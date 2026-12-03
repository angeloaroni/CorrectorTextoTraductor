using System.Text.Json;

namespace CorrectorTexto;

/// <summary>Una corrección, traducción o respuesta guardada en el historial.</summary>
internal sealed class HistoryEntry
{
    public DateTime Time { get; set; }
    public string Action { get; set; } = "";
    public string Original { get; set; } = "";
    public string Result { get; set; } = "";
}

/// <summary>
/// Historial de las últimas correcciones, guardado solo en este PC (%APPDATA%\CorrectorTexto\history.json).
/// </summary>
internal static class HistoryStore
{
    public const int MaxEntries = 50;

    public static string FilePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CorrectorTexto", "history.json");

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = false };
    private static readonly object Gate = new();

    /// <summary>Entradas, de la más reciente a la más antigua.</summary>
    public static List<HistoryEntry> Load()
    {
        lock (Gate)
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<List<HistoryEntry>>(File.ReadAllText(FilePath)) ?? new();
            }
            catch { /* archivo dañado: historial vacío */ }
            return new();
        }
    }

    /// <summary>Añade una entrada (nunca lanza: el historial no debe romper la corrección).</summary>
    public static void Add(string action, string original, string result, DateTime? when = null)
    {
        if (string.IsNullOrWhiteSpace(result)) return;
        try
        {
            lock (Gate)
            {
                var list = Load();
                list.Insert(0, new HistoryEntry { Time = when ?? DateTime.Now, Action = action, Original = original, Result = result });
                if (list.Count > MaxEntries) list.RemoveRange(MaxEntries, list.Count - MaxEntries);
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(list, JsonOpts));
            }
        }
        catch { /* informativo */ }
    }

    public static void Clear()
    {
        lock (Gate)
        {
            try { if (File.Exists(FilePath)) File.Delete(FilePath); } catch { }
        }
    }
}
