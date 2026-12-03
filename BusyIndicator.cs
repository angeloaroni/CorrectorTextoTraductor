namespace CorrectorTexto;

/// <summary>
/// Pastilla flotante junto al cursor ("Corrigiendo…") con un icono que gira, colores del tema y esquinas
/// redondeadas. No roba el foco, así el Ctrl+V posterior llega a la aplicación donde estaba el texto.
/// </summary>
internal sealed class BusyIndicator : Form
{
    private readonly Label _label;
    private readonly Label _spinner;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 90 };
    private float _angle;

    public BusyIndicator()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Padding = new Padding(12, 8, 14, 8);

        var p = Theme.Current;
        BackColor = p.Surface;

        // Icono de "sincronizar" de Fluent que gira mientras se trabaja.
        _spinner = new Label
        {
            AutoSize = false, Size = new Size(22, 22), Margin = new Padding(0, 0, 8, 0),
            Tag = "keep-colors", BackColor = p.Surface,
        };
        _spinner.Paint += (_, e) =>
        {
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            e.Graphics.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
            e.Graphics.TranslateTransform(11, 11);
            e.Graphics.RotateTransform(_angle);
            using var f = FluentIcons.Font(12f);
            using var b = new SolidBrush(Theme.Current.Accent);
            var sz = e.Graphics.MeasureString(FluentIcons.Sync, f);
            e.Graphics.DrawString(FluentIcons.Sync, f, b, -sz.Width / 2, -sz.Height / 2);
        };

        _label = new Label
        {
            AutoSize = true, ForeColor = p.Text, BackColor = p.Surface, Tag = "keep-colors",
            Font = Theme.UiFont(10f), Text = "Corrigiendo…", Margin = new Padding(0, 2, 0, 0),
        };

        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false, BackColor = p.Surface, Margin = Padding.Empty };
        row.Controls.Add(_spinner);
        row.Controls.Add(_label);
        Controls.Add(row);

        _timer.Tick += (_, _) => { _angle = (_angle + 30) % 360; _spinner.Invalidate(); };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_NOACTIVATE | Native.WS_EX_TOOLWINDOW | Native.WS_EX_TOPMOST;
            return cp;
        }
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyWindowChrome(Handle); // esquinas redondeadas y sombra de Windows 11
    }

    public void ShowNearCursor(string text)
    {
        _label.Text = text;
        var p = Cursor.Position;
        var screen = Screen.FromPoint(p).WorkingArea;
        var size = GetPreferredSize(Size.Empty);
        Location = new Point(Math.Min(p.X + 16, screen.Right - size.Width), Math.Min(p.Y + 20, screen.Bottom - size.Height));
        _timer.Start();
        if (!Visible) Show();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) _timer.Stop();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _timer.Dispose();
        base.Dispose(disposing);
    }
}
