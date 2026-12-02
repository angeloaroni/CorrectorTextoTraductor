namespace CorrectorTexto;

/// <summary>
/// Pequeña etiqueta flotante junto al cursor ("Corrigiendo…"). No roba el foco,
/// así el Ctrl+V posterior llega a la aplicación donde estaba el texto.
/// </summary>
internal sealed class BusyIndicator : Form
{
    private readonly Label _label;

    public BusyIndicator()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        BackColor = Color.FromArgb(32, 32, 32);
        Padding = new Padding(10, 6, 10, 6);

        _label = new Label
        {
            AutoSize = true,
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 9.5f, FontStyle.Regular),
            Text = "Corrigiendo…",
        };
        Controls.Add(_label);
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

    public void ShowNearCursor(string text)
    {
        _label.Text = text;
        var p = Cursor.Position;
        var screen = Screen.FromPoint(p).WorkingArea;
        var size = GetPreferredSize(Size.Empty);
        int x = Math.Min(p.X + 16, screen.Right - size.Width);
        int y = Math.Min(p.Y + 20, screen.Bottom - size.Height);
        Location = new Point(x, y);
        if (!Visible) Show();
    }
}
