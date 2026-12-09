namespace CorrectorTexto;

internal enum PreviewChoice { Cancel, Replace, Copy }

/// <summary>
/// Vista previa: muestra los cambios (rojo tachado / verde) y deja Reemplazar, Copiar o Cancelar.
/// Con "Corregir y explicar" añade debajo un panel con el porqué de cada cambio.
/// </summary>
internal sealed class PreviewForm : ThemedForm
{
    private readonly RichTextBox _box;
    private readonly CheckBox _onlyResult;
    private readonly string _result;
    private readonly List<(DiffKind Kind, string Text)>? _diff;

    public PreviewChoice Choice { get; private set; } = PreviewChoice.Cancel;

    public PreviewForm(string original, string result, string title, string providerName, IReadOnlyList<string> failures,
        IReadOnlyList<ExplainedChange>? explanations = null)
    {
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
        Size = new Size(620, explanations is { Count: > 0 } ? 560 : 420);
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
        if (explanations is { Count: > 0 }) Controls.Add(BuildExplanations(explanations));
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

    /// <summary>Panel inferior "Por qué": cada cambio con su explicación.</summary>
    private static Control BuildExplanations(IReadOnlyList<ExplainedChange> changes)
    {
        var p = Theme.Current;
        var panel = new Panel { Dock = DockStyle.Bottom, Height = 170, Padding = new Padding(10, 4, 10, 4) };
        var title = new Label
        {
            Dock = DockStyle.Top, Height = 24, Text = $"Por qué ({changes.Count} {(changes.Count == 1 ? "cambio" : "cambios")})",
            Font = Theme.UiFont(9.5f, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft,
        };
        var box = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, DetectUrls = false,
            BackColor = p.Surface, Font = Theme.UiFont(10f),
        };
        var bold = Theme.UiFont(10f, FontStyle.Bold);
        foreach (var c in changes)
        {
            AppendStyled(box, string.IsNullOrEmpty(c.Original) ? "(nada)" : c.Original, bold, Theme.DiffRemovedText);
            AppendStyled(box, "  →  ", bold, p.SubtleText);
            AppendStyled(box, string.IsNullOrEmpty(c.Correction) ? "(se quita)" : c.Correction, bold, Theme.DiffAddedText);
            AppendStyled(box, "\n" + c.Explanation.Trim() + "\n\n", box.Font, p.Text);
        }
        box.SelectionStart = 0;
        panel.Controls.Add(box);
        panel.Controls.Add(title);
        return panel;
    }

    private void Render()
    {
        _box.Clear();
        if (_onlyResult.Checked || _diff == null) _box.Text = _result;
        else RenderDiff(_box, _diff);
    }

    /// <summary>
    /// Añade texto con su fuente y color. Se aplica el formato al trozo ya escrito: dar formato a una posición
    /// vacía (p. ej. al principio de un cuadro vacío) a veces se pierde y el icono salía como un punto.
    /// </summary>
    internal static void AppendStyled(RichTextBox box, string text, Font font, Color color)
    {
        int start = box.TextLength;
        box.AppendText(text);
        box.Select(start, text.Length);
        box.SelectionFont = font;
        box.SelectionColor = color;
        box.Select(box.TextLength, 0);
    }

    /// <summary>Pinta un diff en un RichTextBox: rojo tachado lo que se quita, verde lo que se añade.</summary>
    internal static void RenderDiff(RichTextBox box, List<(DiffKind Kind, string Text)> diff)
    {
        box.Clear();
        using var strike = new Font(box.Font, FontStyle.Strikeout);
        foreach (var (kind, text) in diff)
        {
            box.SelectionStart = box.TextLength;
            box.SelectionLength = 0;
            switch (kind)
            {
                case DiffKind.Removed:
                    box.SelectionColor = Theme.DiffRemovedText;
                    box.SelectionBackColor = Theme.DiffRemovedBack;
                    box.SelectionFont = strike;
                    break;
                case DiffKind.Added:
                    box.SelectionColor = Theme.DiffAddedText;
                    box.SelectionBackColor = Theme.DiffAddedBack;
                    box.SelectionFont = box.Font;
                    break;
                default:
                    box.SelectionColor = Theme.Current.Text;
                    box.SelectionBackColor = Theme.Current.Surface;
                    box.SelectionFont = box.Font;
                    break;
            }
            box.AppendText(text);
        }
        box.SelectionStart = 0;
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
