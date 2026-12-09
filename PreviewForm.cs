namespace CorrectorTexto;

internal enum PreviewChoice { Cancel, Replace, Copy }

/// <summary>Vista previa: muestra los cambios (rojo tachado / verde) y deja Reemplazar, Copiar o Cancelar.</summary>
internal sealed class PreviewForm : ThemedForm
{
    private readonly RichTextBox _box;
    private readonly CheckBox _onlyResult;
    private readonly string _original;
    private readonly string _result;
    private readonly List<(DiffKind Kind, string Text)>? _diff;

    public PreviewChoice Choice { get; private set; } = PreviewChoice.Cancel;

    public PreviewForm(string original, string result, string title, string providerName, IReadOnlyList<string> failures)
    {
        _original = original;
        _result = result;
        _diff = DiffTools.Diff(original, result);

        Text = $"CorrectorTexto — {title}";
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        Font = Theme.UiFont(9.5f);
        Size = new Size(620, 420);
        MinimumSize = new Size(420, 260);

        int changes = _diff?.Count(d => d.Kind != DiffKind.Same) ?? -1;
        var info = new Label
        {
            Dock = DockStyle.Top,
            AutoSize = false,
            Height = 28,
            Padding = new Padding(8, 0, 8, 0),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true, // una sola línea; el texto completo sale al pasar el ratón
            ForeColor = Theme.Current.SubtleText,
            Text = (changes switch
            {
                0 => "Sin cambios.",
                < 0 => "Texto largo: se muestra solo el resultado.",
                _ => "Rojo tachado = se quita · Verde = se añade.",
            }) + $"   Proveedor: {providerName}" +
                   (failures.Count > 0 ? " · antes falló: " + string.Join(" · ", failures) : ""),
        };

        _box = new RichTextBox
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            BackColor = Theme.Current.Surface,
            BorderStyle = BorderStyle.None,
            Font = Theme.UiFont(11f),
            DetectUrls = false,
        };

        _onlyResult = new CheckBox { Text = "Ver solo el resultado", AutoSize = true, Margin = new Padding(8, 8, 8, 0) };
        _onlyResult.CheckedChanged += (_, _) => Render();
        if (_diff == null) { _onlyResult.Checked = true; _onlyResult.Enabled = false; }

        var replace = new Button { Text = "Reemplazar (Enter)", AutoSize = true };
        replace.Click += (_, _) => Finish(PreviewChoice.Replace);
        var copy = new Button { Text = "Copiar", AutoSize = true };
        copy.Click += (_, _) => Finish(PreviewChoice.Copy);
        var cancel = new Button { Text = "Cancelar (Esc)", AutoSize = true };
        cancel.Click += (_, _) => Finish(PreviewChoice.Cancel);

        var bottom = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            AutoSize = true,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(6),
        };
        bottom.Controls.AddRange([cancel, copy, replace, _onlyResult]);

        var holder = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 4), BackColor = Theme.Current.Surface };
        holder.Controls.Add(_box);

        Controls.Add(holder);
        Controls.Add(bottom);
        Controls.Add(info);

        AcceptButton = replace;
        CancelButton = cancel;

        // Cerca del cursor, sin salirse de la pantalla.
        var p = Cursor.Position;
        var wa = Screen.FromPoint(p).WorkingArea;
        Location = new Point(Math.Clamp(p.X - Width / 2, wa.Left, wa.Right - Width), Math.Clamp(p.Y + 20, wa.Top, wa.Bottom - Height));

        Render();
    }

    private void Render()
    {
        _box.Clear();
        if (_onlyResult.Checked || _diff == null)
        {
            _box.Text = _result;
            return;
        }

        using var strike = new Font(_box.Font, FontStyle.Strikeout);
        foreach (var (kind, text) in _diff)
        {
            _box.SelectionStart = _box.TextLength;
            _box.SelectionLength = 0;
            switch (kind)
            {
                case DiffKind.Removed:
                    _box.SelectionColor = Theme.DiffRemovedText;
                    _box.SelectionBackColor = Theme.DiffRemovedBack;
                    _box.SelectionFont = strike;
                    break;
                case DiffKind.Added:
                    _box.SelectionColor = Theme.DiffAddedText;
                    _box.SelectionBackColor = Theme.DiffAddedBack;
                    _box.SelectionFont = _box.Font;
                    break;
                default:
                    _box.SelectionColor = Theme.Current.Text;
                    _box.SelectionBackColor = Theme.Current.Surface;
                    _box.SelectionFont = _box.Font;
                    break;
            }
            _box.AppendText(text);
        }
        _box.SelectionStart = 0;
    }

    private void Finish(PreviewChoice choice)
    {
        Choice = choice;
        Close();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate(); // la ventana debe tener el foco para que Enter / Esc funcionen
    }
}
