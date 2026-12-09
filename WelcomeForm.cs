using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace CorrectorTexto;

/// <summary>
/// Asistente de bienvenida (primera ejecución o "Configuración guiada…"):
/// 1) elegir proveedor (o importar la configuración de un compañero), 2) pegar y probar la clave,
/// 3) practicar el atajo en un cuadro de ejemplo.
/// </summary>
internal sealed class WelcomeForm : ThemedForm
{
    public const string PracticeText = "ola, esto es una prueva de el corector. Selecciona este texto y pulsa Ctrl+Alt+C.";

    private readonly AppSettings _settings;
    private readonly Action _onSaved;
    private readonly Label _step;
    private readonly Label _title;
    private readonly Label _subtitle;
    private readonly Panel _content;
    private readonly Button _back;
    private readonly Button _next;
    private readonly Label _status;
    private int _page;
    private string _provider = "groq";
    private readonly TextBox _key = new() { UseSystemPasswordChar = true, Width = 440, Font = Theme.UiFont(10.5f) };
    private bool _keyTested;

    /// <summary>true si el usuario terminó el asistente (no lo saltó).</summary>
    public bool Completed { get; private set; }

    private static readonly (string Id, string Title, string Description, string Badge)[] Choices =
    [
        ("groq", "Groq", "Gratis con límites diarios. Muy rápido. Necesita una clave (1 minuto).", "Recomendado"),
        ("gemini", "Google Gemini", "Gratis con límites. Buena calidad en español. Necesita una clave de Google.", "Gratis"),
        ("claude", "Claude (Anthropic)", "La mejor calidad para redactar y responder. De pago por uso (céntimos al mes).", "Calidad"),
        ("languagetool", "LanguageTool", "Sin cuenta ni clave. Solo corrige ortografía y gramática (no traduce ni responde).", "Sin clave"),
    ];

    public WelcomeForm(AppSettings settings, Action onSaved)
    {
        _settings = settings;
        _onSaved = onSaved;
        // Si ya tiene un proveedor configurado se respeta; en una instalación nueva se propone Groq.
        if (settings.Provider is "groq" or "gemini" or "claude" or "languagetool" && ProviderCatalog.IsConfigured(settings, settings.Provider)
            && (settings.Provider == "languagetool" || settings.GetProvider(settings.Provider).ApiKeyProtected != null))
            _provider = settings.Provider;

        Text = "Bienvenido a CorrectorTexto";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        Size = new Size(640, 560);

        var header = new Panel { Dock = DockStyle.Top, Height = 104, Padding = new Padding(24, 16, 24, 6) };
        _subtitle = new Label { Dock = DockStyle.Top, Height = 40, ForeColor = Theme.Current.SubtleText, Font = Theme.UiFont(9.5f) };
        _title = new Label { Dock = DockStyle.Top, Height = 34, Font = Theme.TitleFont(15f) };
        _step = new Label { Dock = DockStyle.Top, Height = 20, ForeColor = Theme.Current.SubtleText, Font = Theme.UiFont(8.5f) };
        header.Controls.Add(_subtitle);
        header.Controls.Add(_title);
        header.Controls.Add(_step);

        _content = new Panel { Dock = DockStyle.Fill, Padding = new Padding(24, 4, 24, 4) };

        var skip = new Button { Text = "Saltar", AutoSize = true };
        skip.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        _back = new Button { Text = "Atrás", AutoSize = true };
        _back.Click += (_, _) => Go(_page == 3 && _provider == "languagetool" ? 1 : _page - 1);
        _next = new Button { Text = "Siguiente", AutoSize = true };
        _next.Click += async (_, _) => await NextAsync();
        _status = new Label { AutoSize = true, Margin = new Padding(12, 9, 3, 3), ForeColor = Theme.Current.SubtleText };

        var footer = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(16, 8, 16, 12) };
        footer.Controls.AddRange([_next, _back, skip, _status]);

        Controls.Add(_content);
        Controls.Add(footer);
        Controls.Add(header);
        AcceptButton = _next;

        Go(1);
    }

    private bool _loaded;

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e); // aquí ThemedForm escala la ventana y la página 1
        _loaded = true;
    }

    // ───────────────────────── Navegación ─────────────────────────

    private void Go(int page)
    {
        _page = page;
        _status.Text = "";
        _content.SuspendLayout();
        foreach (Control c in _content.Controls.Cast<Control>().ToList()) c.Dispose();
        _content.Controls.Clear();
        switch (page)
        {
            case 1: BuildChoosePage(); break;
            case 2: BuildKeyPage(); break;
            default: BuildPracticePage(); break;
        }
        // Las páginas 2 y 3 se crean después de escalar la ventana: se escalan ahora (pantallas al 125 %/150 %).
        if (_loaded && DeviceDpi != 96)
            foreach (Control c in _content.Controls) c.Scale(new SizeF(DeviceDpi / 96f, DeviceDpi / 96f));
        _content.ResumeLayout();
        _back.Visible = page > 1;
        _next.Text = page == 3 ? "Empezar" : "Siguiente";
        if (IsHandleCreated) Theme.Apply(this);
    }

    private async Task NextAsync()
    {
        switch (_page)
        {
            case 1:
                if (_provider == "languagetool") { SaveProvider(null); Go(3); }
                else Go(2);
                break;
            case 2:
                if (string.IsNullOrWhiteSpace(_key.Text)) { Status("Pega primero la clave (o pulsa Atrás y elige LanguageTool).", error: true); return; }
                if (!_keyTested && !await TestKeyAsync()) return;
                SaveProvider(_key.Text.Trim());
                Go(3);
                break;
            default:
                Completed = true;
                DialogResult = DialogResult.OK;
                Close();
                break;
        }
    }

    private void SaveProvider(string? key)
    {
        _settings.Provider = _provider;
        if (key != null) _settings.GetProvider(_provider).SetApiKey(key);
        SettingsStore.Save(_settings);
        _onSaved(); // la bandeja recarga ajustes y atajos: la práctica del paso 3 ya funciona
    }

    private void Status(string text, bool error = false, bool ok = false)
    {
        _status.ForeColor = error ? Theme.Current.Danger : ok ? Theme.Current.Success : Theme.Current.SubtleText;
        _status.Text = text;
    }

    private void SetHeader(int step, string title, string subtitle)
    {
        _step.Text = $"PASO {step} DE 3";
        _title.Text = title;
        _subtitle.Text = subtitle;
    }

    // ───────────────────────── Paso 1: proveedor ─────────────────────────

    private void BuildChoosePage()
    {
        SetHeader(1, "Elige cómo corregir", "CorrectorTexto usa un servicio de IA para corregir, mejorar y traducir. Puedes cambiarlo cuando quieras en Ajustes.");
        var list = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        foreach (var c in Choices)
        {
            var card = new ChoiceCard(c.Title, c.Description, c.Badge) { Selected = c.Id == _provider, Width = 560, Height = 62, Margin = new Padding(0, 0, 0, 8) };
            card.Click += (_, _) =>
            {
                _provider = c.Id;
                _keyTested = false;
                foreach (var other in list.Controls.OfType<ChoiceCard>()) other.Selected = other == card;
            };
            card.DoubleClick += async (_, _) => await NextAsync();
            list.Controls.Add(card);
        }
        var import = new LinkLabel { Text = "¿Un compañero te ha pasado su configuración? Importar archivo…", AutoSize = true, Margin = new Padding(0, 6, 0, 0) };
        import.LinkClicked += (_, _) => ImportConfig();
        list.Controls.Add(import);
        _content.Controls.Add(list);
    }

    private void ImportConfig()
    {
        using var dlg = new OpenFileDialog { Filter = ConfigTransfer.FileFilter, Title = "Importar configuración" };
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        try
        {
            var summary = ConfigTransfer.Merge(_settings, ConfigTransfer.Read(dlg.FileName));
            SettingsStore.Save(_settings);
            _onSaved();
            Status($"Importado: {summary}. Ahora elige tu proveedor.", ok: true);
        }
        catch (Exception ex) when (ex is UserFacingException or IOException or UnauthorizedAccessException)
        {
            Status(ex.Message, error: true);
        }
    }

    // ───────────────────────── Paso 2: clave ─────────────────────────

    private void BuildKeyPage()
    {
        var info = ProviderCatalog.Get(_provider);
        var name = ProviderCatalog.ShortName(info);
        SetHeader(2, $"Tu clave de {name}", "La clave se guarda cifrada solo en este PC, para tu usuario de Windows.");

        _key.Text = _settings.GetProvider(_provider).GetApiKey() ?? "";
        _key.TextChanged += (_, _) => _keyTested = false;

        var steps = new Label
        {
            AutoSize = true, MaximumSize = new Size(580, 0), Font = Theme.UiFont(10f),
            Text = $"1.  Pulsa «Abrir la web de {name}» e inicia sesión (o crea una cuenta).\n" +
                   "2.  Crea una clave (API key) y cópiala.\n" +
                   "3.  Pégala aquí debajo y pulsa «Probar».",
        };
        var open = new Button { Text = $"Abrir la web de {name}", AutoSize = true, Margin = new Padding(0, 12, 0, 12) };
        open.Click += (_, _) => { if (info.KeyUrl != null) Process.Start(new ProcessStartInfo(info.KeyUrl) { UseShellExecute = true }); };
        var test = new Button { Text = "Probar", AutoSize = true, Margin = new Padding(8, 0, 0, 0) };
        test.Click += async (_, _) => await TestKeyAsync();
        var keyRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        keyRow.Controls.AddRange([_key, test]);

        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.AddRange([steps, open, new Label { Text = "Clave:", AutoSize = true, Margin = new Padding(0, 4, 0, 2) }, keyRow]);
        _content.Controls.Add(flow);
        BeginInvoke(() => _key.Focus());
    }

    private async Task<bool> TestKeyAsync()
    {
        Status("Probando la clave…");
        UseWaitCursor = true;
        try
        {
            var tmp = new AppSettings { Provider = _provider };
            tmp.GetProvider(_provider).SetApiKey(_key.Text.Trim());
            var svc = ProviderCatalog.Create(tmp, _provider);
            var req = new ProcessRequest("ola, esto es una prueva", Actions.Correct, Prompts.Build(Actions.Correct, [], false), [], false);
            var r = await svc.ProcessAsync(req);
            _keyTested = true;
            Status($"¡Funciona! «ola, esto es una prueva» → «{r.Text}»", ok: true);
            return true;
        }
        catch (UserFacingException ex)
        {
            Status(ex.Message, error: true);
            return false;
        }
        finally { UseWaitCursor = false; }
    }

    // ───────────────────────── Paso 3: práctica ─────────────────────────

    private void BuildPracticePage()
    {
        SetHeader(3, "¡Listo! Pruébalo aquí", "Selecciona el texto de ejemplo y pulsa Ctrl+Alt+C. Funciona igual en Word, Outlook, el navegador o WhatsApp.");
        var box = new TextBox
        {
            Multiline = true, Width = 560, Height = 80, Font = Theme.UiFont(11f), Text = PracticeText, Name = "practice",
        };
        var fallback = new Button { Text = "Corregir el ejemplo sin atajo", AutoSize = true, Margin = new Padding(0, 6, 0, 10) };
        fallback.Click += async (_, _) =>
        {
            Status("Corrigiendo…");
            try
            {
                var chain = new ProcessorChain(_settings);
                var r = await chain.RunAsync(new ProcessRequest(box.Text, Actions.Correct, Prompts.Build(Actions.Correct, _settings.Dictionary, false), _settings.Dictionary, false));
                box.Text = r.Text;
                Status("Hecho. Con el atajo es igual, pero en cualquier programa.", ok: true);
            }
            catch (UserFacingException ex) { Status(ex.Message, error: true); }
        };
        var keys = new TableLayoutPanel { AutoSize = true, ColumnCount = 2 };
        foreach (var (hk, what) in new[]
        {
            (_settings.HotkeyMenu, "Paleta con todas las acciones (busca escribiendo)"),
            (_settings.HotkeyCorrect, "Corregir"),
            (_settings.HotkeyImprove, "Mejorar la redacción"),
            (_settings.HotkeyTranslate, "Traducir"),
            (_settings.HotkeyReply, "Responder a un cliente en su idioma"),
            (_settings.HotkeyReview, "Revisar un correo antes de enviarlo"),
        })
        {
            if (string.IsNullOrWhiteSpace(hk)) continue;
            keys.Controls.Add(new Label { Text = hk, AutoSize = true, Font = Theme.UiFont(9.5f, FontStyle.Bold), Margin = new Padding(0, 2, 16, 2) });
            keys.Controls.Add(new Label { Text = what, AutoSize = true, Font = Theme.UiFont(9.5f), Margin = new Padding(0, 2, 0, 2) });
        }
        var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false };
        flow.Controls.AddRange([box, fallback, new Label { Text = "Atajos principales:", AutoSize = true, Font = Theme.UiFont(9.5f, FontStyle.Bold) }, keys]);
        _content.Controls.Add(flow);
        BeginInvoke(() => { box.Focus(); box.SelectAll(); });
    }

    /// <summary>Tarjeta seleccionable del paso 1 (dibujada a escala de pantalla).</summary>
    private sealed class ChoiceCard : Control
    {
        private readonly string _title, _description, _badge;
        private bool _selected, _hover;

        public bool Selected { get => _selected; set { _selected = value; Invalidate(); } }

        public ChoiceCard(string title, string description, string badge)
        {
            _title = title; _description = description; _badge = badge;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
            Tag = "keep-colors";
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var p = Theme.Current;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            g.Clear(p.Window);
            var r = new RectangleF(1, 1, Width - 3, Height - 3);
            using var path = Rounded(r, Dpi.F(this, 7));
            using (var bg = new SolidBrush(_selected || _hover ? p.SurfaceAlt : p.Surface)) g.FillPath(bg, path);
            using (var border = new Pen(_selected ? p.Accent : p.Border, _selected ? Dpi.F(this, 2) : 1)) g.DrawPath(border, path);

            // Círculo de selección
            float d = Dpi.F(this, 16), cx = Dpi.F(this, 16), cy = (Height - d) / 2;
            using (var ring = new Pen(_selected ? p.Accent : p.SubtleText, Dpi.F(this, 1.6f))) g.DrawEllipse(ring, cx, cy, d, d);
            if (_selected)
            {
                float inner = d * 0.5f;
                using var dot = new SolidBrush(p.Accent);
                g.FillEllipse(dot, cx + (d - inner) / 2, cy + (d - inner) / 2, inner, inner);
            }

            float tx = cx + d + Dpi.F(this, 14);
            using var titleFont = Theme.UiFont(10.5f, FontStyle.Bold);
            using var descFont = Theme.UiFont(9f);
            using var badgeFont = Theme.UiFont(8f, FontStyle.Bold);
            using var text = new SolidBrush(p.Text);
            using var subtle = new SolidBrush(p.SubtleText);
            g.DrawString(_title, titleFont, text, tx, Dpi.F(this, 9));
            var badgeSize = g.MeasureString(_badge, badgeFont);
            var badge = new RectangleF(Width - badgeSize.Width - Dpi.F(this, 26), Dpi.F(this, 10), badgeSize.Width + Dpi.F(this, 12), Dpi.F(this, 20));
            using (var bp = Rounded(badge, Dpi.F(this, 10)))
            using (var bb = new SolidBrush(Color.FromArgb(_selected ? 70 : 40, p.Accent))) g.FillPath(bb, bp);
            using (var accent = new SolidBrush(p.Accent))
                g.DrawString(_badge, badgeFont, accent, badge, new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            g.DrawString(_description, descFont, subtle, new RectangleF(tx, Dpi.F(this, 32), Width - tx - Dpi.F(this, 12), Height - Dpi.F(this, 34)),
                new StringFormat { Trimming = StringTrimming.EllipsisCharacter });
        }

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var path = new GraphicsPath();
            float dd = radius * 2;
            path.AddArc(r.X, r.Y, dd, dd, 180, 90);
            path.AddArc(r.Right - dd, r.Y, dd, dd, 270, 90);
            path.AddArc(r.Right - dd, r.Bottom - dd, dd, dd, 0, 90);
            path.AddArc(r.X, r.Bottom - dd, dd, dd, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
