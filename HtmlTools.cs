using System.Text;
using System.Text.RegularExpressions;

namespace CorrectorTexto;

/// <summary>
/// Utilidades para corregir HTML sin romperlo: detectar HTML, comprobar que la IA no ha tocado
/// el código y extraer solo el texto visible (para LanguageTool).
/// </summary>
internal static partial class HtmlTools
{
    // Todo lo que NO es texto visible: comentarios, <script>, <style>, etiquetas y entidades.
    [GeneratedRegex(@"<!--.*?-->|<script\b.*?</script\s*>|<style\b.*?</style\s*>|<[^<>]+>",
        RegexOptions.Singleline | RegexOptions.IgnoreCase)]
    private static partial Regex MarkupRegex();

    [GeneratedRegex(@"&(#\d+|#x[0-9a-fA-F]+|[a-zA-Z][a-zA-Z0-9]*);")]
    private static partial Regex EntityRegex();

    [GeneratedRegex(@"</[a-zA-Z][\w-]*\s*>|<(br|hr|img|input|meta|link)\b[^<>]*>|<!--", RegexOptions.IgnoreCase)]
    private static partial Regex HtmlSignal();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();

    // Etiquetas que separan bloques de texto (el corrector no debe unir frases a través de ellas).
    private static readonly HashSet<string> BlockTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "p","div","br","li","ul","ol","h1","h2","h3","h4","h5","h6","tr","td","th","table","section",
        "article","header","footer","nav","aside","main","blockquote","pre","hr","dt","dd","figure",
        "figcaption","option","button","label","title","form","fieldset","legend","summary","details",
    };

    public static bool LooksLikeHtml(string text) => HtmlSignal().IsMatch(text);

    /// <summary>Secuencia de todo el código (etiquetas, comentarios, scripts, estilos, entidades), normalizando espacios.</summary>
    private static List<string> MarkupSkeleton(string html)
    {
        var parts = MarkupRegex().Matches(html).Select(m => Spaces().Replace(m.Value, " ")).ToList();
        parts.AddRange(EntityRegex().Matches(html).Select(m => m.Value).Order(StringComparer.Ordinal));
        return parts;
    }

    /// <summary>true si el resultado conserva exactamente el mismo código que el original.</summary>
    public static bool SameMarkup(string original, string result) =>
        MarkupSkeleton(original).SequenceEqual(MarkupSkeleton(result));

    /// <summary>
    /// Texto visible y, para cada carácter, su posición en el original (-1 si es un separador añadido).
    /// </summary>
    public static (string Plain, int[] Map) ExtractVisibleText(string html)
    {
        var sb = new StringBuilder(html.Length);
        var map = new List<int>(html.Length);

        void AddText(int start, int end)
        {
            int i = start;
            while (i < end)
            {
                var ent = EntityRegex().Match(html, i, end - i);
                int stop = ent.Success ? ent.Index : end;
                for (int k = i; k < stop; k++) { sb.Append(html[k]); map.Add(k); }
                if (!ent.Success) break;
                sb.Append(' '); map.Add(-1); // entidad: hueco que no se puede editar
                i = ent.Index + ent.Length;
            }
        }

        int pos = 0;
        foreach (Match m in MarkupRegex().Matches(html))
        {
            AddText(pos, m.Index);
            if (IsBlock(m.Value)) { sb.Append('\n'); map.Add(-1); }
            pos = m.Index + m.Length;
        }
        AddText(pos, html.Length);
        return (sb.ToString(), map.ToArray());
    }

    private static bool IsBlock(string markup)
    {
        if (markup.StartsWith("<!--") || markup.StartsWith("<script", StringComparison.OrdinalIgnoreCase)
            || markup.StartsWith("<style", StringComparison.OrdinalIgnoreCase)) return true;
        var name = new string(markup.TrimStart('<', '/').TakeWhile(c => char.IsLetterOrDigit(c)).ToArray());
        return BlockTags.Contains(name);
    }
}
