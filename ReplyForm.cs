namespace CorrectorTexto;

/// <summary>
/// Responder en el idioma del cliente: muestra su mensaje (traducido a tu idioma), escribes tu respuesta
/// en español (vale con notas) y se redacta en el idioma del cliente. "Ver en español" comprueba lo que dice.
/// </summary>
internal sealed class ReplyForm : ThemedForm
{
    private readonly string _message;
    private readonly Func<Task<ProcessResult>>? _translateMessage;
    private readonly Func<string, string, string, Task<ProcessResult>> _draft;
    private readonly Func<string, Task<ProcessResult>> _backTranslate;

    private readonly RichTextBox _messageBox;
    private readonly CheckBox _showOriginal;
    private readonly TextBox _notes;
    private readonly ComboBox _lang;
    private readonly ComboBox _tone;
    private readonly Button _draftButton;
    private readonly RichTextBox _replyBox;
    private readonly CheckBox _showSpanish;
    private readonly Label _status;
    private readonly Button _copy;
    private readonly CheckBox _addSignature;
    private readonly string _signature;

    private string? _messageTranslation;
    private string? _draftText;
    private string? _draftBody; // respuesta sin firma
    private readonly Dictionary<string, string> _backCache = new();
    private int _draftRequest;

    public PreviewChoice Choice { get; private set; } = PreviewChoice.Cancel;
    public string? DraftText => _draftText;
    /// <summary>Idioma en que se redactó la respuesta.</summary>
    public string? DraftLanguage { get; private set; }

    private static readonly (string Id, string Label)[] Tones = [("formal", "Profesional"), ("cercano", "Cercano")];

    /// <param name="translateMessage">Traduce el mensaje del cliente a tu idioma (null si ya está en tu idioma).</param>
    /// <param name="draft">(notas, idioma, tono) → respuesta redactada.</param>
    /// <param name="backTranslate">Traduce la respuesta a tu idioma para comprobarla.</param>
    public ReplyForm(string message, string? detected, string replyLanguage, string tone,
        Func<Task<ProcessResult>>? translateMessage,
        Func<string, string, string, Task<ProcessResult>> draft,
        Func<string, Task<ProcessResult>> backTranslate,
        string signature = "", bool addSignature = true)
    {
        _message = message;
        _signature = signature.Trim();
        _translateMessage = translateMessage;
        _draft = draft;
        _backTranslate = backTranslate;

        Text = "CorrectorTexto — Responder";
        StartPosition = FormStartPosition.Manual;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        TopMost = true;
        ShowInTaskbar = false;
        KeyPreview = true;
        Font = Theme.UiFont(9.5f);
        Size = new Size(720, 680);
        MinimumSize = new Size(520, 520);
        Padding = new Padding(10);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8 };
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // título mensaje
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 35));       // mensaje
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // título notas
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 25));       // notas
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // opciones
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // título respuesta
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 40));       // respuesta
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));          // botones

        // 1) Mensaje del cliente
        var msgHeader = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
        msgHeader.Controls.Add(Bold("Mensaje del cliente" + (detected != null ? $" (en {detected.ToLowerInvariant()})" : "")));
        _showOriginal = new CheckBox { Text = "Ver original", AutoSize = true, Margin = new Padding(14, 3, 3, 3), Visible = translateMessage != null };
        _showOriginal.CheckedChanged += (_, _) => RenderMessage();
        msgHeader.Controls.Add(_showOriginal);
        _messageBox = ReadOnlyBox();

        // 2) Notas del usuario
        var notesHeader = Bold("Tu respuesta en español (vale con notas o frases sueltas):");
        _notes = new TextBox
        {
            Dock = DockStyle.Fill, Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true,
            Font = Theme.UiFont(10.5f),
            PlaceholderText = "Ej.: gracias, el pedido sale mañana por transportista, llegará en 3-4 días; adjunto factura",
        };

        // 3) Opciones
        _lang = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 130 };
        foreach (var (label, _) in Actions.TranslateTargets) _lang.Items.Add(label);
        _lang.SelectedItem = replyLanguage;
        if (_lang.SelectedIndex < 0) _lang.SelectedIndex = 1;
        _tone = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Width = 120 };
        foreach (var (_, label) in Tones) _tone.Items.Add(label);
        _tone.SelectedIndex = Math.Max(0, Array.FindIndex(Tones, t => t.Id == tone));
        _draftButton = new Button { Text = "Redactar (Ctrl+Enter)", AutoSize = true };
        _draftButton.Click += async (_, _) => await DraftAsync();
        _addSignature = new CheckBox
        {
            Text = "Añadir firma", AutoSize = true, Margin = new Padding(14, 7, 3, 3),
            Checked = addSignature && _signature.Length > 0, Visible = _signature.Length > 0,
        };
        _addSignature.CheckedChanged += (_, _) => { if (_draftBody != null) ShowDraft(); };
        var options = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
        options.Controls.AddRange([
            new Label { Text = "Responder en:", AutoSize = true, Margin = new Padding(3, 8, 3, 3) }, _lang,
            new Label { Text = "Tono:", AutoSize = true, Margin = new Padding(14, 8, 3, 3) }, _tone,
            _addSignature, _draftButton,
        ]);
        _draftButton.Margin = new Padding(14, 2, 3, 3);

        // 4) Respuesta
        var replyHeader = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = false };
        replyHeader.Controls.Add(Bold("Respuesta"));
        _showSpanish = new CheckBox { Text = "Ver en español (para comprobarla)", AutoSize = true, Margin = new Padding(14, 3, 3, 3), Enabled = false };
        _showSpanish.CheckedChanged += async (_, _) => await RenderReplyAsync();
        replyHeader.Controls.Add(_showSpanish);
        _replyBox = ReadOnlyBox();
        _replyBox.ForeColor = Theme.Current.SubtleText;
        _replyBox.Text = "Escribe arriba qué quieres responder y pulsa Redactar (Ctrl+Enter).";

        // 5) Botones
        _status = new Label { AutoSize = true, ForeColor = Theme.Current.SubtleText, Margin = new Padding(3, 9, 3, 3) };
        _copy = new Button { Text = "Copiar (Enter)", AutoSize = true, Enabled = false };
        _copy.Click += (_, _) => Finish(PreviewChoice.Copy);
        var close = new Button { Text = "Cerrar (Esc)", AutoSize = true };
        close.Click += (_, _) => Finish(PreviewChoice.Cancel);
        var bottom = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        bottom.Controls.AddRange([close, _copy, _status]);

        layout.Controls.Add(msgHeader);
        layout.Controls.Add(_messageBox);
        layout.Controls.Add(notesHeader);
        layout.Controls.Add(_notes);
        layout.Controls.Add(options);
        layout.Controls.Add(replyHeader);
        layout.Controls.Add(_replyBox);
        layout.Controls.Add(bottom);
        Controls.Add(layout);
        CancelButton = close;

        var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(wa.Left + (wa.Width - Width) / 2, wa.Top + (wa.Height - Height) / 2);

        _messageBox.Text = message;
        if (translateMessage != null)
        {
            _messageBox.ForeColor = Theme.Current.SubtleText;
            _messageBox.Text = "Traduciendo el mensaje…\n\n" + message;
        }
    }

    private static Label Bold(string text) => new()
    {
        Text = text, AutoSize = true, Font = Theme.UiFont(9.5f, FontStyle.Bold), Margin = new Padding(3, 6, 3, 3),
    };

    private static RichTextBox ReadOnlyBox() => new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, BackColor = Theme.Current.Surface, Font = Theme.UiFont(10.5f), DetectUrls = false,
    };

    protected override async void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
        _notes.Focus();
        if (_translateMessage == null) return;
        try
        {
            _messageTranslation = (await _translateMessage()).Text;
        }
        catch (UserFacingException ex)
        {
            _status.Text = "No se pudo traducir el mensaje: " + ex.Message;
        }
        RenderMessage();
    }

    private void RenderMessage()
    {
        _messageBox.ForeColor = Theme.Current.Text;
        _messageBox.Text = _showOriginal.Checked || _messageTranslation == null ? _message : _messageTranslation;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == (Keys.Control | Keys.Enter))
        {
            _ = DraftAsync();
            return true;
        }
        // Enter copia, salvo cuando se escribe en el cuadro de notas (ahí es un salto de línea).
        if (keyData == Keys.Enter && ActiveControl != _notes && _copy.Enabled)
        {
            Finish(PreviewChoice.Copy);
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private async Task DraftAsync()
    {
        var notes = _notes.Text.Trim();
        if (notes.Length == 0)
        {
            _status.ForeColor = Theme.Current.Danger;
            _status.Text = "Escribe primero qué quieres responder.";
            _notes.Focus();
            return;
        }
        int id = ++_draftRequest;
        var lang = (string)_lang.SelectedItem!;
        var tone = Tones[Math.Max(0, _tone.SelectedIndex)].Id;
        _draftButton.Enabled = _copy.Enabled = _showSpanish.Enabled = false;
        _showSpanish.Checked = false;
        _status.ForeColor = Theme.Current.SubtleText;
        _status.Text = "";
        _replyBox.ForeColor = Theme.Current.SubtleText;
        _replyBox.Text = $"Redactando en {lang.ToLowerInvariant()}…";
        try
        {
            var r = await _draft(notes, lang, tone);
            if (id != _draftRequest) return;
            _draftBody = r.Text;
            DraftLanguage = lang;
            ShowDraft();
            _copy.Enabled = _showSpanish.Enabled = true;
            _status.Text = $"Proveedor: {r.ProviderName}" + (r.Failures.Count > 0 ? " (antes falló: " + string.Join(" · ", r.Failures) + ")" : "");
            _copy.Focus();
        }
        catch (UserFacingException ex)
        {
            if (id != _draftRequest) return;
            _replyBox.ForeColor = Theme.Current.Danger;
            _replyBox.Text = ex.Message;
        }
        finally
        {
            if (id == _draftRequest) _draftButton.Enabled = true;
        }
    }

    /// <summary>Respuesta final = cuerpo redactado + (firma, tal cual la escribiste).</summary>
    private void ShowDraft()
    {
        _draftText = _addSignature.Checked && _signature.Length > 0
            ? _draftBody!.TrimEnd() + "\n\n" + _signature
            : _draftBody;
        _showSpanish.Checked = false;
        _replyBox.ForeColor = Theme.Current.Text;
        _replyBox.Text = _draftText;
    }

    private async Task RenderReplyAsync()
    {
        if (_draftText == null) return;
        if (!_showSpanish.Checked)
        {
            _replyBox.ForeColor = Theme.Current.Text;
            _replyBox.Text = _draftText;
            return;
        }
        var draft = _draftText;
        if (!_backCache.TryGetValue(draft, out var spanish))
        {
            _replyBox.ForeColor = Theme.Current.SubtleText;
            _replyBox.Text = "Traduciendo la respuesta al español…";
            try { spanish = (await _backTranslate(draft)).Text; }
            catch (UserFacingException ex) { spanish = "No se pudo traducir: " + ex.Message; }
            _backCache[draft] = spanish;
        }
        if (_showSpanish.Checked && _draftText == draft)
        {
            _replyBox.ForeColor = Theme.Current.SubtleText;
            _replyBox.Text = spanish;
        }
    }

    private void Finish(PreviewChoice choice)
    {
        Choice = choice;
        Close();
    }
}
