using System.Diagnostics;
using System.Text;

namespace CorrectorTexto;

/// <summary>
/// Regla por aplicación: si el nombre del programa o el título de la ventana contienen <see cref="Match"/>,
/// se aplica <see cref="Mode"/>: "excluir" (los atajos no hacen nada) o un tono: "formal", "cercano", "neutro".
/// </summary>
internal sealed class AppRule
{
    public string Match { get; set; } = "";
    public string Mode { get; set; } = "neutro";

    public static readonly (string Id, string Label)[] Modes =
    [
        ("excluir", "Excluir (no actuar)"),
        ("formal", "Tono formal"),
        ("cercano", "Tono cercano"),
        ("neutro", "Tono neutro"),
    ];

    public static List<AppRule> Defaults() =>
    [
        new() { Match = "Outlook", Mode = "formal" },
        new() { Match = "WhatsApp", Mode = "cercano" },
        new() { Match = "Telegram", Mode = "cercano" },
        new() { Match = "KeePass", Mode = "excluir" },
        new() { Match = "1Password", Mode = "excluir" },
        new() { Match = "Bitwarden", Mode = "excluir" },
    ];
}

/// <summary>Programa y título de la ventana activa.</summary>
internal sealed record ForegroundApp(string ProcessName, string Title)
{
    /// <summary>Nombre legible para avisos ("Outlook", "chrome — Gmail"…).</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Title) ? ProcessName : $"{ProcessName} — {Truncate(Title, 40)}";

    private static string Truncate(string s, int n) => s.Length <= n ? s : s[..n] + "…";

    public static ForegroundApp Get(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return new("", "");
        var title = GetTitle(hwnd);
        var process = GetProcessName(hwnd);

        // Las apps de la Microsoft Store se muestran dentro de ApplicationFrameHost: buscamos la ventana real.
        if (process.Equals("ApplicationFrameHost", StringComparison.OrdinalIgnoreCase))
        {
            Native.GetWindowThreadProcessId(hwnd, out uint hostPid);
            string? inner = null;
            Native.EnumChildWindows(hwnd, (child, _) =>
            {
                Native.GetWindowThreadProcessId(child, out uint pid);
                if (pid != hostPid) { inner = GetProcessName(child); return false; }
                return true;
            }, IntPtr.Zero);
            if (inner != null) process = inner;
        }
        return new(process, title);
    }

    private static string GetTitle(IntPtr hwnd)
    {
        var sb = new StringBuilder(512);
        Native.GetWindowText(hwnd, sb, sb.Capacity);
        return sb.ToString();
    }

    private static string GetProcessName(IntPtr hwnd)
    {
        try
        {
            Native.GetWindowThreadProcessId(hwnd, out uint pid);
            using var p = Process.GetProcessById((int)pid);
            return p.ProcessName;
        }
        catch { return ""; }
    }
}

internal static class AppRules
{
    /// <summary>Primera regla que coincide con el programa o el título, o null.</summary>
    public static AppRule? Find(IEnumerable<AppRule> rules, ForegroundApp app) =>
        rules.FirstOrDefault(r => !string.IsNullOrWhiteSpace(r.Match) &&
            (app.ProcessName.Contains(r.Match.Trim(), StringComparison.OrdinalIgnoreCase) ||
             app.Title.Contains(r.Match.Trim(), StringComparison.OrdinalIgnoreCase)));

    /// <summary>Tono de la regla ("formal", "cercano", "neutro"), o null si no hay regla de tono.</summary>
    public static string? ToneFor(AppRule? rule) => rule?.Mode is "formal" or "cercano" or "neutro" ? rule.Mode : null;

    /// <summary>Programas con ventana visible ahora mismo (para el botón "Añadir programa abierto").</summary>
    public static List<string> OpenProgramNames()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrWhiteSpace(p.MainWindowTitle)
                    && p.ProcessName is not ("ApplicationFrameHost" or "TextInputHost" or "CorrectorTexto"))
                    names.Add(p.ProcessName);
            }
            catch { /* proceso sin acceso */ }
            finally { p.Dispose(); }
        }
        return names.ToList();
    }
}
