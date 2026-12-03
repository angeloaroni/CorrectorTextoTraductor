using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace CorrectorTexto;

internal enum TrayState { Normal, Working, Paused, Error }

/// <summary>
/// Iconos de la app dibujados en tiempo de ejecución (nítidos a cualquier tamaño, sin archivos externos):
/// cuadrado redondeado con degradado y un ✓ (estilo Windows 11). En la bandeja cambian según el estado.
/// </summary>
internal static class AppIcons
{
    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr handle);

    private static readonly Dictionary<(TrayState, int, int), Icon> Cache = new();
    public const int WorkingFrames = 8;

    private static (Color From, Color To) Colors(TrayState s) => s switch
    {
        TrayState.Working => (Color.FromArgb(0, 120, 212), Color.FromArgb(0, 166, 237)),
        TrayState.Paused => (Color.FromArgb(105, 105, 105), Color.FromArgb(140, 140, 140)),
        TrayState.Error => (Color.FromArgb(196, 43, 28), Color.FromArgb(232, 90, 60)),
        _ => (Color.FromArgb(16, 150, 90), Color.FromArgb(14, 165, 233)),
    };

    /// <summary>Dibuja el icono en un mapa de bits de <paramref name="px"/> píxeles.</summary>
    public static Bitmap Render(int px, TrayState state = TrayState.Normal, int frame = 0)
    {
        var bmp = new Bitmap(px, px, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.Clear(Color.Transparent);

        float pad = Math.Max(0.5f, px * 0.04f);
        var r = new RectangleF(pad, pad, px - 2 * pad, px - 2 * pad);
        float radius = px * 0.24f;
        var (c1, c2) = Colors(state);
        using (var path = Rounded(r, radius))
        using (var brush = new LinearGradientBrush(r, c1, c2, 45f))
            g.FillPath(brush, path);

        float w = Math.Max(1.6f, px * 0.11f);
        using var pen = new Pen(Color.White, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        switch (state)
        {
            case TrayState.Working:
            {
                // Arco que gira (8 fotogramas).
                float inset = px * 0.27f;
                var arc = new RectangleF(inset, inset, px - 2 * inset, px - 2 * inset);
                g.DrawArc(pen, arc, frame * (360f / WorkingFrames), 270);
                break;
            }
            case TrayState.Paused:
            {
                float h1 = px * 0.32f, h2 = px * 0.68f;
                g.DrawLine(pen, px * 0.40f, h1, px * 0.40f, h2);
                g.DrawLine(pen, px * 0.60f, h1, px * 0.60f, h2);
                break;
            }
            case TrayState.Error:
            {
                g.DrawLine(pen, px * 0.5f, px * 0.27f, px * 0.5f, px * 0.58f);
                using var dot = new SolidBrush(Color.White);
                float d = w * 1.15f;
                g.FillEllipse(dot, px * 0.5f - d / 2, px * 0.72f - d / 2, d, d);
                break;
            }
            default:
                g.DrawLines(pen, new PointF[] { new(px * 0.28f, px * 0.53f), new(px * 0.44f, px * 0.69f), new(px * 0.73f, px * 0.34f) });
                break;
        }
        return bmp;
    }

    /// <summary>Icono para la bandeja (al tamaño que pide Windows según el escalado de pantalla), en caché.</summary>
    public static Icon Tray(TrayState state, int frame = 0)
    {
        int px = SystemInformation.SmallIconSize.Width;
        var key = (state, state == TrayState.Working ? frame % WorkingFrames : 0, px);
        if (Cache.TryGetValue(key, out var icon)) return icon;
        using var bmp = Render(px, state, key.Item2);
        return Cache[key] = ToIcon(bmp);
    }

    /// <summary>Icono de las ventanas (barra de título y Alt+Tab).</summary>
    public static Icon Window => _window ??= LoadWindowIcon();
    private static Icon? _window;

    private static Icon LoadWindowIcon()
    {
        // El .exe lleva el icono multirresolución (assets\CorrectorTexto.ico); si no, se dibuja.
        try
        {
            if (Environment.ProcessPath is { } exe && Icon.ExtractAssociatedIcon(exe) is { } ico) return ico;
        }
        catch { }
        using var bmp = Render(32);
        return ToIcon(bmp);
    }

    private static Icon ToIcon(Bitmap bmp)
    {
        IntPtr h = bmp.GetHicon();
        try
        {
            using var tmp = Icon.FromHandle(h);
            return (Icon)tmp.Clone(); // copia propia: el identificador original se libera sin fugas
        }
        finally { DestroyIcon(h); }
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Escribe un archivo .ico multirresolución (PNG por tamaño), para el .exe y el instalador.</summary>
    public static void WriteIcoFile(string path, int[] sizes)
    {
        var images = sizes.Select(s =>
        {
            using var bmp = Render(s);
            using var ms = new MemoryStream();
            bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            return (Size: s, Data: ms.ToArray());
        }).ToList();

        using var fs = File.Create(path);
        using var w = new BinaryWriter(fs);
        w.Write((short)0); w.Write((short)1); w.Write((short)images.Count); // cabecera ICONDIR
        int offset = 6 + 16 * images.Count;
        foreach (var (size, data) in images)
        {
            w.Write((byte)(size >= 256 ? 0 : size)); w.Write((byte)(size >= 256 ? 0 : size));
            w.Write((byte)0); w.Write((byte)0); w.Write((short)1); w.Write((short)32);
            w.Write(data.Length); w.Write(offset);
            offset += data.Length;
        }
        foreach (var (_, data) in images) w.Write(data);
    }
}
