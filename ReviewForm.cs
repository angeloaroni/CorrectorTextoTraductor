namespace CorrectorTexto;

/// <summary>
/// "Revisar antes de enviar": muestra los puntos a mejorar del correo (errores, tono, adjuntos, datos, claridad,
/// saludo) y, debajo, el correo corregido con los cambios marcados.
/// </summary>
internal sealed class ReviewForm : ThemedForm
{
    private readonly string _corrected;
    private readonly RichTextBox _points;
    private readonly RichTextBox _diffBox;
    private readonly CheckBox _onlyResult;
    private readonly List<(DiffKind Kind, string Text)>? _diff;

    public PreviewChoice Choice { get; private set; } = PreviewChoice.Cancel;
    public string Corrected => _corrected;

    private static readonly Dictionary<string, (string Glyph, string Label)> Kinds = new()
    {
        ["error"] = ("", "Error"),        // advertencia
        ["tono"] = ("", "Tono"),          // cara
        ["adjunto"] = ("", "Adjunto"),    // clip
        ["datos"] = ("", "Datos"),        // calculadora/números
        ["claridad"] = ("", "Claridad"),  // bombilla
        ["saludo"] = ("", "Saludo"),      // mensaje
    };

    public ReviewForm(string original, ReviewResult review, string providerName)
    {
        _corrected = review.Corrected.Trim().Length > 0 ? review.Corrected : original;
        _diff = DiffTools.Diff(original, _corrected);
        bool changed = _corrected != original;
        bool ok = review.Points.Count == 0;

        Text = "CorrectorTexto — Revisar antes de enviar";
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        Size = new Size(640, 600);
        MinimumSize = new Size(460, 400);

        var p = Theme.Current;

        // Cabecera: ✓ todo bien / ⚠ N puntos + resumen.
        var header = new Panel { Dock = DockStyle.Top, Height = 58, Padding = new Padding(12, 8, 12, 4) };
        var icon = new Label
        {
            Dock = DockStyle.Left, Width = 36, Text = ok ? FluentIcons.Check : "", Font = FluentIcons.Font(16f),
            TextAlign = ContentAlignment.MiddleCenter, ForeColor = ok ? p.Success : Color.FromArgb(234, 179, 8), Tag = "keep-colors",
        };
        var title = new Label
        {
            Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
            Font = Theme.UiFont(10.5f, FontStyle.Bold),
            Text = (ok ? "Todo bien, listo para enviar." : $"{review.Points.Count} {(review.Points.Count == 1 ? "punto a revisar" : "puntos a revisar")}") +
                   (string.IsNullOrWhiteSpace(review.Summary) ? "" : "  ·  " + review.Summary.Trim()),
        };
        header.Controls.Add(title);
        header.Controls.Add(icon);

        // Lista de puntos.
        _points = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, DetectUrls = false,
            BackColor = p.Surface, Font = Theme.UiFont(10f),
        };
        var pointsHolder = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 6, 12, 6), BackColor = p.Surface };
        pointsHolder.Controls.Add(_points);

        // Correo corregido con cambios.
        var correctedTitle = new Label
        {
            Dock = DockStyle.Top, Height = 26, Padding = new Padding(12, 0, 12, 0), TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.UiFont(9.5f, FontStyle.Bold),
            Text = changed ? "Correo corregido (rojo tachado = se quita · verde = se añade)" : "El texto no necesita cambios",
        };
        _diffBox = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, DetectUrls = false,
            BackColor = p.Surface, Font = Theme.UiFont(10.5f),
        };
        var diffHolder = new Panel { Dock = DockStyle.Fill, Padding = new Padding(12, 4, 12, 4), BackColor = p.Surface };
        diffHolder.Controls.Add(_diffBox);
        var lower = new Panel { Dock = DockStyle.Bottom, Height = 230 };
        lower.Controls.Add(diffHolder);
        lower.Controls.Add(correctedTitle);

        // Botones.
        _onlyResult = new CheckBox { Text = "Ver solo el corregido", AutoSize = true, Margin = new Padding(8, 8, 8, 0) };
        _onlyResult.CheckedChanged += (_, _) => RenderDiff();
        var apply = new Button { Text = "Aplicar correcciones (Enter)", AutoSize = true, Enabled = changed };
        apply.Click += (_, _) => Finish(PreviewChoice.Replace);
        var copy = new Button { Text = "Copiar corregido", AutoSize = true, Enabled = changed };
        copy.Click += (_, _) => Finish(PreviewChoice.Copy);
        var close = new Button { Text = "Cerrar (Esc)", AutoSize = true };
        close.Click += (_, _) => Finish(PreviewChoice.Cancel);
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        bottom.Controls.AddRange([close, copy, apply, _onlyResult]);
        if (!changed) _onlyResult.Visible = false;

        var info = new Label
        {
            Dock = DockStyle.Bottom, Height = 22, Padding = new Padding(12, 0, 12, 0), TextAlign = ContentAlignment.MiddleLeft,
            Font = Theme.UiFont(8.5f), ForeColor = p.SubtleText, AutoEllipsis = true,
            Text = $"Proveedor: {providerName}. «Aplicar» solo funciona si el texto seleccionado se puede editar.",
        };

        Controls.Add(pointsHolder);
        Controls.Add(lower);
        Controls.Add(info);
        Controls.Add(bottom);
        Controls.Add(header);

        AcceptButton = changed ? apply : close;
        CancelButton = close;

        var cur = Cursor.Position;
        var wa = Screen.FromPoint(cur).WorkingArea;
        Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);

        RenderPoints(review);
        RenderDiff();
    }

    private void RenderPoints(ReviewResult review)
    {
        var p = Theme.Current;
        _points.Clear();
        if (review.Points.Count == 0)
        {
            _points.SelectionColor = p.SubtleText;
            _points.AppendText("No se han encontrado errores, problemas de tono, huecos sin rellenar ni datos incompletos.");
            return;
        }
        var glyphFont = FluentIcons.Font(10f);
        var bold = Theme.UiFont(10f, FontStyle.Bold);
        foreach (var pt in review.Points)
        {
            var (g, l) = Kinds.GetValueOrDefault(pt.Kind.Trim().ToLowerInvariant(), (FluentIcons.Star, "Nota"));
            // Formato aplicado al texto ya escrito (al principio del cuadro vacío se perdía y el icono salía como un punto).
            PreviewForm.AppendStyled(_points, g + "  ", glyphFont, p.Accent);
            PreviewForm.AppendStyled(_points, l + ": ", bold, p.Text);
            PreviewForm.AppendStyled(_points, pt.Text.Trim() + "\n", _points.Font, p.Text);
            if (!string.IsNullOrWhiteSpace(pt.Suggestion))
                PreviewForm.AppendStyled(_points, "      → " + pt.Suggestion.Trim() + "\n", _points.Font, p.SubtleText);
            PreviewForm.AppendStyled(_points, "\n", _points.Font, p.Text);
        }
        _points.SelectionStart = 0;
    }

    private void RenderDiff()
    {
        if (_onlyResult.Checked || _diff == null) { _diffBox.Clear(); _diffBox.Text = _corrected; }
        else PreviewForm.RenderDiff(_diffBox, _diff);
    }

    private void Finish(PreviewChoice choice)
    {
        Choice = choice;
        Close();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
    }
}
