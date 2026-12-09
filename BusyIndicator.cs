using System.Drawing.Drawing2D;

namespace CorrectorTexto;

/// <summary>
/// Pastilla flotante junto al cursor ("Corrigiendo…"): un círculo animado (estilo Windows 11) centrado a la
/// izquierda y el texto a su lado, con colores del tema, esquinas redondeadas y sombra. Todo se dibuja a mano
/// y a escala de pantalla. No roba el foco: el Ctrl+V posterior llega a la aplicación donde estaba el texto.
/// </summary>
internal sealed class BusyIndicator : Form
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 16 };
    private readonly Font _font = Theme.UiFont(9.5f);
    private string _text = "Corrigiendo…";
    private float _angle;
    private float _sweep = 60f;
    private bool _growing = true;

    public BusyIndicator()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoScaleMode = AutoScaleMode.None;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint, true);

        // Animación tipo "ProgressRing": gira y el arco crece y encoge.
        _timer.Tick += (_, _) =>
        {
            _angle = (_angle + 7f) % 360f;
            _sweep += _growing ? 4f : -4f;
            if (_sweep >= 260f) _growing = false;
            else if (_sweep <= 40f) _growing = true;
            Invalidate();
        };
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

    // Medidas a 100 %.
    private const float PadX = 14, Ring = 16, Gap = 10, HeightPx = 38;

    private Size Measure()
    {
        using var g = CreateGraphics();
        var t = g.MeasureString(_text, _font);
        int w = (int)Math.Ceiling(Dpi.F(this, PadX) * 2 + Dpi.F(this, Ring) + Dpi.F(this, Gap) + t.Width);
        return new Size(w, Dpi.S(this, HeightPx));
    }

    public void ShowNearCursor(string text)
    {
        _text = text;
        if (!IsHandleCreated) { Location = Cursor.Position; CreateControl(); _ = Handle; }
        var size = Measure();
        var cur = Cursor.Position;
        var wa = Screen.FromPoint(cur).WorkingArea;
        int off = Dpi.S(this, 18);
        Bounds = new Rectangle(
            Math.Min(cur.X + off, wa.Right - size.Width - Dpi.S(this, 6)),
            Math.Min(cur.Y + off, wa.Bottom - size.Height - Dpi.S(this, 6)),
            size.Width, size.Height);
        _timer.Start();
        if (!Visible) Show();
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Theme.Current;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

        using (var bg = new SolidBrush(p.Surface)) g.FillRectangle(bg, ClientRectangle);
        using (var border = new Pen(p.Border, 1f)) g.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

        // Anillo: pista tenue + arco de color de acento, centrado verticalmente.
        float ring = Dpi.F(this, Ring), stroke = Dpi.F(this, 2.2f);
        var rect = new RectangleF(Dpi.F(this, PadX), (Height - ring) / 2f, ring, ring);
        using (var track = new Pen(Color.FromArgb(50, p.SubtleText), stroke)) g.DrawEllipse(track, rect);
        using (var arc = new Pen(p.Accent, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            g.DrawArc(arc, rect, _angle, _sweep);

        // Texto centrado verticalmente junto al anillo.
        using var brush = new SolidBrush(p.Text);
        var textRect = new RectangleF(rect.Right + Dpi.F(this, Gap), 0, Width - rect.Right - Dpi.F(this, Gap), Height);
        g.DrawString(_text, _font, brush, textRect, new StringFormat { LineAlignment = StringAlignment.Center, FormatFlags = StringFormatFlags.NoWrap });
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (!Visible) _timer.Stop();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _timer.Dispose(); _font.Dispose(); }
        base.Dispose(disposing);
    }
}
