using System.Diagnostics;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace CorrectorTexto;

/// <summary>Una versión publicada en GitHub Releases.</summary>
internal sealed record ReleaseInfo(Version Version, string Tag, string? SetupUrl, string? ShaUrl, string PageUrl);

/// <summary>
/// Actualizaciones desde GitHub Releases del repositorio público. Solo se descargan instaladores de ese
/// repositorio, por HTTPS, y se comprueba su SHA-256 antes de ejecutarlos.
/// </summary>
internal static class Updater
{
    public const string Repo = "angeloaroni/CorrectorTextoTraductor";
    private const string LatestUrl = $"https://api.github.com/repos/{Repo}/releases/latest";
    private const string DownloadPrefix = $"https://github.com/{Repo}/releases/download/";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        c.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("CorrectorTexto-updater", "1.0"));
        c.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        return c;
    }

    /// <summary>Versión instalada (Mayor.Menor.Revisión).</summary>
    public static Version Current
    {
        get
        {
            var v = Assembly.GetEntryAssembly()?.GetName().Version ?? new Version(0, 0, 0);
            return new Version(v.Major, v.Minor, Math.Max(0, v.Build));
        }
    }

    /// <summary>Interpreta la respuesta de /releases/latest. Devuelve null si no es válida.</summary>
    public static ReleaseInfo? ParseRelease(string json)
    {
        try
        {
            var n = JsonNode.Parse(json);
            var tag = n?["tag_name"]?.GetValue<string>();
            if (tag == null || !Version.TryParse(tag.TrimStart('v', 'V'), out var v)) return null;
            v = new Version(v.Major, v.Minor, Math.Max(0, v.Build));

            string? setup = null, sha = null;
            foreach (var a in n?["assets"]?.AsArray() ?? [])
            {
                var name = a?["name"]?.GetValue<string>() ?? "";
                var url = a?["browser_download_url"]?.GetValue<string>();
                if (url == null || !url.StartsWith(DownloadPrefix, StringComparison.Ordinal)) continue; // solo de este repo
                if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && name.Contains("Setup", StringComparison.OrdinalIgnoreCase)) setup = url;
                else if (name.EndsWith(".sha256", StringComparison.OrdinalIgnoreCase)) sha = url;
            }
            return new ReleaseInfo(v, tag, setup, sha, n?["html_url"]?.GetValue<string>() ?? $"https://github.com/{Repo}/releases");
        }
        catch { return null; }
    }

    /// <summary>Última versión publicada, o null si no hay ninguna. Lanza UserFacingException si no se puede consultar.</summary>
    public static async Task<ReleaseInfo?> GetLatestAsync()
    {
        HttpResponseMessage resp;
        try { resp = await Http.GetAsync(LatestUrl); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            throw new UserFacingException("No se pudo comprobar si hay actualizaciones (sin conexión con GitHub).", ex);
        }
        using (resp)
        {
            if ((int)resp.StatusCode == 404) return null; // aún no hay versiones publicadas
            if (!resp.IsSuccessStatusCode)
                throw new UserFacingException($"GitHub respondió {(int)resp.StatusCode} al buscar actualizaciones.");
            return ParseRelease(await resp.Content.ReadAsStringAsync());
        }
    }

    public static bool IsNewer(ReleaseInfo r) => r.Version > Current;

    /// <summary>Descarga el instalador y comprueba su SHA-256. Devuelve la ruta local.</summary>
    public static async Task<string> DownloadAsync(ReleaseInfo r)
    {
        if (r.SetupUrl == null || r.ShaUrl == null)
            throw new UserFacingException("Esa versión no tiene instalador publicado. Descárgala desde la página de GitHub.");

        var dir = Path.Combine(Path.GetTempPath(), "CorrectorTexto-update");
        Directory.CreateDirectory(dir);
        var file = Path.Combine(dir, Path.GetFileName(new Uri(r.SetupUrl).LocalPath));
        try
        {
            var expected = ParseSha256(await Http.GetStringAsync(r.ShaUrl));
            await using (var src = await Http.GetStreamAsync(r.SetupUrl))
            await using (var dst = File.Create(file))
                await src.CopyToAsync(dst);

            if (!VerifySha256(file, expected))
            {
                File.Delete(file);
                throw new UserFacingException("El instalador descargado no coincide con su huella SHA-256. No se ha instalado nada.");
            }
            return file;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or IOException)
        {
            throw new UserFacingException("No se pudo descargar la actualización: " + ex.Message, ex);
        }
    }

    /// <summary>Lee el hash de un archivo .sha256 ("hash  nombre" o solo "hash").</summary>
    public static string ParseSha256(string content)
    {
        var hash = content.Trim().Split([' ', '\t', '*'], StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "";
        if (hash.Length != 64 || !hash.All(Uri.IsHexDigit))
            throw new UserFacingException("El archivo de huella SHA-256 de la versión no es válido.");
        return hash.ToLowerInvariant();
    }

    public static bool VerifySha256(string file, string expectedHex)
    {
        using var s = File.OpenRead(file);
        return Convert.ToHexString(SHA256.HashData(s)).Equals(expectedHex, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Lanza el instalador en modo silencioso; cierra esta app y el instalador la vuelve a abrir.</summary>
    public static void RunInstaller(string file)
    {
        // Esperamos 2 s antes de lanzar el instalador para que esta app ya se haya cerrado del todo.
        var args = $"/C timeout /t 2 /nobreak >nul & start \"\" \"{file}\" /SILENT /SUPPRESSMSGBOXES /NORESTART /CLOSEAPPLICATIONS";
        Process.Start(new ProcessStartInfo("cmd.exe", args) { UseShellExecute = false, CreateNoWindow = true });
    }
}
