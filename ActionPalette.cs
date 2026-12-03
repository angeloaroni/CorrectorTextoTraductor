using System.Globalization;
using System.Text;

namespace CorrectorTexto;

/// <summary>Una fila de la paleta: una acción o un título de grupo.</summary>
internal sealed record PaletteItem(string Title, string Glyph, string? Shortcut, TextAction? Action, string Key, bool IsHeader = false);

/// <summary>
/// Paleta de comandos (Ctrl+Alt+Q): tarjeta flotante con buscador, iconos Fluent, atajos y acciones recientes.
/// Teclado: escribir para filtrar, ↑/↓ para moverse, Enter para elegir, Esc para cerrar.
/// </summary>
internal sealed class ActionPalette : ThemedForm
{
    private const int RowHeight = 36, HeaderHeight = 26, MaxVisibleHeight = 430, PaletteWidth = 470;

    private readonly TextBox _search;
    private readonly ListBox _list;
    private readonly List<PaletteItem> _all;
    private readonly List<PaletteItem> _recent;
    private List<PaletteItem> _visible = new();

    public TextAction? Chosen { get; private set; }

    public ActionPalette(AppSettings settings, int chars)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        KeyPreview = true;
        Padding = new Padding(1); // borde de 1 px
        Width = PaletteWidth;

        _all = BuildItems(settings);
        _recent = settings.RecentActions
            .Select(k => _all.FirstOrDefault(i => i.Key == k))
            .Where(i => i != null).Select(i => i!).Take(3).ToList();

        var p = Theme.Current;
        var searchRow = new Panel { Dock = DockStyle.Top, Height = 48, Padding = new Padding(14, 12, 14, 8), Tag = "keep-colors", BackColor = p.Surface };
        var icon = new Label
        {
            Text = FluentIcons.Search, Font = FluentIcons.Font(12f), AutoSize = false, Size = new Size(26, 26),
            Dock = DockStyle.Left, TextAlign = ContentAlignment.MiddleLeft, Tag = "keep-colors", ForeColor = p.SubtleText, BackColor = p.Surface,
        };
        var count = new Label
        {
            Text = $"{chars:N0} caracteres", AutoSize = true, Dock = DockStyle.Right, Font = Theme.UiFont(8.5f),
            Padding = new Padding(0, 5, 0, 0), Tag = "keep-colors", ForeColor = p.SubtleText, BackColor = p.Surface,
        };
        _search = new TextBox
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, Font = Theme.UiFont(12f), Tag = "keep-colors",
            BackColor = p.Surface, ForeColor = p.Text, PlaceholderText = "Escribe para buscar una acción…",
        };
        searchRow.Controls.Add(_search);
        searchRow.Controls.Add(icon);
        searchRow.Controls.Add(count);

        var separator = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = p.Border, Tag = "keep-colors" };

        _list = new ListBox
        {
            Dock = DockStyle.Fill, BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawVariable,
            IntegralHeight = false, Tag = "keep-colors", BackColor = p.Surface,
        };
        _list.MeasureItem += (_, e) => e.ItemHeight = e.Index >= 0 && e.Index < _visible.Count && _visible[e.Index].IsHeader ? HeaderHeight : RowHeight;
        _list.DrawItem += DrawItem;
        _list.MouseClick += (_, e) =>
        {
            int i = _list.IndexFromPoint(e.Location);
            if (i >= 0 && i < _visible.Count && !_visible[i].IsHeader) Choose(_visible[i]);
        };
        _list.MouseMove += (_, e) =>
        {
            int i = _list.IndexFromPoint(e.Location);
            if (i >= 0 && i < _visible.Count && !_visible[i].IsHeader && _list.SelectedIndex != i) _list.SelectedIndex = i;
        };

        var footer = new Label
        {
            Dock = DockStyle.Bottom, Height = 28, Text = "↑↓ moverse   ·   Enter elegir   ·   Esc cerrar",
            TextAlign = ContentAlignment.MiddleCenter, Font = Theme.UiFont(8.5f), Tag = "keep-colors",
            ForeColor = p.SubtleText, BackColor = p.Window,
        };

        BackColor = p.Border; // el Padding de 1 px queda como borde
        var body = new Panel { Dock = DockStyle.Fill, Tag = "keep-colors", BackColor = p.Surface };
        body.Controls.Add(_list);
        body.Controls.Add(separator);
        body.Controls.Add(searchRow);
        body.Controls.Add(footer);
        Controls.Add(body);

        _search.TextChanged += (_, _) => Filter();
        Deactivate += (_, _) => { if (!IsDisposed && Visible) Close(); }; // clic fuera = cerrar
        Filter();
    }

    /// <summary>Todas las acciones disponibles, en el orden del menú.</summary>
    public static List<PaletteItem> BuildItems(AppSettings s)
    {
        string? Hk(string h) => string.IsNullOrWhiteSpace(h) ? null : h;
        var items = new List<PaletteItem>();
        foreach (var a in Actions.MenuMain)
        {
            string? sc = a == Actions.Correct ? Hk(s.HotkeyCorrect) : a == Actions.Improve ? Hk(s.HotkeyImprove)
                : a == Actions.Formal ? Hk(s.HotkeyFormal) : null;
            items.Add(new(a.Name, FluentIcons.ForAction(a), sc, a, a.Id));
        }
        items.Add(new("Responder al cliente", FluentIcons.Reply, Hk(s.HotkeyReply), Actions.Reply, Actions.Reply.Id));
        items.Add(new("Traducir (automático)", FluentIcons.Globe, Hk(s.HotkeyTranslate), Actions.SmartTranslate, Actions.SmartTranslate.Id));
        foreach (var (label, lang) in Actions.TranslateTargets)
        {
            var a = Actions.Translate(label, lang);
            items.Add(new(a.Name, FluentIcons.Globe, null, a, a.Id));
        }
        for (int i = 0; i < s.CustomActions.Count; i++)
        {
            var ca = s.CustomActions[i];
            if (!string.IsNullOrWhiteSpace(ca.Name))
                items.Add(new(ca.Name, FluentIcons.Star, Hk(ca.Hotkey), ca.ToAction(i), "custom:" + ca.Name));
        }
        return items;
    }

    /// <summary>Clave estable para recordar una acción en "recientes".</summary>
    public static string KeyFor(TextAction a, AppSettings s) =>
        a.Id.StartsWith("custom") && int.TryParse(a.Id["custom".Length..], out int i) && i < s.CustomActions.Count
            ? "custom:" + s.CustomActions[i].Name
            : a.Id;

    /// <summary>Texto sin tildes y en minúsculas, para buscar ("ingles" encuentra "Inglés").</summary>
    public static string Normalize(string s)
    {
        var sb = new StringBuilder();
        foreach (var c in s.ToLowerInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sb.Append(c);
        return sb.ToString();
    }

    /// <summary>Acciones que coinciden con la búsqueda (todas las palabras deben aparecer).</summary>
    public static List<PaletteItem> Match(IEnumerable<PaletteItem> items, string query)
    {
        var words = Normalize(query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return items.Where(i => words.All(w => Normalize(i.Title).Contains(w))).ToList();
    }

    private void Filter()
    {
        var q = _search.Text.Trim();
        var list = new List<PaletteItem>();
        if (q.Length == 0)
        {
            if (_recent.Count > 0)
            {
                list.Add(Header("Usadas recientemente"));
                list.AddRange(_recent);
                list.Add(Header("Todas las acciones"));
            }
            list.AddRange(_all);
        }
        else
        {
            list.AddRange(Match(_all, q));
        }
        _visible = list;

        _list.BeginUpdate();
        _list.Items.Clear();
        foreach (var i in _visible) _list.Items.Add(i.Title);
        _list.EndUpdate();
        SelectFirst();
        ResizeToContent();
    }

    private static PaletteItem Header(string title) => new(title, "", null, null, "", IsHeader: true);

    private void SelectFirst()
    {
        int i = _visible.FindIndex(v => !v.IsHeader);
        _list.SelectedIndex = i;
        _list.Invalidate();
    }

    private void ResizeToContent()
    {
        int content = _visible.Sum(v => v.IsHeader ? HeaderHeight : RowHeight);
        if (_visible.Count == 0) content = RowHeight;
        int listHeight = Math.Min(MaxVisibleHeight, content + 6);
        Height = 2 + 48 + 1 + listHeight + 28;
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Down: MoveSelection(+1); return true;
            case Keys.Up: MoveSelection(-1); return true;
            case Keys.Enter:
                if (_list.SelectedIndex >= 0 && _list.SelectedIndex < _visible.Count && !_visible[_list.SelectedIndex].IsHeader)
                    Choose(_visible[_list.SelectedIndex]);
                return true;
            case Keys.Escape: Close(); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void MoveSelection(int delta)
    {
        if (_visible.Count == 0) return;
        int i = _list.SelectedIndex;
        do { i = (i + delta + _visible.Count) % _visible.Count; } while (_visible[i].IsHeader && i != _list.SelectedIndex);
        _list.SelectedIndex = i;
    }

    private void Choose(PaletteItem item)
    {
        Chosen = item.Action;
        Close();
    }

    private void DrawItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _visible.Count) return;
        var item = _visible[e.Index];
        var p = Theme.Current;
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var bg = new SolidBrush(p.Surface)) g.FillRectangle(bg, e.Bounds);

        if (item.IsHeader)
        {
            using var hf = Theme.UiFont(8.5f, FontStyle.Bold);
            using var hb = new SolidBrush(p.SubtleText);
            g.DrawString(item.Title.ToUpperInvariant(), hf, hb, e.Bounds.X + 16, e.Bounds.Y + 8);
            return;
        }

        bool selected = (e.State & DrawItemState.Selected) != 0;
        var r = new Rectangle(e.Bounds.X + 6, e.Bounds.Y + 2, e.Bounds.Width - 12, e.Bounds.Height - 4);
        if (selected)
        {
            using var sel = new SolidBrush(p.SurfaceAlt);
            using var path = Rounded(r, 6);
            g.FillPath(sel, path);
            using var accent = new SolidBrush(p.Accent);
            using var bar = Rounded(new Rectangle(r.X, r.Y + 8, 3, r.Height - 16), 1);
            g.FillPath(accent, bar);
        }

        using var iconFont = FluentIcons.Font(12f);
        using var iconBrush = new SolidBrush(selected ? p.Accent : p.Text);
        g.DrawString(item.Glyph, iconFont, iconBrush, r.X + 12, r.Y + 7);

        using var textFont = Theme.UiFont(10.5f);
        using var textBrush = new SolidBrush(p.Text);
        g.DrawString(item.Title, textFont, textBrush, r.X + 44, r.Y + 6);

        if (item.Shortcut != null)
        {
            using var scFont = Theme.UiFont(8.5f);
            var size = g.MeasureString(item.Shortcut, scFont);
            var chip = new RectangleF(r.Right - size.Width - 18, r.Y + 7, size.Width + 10, r.Height - 14);
            using var chipBg = new SolidBrush(selected ? p.Surface : p.SurfaceAlt);
            using var chipPath = Rounded(Rectangle.Round(chip), 4);
            g.FillPath(chipBg, chipPath);
            using var scBrush = new SolidBrush(p.SubtleText);
            g.DrawString(item.Shortcut, scFont, scBrush, chip.X + 5, chip.Y + (chip.Height - size.Height) / 2);
        }
    }

    private static System.Drawing.Drawing2D.GraphicsPath Rounded(Rectangle r, int radius)
    {
        var path = new System.Drawing.Drawing2D.GraphicsPath();
        int d = radius * 2;
        if (r.Width < d || r.Height < d) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    /// <summary>Muestra la paleta junto al cursor y devuelve la acción elegida (o null).</summary>
    public static async Task<TextAction?> ShowAsync(AppSettings settings, int chars, Action<ActionPalette>? onShown = null)
    {
        var tcs = new TaskCompletionSource<TextAction?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var form = new ActionPalette(settings, chars);
        form.FormClosed += (_, _) => tcs.TrySetResult(form.Chosen);

        var cur = Cursor.Position;
        var wa = Screen.FromPoint(cur).WorkingArea;
        form.Location = new Point(
            Math.Clamp(cur.X - form.Width / 2, wa.Left + 8, wa.Right - form.Width - 8),
            Math.Clamp(cur.Y + 16, wa.Top + 8, wa.Bottom - MaxVisibleHeight - 120));
        form.Show();
        Native.SetForegroundWindow(form.Handle);
        form.Activate();
        form._search.Focus();
        onShown?.Invoke(form);

        var chosen = await tcs.Task;
        // Se libera en el siguiente ciclo, fuera de sus propios eventos.
        SynchronizationContext.Current?.Post(_ => form.Dispose(), null);
        if (chosen != null) Remember(settings, chosen);
        return chosen;
    }

    /// <summary>Guarda la acción al principio de "usadas recientemente" (máximo 3).</summary>
    private static void Remember(AppSettings s, TextAction a)
    {
        var key = KeyFor(a, s);
        s.RecentActions.Remove(key);
        s.RecentActions.Insert(0, key);
        if (s.RecentActions.Count > 3) s.RecentActions.RemoveRange(3, s.RecentActions.Count - 3);
        try { SettingsStore.Save(s); } catch { /* no es importante */ }
    }
}
