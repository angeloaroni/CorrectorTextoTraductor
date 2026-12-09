using System.Text.Json;
using System.Text.Json.Serialization;

namespace CorrectorTexto;

/// <summary>Resultado de "Revisar antes de enviar".</summary>
internal sealed class ReviewResult
{
    [JsonPropertyName("resumen")] public string Summary { get; set; } = "";
    [JsonPropertyName("puntos")] public List<ReviewPoint> Points { get; set; } = new();
    [JsonPropertyName("texto_corregido")] public string Corrected { get; set; } = "";
}

internal sealed class ReviewPoint
{
    /// <summary>error | tono | adjunto | datos | claridad | saludo</summary>
    [JsonPropertyName("tipo")] public string Kind { get; set; } = "";
    [JsonPropertyName("texto")] public string Text { get; set; } = "";
    [JsonPropertyName("sugerencia")] public string Suggestion { get; set; } = "";
}

/// <summary>Resultado de "Corregir y explicar".</summary>
internal sealed class ExplainResult
{
    [JsonPropertyName("texto_corregido")] public string Corrected { get; set; } = "";
    [JsonPropertyName("cambios")] public List<ExplainedChange> Changes { get; set; } = new();
}

internal sealed class ExplainedChange
{
    [JsonPropertyName("original")] public string Original { get; set; } = "";
    [JsonPropertyName("correccion")] public string Correction { get; set; } = "";
    [JsonPropertyName("explicacion")] public string Explanation { get; set; } = "";
}

/// <summary>
/// Lectura tolerante de las respuestas JSON de las IA: admite ```json … ```, texto antes o después del objeto
/// y mayúsculas distintas en los nombres.
/// </summary>
internal static class JsonReply
{
    private static readonly JsonSerializerOptions Opts = new()
    {
        PropertyNameCaseInsensitive = true,
        AllowTrailingCommas = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
    };

    public static bool TryParse<T>(string raw, out T? value) where T : class
    {
        value = null;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        int start = raw.IndexOf('{'), end = raw.LastIndexOf('}');
        if (start < 0 || end <= start) return false;
        try
        {
            value = JsonSerializer.Deserialize<T>(raw[start..(end + 1)], Opts);
            return value != null;
        }
        catch (JsonException) { return false; }
    }

    /// <summary>Para ProcessorChain: ¿la respuesta es una revisión válida?</summary>
    public static bool IsReview(string raw) => TryParse<ReviewResult>(raw, out var r) && r!.Corrected.Length > 0;

    /// <summary>Para ProcessorChain: ¿la respuesta es una corrección explicada válida?</summary>
    public static bool IsExplain(string raw) => TryParse<ExplainResult>(raw, out var r) && r!.Corrected.Length > 0;
}
