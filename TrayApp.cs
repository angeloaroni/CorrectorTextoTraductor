using System.Diagnostics;
using System.Drawing.Drawing2D;

namespace CorrectorTexto;

/// <summary>Aplicación de bandeja: icono, atajos, menú de acciones y el flujo copiar → procesar → (vista previa) → pegar.</summary>
internal sealed class TrayApp : ApplicationContext
{
    private readonly NotifyIcon _tray;
    private readonly HotkeyManager _hotkeys = new();
    private readonly ToolStripMenuItem _pauseItem;
    private AppSettings _settings = SettingsStore.Load();
    private BusyIndicator? _busy;
    private bool _working;
    private bool _paused;
    private readonly ToolStripMenuItem _updateItem;
    private readonly System.Windows.Forms.Timer _updateTimer = new() { Interval = 24 * 60 * 60 * 1000 };
    private ReleaseInfo? _pendingUpdate;
    private Action? _balloonAction;
    private readonly ContextMenuStrip _menu;
    private readonly System.Windows.Forms.Timer _spinTimer = new() { Interval = 110 };
    private readonly System.Windows.Forms.Timer _errorTimer = new() { Interval = 6000 };
    private int _spinFrame;
    private bool _showingError;

    public TrayApp()
    {
        _pauseItem = new ToolStripMenuItem("Pausar", null, (_, _) => TogglePause()) { Tag = FluentIcons.Pause };
        var menu = _menu = new ContextMenuStrip { Renderer = new ThemedMenuRenderer(), Font = Theme.UiFont(9.5f), Padding = new Padding(2, 4, 2, 4) };
        _updateItem = new ToolStripMenuItem("Actualizar", null, async (_, _) => await InstallUpdateAsync())
            { Visible = false, Font = Theme.UiFont(9.5f, FontStyle.Bold), Tag = FluentIcons.Download };
        menu.Items.Add(_updateItem);
        menu.Items.Add(new ToolStripMenuItem("Ajustes…", null, (_, _) => OpenSettings()) { Tag = FluentIcons.Settings });
        menu.Items.Add(new ToolStripMenuItem("Configuración guiada…", null, (_, _) => OpenWelcome()) { Tag = "\uE82F" });
        menu.Items.Add(new ToolStripMenuItem("Historial…", null, (_, _) => { using var f = new HistoryForm(); f.ShowDialog(); TrimMemory(); }) { Tag = FluentIcons.History });
        menu.Items.Add(new ToolStripMenuItem("Uso…", null, (_, _) => { using var f = new UsageForm(); f.ShowDialog(); TrimMemory(); }) { Tag = FluentIcons.Chart });
        menu.Items.Add(_pauseItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem($"Buscar actualizaciones (v{Updater.Current})", null, async (_, _) => await CheckForUpdatesAsync(manual: true)) { Tag = FluentIcons.Refresh });
        menu.Items.Add(new ToolStripMenuItem("Salir", null, (_, _) => ExitThread()) { Tag = FluentIcons.Close });
        RefreshMenuIcons();
        Theme.Changed += () => { RefreshMenuIcons(); _menu.Invalidate(); };

        _tray = new NotifyIcon
        {
            Icon = AppIcons.Tray(TrayState.Normal),
            Text = "CorrectorTexto",
            ContextMenuStrip = menu,
            Visible = true,
        };
        _spinTimer.Tick += (_, _) => { _spinFrame++; _tray.Icon = AppIcons.Tray(TrayState.Working, _spinFrame); };
        _errorTimer.Tick += (_, _) => { _errorTimer.Stop(); _showingError = false; UpdateTrayIcon(); };
        _tray.DoubleClick += (_, _) => OpenSettings();
        _tray.BalloonTipClicked += (_, _) => { var a = _balloonAction; _balloonAction = null; a?.Invoke(); };
        _tray.BalloonTipClosed += (_, _) => _balloonAction = null;
        Program.ReportError = msg => { FlashError(); NotifyWithButtons(msg, ToolTipIcon.Error, ("Ver detalles", "log")); };
        UsageStore.Warning += msg => NotifyWithButtons(msg, ToolTipIcon.Warning, ("Ver uso", "usage"));
        Toasts.Activated += OnToastAction;
        if (Program.LaunchedFromToast) Toasts.EnsureInitialized(); // Windows nos abrió desde una notificación

        SettingsStore.FixStartupPath();
        RegisterHotkeys();

        // Actualizaciones: comprobación discreta poco después de arrancar y luego cada 24 h.
        _updateTimer.Tick += async (_, _) => await CheckForUpdatesAsync(manual: false);
        _updateTimer.Start();
        var first = new System.Windows.Forms.Timer { Interval = 15_000 };
        first.Tick += async (_, _) => { first.Dispose(); await CheckForUpdatesAsync(manual: false); };
        first.Start();

        if (!ProviderCatalog.IsConfigured(_settings))
        {
            var t = new System.Windows.Forms.Timer { Interval = 500 };
            t.Tick += (_, _) => { t.Dispose(); OpenWelcome(); };
            t.Start();
        }
        else
        {
            TrimMemory();
        }
    }

    // ───────────────────────── Atajos ─────────────────────────

    private void RegisterHotkeys()
    {
        _hotkeys.UnregisterAll();
        var failed = new List<string>();
        void Reg(string hk, TextAction? action)
        {
            if (string.IsNullOrWhiteSpace(hk)) return;
            if (!_hotkeys.Register(hk, () => _ = OnHotkeyAsync(action))) failed.Add(hk);
        }
        Reg(_settings.HotkeyMenu, null);
        Reg(_settings.HotkeyCorrect, Actions.Correct);
        Reg(_settings.HotkeyImprove, Actions.Improve);
        Reg(_settings.HotkeyFormal, Actions.Formal);
        Reg(_settings.HotkeyTranslate, Actions.SmartTranslate);
        Reg(_settings.HotkeyReply, Actions.Reply);
        Reg(_settings.HotkeyReview, Actions.Review);
        Reg(_settings.HotkeyExplain, Actions.Explain);
        for (int i = 0; i < _settings.CustomActions.Count; i++)
            Reg(_settings.CustomActions[i].Hotkey, _settings.CustomActions[i].ToAction(i));

        var prov = ProviderCatalog.ShortName(_settings.Provider);
        _tray.Text = Truncate($"CorrectorTexto · {prov}\nMenú: {_settings.HotkeyMenu}\nCorregir: {_settings.HotkeyCorrect}\nMejorar: {_settings.HotkeyImprove}", 127);
        if (failed.Count > 0)
            _tray.ShowBalloonTip(6000, "Atajo no disponible",
                $"Otra aplicación ya usa: {string.Join(", ", failed)}. Cámbialo en Ajustes.", ToolTipIcon.Warning);
    }

    /// <param name="action">Acción directa, o null para abrir el menú de acciones.</param>
    private async Task OnHotkeyAsync(TextAction? action)
    {
        if (_working || _paused) return;
        _working = true;
        try
        {
            var chain = new ProcessorChain(_settings);
            if (!chain.ProviderOrder().Any(id => ProviderCatalog.IsConfigured(_settings, id)))
            {
                OpenSettings();
                return;
            }

            await SelectionService.WaitForModifiersReleasedAsync();
            var target = Native.GetForegroundWindow();

            // Reglas por aplicación: en programas excluidos no se copia ni se envía nada.
            var app = ForegroundApp.Get(target);
            var rule = AppRules.Find(_settings.AppRules, app);
            if (rule?.Mode == "excluir")
            {
                Notify($"Atajos desactivados en {app.DisplayName} (Ajustes → Aplicaciones).", ToolTipIcon.Info);
                return;
            }
            var tone = AppRules.ToneFor(rule);

            var text = await SelectionService.CaptureSelectionAsync();
            if (string.IsNullOrWhiteSpace(text))
            {
                Notify("Selecciona primero el texto.", ToolTipIcon.Info);
                return;
            }

            bool fromMenu = action == null;
            if (fromMenu)
            {
                action = await ActionPalette.ShowAsync(_settings, text.Length);
                if (action == null)
                {
                    await SelectionService.RestoreFocusAsync(target);
                    return;
                }
            }

            if (action == Actions.Reply)
                await ReplyFlowAsync(chain, text, target, tone);
            else if (action == Actions.Review)
                await ReviewFlowAsync(chain, text, target);
            else if (action == Actions.Explain)
                await ExplainFlowAsync(chain, text, target);
            else
                await ProcessAndApplyAsync(chain, action!, text, target, fromMenu, tone);
        }
        catch (UserFacingException ex)
        {
            FlashError();
            // Si el problema se arregla en Ajustes (clave, modelo, proveedor), el aviso lleva el botón.
            if (ex.Message.Contains("API key", StringComparison.OrdinalIgnoreCase) || ex.Message.Contains("Ajustes"))
                NotifyWithButtons(ex.Message, ToolTipIcon.Warning, ("Abrir Ajustes", "settings"));
            else
                Notify(ex.Message, ToolTipIcon.Warning);
        }
        catch (Exception ex)
        {
            Program.HandleUnexpected(ex);
        }
        finally
        {
            HideBusy();
            _working = false;
            TrimMemory();
        }
    }

    private async Task ProcessAndApplyAsync(ProcessorChain chain, TextAction action, string text, IntPtr target, bool fromMenu, string? tone)
    {
        if (!chain.CanRun(action))
            throw new UserFacingException("LanguageTool solo corrige. Para esta acción configura otro proveedor (o uno de respaldo) en Ajustes.");

        if (text.Length > _settings.MaxChars &&
            MessageBox.Show($"El texto seleccionado tiene {text.Length:N0} caracteres. ¿Enviarlo igualmente?",
                "CorrectorTexto", MessageBoxButtons.YesNo, MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2, MessageBoxOptions.DefaultDesktopOnly) != DialogResult.Yes)
        {
            await SelectionService.RestoreFocusAsync(target);
            return;
        }

        bool isHtml = _settings.HtmlAware && HtmlTools.LooksLikeHtml(text);
        var dict = _settings.Dictionary;

        // Las traducciones van siempre a su ventana: si el texto era de una página web u otro sitio
        // que no se puede editar, pegar no tendría efecto y la traducción se perdería.
        if (!action.KeepLanguage)
        {
            await TranslateFlowAsync(chain, action, text, target, isHtml);
            return;
        }

        var req = new ProcessRequest(text, action, Prompts.Build(action, dict, isHtml, tone), dict, isHtml);

        ShowBusy(action.BusyText + (isHtml ? " (HTML)" : ""));
        var result = await chain.RunAsync(req);
        HideBusy();

        if (result.Text == text)
        {
            Notify(action.CorrectOnly ? "No se han encontrado errores." : "El texto no ha cambiado.", ToolTipIcon.Info);
            await SelectionService.RestoreFocusAsync(target);
            return;
        }

        bool preview = _settings.PreviewMode == "always" || (_settings.PreviewMode == "menu" && fromMenu);
        var choice = PreviewChoice.Replace;
        if (preview)
        {
            using var form = new PreviewForm(text, result.Text, action.Name, result.ProviderName, result.Failures);
            form.ShowDialog();
            choice = form.Choice;
        }

        if (choice != PreviewChoice.Cancel) AddHistory(action.Name, text, result.Text);
        await ApplyChoiceAsync(choice, result.Text, target);
        if (choice == PreviewChoice.Replace && result.Failures.Count > 0)
            Notify($"Hecho con {result.ProviderName}. Antes falló: {string.Join(" · ", result.Failures)}", ToolTipIcon.Info);
    }

    /// <summary>
    /// Traducción: si el texto está en otro idioma se traduce a tu idioma; si está en tu idioma
    /// (o no se reconoce) la ventana te deja elegir con 1, 2, 3… Se puede cambiar de idioma sin cerrarla.
    /// </summary>
    private async Task TranslateFlowAsync(ProcessorChain chain, TextAction action, string text, IntPtr target, bool isHtml)
    {
        var native = Actions.IsKnownLanguage(_settings.TranslateTarget) ? _settings.TranslateTarget : "Español";
        var languages = new[] { native }.Concat(_settings.TranslateLanguages)
            .Where(Actions.IsKnownLanguage).Distinct().ToList();

        var detected = LanguageDetector.Detect(text);
        var start = Actions.TranslateLabelOf(action)                          // idioma elegido en el menú
                    ?? (detected != null && detected != native ? native : null); // automático
        if (start != null && !languages.Contains(start)) languages.Add(start);

        var dict = _settings.Dictionary;
        Task<ProcessResult> Run(string label)
        {
            var a = Actions.TranslateTo(label);
            var rule = Glossary.RuleFor(label, native, _settings.Glossary);
            return chain.RunAsync(new ProcessRequest(text, a, Prompts.Build(a, dict, isHtml, glossaryRule: rule), dict, isHtml));
        }

        using var form = new TranslationForm(text, languages, detected, start, Run);
        form.ShowDialog();
        var resultText = form.ResultText;
        if (resultText != null) AddHistory($"Traducir al {form.CurrentLanguage?.ToLowerInvariant()}", text, resultText);
        await ApplyChoiceAsync(resultText == null ? PreviewChoice.Cancel : form.Choice, resultText ?? "", target);
    }

    /// <summary>
    /// Responder: la selección es el mensaje del cliente. Se traduce a tu idioma, escribes tu respuesta en
    /// español y se redacta en el idioma del cliente. El resultado se copia (no se reemplaza el mensaje).
    /// </summary>
    private async Task ReplyFlowAsync(ProcessorChain chain, string message, IntPtr target, string? appTone)
    {
        if (!chain.CanRun(Actions.Reply))
            throw new UserFacingException("Para Responder hace falta un proveedor de IA (LanguageTool solo corrige). Configúralo en Ajustes.");

        var native = Actions.IsKnownLanguage(_settings.TranslateTarget) ? _settings.TranslateTarget : "Español";
        var detected = LanguageDetector.Detect(message);
        var replyLang = detected != null && detected != native
            ? detected
            : _settings.TranslateLanguages.FirstOrDefault(Actions.IsKnownLanguage) ?? "Inglés";
        var dict = _settings.Dictionary;

        Task<ProcessResult> ToNative(string text)
        {
            var a = Actions.TranslateTo(native);
            var rule = Glossary.RuleFor(native, native, _settings.Glossary);
            return chain.RunAsync(new ProcessRequest(text, a, Prompts.Build(a, dict, false, glossaryRule: rule), dict, false));
        }

        using var form = new ReplyForm(message, detected, replyLang, appTone == "cercano" ? "cercano" : "formal",
            detected == native ? null : () => ToNative(message),
            (notes, lang, tone) => chain.RunAsync(new ProcessRequest(notes, Actions.Reply,
                Prompts.BuildReply(lang, tone, dict, Glossary.RuleFor(lang, native, _settings.Glossary)), dict, false, Context: message)),
            ToNative, _settings.Signature, _settings.AddSignature, _settings.QuickReplies);
        form.ShowDialog();

        if (form.Choice == PreviewChoice.Copy && form.DraftText != null)
        {
            AddHistory($"Responder en {form.DraftLanguage?.ToLowerInvariant()}", message, form.DraftText);
            Clipboard.SetText(form.DraftText, TextDataFormat.UnicodeText);
            Notify("Respuesta copiada: pégala en tu correo con Ctrl+V.", ToolTipIcon.Info);
        }
        await SelectionService.RestoreFocusAsync(target);
    }

    // ───────────────────────── Actualizaciones ─────────────────────────

    // ───────────────────────── Icono de la bandeja y estado ─────────────────────────

    private void ShowBusy(string text)
    {
        _busy ??= new BusyIndicator();
        _busy.ShowNearCursor(text);
        _spinTimer.Start();
    }

    private void HideBusy()
    {
        _busy?.Hide();
        _spinTimer.Stop();
        UpdateTrayIcon();
    }

    /// <summary>Icono rojo durante unos segundos tras un error.</summary>
    private void FlashError()
    {
        _showingError = true;
        _errorTimer.Stop();
        _errorTimer.Start();
        UpdateTrayIcon();
    }

    private void UpdateTrayIcon()
    {
        if (_spinTimer.Enabled) return;
        var state = _showingError ? TrayState.Error : _paused ? TrayState.Paused : TrayState.Normal;
        _tray.Icon = AppIcons.Tray(state);
    }

    private void RefreshMenuIcons()
    {
        foreach (ToolStripItem item in _menu.Items)
            if (item.Tag is string glyph)
            {
                var old = item.Image;
                item.Image = FluentIcons.Render(glyph, Theme.Current.Text, 16);
                old?.Dispose();
            }
    }

    /// <summary>Revisar antes de enviar: puntos a mejorar + correo corregido con los cambios marcados.</summary>
    private async Task ReviewFlowAsync(ProcessorChain chain, string text, IntPtr target)
    {
        if (!chain.CanRun(Actions.Review))
            throw new UserFacingException("Para revisar hace falta un proveedor de IA (LanguageTool solo corrige). Configúralo en Ajustes.");
        var dict = _settings.Dictionary;
        var req = new ProcessRequest(text, Actions.Review, Prompts.BuildReview(dict), dict, false, RawOutput: true);

        ShowBusy("Revisando el correo…");
        var result = await chain.RunAsync(req, accept: JsonReply.IsReview);
        HideBusy();
        JsonReply.TryParse<ReviewResult>(result.Text, out var review);

        using var form = new ReviewForm(text, review!, result.ProviderName);
        form.ShowDialog();
        if (form.Choice != PreviewChoice.Cancel) AddHistory(Actions.Review.Name, text, form.Corrected);
        await ApplyChoiceAsync(form.Choice, form.Corrected, target);
    }

    /// <summary>Corregir y explicar: vista previa con el porqué de cada cambio.</summary>
    private async Task ExplainFlowAsync(ProcessorChain chain, string text, IntPtr target)
    {
        if (!chain.CanRun(Actions.Explain))
            throw new UserFacingException("Para explicar los errores hace falta un proveedor de IA (LanguageTool solo corrige). Configúralo en Ajustes.");
        var dict = _settings.Dictionary;
        var req = new ProcessRequest(text, Actions.Explain, Prompts.BuildExplain(dict), dict, false, RawOutput: true);

        ShowBusy("Corrigiendo y explicando…");
        var result = await chain.RunAsync(req, accept: JsonReply.IsExplain);
        HideBusy();
        JsonReply.TryParse<ExplainResult>(result.Text, out var ex);
        var corrected = TextUtil.PreserveEdges(text, ex!.Corrected);

        if (corrected == text || ex.Changes.Count == 0)
        {
            Notify("No se han encontrado errores. ¡Bien escrito!", ToolTipIcon.Info);
            await SelectionService.RestoreFocusAsync(target);
            return;
        }

        using var form = new PreviewForm(text, corrected, Actions.Explain.Name, result.ProviderName, result.Failures, ex.Changes);
        form.ShowDialog();
        if (form.Choice != PreviewChoice.Cancel) AddHistory(Actions.Explain.Name, text, corrected);
        await ApplyChoiceAsync(form.Choice, corrected, target);
    }

    private void AddHistory(string action, string original, string result)
    {
        if (_settings.HistoryEnabled) HistoryStore.Add(action, original, result);
    }

    private async Task CheckForUpdatesAsync(bool manual)
    {
        if (!manual && !_settings.AutoUpdate) return;
        try
        {
            var latest = await Updater.GetLatestAsync();
            if (latest != null && Updater.IsNewer(latest))
            {
                bool isNew = _pendingUpdate?.Version != latest.Version;
                _pendingUpdate = latest;
                _updateItem.Text = $"Actualizar a v{latest.Version}";
                _updateItem.Visible = true;
                if (manual || isNew)
                    NotifyWithButtons($"Hay una versión nueva: v{latest.Version} (tienes v{Updater.Current}).",
                        ToolTipIcon.Info, ("Actualizar ahora", "update"), ("Más tarde", "later"));
            }
            else if (manual)
            {
                Notify(latest == null ? "Todavía no hay versiones publicadas." : $"Tienes la última versión (v{Updater.Current}).", ToolTipIcon.Info);
            }
        }
        catch (UserFacingException ex)
        {
            if (manual) Notify(ex.Message, ToolTipIcon.Warning);
        }
        finally
        {
            TrimMemory(); // la conexión con GitHub carga código de red que ya no hace falta en reposo
        }
    }

    private async Task InstallUpdateAsync(bool confirm = true)
    {
        var r = _pendingUpdate;
        if (r == null || _working) return;
        if (confirm && MessageBox.Show($"Se descargará CorrectorTexto v{r.Version} desde GitHub y se instalará.\n" +
                            "La aplicación se cerrará un momento y volverá a abrirse. Tus ajustes se conservan.\n\n¿Continuar?",
                "Actualizar CorrectorTexto", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        _working = true;
        try
        {
            Notify($"Descargando v{r.Version}…", ToolTipIcon.Info);
            var file = await Updater.DownloadAsync(r);
            Updater.RunInstaller(file);
            ExitThread(); // el instalador necesita que la app esté cerrada
        }
        catch (UserFacingException ex)
        {
            Notify(ex.Message, ToolTipIcon.Warning);
        }
        catch (Exception ex)
        {
            Program.HandleUnexpected(ex);
        }
        finally
        {
            _working = false;
        }
    }

    /// <summary>Aplica la elección de la vista previa: reemplazar, copiar o nada.</summary>
    private async Task ApplyChoiceAsync(PreviewChoice choice, string resultText, IntPtr target)
    {
        if (choice == PreviewChoice.Cancel)
        {
            await SelectionService.RestoreFocusAsync(target);
            return;
        }
        if (choice == PreviewChoice.Copy)
        {
            Clipboard.SetText(resultText, TextDataFormat.UnicodeText);
            Notify("Resultado copiado al portapapeles.", ToolTipIcon.Info);
            await SelectionService.RestoreFocusAsync(target);
            return;
        }

        await SelectionService.RestoreFocusAsync(target);
        if (Native.GetForegroundWindow() != target)
        {
            // Nunca pegamos en una ventana distinta a la original.
            Clipboard.SetText(resultText, TextDataFormat.UnicodeText);
            Notify("No pude volver a la ventana original. El resultado está copiado: pégalo con Ctrl+V.", ToolTipIcon.Warning);
            return;
        }
        await SelectionService.ReplaceSelectionAsync(resultText);
    }

    // ───────────────────────── Bandeja ─────────────────────────

    /// <summary>Asistente de bienvenida. Los atajos siguen activos para poder practicar en el paso 3.</summary>
    private void OpenWelcome()
    {
        if (Application.OpenForms.OfType<WelcomeForm>().FirstOrDefault() is { } open) { open.Activate(); return; }
        using var f = new WelcomeForm(_settings, () =>
        {
            _settings = SettingsStore.Load();
            if (!_paused) RegisterHotkeys();
        });
        var result = f.ShowDialog();
        _settings = SettingsStore.Load();
        if (!_paused) RegisterHotkeys();
        if (result == DialogResult.OK)
            Notify("Listo. Selecciona texto en cualquier programa y pulsa un atajo; con " + _settings.HotkeyMenu + " ves todas las acciones.", ToolTipIcon.Info);
        else if (!ProviderCatalog.IsConfigured(_settings))
            OpenSettings(); // lo saltó sin configurar: Ajustes como antes
        TrimMemory();
    }

    private void OpenSettings()
    {
        if (Application.OpenForms.OfType<SettingsForm>().FirstOrDefault() is { } open)
        {
            open.Activate();
            return;
        }
        // Liberamos los atajos mientras se editan, para poder pulsarlos en las casillas.
        _hotkeys.UnregisterAll();
        using (var f = new SettingsForm(_settings))
        {
            f.ShowDialog();
        }
        _settings = SettingsStore.Load();
        if (!_paused) RegisterHotkeys();
        TrimMemory();
    }

    private void TogglePause()
    {
        _paused = !_paused;
        _pauseItem.Text = _paused ? "Reanudar" : "Pausar";
        _pauseItem.Tag = _paused ? FluentIcons.Play : FluentIcons.Pause;
        RefreshMenuIcons();
        UpdateTrayIcon();
        if (_paused) _hotkeys.UnregisterAll(); else RegisterHotkeys();
    }

    /// <summary>
    /// Notificación con botones (Windows 10/11). Si no se puede mostrar, aviso clásico: al hacer clic se ejecuta
    /// la acción del primer botón.
    /// </summary>
    private void NotifyWithButtons(string message, ToolTipIcon icon, params (string Label, string Action)[] buttons)
    {
        string title = icon switch
        {
            ToolTipIcon.Error => "CorrectorTexto · Error",
            ToolTipIcon.Warning => "CorrectorTexto · Atención",
            _ => "CorrectorTexto",
        };
        if (Toasts.TryShow(title, message, buttons)) return;
        var first = buttons.FirstOrDefault().Action;
        Notify(message, icon, first == null ? null : () => OnToastAction(first));
    }

    /// <summary>Botón pulsado en una notificación.</summary>
    private async void OnToastAction(string action)
    {
        try
        {
            switch (action)
            {
                case "update":
                    if (_pendingUpdate == null) await CheckForUpdatesAsync(manual: true);
                    await InstallUpdateAsync(confirm: false); // el botón ya es la confirmación
                    break;
                case "settings": OpenSettings(); break;
                case "usage": { using var f = new UsageForm(); f.ShowDialog(); TrimMemory(); break; }
                case "log":
                    if (File.Exists(Program.LogPath))
                        Process.Start(new ProcessStartInfo(Program.LogPath) { UseShellExecute = true });
                    break;
                // "open" (clic en la notificación) y "later": nada.
            }
        }
        catch (Exception ex) { Program.Log(ex); }
    }

    /// <summary>
    /// Aviso de Windows (en Windows 10/11 se muestra como notificación nativa y queda en el centro de
    /// notificaciones). Los informativos llevan el icono de la app; al hacer clic se ejecuta <paramref name="onClick"/>.
    /// </summary>
    private void Notify(string message, ToolTipIcon icon, Action? onClick = null, string? title = null)
    {
        _balloonAction = onClick;
        title ??= icon switch
        {
            ToolTipIcon.Error => "CorrectorTexto · Error",
            ToolTipIcon.Warning => "CorrectorTexto · Atención",
            _ => "CorrectorTexto",
        };
        _tray.ShowBalloonTip(5000, title, message, icon == ToolTipIcon.Info ? ToolTipIcon.None : icon);
    }

    /// <summary>Devuelve a Windows la memoria que no se usa mientras la app está en reposo.</summary>
    private static void TrimMemory()
    {
        GC.Collect();
        GC.WaitForPendingFinalizers();
        Native.EmptyWorkingSet(Process.GetCurrentProcess().Handle);
    }

    private static string Truncate(string s, int max) => s.Length <= max ? s : s[..max];

    protected override void ExitThreadCore()
    {
        _tray.Visible = false;
        _tray.Dispose();
        _hotkeys.Dispose();
        _busy?.Dispose();
        _updateTimer.Dispose();
        _spinTimer.Dispose();
        _errorTimer.Dispose();
        base.ExitThreadCore();
    }
}
