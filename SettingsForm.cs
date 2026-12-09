using System.Diagnostics;

namespace CorrectorTexto;

/// <summary>Ventana de ajustes con pestañas (solo se crea cuando la abres; se libera al cerrarla).</summary>
internal sealed class SettingsForm : ThemedForm
{
    private readonly AppSettings _settings;

    // Valores en edición por proveedor (la key en claro solo vive en memoria mientras la ventana está abierta).
    private readonly Dictionary<string, (string Key, string Model, string BaseUrl)> _work = new();
    private ProviderInfo _current = ProviderCatalog.All[0];

    // Pestaña Proveedor
    private readonly ComboBox _provider = new() { Width = 380, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly Label _providerNotes = new() { AutoSize = true, ForeColor = Theme.Current.SubtleText, MaximumSize = new Size(380, 0) };
    private readonly TextBox _apiKey = new() { UseSystemPasswordChar = true, Width = 320 };
    private readonly LinkLabel _keyLink = new() { Text = "Conseguir API key", AutoSize = true };
    private readonly ComboBox _model = new() { Width = 380, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly TextBox _baseUrl = new() { Width = 380 };
    private readonly ComboBox _effort = new() { Width = 120, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly ComboBox _language = new() { Width = 120, DropDownStyle = ComboBoxStyle.DropDown };
    private readonly Dictionary<Control, Label> _labels = new();

    // Pestaña Respaldo
    private readonly CheckedListBox _fallbacks = new() { Width = 420, Height = 170, CheckOnClick = true };
    private readonly List<string> _fallbackIds = new();

    // Pestaña Atajos
    private readonly TextBox _hkMenu = HotkeyBox();
    private readonly TextBox _hkCorrect = HotkeyBox();
    private readonly TextBox _hkImprove = HotkeyBox();
    private readonly TextBox _hkFormal = HotkeyBox();
    private readonly TextBox _hkTranslate = HotkeyBox();
    private readonly TextBox _hkReply = HotkeyBox();
    private readonly TextBox _hkReview = HotkeyBox();
    private readonly TextBox _hkExplain = HotkeyBox();
    private readonly CheckBox _autoUpdate = new() { Text = "Buscar actualizaciones automáticamente", AutoSize = true };
    private readonly DataGridView _rules = new()
    {
        Width = 500, Height = 220, AllowUserToAddRows = true, AllowUserToDeleteRows = true, RowHeadersWidth = 24,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
        BackgroundColor = Theme.Current.Surface, EditMode = DataGridViewEditMode.EditOnEnter,
    };
    private readonly ComboBox _translateTo = new() { Width = 160, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckedListBox _quickLangs = new() { Width = 260, Height = 150, CheckOnClick = true };
    private readonly CheckBox _history = new() { Text = "Guardar historial (últimas 50, solo en este PC)", AutoSize = true };
    private readonly TextBox _signature = new() { Multiline = true, AcceptsReturn = true, ScrollBars = ScrollBars.Vertical, Width = 520, Height = 76, Font = Theme.UiFont(10f) };
    private readonly DataGridView _quick = new()
    {
        Width = 520, Height = 200, AllowUserToAddRows = true, AllowUserToDeleteRows = true, RowHeadersWidth = 24,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, EditMode = DataGridViewEditMode.EditOnEnter,
    };
    private readonly CheckBox _addSignature = new() { Text = "Añadir la firma a las respuestas (se puede quitar en cada respuesta)", AutoSize = true };
    private readonly DataGridView _glossary = new()
    {
        Width = 520, Height = 250, AllowUserToAddRows = true, AllowUserToDeleteRows = true, RowHeadersWidth = 24,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = Theme.Current.Surface,
        EditMode = DataGridViewEditMode.EditOnEnter,
    };
    private List<string> _glossaryLangs = new();
    private readonly ComboBox _preview = new() { Width = 260, DropDownStyle = ComboBoxStyle.DropDownList };
    private readonly CheckBox _html = new() { Text = "Proteger el código HTML (solo corregir el texto visible)", AutoSize = true };
    private readonly CheckBox _startup = new() { Text = "Iniciar con Windows", AutoSize = true };

    // Pestaña Acciones propias
    private readonly List<CustomAction> _custom;
    private readonly ListBox _customList = new() { Width = 420, Height = 200 };

    // Pestaña Diccionario
    private readonly TextBox _dictionary = new() { Multiline = true, ScrollBars = ScrollBars.Vertical, Width = 420, Height = 200, AcceptsReturn = true };

    private readonly Label _status = new() { AutoSize = true, ForeColor = Theme.Current.SubtleText, MaximumSize = new Size(520, 0) };

    private static readonly (string Id, string Label)[] PreviewModes =
    [
        ("menu", "Solo cuando uso el menú (recomendado)"),
        ("always", "Siempre"),
        ("never", "Nunca (reemplazar directamente)"),
    ];

    public SettingsForm(AppSettings settings)
    {
        _settings = settings;
        _custom = settings.CustomActions.Select(c => new CustomAction { Name = c.Name, Instruction = c.Instruction, Hotkey = c.Hotkey }).ToList();

        Text = "CorrectorTexto — Ajustes";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = Theme.UiFont(9f);
        Padding = new Padding(10);

        foreach (var p in ProviderCatalog.All)
        {
            _provider.Items.Add(p.DisplayName);
            var cfg = settings.GetProvider(p.Id);
            var key = cfg.GetApiKey() ?? (p.Id == "claude" ? Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY") ?? "" : "");
            _work[p.Id] = (key, cfg.Model ?? p.DefaultModel, cfg.BaseUrl ?? p.DefaultBaseUrl);
        }

        // Pestañas sin cabecera (FlatButtons + alto 1 px): se navega con la barra lateral, al estilo de Windows 11.
        var tabs = new TabControl
        {
            Width = 560, Height = 440, Appearance = TabAppearance.FlatButtons,
            ItemSize = new Size(0, 1), SizeMode = TabSizeMode.Fixed, Margin = new Padding(0),
        };
        tabs.TabPages.Add(BuildProviderTab());
        tabs.TabPages.Add(BuildFallbackTab());
        tabs.TabPages.Add(BuildHotkeysTab());
        tabs.TabPages.Add(BuildTranslateTab());
        tabs.TabPages.Add(BuildReplyTab());
        tabs.TabPages.Add(BuildGlossaryTab());
        tabs.TabPages.Add(BuildAppsTab());
        tabs.TabPages.Add(BuildCustomTab());
        tabs.TabPages.Add(BuildDictionaryTab());

        var ok = new Button { Text = "Guardar", AutoSize = true };
        ok.Click += (_, _) => SaveAndClose();
        var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Width = 560 + SidebarWidth + 6 };
        var export = new Button { Text = "Exportar configuración…", AutoSize = true };
        export.Click += (_, _) => ExportConfig();
        var import = new Button { Text = "Importar…", AutoSize = true };
        import.Click += (_, _) => ImportConfig();
        buttons.Controls.AddRange([cancel, ok, new Label { Width = 60 }, import, export]);

        // El TabControl siempre pinta un marco claro: lo metemos en un panel algo más pequeño que lo recorta.
        var sidebar = BuildSidebar(tabs);
        var clip = new Panel { Size = new Size(552, 434), Margin = Padding.Empty };
        tabs.Location = new Point(-4, -7);
        tabs.Size = new Size(560, 445);
        clip.Controls.Add(tabs);
        var content = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        content.Controls.AddRange([sidebar, clip]);

        var root = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        root.Controls.AddRange([content, _status, buttons]);
        Controls.Add(root);

        AcceptButton = ok;
        CancelButton = cancel;
    }

    // ───────────────────────── Pestañas ─────────────────────────

    private static TabPage Page(string title) => new(title) { Padding = new Padding(10), UseVisualStyleBackColor = true };

    private const int SidebarWidth = 190;

    private static readonly Dictionary<string, string> SectionIcons = new()
    {
        ["Proveedor"] = "",          // nube
        ["Respaldo"] = "",           // escudo
        ["Atajos y menú"] = "",      // teclado
        ["Traducción"] = FluentIcons.Globe,
        ["Respuestas"] = FluentIcons.Reply,
        ["Glosario"] = "",           // diccionario
        ["Aplicaciones"] = "",       // todas las apps
        ["Acciones propias"] = FluentIcons.Star,
        ["Diccionario"] = "",        // tipografía
    };

    /// <summary>Barra lateral con iconos que sustituye a las cabeceras de las pestañas.</summary>
    private Control BuildSidebar(TabControl tabs)
    {
        var list = new ListBox
        {
            Width = SidebarWidth, Height = tabs.Height, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 36,
            BorderStyle = BorderStyle.None, IntegralHeight = false, Tag = "keep-colors", Margin = new Padding(0, 0, 6, 0),
        };
        foreach (TabPage page in tabs.TabPages) list.Items.Add(page.Text);

        list.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            var p = Theme.Current;
            bool selected = (e.State & DrawItemState.Selected) != 0;
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            using (var bg = new SolidBrush(p.Window)) g.FillRectangle(bg, e.Bounds);
            int px(float v) => Dpi.S(list, v);
            var r = new Rectangle(e.Bounds.X + px(2), e.Bounds.Y + px(2), e.Bounds.Width - px(4), e.Bounds.Height - px(4));
            if (selected)
            {
                using var sel = new SolidBrush(p.SurfaceAlt);
                using var path = RoundRect(r, px(5));
                g.FillPath(sel, path);
                using var accent = new SolidBrush(p.Accent);
                using var bar = RoundRect(new Rectangle(r.X, r.Y + r.Height / 4, px(3), r.Height / 2), 1);
                g.FillPath(accent, bar);
            }
            var name = (string)list.Items[e.Index];
            using var iconFont = FluentIcons.Font(10f);
            using var textFont = Theme.UiFont(9f, selected ? FontStyle.Bold : FontStyle.Regular);
            using var fg = new SolidBrush(p.Text);
            var middle = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };
            g.DrawString(SectionIcons.GetValueOrDefault(name, FluentIcons.Settings), iconFont, fg,
                new RectangleF(r.X + px(10), r.Y, px(22), r.Height), new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            g.DrawString(name, textFont, fg, new RectangleF(r.X + px(38), r.Y, r.Width - px(40), r.Height), middle);
        };
        list.SelectedIndexChanged += (_, _) => { if (list.SelectedIndex >= 0) tabs.SelectedIndex = list.SelectedIndex; };
        tabs.SelectedIndexChanged += (_, _) => { if (list.SelectedIndex != tabs.SelectedIndex) list.SelectedIndex = tabs.SelectedIndex; };
        list.HandleCreated += (_, _) =>
        {
            list.BackColor = Theme.Current.Window;
            list.ItemHeight = Dpi.S(list, 36);
            list.SelectedIndex = Math.Max(0, tabs.SelectedIndex);
        };
        list.SelectedIndex = 0;
        return list;
    }

    private static System.Drawing.Drawing2D.GraphicsPath RoundRect(Rectangle r, int radius)
    {
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        int d = radius * 2;
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    private static Label Hint(string text) => new()
    {
        AutoSize = true, MaximumSize = new Size(520, 0), ForeColor = Theme.Current.SubtleText, Text = text, Margin = new Padding(3, 8, 3, 3),
    };

    private TabPage BuildProviderTab()
    {
        var page = Page("Proveedor");
        _effort.Items.AddRange(["low", "medium", "high"]);
        _language.Items.AddRange(["auto", "es", "en-US", "en-GB", "pt-PT", "fr", "de-DE", "it", "ca-ES"]);

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
        void Row(string label, Control c)
        {
            var l = new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 10, 3) };
            _labels[c] = l;
            grid.Controls.Add(l);
            grid.Controls.Add(c);
        }

        var showKey = new CheckBox { Text = "Ver", AutoSize = true };
        showKey.CheckedChanged += (_, _) => _apiKey.UseSystemPasswordChar = !showKey.Checked;
        var keyPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = Padding.Empty };
        keyPanel.Controls.AddRange([_apiKey, showKey]);

        var test = new Button { Text = "Probar conexión", AutoSize = true };
        test.Click += async (_, _) => await TestAsync();

        Row("Proveedor principal:", _provider);
        Row("", _providerNotes);
        Row("API key:", keyPanel);
        Row("", _keyLink);
        Row("Modelo:", _model);
        Row("URL base:", _baseUrl);
        Row("Esfuerzo (Claude):", _effort);
        Row("Idioma:", _language);
        Row("", test);

        _keyLink.LinkClicked += (_, _) =>
        {
            if (_current.KeyUrl != null) Process.Start(new ProcessStartInfo(_current.KeyUrl) { UseShellExecute = true });
        };

        _current = ProviderCatalog.Get(_settings.Provider);
        _provider.SelectedIndex = Array.IndexOf(ProviderCatalog.All, _current);
        LoadProviderFields();
        _provider.SelectedIndexChanged += (_, _) =>
        {
            StoreProviderFields();
            var checkedIds = CheckedFallbackIds();
            _current = ProviderCatalog.All[_provider.SelectedIndex];
            LoadProviderFields();
            RefreshFallbackList(checkedIds);
            _status.Text = "";
        };

        _effort.SelectedItem = _settings.Effort;
        if (_effort.SelectedIndex < 0) _effort.SelectedItem = "low";
        _language.Text = _settings.Language;

        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.AddRange([grid, Hint(
            "Cada proveedor guarda su propia API key, cifrada para tu usuario de Windows. Puedes configurar varios " +
            "(cambia el desplegable) y usarlos como respaldo. Los nombres de modelo cambian con el tiempo: puedes " +
            "escribir cualquiera que ofrezca el proveedor.")]);
        page.Controls.Add(flow);
        return page;
    }

    private TabPage BuildFallbackTab()
    {
        var page = Page("Respaldo");
        var up = new Button { Text = "▲ Subir", AutoSize = true };
        var down = new Button { Text = "▼ Bajar", AutoSize = true };
        up.Click += (_, _) => MoveFallback(-1);
        down.Click += (_, _) => MoveFallback(+1);

        // Orden inicial: los de respaldo guardados primero, luego el resto.
        _fallbackIds.AddRange(_settings.Fallbacks.Where(id => ProviderCatalog.All.Any(p => p.Id == id)));
        _fallbackIds.AddRange(ProviderCatalog.All.Select(p => p.Id).Where(id => !_fallbackIds.Contains(id)));
        RefreshFallbackList(_settings.Fallbacks.ToHashSet());

        var moveRow = new FlowLayoutPanel { AutoSize = true };
        moveRow.Controls.AddRange([up, down]);

        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.AddRange([
            Hint("Si el proveedor principal falla (sin internet, límite gratuito agotado, error del servicio…), " +
                 "se probarán estos, en este orden. Marca los que quieras usar:"),
            _fallbacks, moveRow,
            Hint("Consejo: pon proveedores gratuitos (Gemini, Groq) y, al final, LanguageTool, que no necesita cuenta " +
                 "(solo sirve para Corregir). Los que no tengan API key configurada se saltan."),
        ]);
        page.Controls.Add(flow);
        return page;
    }

    private HashSet<string> CheckedFallbackIds()
    {
        var visible = VisibleFallbackIds();
        return _fallbacks.CheckedIndices.Cast<int>().Where(i => i < visible.Count).Select(i => visible[i]).ToHashSet();
    }

    private void RefreshFallbackList(HashSet<string>? checkedIds = null)
    {
        checkedIds ??= CheckedFallbackIds();
        _fallbacks.Items.Clear();
        foreach (var id in VisibleFallbackIds())
        {
            var info = ProviderCatalog.Get(id);
            bool ready = !info.NeedsApiKey || !string.IsNullOrWhiteSpace(_work[id].Key);
            _fallbacks.Items.Add(ProviderCatalog.ShortName(info) + (ready ? "" : "   (sin API key)"), checkedIds.Contains(id));
        }
    }

    private List<string> VisibleFallbackIds() => _fallbackIds.Where(id => id != _current.Id).ToList();

    private void MoveFallback(int delta)
    {
        int i = _fallbacks.SelectedIndex;
        var visible = VisibleFallbackIds();
        int j = i + delta;
        if (i < 0 || j < 0 || j >= visible.Count) return;
        var checkedIds = CheckedFallbackIds();
        int a = _fallbackIds.IndexOf(visible[i]), b = _fallbackIds.IndexOf(visible[j]);
        (_fallbackIds[a], _fallbackIds[b]) = (_fallbackIds[b], _fallbackIds[a]);
        RefreshFallbackList(checkedIds);
        _fallbacks.SelectedIndex = j;
    }

    private TabPage BuildHotkeysTab()
    {
        var page = Page("Atajos y menú");
        foreach (var (_, label) in PreviewModes) _preview.Items.Add(label);
        _preview.SelectedIndex = Math.Max(0, Array.FindIndex(PreviewModes, m => m.Id == _settings.PreviewMode));

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
        void Row(string label, Control c)
        {
            grid.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 10, 3) });
            grid.Controls.Add(c);
        }
        Row("Menú de acciones:", _hkMenu);
        Row("Corregir:", _hkCorrect);
        Row("Mejorar:", _hkImprove);
        Row("Formal:", _hkFormal);

        Row("Traducir:", _hkTranslate);
        Row("Responder:", _hkReply);
        Row("Revisar antes de enviar:", _hkReview);
        Row("Corregir y explicar:", _hkExplain);
        Row("Vista previa de cambios:", _preview);

        _hkMenu.Text = _settings.HotkeyMenu;
        _hkCorrect.Text = _settings.HotkeyCorrect;
        _hkImprove.Text = _settings.HotkeyImprove;
        _hkFormal.Text = _settings.HotkeyFormal;
        _hkTranslate.Text = _settings.HotkeyTranslate;
        _hkReply.Text = _settings.HotkeyReply;
        _hkReview.Text = _settings.HotkeyReview;
        _hkExplain.Text = _settings.HotkeyExplain;
        _autoUpdate.Checked = _settings.AutoUpdate;
        _history.Checked = _settings.HistoryEnabled;
        _html.Checked = _settings.HtmlAware;
        _startup.Checked = SettingsStore.GetStartWithWindows();

        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.AddRange([grid, _html, _startup, _autoUpdate, _history, Hint(
            "Haz clic en una casilla y pulsa la combinación; Retroceso la deja vacía (desactivada).")]);
        page.Controls.Add(flow);
        return page;
    }

    private TabPage BuildTranslateTab()
    {
        var page = Page("Traducción");
        foreach (var (label, _) in Actions.TranslateTargets)
        {
            _translateTo.Items.Add(label);
            _quickLangs.Items.Add(label, _settings.TranslateLanguages.Contains(label));
        }
        _translateTo.SelectedItem = Actions.IsKnownLanguage(_settings.TranslateTarget) ? _settings.TranslateTarget : "Español";

        var grid = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
        grid.Controls.Add(new Label { Text = "Tu idioma:", AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 10, 3) });
        grid.Controls.Add(_translateTo);
        grid.Controls.Add(new Label { Text = "Idiomas rápidos:", AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top, Margin = new Padding(3, 7, 10, 3) });
        grid.Controls.Add(_quickLangs);

        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.AddRange([grid, Hint(
            "Con el atajo de traducir:\n" +
            "• Si el texto está en otro idioma, se traduce directamente a tu idioma.\n" +
            "• Si está en tu idioma, se abre la ventana para elegir: tecla 1 = tu idioma, 2, 3… = idiomas rápidos.\n" +
            "En la ventana de traducción puedes pulsar 1, 2, 3… para cambiar de idioma al instante.")]);
        page.Controls.Add(flow);
        return page;
    }

    private TabPage BuildReplyTab()
    {
        var page = Page("Respuestas");
        // Las casillas de varias líneas de Windows necesitan "\r\n" para mostrar los saltos de línea.
        _signature.Text = _settings.Signature.Replace("\r\n", "\n").Replace("\n", "\r\n");
        _signature.PlaceholderText = "Angelo\nDepartamento comercial\nMi Empresa S.L. · +34 600 000 000";
        _addSignature.Checked = _settings.AddSignature;
        _quick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Botón", FillWeight = 28 });
        _quick.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Notas (… = hueco a rellenar)", FillWeight = 72 });
        foreach (var q in _settings.QuickReplies) _quick.Rows.Add(q.Name, q.Notes);
        var restore = new LinkLabel { Text = "Restaurar las respuestas rápidas de ejemplo", AutoSize = true, Margin = new Padding(3, 4, 3, 3) };
        restore.LinkClicked += (_, _) =>
        {
            _quick.Rows.Clear();
            foreach (var q in QuickReply.Defaults()) _quick.Rows.Add(q.Name, q.Notes);
        };
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.AddRange([
            new Label { Text = "Firma (se añade debajo de cada respuesta, tal cual):", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 6, 3, 3) },
            _signature, _addSignature,
            new Label { Text = "Respuestas rápidas (botones de la ventana Responder, Alt+1, Alt+2…):", AutoSize = true, Font = new Font(Font, FontStyle.Bold), Margin = new Padding(3, 10, 3, 3) },
            _quick, restore,
        ]);
        page.Controls.Add(flow);
        return page;
    }

    private TabPage BuildGlossaryTab()
    {
        var page = Page("Glosario");
        var native = Actions.IsKnownLanguage(_settings.TranslateTarget) ? _settings.TranslateTarget : "Español";
        _glossaryLangs = _settings.TranslateLanguages.Where(l => Actions.IsKnownLanguage(l) && l != native).Distinct().ToList();
        _glossary.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = native + " (tu término)", FillWeight = 34 });
        foreach (var l in _glossaryLangs)
            _glossary.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = l, FillWeight = 22 });
        foreach (var e in _settings.Glossary)
        {
            int i = _glossary.Rows.Add();
            var row = _glossary.Rows[i];
            row.Tag = e.Clone(); // conserva traducciones de idiomas que no se muestran
            row.Cells[0].Value = e.Term;
            for (int c = 0; c < _glossaryLangs.Count; c++)
                row.Cells[c + 1].Value = e.Translations.GetValueOrDefault(_glossaryLangs[c], "");
        }
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.AddRange([
            Hint("Términos que deben traducirse siempre igual: productos, piezas, secciones de tu web… Se usan al " +
                 "traducir y al responder, en los dos sentidos (p. ej. «molde» → «mould» y al revés). Las columnas son tus idiomas " +
                 "rápidos (Ajustes → Traducción). Para no traducir un nombre, usa el Diccionario."),
            _glossary,
        ]);
        page.Controls.Add(flow);
        return page;
    }

    private List<QuickReply> ReadQuickReplies()
    {
        _quick.EndEdit();
        var list = new List<QuickReply>();
        foreach (DataGridViewRow r in _quick.Rows)
        {
            if (r.IsNewRow) continue;
            var name = (r.Cells[0].Value as string ?? "").Trim();
            var notes = (r.Cells[1].Value as string ?? "").Trim();
            if (name.Length > 0 && notes.Length > 0) list.Add(new QuickReply { Name = name, Notes = notes });
        }
        return list;
    }

    private List<GlossaryEntry> ReadGlossary()
    {
        _glossary.EndEdit();
        var list = new List<GlossaryEntry>();
        foreach (DataGridViewRow r in _glossary.Rows)
        {
            if (r.IsNewRow) continue;
            var term = (r.Cells[0].Value as string ?? "").Trim();
            if (term.Length == 0) continue;
            var e = (r.Tag as GlossaryEntry)?.Clone() ?? new GlossaryEntry();
            e.Term = term;
            for (int c = 0; c < _glossaryLangs.Count; c++)
            {
                var v = (r.Cells[c + 1].Value as string ?? "").Trim();
                if (v.Length > 0) e.Translations[_glossaryLangs[c]] = v; else e.Translations.Remove(_glossaryLangs[c]);
            }
            list.Add(e);
        }
        return list;
    }

    private void ExportConfig()
    {
        using var dlg = new SaveFileDialog
        {
            Filter = ConfigTransfer.FileFilter, FileName = "CorrectorTexto.ctconfig.json",
            Title = "Exportar configuración (sin API keys)",
        };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        var tmp = new AppSettings();
        ApplyTo(tmp); // lo que ves ahora en la ventana, aunque no hayas guardado
        ConfigTransfer.Export(tmp, dlg.FileName);
        _status.ForeColor = Theme.Current.Success;
        _status.Text = "Exportado: reglas de aplicaciones, diccionario, glosario, acciones propias e idiomas. " +
                       "No incluye API keys, proveedores, atajos, firma ni historial.";
    }

    private void ImportConfig()
    {
        using var dlg = new OpenFileDialog { Filter = ConfigTransfer.FileFilter, Title = "Importar configuración" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var cfg = ConfigTransfer.Read(dlg.FileName);
            if (MessageBox.Show(this,
                    "Se añadirán a tu configuración las reglas, el diccionario, el glosario y las acciones propias del archivo " +
                    "(lo que coincida se actualiza) y se usarán sus idiomas de traducción.\n" +
                    "No se tocan tus API keys, proveedores, atajos, firma ni historial.\n\n¿Importar y guardar?",
                    "Importar configuración", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            ApplyTo(_settings); // primero lo que tengas en pantalla
            var summary = ConfigTransfer.Merge(_settings, cfg);
            SettingsStore.Save(_settings);
            MessageBox.Show(this, $"Importado: {summary}.\nLa ventana de Ajustes se cerrará para recargar los cambios.",
                "Importar configuración", MessageBoxButtons.OK, MessageBoxIcon.Information);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception ex) when (ex is UserFacingException or IOException or UnauthorizedAccessException)
        {
            Error(ex.Message);
        }
    }

    private TabPage BuildAppsTab()
    {
        var page = Page("Aplicaciones");
        var matchCol = new DataGridViewTextBoxColumn { HeaderText = "Programa o título de ventana que contiene…", FillWeight = 60 };
        var modeCol = new DataGridViewComboBoxColumn { HeaderText = "Qué hacer", FillWeight = 40, FlatStyle = FlatStyle.Flat };
        foreach (var (_, label) in AppRule.Modes) modeCol.Items.Add(label);
        _rules.Columns.AddRange(matchCol, modeCol);
        foreach (var r in _settings.AppRules)
            _rules.Rows.Add(r.Match, AppRule.Modes.FirstOrDefault(m => m.Id == r.Mode).Label ?? AppRule.Modes[3].Label);
        _rules.DefaultValuesNeeded += (_, e) => e.Row.Cells[1].Value = AppRule.Modes[1].Label;

        var addOpen = new Button { Text = "Añadir programa abierto ▾", AutoSize = true };
        addOpen.Click += (_, _) =>
        {
            var menu = new ContextMenuStrip();
            foreach (var name in AppRules.OpenProgramNames())
                menu.Items.Add(name, null, (_, _) => _rules.Rows.Add(name, AppRule.Modes[1].Label));
            if (menu.Items.Count == 0) menu.Items.Add("(no hay programas con ventana)").Enabled = false;
            menu.Show(addOpen, new Point(0, addOpen.Height));
        };
        var remove = new Button { Text = "Quitar seleccionada", AutoSize = true };
        remove.Click += (_, _) =>
        {
            foreach (DataGridViewRow r in _rules.SelectedRows)
                if (!r.IsNewRow) _rules.Rows.Remove(r);
        };
        var defaults = new LinkLabel { Text = "Restaurar valores recomendados", AutoSize = true, Margin = new Padding(10, 8, 3, 3) };
        defaults.LinkClicked += (_, _) =>
        {
            _rules.Rows.Clear();
            foreach (var r in AppRule.Defaults())
                _rules.Rows.Add(r.Match, AppRule.Modes.First(m => m.Id == r.Mode).Label);
        };
        var row = new FlowLayoutPanel { AutoSize = true };
        row.Controls.AddRange([addOpen, remove, defaults]);

        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.AddRange([
            Hint("Si el programa activo (p. ej. «OUTLOOK», «WhatsApp») o el título de la ventana (p. ej. «Gmail» en el " +
                 "navegador) contiene el texto, se aplica la regla. «Excluir» desactiva los atajos ahí: no se copia ni se " +
                 "envía nada. El tono se usa al Mejorar, Desarrollar, Resumir, en tus acciones propias y al Responder."),
            _rules, row,
        ]);
        page.Controls.Add(flow);
        return page;
    }

    private List<AppRule> ReadRules()
    {
        var list = new List<AppRule>();
        foreach (DataGridViewRow r in _rules.Rows)
        {
            if (r.IsNewRow) continue;
            var match = (r.Cells[0].Value as string ?? "").Trim();
            if (match.Length == 0) continue;
            var label = r.Cells[1].Value as string;
            list.Add(new AppRule { Match = match, Mode = AppRule.Modes.FirstOrDefault(m => m.Label == label).Id ?? "neutro" });
        }
        return list;
    }

    private TabPage BuildCustomTab()
    {
        var page = Page("Acciones propias");
        RefreshCustomList();

        var add = new Button { Text = "Añadir…", AutoSize = true };
        var edit = new Button { Text = "Editar…", AutoSize = true };
        var del = new Button { Text = "Eliminar", AutoSize = true };
        add.Click += (_, _) =>
        {
            var ca = new CustomAction();
            if (CustomActionForm.Edit(this, ca)) { _custom.Add(ca); RefreshCustomList(); }
        };
        edit.Click += (_, _) => EditSelectedCustom();
        _customList.DoubleClick += (_, _) => EditSelectedCustom();
        del.Click += (_, _) =>
        {
            if (_customList.SelectedIndex >= 0) { _custom.RemoveAt(_customList.SelectedIndex); RefreshCustomList(); }
        };

        var row = new FlowLayoutPanel { AutoSize = true };
        row.Controls.AddRange([add, edit, del]);

        var examples = new LinkLabel { Text = "Añadir ejemplos para tu tienda", AutoSize = true };
        examples.LinkClicked += (_, _) =>
        {
            _custom.AddRange(CustomActionForm.Examples().Where(e => !_custom.Any(c => c.Name == e.Name)));
            RefreshCustomList();
        };

        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.AddRange([
            Hint("Crea tus propias acciones con instrucciones a tu medida. Aparecen en el menú de acciones y, " +
                 "si les pones atajo, también funcionan directamente."),
            _customList, row, examples,
        ]);
        page.Controls.Add(flow);
        return page;
    }

    private void EditSelectedCustom()
    {
        int i = _customList.SelectedIndex;
        if (i < 0) return;
        if (CustomActionForm.Edit(this, _custom[i])) RefreshCustomList();
        _customList.SelectedIndex = i;
    }

    private void RefreshCustomList()
    {
        _customList.Items.Clear();
        foreach (var c in _custom)
            _customList.Items.Add(string.IsNullOrWhiteSpace(c.Hotkey) ? c.Name : $"{c.Name}   ({c.Hotkey})");
    }

    private TabPage BuildDictionaryTab()
    {
        var page = Page("Diccionario");
        _dictionary.Text = string.Join(Environment.NewLine, _settings.Dictionary);
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.AddRange([
            Hint("Palabras o expresiones que nunca se deben cambiar: marcas, nombres de productos, referencias, " +
                 "términos técnicos… Una por línea, escritas exactamente como deben quedar."),
            _dictionary,
        ]);
        page.Controls.Add(flow);
        return page;
    }

    // ───────────────────────── Proveedor: carga / guarda campos ─────────────────────────

    private void StoreProviderFields() =>
        _work[_current.Id] = (_apiKey.Text.Trim(), _model.Text.Trim(), _baseUrl.Text.Trim());

    private void LoadProviderFields()
    {
        var p = _current;
        var w = _work[p.Id];
        _providerNotes.Text = p.Notes;

        _apiKey.Text = w.Key;
        SetVisible(_apiKey.Parent!, p.NeedsApiKey || p.Id == "ollama");
        _labels[_apiKey.Parent!].Text = p.NeedsApiKey ? "API key:" : "API key (opcional):";
        SetVisible(_keyLink, p.KeyUrl != null);
        _keyLink.Text = p.Id == "ollama" ? "Descargar Ollama" : "Conseguir API key";

        _model.Items.Clear();
        _model.Items.AddRange(p.SuggestedModels);
        _model.Text = w.Model;
        SetVisible(_model, p.Kind != ProviderKind.LanguageTool);

        _baseUrl.Text = w.BaseUrl;
        SetVisible(_baseUrl, p.BaseUrlEditable);

        SetVisible(_effort, p.Kind == ProviderKind.Claude);
        SetVisible(_language, p.Kind == ProviderKind.LanguageTool);
    }

    private void SetVisible(Control c, bool visible)
    {
        c.Visible = visible;
        if (_labels.TryGetValue(c, out var l)) l.Visible = visible;
    }

    private static TextBox HotkeyBox()
    {
        var tb = new TextBox { Width = 170, ReadOnly = true, BackColor = Theme.Current.Surface, ShortcutsEnabled = false };
        tb.KeyDown += (_, e) =>
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            if (e.KeyCode is Keys.Back or Keys.Delete && e.Modifiers == Keys.None) { tb.Text = ""; return; }
            tb.Text = HotkeyManager.Format(e.KeyData);
        };
        return tb;
    }

    /// <summary>Copia en un AppSettings los valores de la ventana (cifrando las keys).</summary>
    private void ApplyTo(AppSettings target)
    {
        StoreProviderFields();
        target.Provider = _current.Id;
        foreach (var (id, w) in _work)
        {
            var cfg = target.GetProvider(id);
            cfg.SetApiKey(w.Key);
            var info = ProviderCatalog.Get(id);
            cfg.Model = string.IsNullOrWhiteSpace(w.Model) || w.Model == info.DefaultModel ? null : w.Model;
            cfg.BaseUrl = string.IsNullOrWhiteSpace(w.BaseUrl) || w.BaseUrl == info.DefaultBaseUrl ? null : w.BaseUrl;
        }
        target.Effort = _effort.Text;
        target.Language = string.IsNullOrWhiteSpace(_language.Text) ? "auto" : _language.Text.Trim();

        var chosen = CheckedFallbackIds();
        target.Fallbacks = VisibleFallbackIds().Where(chosen.Contains).ToList();

        target.HotkeyMenu = _hkMenu.Text;
        target.HotkeyCorrect = _hkCorrect.Text;
        target.HotkeyImprove = _hkImprove.Text;
        target.HotkeyFormal = _hkFormal.Text;
        target.HotkeyTranslate = _hkTranslate.Text;
        target.HotkeyReply = _hkReply.Text;
        target.HotkeyReview = _hkReview.Text;
        target.HotkeyExplain = _hkExplain.Text;
        target.AutoUpdate = _autoUpdate.Checked;
        _rules.EndEdit();
        target.AppRules = ReadRules();
        target.TranslateTarget = _translateTo.SelectedItem as string ?? "Español";
        target.TranslateLanguages = _quickLangs.CheckedItems.Cast<string>()
            .Where(l => l != target.TranslateTarget).ToList();
        target.PreviewMode = PreviewModes[Math.Max(0, _preview.SelectedIndex)].Id;
        target.HistoryEnabled = _history.Checked;
        target.Signature = _signature.Text.Trim();
        target.AddSignature = _addSignature.Checked;
        target.QuickReplies = ReadQuickReplies();
        target.Glossary = ReadGlossary();
        target.HtmlAware = _html.Checked;
        target.CustomActions = _custom.ToList();
        target.Dictionary = _dictionary.Lines.Select(l => l.Trim()).Where(l => l.Length > 0)
            .Distinct(StringComparer.Ordinal).ToList();
    }

    private async Task TestAsync()
    {
        _status.ForeColor = Theme.Current.SubtleText;
        _status.Text = $"Probando {ProviderCatalog.ShortName(_current)}…";
        UseWaitCursor = true;
        const string sample = "ola, esto es una prueva de el corector";
        try
        {
            var tmp = new AppSettings();
            ApplyTo(tmp);
            var svc = ProviderCatalog.Create(tmp, _current.Id);
            var req = new ProcessRequest(sample, Actions.Correct, Prompts.Build(Actions.Correct, [], false), [], false);
            var r = await svc.ProcessAsync(req);
            _status.ForeColor = Theme.Current.Success;
            _status.Text = $"¡Funciona! «{sample}» → «{r}»";
        }
        catch (Exception ex)
        {
            _status.ForeColor = Theme.Current.Danger;
            _status.Text = "Error: " + (ex is UserFacingException ? ex.Message : ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            UseWaitCursor = false;
            RefreshFallbackList();
        }
    }

    private void SaveAndClose()
    {
        var hotkeys = new List<string> { _hkMenu.Text, _hkCorrect.Text, _hkImprove.Text, _hkFormal.Text, _hkTranslate.Text, _hkReply.Text, _hkReview.Text, _hkExplain.Text };
        hotkeys.AddRange(_custom.Select(c => c.Hotkey));
        foreach (var hk in hotkeys)
        {
            if (!string.IsNullOrEmpty(hk) && !HotkeyManager.TryParse(hk, out _, out _))
            {
                Error($"El atajo «{hk}» no es válido: usa al menos Ctrl/Alt/Shift/Win + una tecla.");
                return;
            }
        }
        var dup = hotkeys.Where(h => !string.IsNullOrEmpty(h)).GroupBy(h => h, StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(g => g.Count() > 1);
        if (dup != null)
        {
            Error($"El atajo «{dup.Key}» está repetido.");
            return;
        }

        ApplyTo(_settings);
        SettingsStore.Save(_settings);
        try { SettingsStore.SetStartWithWindows(_startup.Checked); } catch { /* sin permisos de registro: ignorar */ }

        DialogResult = DialogResult.OK;
        Close();
    }

    private void Error(string msg)
    {
        _status.ForeColor = Theme.Current.Danger;
        _status.Text = msg;
    }
}

/// <summary>Diálogo para crear o editar una acción propia.</summary>
internal sealed class CustomActionForm : ThemedForm
{
    private readonly TextBox _name = new() { Width = 400 };
    private readonly TextBox _instruction = new() { Width = 400, Height = 140, Multiline = true, ScrollBars = ScrollBars.Vertical, AcceptsReturn = true };
    private readonly TextBox _hotkey = new() { Width = 170, ReadOnly = true, BackColor = Theme.Current.Surface, ShortcutsEnabled = false };
    private readonly Label _error = new() { AutoSize = true, ForeColor = Theme.Current.Danger };

    public static bool Edit(IWin32Window owner, CustomAction ca)
    {
        using var f = new CustomActionForm(ca);
        if (f.ShowDialog(owner) != DialogResult.OK) return false;
        ca.Name = f._name.Text.Trim();
        ca.Instruction = f._instruction.Text.Trim();
        ca.Hotkey = f._hotkey.Text;
        return true;
    }

    public static IEnumerable<CustomAction> Examples() =>
    [
        new() { Name = "Respuesta a cliente", Instruction =
            "Reescribe el texto como una respuesta amable y profesional a un cliente de una tienda online, " +
            "tratándole de usted, clara y breve. Mantén todos los datos (pedidos, plazos, precios) exactamente como están." },
        new() { Name = "Descripción de producto SEO", Instruction =
            "Reescribe el texto como una descripción de producto para tienda online: atractiva, clara, con frases " +
            "cortas y las palabras clave importantes de forma natural. No inventes características, medidas ni precios." },
        new() { Name = "Viñetas", Instruction =
            "Convierte el texto en una lista de viñetas breve y clara, una idea por viñeta, sin perder información." },
    ];

    private CustomActionForm(CustomAction ca)
    {
        Text = "Acción propia";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterParent;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        Font = Theme.UiFont(9f);
        Padding = new Padding(12);

        _name.Text = ca.Name;
        _instruction.Text = ca.Instruction;
        _hotkey.Text = ca.Hotkey;
        _hotkey.KeyDown += (_, e) =>
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            if (e.KeyCode is Keys.Back or Keys.Delete && e.Modifiers == Keys.None) { _hotkey.Text = ""; return; }
            _hotkey.Text = HotkeyManager.Format(e.KeyData);
        };

        var ok = new Button { Text = "Aceptar", AutoSize = true };
        ok.Click += (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(_name.Text)) { _error.Text = "Ponle un nombre."; return; }
            if (string.IsNullOrWhiteSpace(_instruction.Text)) { _error.Text = "Escribe qué debe hacer con el texto."; return; }
            DialogResult = DialogResult.OK;
            Close();
        };
        var cancel = new Button { Text = "Cancelar", AutoSize = true, DialogResult = DialogResult.Cancel };
        var buttons = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Width = 400 };
        buttons.Controls.AddRange([cancel, ok]);

        var flow = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, WrapContents = false };
        flow.Controls.AddRange([
            new Label { Text = "Nombre (aparece en el menú):", AutoSize = true }, _name,
            new Label { Text = "Qué debe hacer con el texto seleccionado:", AutoSize = true, Margin = new Padding(3, 10, 3, 3) },
            _instruction,
            new Label { Text = "Atajo (opcional; haz clic y pulsa la combinación, Retroceso para quitarlo):", AutoSize = true, Margin = new Padding(3, 10, 3, 3) },
            _hotkey, _error, buttons,
        ]);
        Controls.Add(flow);
        CancelButton = cancel;
    }
}
