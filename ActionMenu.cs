namespace CorrectorTexto;

/// <summary>Menú de acciones que aparece junto al cursor.</summary>
internal static class ActionMenu
{
    /// <summary>Muestra el menú de acciones junto al cursor y devuelve la elegida (o null).</summary>
    public static async Task<TextAction?> ShowAsync(AppSettings settings, int chars, Action<ContextMenuStrip>? onShown = null)
    {
        // Importante: el resultado se entrega DESPUÉS de que Windows termine de cerrar el menú.
        // Si se entregara dentro del propio clic, el código que sigue liberaría el menú mientras
        // aún se está cerrando (ObjectDisposedException).
        var tcs = new TaskCompletionSource<TextAction?>(TaskCreationOptions.RunContinuationsAsynchronously);
        TextAction? chosen = null;
        var host = new MenuHost();
        var menu = new ContextMenuStrip { ShowImageMargin = false, Font = new Font("Segoe UI", 10f) };

        ToolStripMenuItem Item(TextAction a, string? shortcut = null)
        {
            var it = new ToolStripMenuItem("&" + a.Name.Replace("&", "&&")) { ShortcutKeyDisplayString = shortcut };
            it.Click += (_, _) => chosen = a; // solo se anota; se entrega al cerrarse el menú
            return it;
        }

        menu.Items.Add(new ToolStripLabel($"CorrectorTexto · {chars:N0} caracteres") { ForeColor = Color.Gray });
        menu.Items.Add(new ToolStripSeparator());
        foreach (var a in Actions.MenuMain)
        {
            string? sc = a == Actions.Correct ? settings.HotkeyCorrect
                : a == Actions.Improve ? settings.HotkeyImprove
                : a == Actions.Formal ? settings.HotkeyFormal : null;
            menu.Items.Add(Item(a, sc));
        }

        var translate = new ToolStripMenuItem("&Traducir");
        var auto = Item(Actions.SmartTranslate, string.IsNullOrWhiteSpace(settings.HotkeyTranslate) ? null : settings.HotkeyTranslate);
        auto.Text = "&Automático (a tu idioma o elegir)";
        translate.DropDownItems.Add(auto);
        translate.DropDownItems.Add(new ToolStripSeparator());
        foreach (var (label, lang) in Actions.TranslateTargets)
            translate.DropDownItems.Add(Item(Actions.Translate(label, lang)));
        menu.Items.Add(translate);
        menu.Items.Add(Item(Actions.Reply, string.IsNullOrWhiteSpace(settings.HotkeyReply) ? null : settings.HotkeyReply));

        if (settings.CustomActions.Count > 0)
        {
            menu.Items.Add(new ToolStripSeparator());
            for (int i = 0; i < settings.CustomActions.Count; i++)
            {
                var ca = settings.CustomActions[i];
                if (!string.IsNullOrWhiteSpace(ca.Name))
                    menu.Items.Add(Item(ca.ToAction(i), string.IsNullOrWhiteSpace(ca.Hotkey) ? null : ca.Hotkey));
            }
        }

        // El Click de la opción llega antes que Closed; aun así esperamos a que el cierre termine del todo.
        menu.Closed += (_, _) => host.BeginInvoke(() => tcs.TrySetResult(chosen));

        // Un menú solo se cierra bien al hacer clic fuera si nuestra app tiene el foco.
        host.Show();
        Native.SetForegroundWindow(host.Handle);
        menu.Show(Cursor.Position);
        menu.Focus();
        onShown?.Invoke(menu);

        try
        {
            return await tcs.Task;
        }
        finally
        {
            host.Hide();
            // Liberamos el menú y la ventana auxiliar en el siguiente ciclo, ya fuera de cualquier evento suyo.
            host.BeginInvoke(() => { menu.Dispose(); host.Dispose(); });
        }
    }

    /// <summary>Ventana invisible que recibe el foco mientras se muestra el menú.</summary>
    private sealed class MenuHost : Form
    {
        public MenuHost()
        {
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Size = new Size(1, 1);
            Location = new Point(Cursor.Position.X, Cursor.Position.Y);
            Opacity = 0;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= Native.WS_EX_TOOLWINDOW;
                return cp;
            }
        }
    }
}
