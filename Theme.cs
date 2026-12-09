using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace CorrectorTexto;

/// <summary>Colores de un tema (claro u oscuro) al estilo de Windows 11.</summary>
internal sealed record Palette(
    bool Dark,
    Color Window,      // fondo de la ventana
    Color Surface,     // tarjetas, cuadros de texto, listas
    Color SurfaceAlt,  // botones, cabeceras, hover
    Color Border,
    Color Text,
    Color SubtleText,
    Color Accent,
    Color AccentText,  // texto sobre el color de acento
    Color Selection,
    Color Danger,
    Color Success);

/// <summary>
/// Tema visual: sigue el modo claro/oscuro de Windows, barra de título oscura, esquinas redondeadas
/// (Windows 11), tipografía Segoe UI Variable y barras de desplazamiento oscuras.
/// </summary>
internal static class Theme
{
    public static readonly Palette Light = new(false,
        Window: Color.FromArgb(243, 243, 243), Surface: Color.FromArgb(255, 255, 255), SurfaceAlt: Color.FromArgb(249, 249, 249),
        Border: Color.FromArgb(222, 222, 222), Text: Color.FromArgb(27, 27, 27), SubtleText: Color.FromArgb(96, 96, 96),
        Accent: Color.FromArgb(0, 95, 184), AccentText: Color.White, Selection: Color.FromArgb(204, 228, 247),
        Danger: Color.FromArgb(196, 43, 28), Success: Color.FromArgb(15, 123, 15));

    public static readonly Palette DarkPalette = new(true,
        Window: Color.FromArgb(32, 32, 32), Surface: Color.FromArgb(43, 43, 43), SurfaceAlt: Color.FromArgb(55, 55, 55),
        Border: Color.FromArgb(70, 70, 70), Text: Color.FromArgb(240, 240, 240), SubtleText: Color.FromArgb(170, 170, 170),
        Accent: Color.FromArgb(76, 194, 255), AccentText: Color.FromArgb(0, 0, 0), Selection: Color.FromArgb(0, 80, 130),
        Danger: Color.FromArgb(255, 153, 164), Success: Color.FromArgb(108, 203, 95));

    /// <summary>Paleta actual (se recalcula cuando Windows cambia de tema).</summary>
    public static Palette Current { get; private set; } = Detect();

    public static event Action? Changed;

    private static readonly Lazy<string> UiFontFamily = new(() => FontExists("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI");
    private static readonly Lazy<string> DisplayFontFamily = new(() => FontExists("Segoe UI Variable Display") ? "Segoe UI Variable Display" : "Segoe UI");

    public static Font UiFont(float size = 9.5f, FontStyle style = FontStyle.Regular) => new(UiFontFamily.Value, size, style);

    // Colores de "se quita" / "se añade" en la vista previa.
    public static Color DiffRemovedText => Current.Dark ? Color.FromArgb(255, 153, 164) : Color.FromArgb(185, 28, 28);
    public static Color DiffRemovedBack => Current.Dark ? Color.FromArgb(90, 30, 36) : Color.FromArgb(254, 226, 226);
    public static Color DiffAddedText => Current.Dark ? Color.FromArgb(120, 214, 110) : Color.FromArgb(21, 128, 61);
    public static Color DiffAddedBack => Current.Dark ? Color.FromArgb(24, 66, 34) : Color.FromArgb(220, 252, 231);
    public static Font TitleFont(float size = 12f) => new(DisplayFontFamily.Value, size, FontStyle.Bold);

    static Theme()
    {
        SystemEvents.UserPreferenceChanged += (_, e) =>
        {
            if (e.Category != UserPreferenceCategory.General) return;
            var p = Detect();
            if (p.Dark == Current.Dark) return;
            Current = p;
            Changed?.Invoke();
        };
    }

    /// <summary>Modo de Windows: "Elige el modo de aplicación predeterminado" (claro/oscuro).</summary>
    public static Palette Detect()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (k?.GetValue("AppsUseLightTheme") is int light && light == 0) return DarkPalette;
        }
        catch { /* sin acceso: tema claro */ }
        return Light;
    }

    private static bool FontExists(string name)
    {
        using var f = new Font(name, 10f);
        return f.Name.Equals(name, StringComparison.OrdinalIgnoreCase);
    }

    // ───────────────────────── Ventana (DWM) ─────────────────────────

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? appName, string? idList);

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2, DWMWCP_ROUNDSMALL = 3;

    /// <summary>Barra de título clara/oscura y esquinas redondeadas (en Windows 10 se ignora sin error).</summary>
    public static void ApplyWindowChrome(IntPtr hwnd, bool smallCorners = false)
    {
        int dark = Current.Dark ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
        int corner = smallCorners ? DWMWCP_ROUNDSMALL : DWMWCP_ROUND;
        DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
    }

    // ───────────────────────── Controles ─────────────────────────

    /// <summary>Aplica el tema a un formulario y a todos sus controles.</summary>
    public static void Apply(Control root)
    {
        var p = Current;
        if (root is Form f)
        {
            f.BackColor = p.Window;
            f.ForeColor = p.Text;
            if (f.IsHandleCreated) ApplyWindowChrome(f.Handle);
        }
        foreach (Control c in root.Controls) ApplyControl(c, p);
    }

    private static void ApplyControl(Control c, Palette p)
    {
        if (c.Tag as string == "keep-colors") return; // controles que se pintan solos

        switch (c)
        {
            case Button b:
                b.FlatStyle = FlatStyle.Flat;
                b.UseVisualStyleBackColor = false;
                bool primary = b.FindForm()?.AcceptButton == b;
                b.BackColor = primary ? p.Accent : p.SurfaceAlt;
                b.ForeColor = primary ? p.AccentText : p.Text;
                b.FlatAppearance.BorderColor = primary ? p.Accent : p.Border;
                b.FlatAppearance.MouseOverBackColor = primary ? ControlPaint.Light(p.Accent, 0.15f) : p.Border;
                b.FlatAppearance.MouseDownBackColor = primary ? ControlPaint.Dark(p.Accent, 0.05f) : p.Border;
                b.Padding = new Padding(4, 0, 4, 0);
                b.Cursor = Cursors.Hand;
                break;
            case TextBoxBase t:
                t.BackColor = t is RichTextBox && ((RichTextBox)t).ReadOnly ? p.Surface : p.Surface;
                t.ForeColor = p.Text;
                if (t is TextBox tb) tb.BorderStyle = BorderStyle.FixedSingle;
                else if (t is RichTextBox rtb) rtb.BorderStyle = BorderStyle.None; // el borde 3D clásico desentona
                DarkScrollbars(t);
                break;
            case ComboBox cb:
                cb.FlatStyle = FlatStyle.Flat;
                cb.BackColor = p.Surface;
                cb.ForeColor = p.Text;
                DarkScrollbars(cb, "CFD");
                break;
            case CheckedListBox clb:
                clb.BackColor = p.Surface;
                clb.ForeColor = p.Text;
                clb.BorderStyle = BorderStyle.FixedSingle;
                DarkScrollbars(clb);
                break;
            case ListBox lb:
                lb.BackColor = p.Surface;
                lb.ForeColor = p.Text;
                lb.BorderStyle = BorderStyle.FixedSingle;
                DarkScrollbars(lb);
                break;
            case ListView lv:
                lv.BackColor = p.Surface;
                lv.ForeColor = p.Text;
                lv.BorderStyle = BorderStyle.FixedSingle;
                DarkScrollbars(lv);
                break;
            case DataGridView g:
                g.BackgroundColor = p.Surface;
                g.GridColor = p.Border;
                g.BorderStyle = BorderStyle.FixedSingle;
                g.EnableHeadersVisualStyles = false;
                g.ColumnHeadersDefaultCellStyle.BackColor = p.SurfaceAlt;
                g.ColumnHeadersDefaultCellStyle.ForeColor = p.Text;
                g.ColumnHeadersDefaultCellStyle.SelectionBackColor = p.SurfaceAlt;
                g.RowHeadersDefaultCellStyle.BackColor = p.SurfaceAlt;
                g.RowHeadersDefaultCellStyle.ForeColor = p.Text;
                g.RowHeadersDefaultCellStyle.SelectionBackColor = p.Selection;
                g.DefaultCellStyle.BackColor = p.Surface;
                g.DefaultCellStyle.ForeColor = p.Text;
                g.DefaultCellStyle.SelectionBackColor = p.Selection;
                g.DefaultCellStyle.SelectionForeColor = p.Text;
                DarkScrollbars(g);
                break;
            case CheckBox or RadioButton:
                c.ForeColor = p.Text;
                c.BackColor = Color.Transparent;
                if (c is CheckBox chk) chk.FlatStyle = FlatStyle.Standard;
                break;
            case LinkLabel ll:
                ll.LinkColor = p.Accent;
                ll.ActiveLinkColor = p.Accent;
                ll.VisitedLinkColor = p.Accent;
                ll.BackColor = Color.Transparent;
                break;
            case Label l:
                l.BackColor = Color.Transparent;
                // Respeta los textos de estado en color (rojo/verde/gris) y los "atenuados".
                if (l.ForeColor == SystemColors.ControlText || l.ForeColor == Light.Text || l.ForeColor == DarkPalette.Text)
                    l.ForeColor = p.Text;
                else if (l.ForeColor == Color.DimGray || l.ForeColor == Color.Gray || l.ForeColor == Light.SubtleText || l.ForeColor == DarkPalette.SubtleText)
                    l.ForeColor = p.SubtleText;
                break;
            case TabControl tc:
                foreach (TabPage tp in tc.TabPages)
                {
                    tp.UseVisualStyleBackColor = false;
                    tp.BackColor = p.Window;
                    tp.ForeColor = p.Text;
                }
                break;
            case SplitContainer sc:
                sc.BackColor = p.Border;
                sc.Panel1.BackColor = sc.Panel2.BackColor = p.Window;
                break;
            case Panel or TableLayoutPanel or FlowLayoutPanel or GroupBox or TabPage:
                c.BackColor = c.BackColor == SystemColors.Window || c.BackColor == Light.Surface || c.BackColor == DarkPalette.Surface
                    ? p.Surface : p.Window;
                c.ForeColor = p.Text;
                break;
        }
        foreach (Control child in c.Controls) ApplyControl(child, p);
    }

    /// <summary>Barras de desplazamiento oscuras en modo oscuro (tema "DarkMode_Explorer" de Windows).</summary>
    private static void DarkScrollbars(Control c, string kind = "Explorer")
    {
        void Set() => SetWindowTheme(c.Handle, Current.Dark ? $"DarkMode_{kind}" : (kind == "CFD" ? "CFD" : "Explorer"), null);
        if (c.IsHandleCreated) Set();
        else c.HandleCreated += (_, _) => Set();
    }
}

/// <summary>Colores de los menús (bandeja) según el tema.</summary>
internal sealed class ThemedMenuColors : ProfessionalColorTable
{
    private static Palette P => Theme.Current;
    public override Color ToolStripDropDownBackground => P.Surface;
    public override Color ImageMarginGradientBegin => P.Surface;
    public override Color ImageMarginGradientMiddle => P.Surface;
    public override Color ImageMarginGradientEnd => P.Surface;
    public override Color MenuBorder => P.Border;
    public override Color MenuItemBorder => P.SurfaceAlt;
    public override Color MenuItemSelected => P.SurfaceAlt;
    public override Color MenuItemSelectedGradientBegin => P.SurfaceAlt;
    public override Color MenuItemSelectedGradientEnd => P.SurfaceAlt;
    public override Color SeparatorDark => P.Border;
    public override Color SeparatorLight => P.Border;
    public override Color CheckBackground => P.SurfaceAlt;
    public override Color CheckSelectedBackground => P.SurfaceAlt;
}

internal sealed class ThemedMenuRenderer : ToolStripProfessionalRenderer
{
    public ThemedMenuRenderer() : base(new ThemedMenuColors()) { RoundedEdges = true; }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        e.TextColor = e.Item.Enabled ? Theme.Current.Text : Theme.Current.SubtleText;
        base.OnRenderItemText(e);
    }

    protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
    {
        e.ArrowColor = Theme.Current.Text;
        base.OnRenderArrow(e);
    }
}

/// <summary>Escala de pantalla: los tamaños en píxeles se escriben pensando en el 100 % y se multiplican.</summary>
internal static class Dpi
{
    public static float Scale(Control c) => c.DeviceDpi / 96f;
    public static int S(Control c, float px) => (int)Math.Round(px * c.DeviceDpi / 96f);
    public static float F(Control c, float px) => px * c.DeviceDpi / 96f;
}

/// <summary>Formulario que aplica el tema de Windows automáticamente (y lo actualiza si cambia).</summary>
internal class ThemedForm : Form
{
    private bool _scaled;

    public ThemedForm()
    {
        Font = Theme.UiFont();
        // Las ventanas se diseñan a 96 ppp (100 %). Con esto, en pantallas al 125 % / 150 % todos los tamaños
        // y posiciones se escalan igual que las letras (antes solo crecían las letras y el texto se cortaba).
        AutoScaleMode = AutoScaleMode.None; // escalado manual y único en OnLoad
        Icon = AppIcons.Window;
        Theme.Changed += OnThemeChanged;
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyWindowChrome(Handle);
    }

    protected override void OnLoad(EventArgs e)
    {
        // Los controles se crean por código (sin diseñador): aplicamos el escalado una vez, al cargar.
        if (!_scaled && DeviceDpi != 96)
        {
            _scaled = true;
            Scale(new SizeF(DeviceDpi / 96f, DeviceDpi / 96f));
        }
        Theme.Apply(this);
        base.OnLoad(e);
    }

    private void OnThemeChanged()
    {
        if (IsDisposed) return;
        if (InvokeRequired) { BeginInvoke(OnThemeChanged); return; }
        Theme.Apply(this);
        Invalidate(true);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) Theme.Changed -= OnThemeChanged;
        base.Dispose(disposing);
    }
}
