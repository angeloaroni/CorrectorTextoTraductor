using System.Text;
using System.Text.Json.Nodes;

namespace CorrectorTexto;

/// <summary>
/// Corrección ortográfica y gramatical con la API pública gratuita de LanguageTool.
/// No reescribe ni cambia el estilo: aplica la primera sugerencia de cada error detectado.
/// Respeta el diccionario personal y, si el texto es HTML, solo toca el texto visible.
/// </summary>
internal sealed class LanguageToolService : ITextProcessor
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(30) };
    private readonly Uri _endpoint;
    private readonly string _language;

    public bool SupportsRewrite => false;

    public LanguageToolService(string baseUrl, string language)
    {
        if (!Uri.TryCreate(baseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var b) || b.Scheme is not ("http" or "https"))
            throw new UserFacingException("La URL de LanguageTool no es válida. Revísala en Ajustes.");
        _endpoint = new Uri(b, "check");
        _language = string.IsNullOrWhiteSpace(language) ? "auto" : language;
    }

    public async Task<ProcessOutput> ProcessAsync(ProcessRequest req, CancellationToken ct = default)
    {
        if (!req.Action.CorrectOnly)
            throw new UserFacingException("LanguageTool solo corrige ortografía y gramática.");

        var original = req.Text;
        string plain;
        int[] map;
        if (req.IsHtml)
        {
            (plain, map) = HtmlTools.ExtractVisibleText(original);
        }
        else
        {
            plain = original;
            map = Enumerable.Range(0, original.Length).ToArray();
        }
        if (string.IsNullOrWhiteSpace(plain)) return new ProcessOutput(original);

        var matches = await CheckAsync(plain, ct);
        var protectedRanges = FindDictionaryRanges(plain, req.Dictionary);

        // Convertimos cada sugerencia a una edición sobre el texto original.
        var edits = new List<(int Start, int Length, string Repl)>();
        foreach (var (offset, length, suggestion) in matches)
        {
            if (offset < 0 || offset + length > plain.Length) continue;
            var repl = AvoidDoublePunctuation(plain, offset, length, suggestion);
            if (protectedRanges.Any(r => offset < r.End && offset + length > r.Start)) continue;
            if (!TryMap(map, offset, length, original.Length, out int start)) continue;
            edits.Add((start, length, repl));
        }

        // Aplicamos de atrás hacia delante para que las posiciones sigan siendo válidas.
        var sb = new StringBuilder(original);
        int lastStart = int.MaxValue;
        foreach (var e in edits.OrderByDescending(e => e.Start))
        {
            if (e.Start + e.Length > lastStart) continue; // se solapa con otra corrección
            sb.Remove(e.Start, e.Length).Insert(e.Start, e.Repl);
            lastStart = e.Start;
        }
        return new ProcessOutput(sb.ToString());
    }

    /// <summary>
    /// Algunas reglas sugieren p. ej. "ola" → "hola," aunque la coma ya esté detrás; evitamos duplicarla.
    /// </summary>
    private static string AvoidDoublePunctuation(string text, int offset, int length, string repl)
    {
        if (repl.Length > 1 && char.IsPunctuation(repl[^1]))
        {
            int after = offset + length;
            if (after < text.Length && text[after] == repl[^1]) repl = repl[..^1];
        }
        if (repl.Length > 1 && char.IsPunctuation(repl[0]) && offset > 0 && text[offset - 1] == repl[0])
            repl = repl[1..];
        return repl;
    }

    /// <summary>El tramo [offset, offset+length) debe corresponder a caracteres contiguos del original.</summary>
    private static bool TryMap(int[] map, int offset, int length, int originalLength, out int start)
    {
        start = -1;
        if (length == 0)
        {
            // Inserción: la colocamos justo antes del carácter equivalente (o al final).
            start = offset < map.Length ? map[offset] : (map.Length > 0 && map[^1] >= 0 ? map[^1] + 1 : originalLength);
            return start >= 0;
        }
        start = map[offset];
        if (start < 0) return false;
        for (int i = 1; i < length; i++)
            if (map[offset + i] != start + i) return false; // cruza una etiqueta o entidad
        return true;
    }

    private static List<(int Start, int End)> FindDictionaryRanges(string text, IReadOnlyCollection<string> dictionary)
    {
        var ranges = new List<(int, int)>();
        foreach (var term in dictionary.Where(t => !string.IsNullOrWhiteSpace(t)))
        {
            int i = 0;
            while ((i = text.IndexOf(term, i, StringComparison.OrdinalIgnoreCase)) >= 0)
            {
                ranges.Add((i, i + term.Length));
                i += term.Length;
            }
        }
        return ranges;
    }

    private async Task<List<(int Offset, int Length, string Repl)>> CheckAsync(string text, CancellationToken ct)
    {
        var form = new Dictionary<string, string> { ["text"] = text, ["language"] = _language };
        if (_language == "auto") form["preferredVariants"] = "es,en-US,pt-PT,de-DE,ca-ES";

        HttpResponseMessage resp;
        try
        {
            resp = await Http.PostAsync(_endpoint, new FormUrlEncodedContent(form), ct);
        }
        catch (HttpRequestException ex)
        {
            throw new UserFacingException("Sin conexión con LanguageTool. Comprueba tu internet.", ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new UserFacingException("LanguageTool tardó demasiado en responder.", ex);
        }

        using (resp)
        {
            if ((int)resp.StatusCode == 429)
                throw new UserFacingException("Límite gratuito de LanguageTool alcanzado. Espera un minuto.");
            if ((int)resp.StatusCode == 413)
                throw new UserFacingException("Texto demasiado largo para LanguageTool gratuito; selecciona menos.");
            if (!resp.IsSuccessStatusCode)
                throw new UserFacingException($"Error {(int)resp.StatusCode} de LanguageTool.");

            var json = JsonNode.Parse(await resp.Content.ReadAsStringAsync(ct));
            var list = new List<(int, int, string)>();
            foreach (var m in json?["matches"]?.AsArray() ?? [])
            {
                var repl = m?["replacements"]?.AsArray().FirstOrDefault()?["value"]?.GetValue<string>();
                if (repl == null) continue;
                // Las posiciones son en unidades UTF-16, igual que string en .NET.
                list.Add((m?["offset"]?.GetValue<int>() ?? -1, m?["length"]?.GetValue<int>() ?? 0, repl));
            }
            return list;
        }
    }
}
