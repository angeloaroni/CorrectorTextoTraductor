namespace CorrectorTexto;

/// <summary>
/// Iconos oficiales de Windows: fuente "Segoe Fluent Icons" (Windows 11) o "Segoe MDL2 Assets" (Windows 10),
/// que comparten los códigos de los iconos usados aquí.
/// </summary>
internal static class FluentIcons
{
    public const string Check = "";
    public const string Edit = "";
    public const string Contact = "";      // formal
    public const string Emoji = "";        // cercano
    public const string List = "";         // resumir
    public const string Add = "";          // desarrollar
    public const string Globe = "";        // traducir
    public const string Reply = "";        // responder
    public const string Star = "";         // acción propia
    public const string Search = "";
    public const string Settings = "";
    public const string History = "";
    public const string Chart = "";        // uso
    public const string Pause = "";
    public const string Play = "";
    public const string Refresh = "";
    public const string Download = "";
    public const string Close = "";
    public const string Sync = "";

    private static readonly Lazy<string> Family = new(() =>
    {
        foreach (var name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
        {
            using var f = new Font(name, 10f);
            if (f.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return name;
        }
        return "Segoe UI Symbol";
    });

    public static Font Font(float size) => new(Family.Value, size, GraphicsUnit.Point);

    /// <summary>Icono para una acción del menú.</summary>
    public static string ForAction(TextAction a) => a.Id switch
    {
        "correct" => Check,
        "improve" => Edit,
        "formal" => Contact,
        "informal" => Emoji,
        "summarize" => List,
        "expand" => Add,
        "reply" => Reply,
        _ when a.Id.StartsWith("translate") => Globe,
        _ => Star,
    };

    /// <summary>Dibuja un icono en un mapa de bits (para menús de la bandeja).</summary>
    public static Bitmap Render(string glyph, Color color, int px = 16)
    {
        var bmp = new Bitmap(px, px);
        using var g = Graphics.FromImage(bmp);
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
        using var f = new Font(Family.Value, px * 0.62f, GraphicsUnit.Pixel);
        using var b = new SolidBrush(color);
        var sz = g.MeasureString(glyph, f);
        g.DrawString(glyph, f, b, (px - sz.Width) / 2, (px - sz.Height) / 2 + 1);
        return bmp;
    }
}
