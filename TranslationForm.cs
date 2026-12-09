namespace CorrectorTexto;

/// <summary>
/// Ventana de traducción: muestra la traducción y permite cambiar de idioma al instante con
/// las teclas 1, 2, 3… (o los botones). Las traducciones ya hechas se guardan para no repetirlas.
/// </summary>
internal sealed class TranslationForm : ThemedForm
{
    private readonly string _original;
    private readonly Func<string, Task<ProcessResult>> _translate;
    private readonly Dictionary<string, ProcessResult> _cache = new();
    private readonly List<(string Label, Button Button)> _langButtons = new();
    private readonly RichTextBox _box;
    private readonly Label _info;
    private readonly CheckBox _showOriginal;
    private readonly Button _replace, _copy;
    private string? _currentLabel;
    private int _requestId;
    private readonly ToolTip _tips = new();

    public PreviewChoice Choice { get; private set; } = PreviewChoice.Cancel;
    /// <summary>Traducción mostrada al cerrar (si la hay).</summary>
    public string? ResultText => _currentLabel != null && _cache.TryGetValue(_currentLabel, out var r) ? r.Text : null;
    /// <summary>Idioma de la traducción mostrada al cerrar.</summary>
    public string? CurrentLanguage => _currentLabel;

    /// <param name="languages">Idiomas de los botones, en orden (tecla 1 = el primero).</param>
    /// <param name="detected">Idioma detectado del original (o null).</param>
    /// <param name="startLabel">Idioma con el que empezar a traducir, o null para esperar a que el usuario elija.</param>
    public TranslationForm(string original, IReadOnlyList<string> languages, string? detected, string? startLabel,
        Func<string, Task<ProcessResult>> translate)
    {
        _original = original;
        _translate = translate;

        Text = "CorrectorTexto — Traducir";
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        Font = Theme.UiFont(9.5f);
        Size = new Size(640, 440);
        MinimumSize = new Size(460, 280);

        // Fila de idiomas: "Original: inglés  →  [1 Español] [2 Inglés] …"
        var langRow = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 6, 6, 0), WrapContents = true };
        langRow.Controls.Add(new Label
        {
            AutoSize = true, Margin = new Padding(3, 8, 6, 3), ForeColor = Theme.Current.SubtleText,
            Text = detected != null ? $"Del {detected.ToLowerInvariant()} al:" : "Traducir al:",
        });
        for (int i = 0; i < languages.Count; i++)
        {
            var label = languages[i];
            var b = new Button { Text = $"{i + 1}  {label}", AutoSize = true, FlatStyle = FlatStyle.System, TabStop = false };
            b.Click += async (_, _) => await ShowLanguageAsync(label);
            _langButtons.Add((label, b));
            langRow.Controls.Add(b);
        }

        _info = new Label
        {
            // Una sola línea: si no cabe termina en "…" y el texto completo sale al pasar el ratón.
            Dock = DockStyle.Top, AutoSize = false, Height = 28, Padding = new Padding(10, 0, 10, 0),
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true, ForeColor = Theme.Current.SubtleText,
        };

        _box = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, BackColor = Theme.Current.Surface, BorderStyle = BorderStyle.None,
            Font = Theme.UiFont(11f), DetectUrls = false,
        };
        var holder = new Panel { Dock = DockStyle.Fill, Padding = new Padding(10, 4, 10, 4), BackColor = Theme.Current.Surface };
        holder.Controls.Add(_box);

        _showOriginal = new CheckBox { Text = "Ver el texto original", AutoSize = true, Margin = new Padding(8, 8, 8, 0) };
        _showOriginal.CheckedChanged += (_, _) => RenderCurrent();
        _replace = new Button { Text = "Reemplazar (Enter)", AutoSize = true, Enabled = false };
        _tips.SetToolTip(_replace, "Cambia el texto seleccionado por la traducción. Solo funciona si ese texto se puede editar " +
                                   "(un correo que escribes, un documento…). En una página web usa Copiar.");
        _replace.Click += (_, _) => Finish(PreviewChoice.Replace);
        _copy = new Button { Text = "Copiar", AutoSize = true, Enabled = false };
        _copy.Click += (_, _) => Finish(PreviewChoice.Copy);
        var close = new Button { Text = "Cerrar (Esc)", AutoSize = true };
        close.Click += (_, _) => Finish(PreviewChoice.Cancel);

        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        bottom.Controls.AddRange([close, _copy, _replace, _showOriginal]);

        Controls.Add(holder);
        Controls.Add(bottom);
        Controls.Add(_info);
        Controls.Add(langRow);
        CancelButton = close;

        var p = Cursor.Position;
        var wa = Screen.FromPoint(p).WorkingArea;
        Location = new Point(Math.Clamp(p.X - Width / 2, wa.Left, wa.Right - Width), Math.Clamp(p.Y + 20, wa.Top, wa.Bottom - Height));

        if (startLabel != null)
        {
            Shown += async (_, _) => await ShowLanguageAsync(startLabel);
        }
        else
        {
            _box.ForeColor = Theme.Current.SubtleText;
            _box.Text = languages.Count > 0
                ? $"Pulsa {string.Join(", ", Enumerable.Range(1, languages.Count))} para elegir el idioma de la traducción."
                : "No hay idiomas configurados. Añádelos en Ajustes → Traducción.";
            _info.Text = detected != null && languages.Count > 0 && detected == languages[0]
                ? "El texto parece estar ya en tu idioma: elige a qué idioma traducirlo."
                : "No he reconocido el idioma del texto: elige a qué idioma traducirlo.";
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate(); // necesario para que las teclas 1, 2, 3, Enter y Esc lleguen a esta ventana
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Teclas 1–9 (fila superior o teclado numérico) eligen idioma.
        int n = keyData switch
        {
            >= Keys.D1 and <= Keys.D9 => keyData - Keys.D0,
            >= Keys.NumPad1 and <= Keys.NumPad9 => keyData - Keys.NumPad0,
            _ => 0,
        };
        if (n > 0 && n <= _langButtons.Count)
        {
            _ = ShowLanguageAsync(_langButtons[n - 1].Label);
            return true;
        }
        if (keyData == Keys.Enter)
        {
            if (_replace.Enabled) Finish(PreviewChoice.Replace);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private async Task ShowLanguageAsync(string label)
    {
        _currentLabel = label;
        _showOriginal.Checked = false;
        foreach (var (l, b) in _langButtons) b.Font = new Font(Font, l == label ? FontStyle.Bold : FontStyle.Regular);

        if (_cache.ContainsKey(label)) { RenderCurrent(); return; }

        int id = ++_requestId;
        _replace.Enabled = _copy.Enabled = false;
        _box.ForeColor = Theme.Current.SubtleText;
        _box.Text = $"Traduciendo al {label.ToLowerInvariant()}…";
        _info.Text = "";
        try
        {
            var r = await _translate(label);
            _cache[label] = r;
            if (id == _requestId) RenderCurrent(); // si mientras tanto eligió otro idioma, no pisamos su vista
        }
        catch (UserFacingException ex)
        {
            if (id != _requestId) return;
            _box.ForeColor = Theme.Current.Danger;
            _box.Text = ex.Message;
        }
    }

    private void RenderCurrent()
    {
        if (_showOriginal.Checked)
        {
            _box.ForeColor = Theme.Current.Text;
            _box.Text = _original;
            return;
        }
        if (_currentLabel == null || !_cache.TryGetValue(_currentLabel, out var r)) return;
        _box.ForeColor = Theme.Current.Text;
        _box.Text = r.Text;
        _replace.Enabled = _copy.Enabled = true;
        _info.Text = $"Traducción al {_currentLabel.ToLowerInvariant()} · {r.ProviderName}" +
                     (r.Failures.Count > 0 ? " · antes falló: " + string.Join(" · ", r.Failures) : "");
        _tips.SetToolTip(_info, _info.Text);
    }

    private void Finish(PreviewChoice choice)
    {
        Choice = choice;
        Close();
    }
}
