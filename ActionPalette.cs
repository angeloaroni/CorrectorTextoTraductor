using System.Drawing.Drawing2D;
using System.Globalization;
using System.Text;

namespace CorrectorTexto;

/// <summary>Una fila de la paleta: una acción o un título de grupo.</summary>
internal sealed record PaletteItem(string Title, string Glyph, string? Shortcut, TextAction? Action, string Key, bool IsHeader = false);

/// <summary>
/// Paleta de comandos (Ctrl+Alt+Q): tarjeta flotante con buscador, iconos Fluent, atajos y acciones recientes.
/// Teclado: escribir para filtrar, ↑/↓ para moverse, Enter para elegir, Esc para cerrar.
/// Todos los tamaños se escriben a 100 % y se escalan con la pantalla (125 %, 150 %…).
/// </summary>
internal sealed class ActionPalette : Form
{
    // Medidas a 100 % de escala.
    private const int PaletteWidth = 400, SearchHeight = 44, FooterHeight = 26, MaxListHeight = 340;

    private readonly TextBox _search;
    private readonly PaletteList _list;
    private readonly Label _count;
    private readonly Label _icon;
    private readonly Label _footer;
    private readonly Panel _searchRow;
    private readonly Panel _separator;
    private readonly List<PaletteItem> _all;
    private readonly List<PaletteItem> _recent;

    public TextAction? Chosen { get; private set; }

    public ActionPalette(AppSettings settings, int chars)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        KeyPreview = true;
        AutoScaleMode = AutoScaleMode.None;
        Font = Theme.UiFont(9.5f);

        _all = BuildItems(settings);
        _recent = settings.RecentActions
            .Select(k => _all.FirstOrDefault(i => i.Key == k))
            .Where(i => i != null).Select(i => i!).Take(3).ToList();

        var p = Theme.Current;
        BackColor = p.Border; // 1 px de borde alrededor del contenido

        _searchRow = new Panel { BackColor = p.Surface };
        _icon = new Label
        {
            Text = FluentIcons.Search, Font = FluentIcons.Font(10f), AutoSize = false,
            TextAlign = ContentAlignment.MiddleCenter, ForeColor = p.SubtleText, BackColor = p.Surface,
        };
        _count = new Label
        {
            Text = $"{chars:N0} caracteres", AutoSize = false, Font = Theme.UiFont(8f),
            TextAlign = ContentAlignment.MiddleRight, ForeColor = p.SubtleText, BackColor = p.Surface,
        };
        _search = new TextBox
        {
            BorderStyle = BorderStyle.None, Font = Theme.UiFont(10.5f),
            BackColor = p.Surface, ForeColor = p.Text, PlaceholderText = "Buscar una acción…",
        };
        _searchRow.Controls.AddRange([_icon, _search, _count]);

        _separator = new Panel { BackColor = p.Border };
        _list = new PaletteList { BackColor = p.Surface };
        _list.ItemChosen += Choose;

        _footer = new Label
        {
            Text = "↑↓ moverse    Enter elegir    Esc cerrar", TextAlign = ContentAlignment.MiddleCenter,
            Font = Theme.UiFont(8f), ForeColor = p.SubtleText, BackColor = p.Window,
        };

        Controls.AddRange([_searchRow, _separator, _list, _footer]);

        _search.TextChanged += (_, _) => Filter();
        Deactivate += (_, _) => { if (!IsDisposed && Visible) Close(); }; // clic fuera = cerrar
        Filter();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyWindowChrome(Handle); // esquinas redondeadas y sombra (Windows 11)
        LayoutPalette();
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        base.OnDpiChanged(e);
        LayoutPalette();
    }

    /// <summary>Coloca y dimensiona todo según la escala de la pantalla.</summary>
    private void LayoutPalette()
    {
        int b = 1, w = Dpi.S(this, PaletteWidth);
        int sh = Dpi.S(this, SearchHeight), fh = Dpi.S(this, FooterHeight);
        int listH = Math.Min(Dpi.S(this, MaxListHeight), _list.ContentHeight + Dpi.S(this, 8));
        Size = new Size(w, b + sh + 1 + listH + fh + b);

        _searchRow.Bounds = new Rectangle(b, b, w - 2 * b, sh);
        int pad = Dpi.S(this, 12), icon = Dpi.S(this, 22);
        _icon.Bounds = new Rectangle(pad, (sh - icon) / 2, icon, icon);
        int countW = Dpi.S(this, 92);
        _count.Bounds = new Rectangle(_searchRow.Width - pad - countW, 0, countW, sh);
        int textH = _search.PreferredHeight;
        _search.Bounds = new Rectangle(pad + icon + Dpi.S(this, 6), (sh - textH) / 2, _count.Left - (pad + icon + Dpi.S(this, 12)), textH);

        _separator.Bounds = new Rectangle(b, b + sh, w - 2 * b, 1);
        _list.Bounds = new Rectangle(b, b + sh + 1, w - 2 * b, listH);
        _footer.Bounds = new Rectangle(b, _list.Bottom, w - 2 * b, fh);
    }

    // ───────────────────────── Datos ─────────────────────────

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
        items.Add(new(Actions.Review.Name, "\uE8FB", Hk(s.HotkeyReview), Actions.Review, Actions.Review.Id));
        items.Add(new(Actions.Explain.Name, "\uE82F", Hk(s.HotkeyExplain), Actions.Explain, Actions.Explain.Id));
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
                list.Add(Header("Recientes"));
                list.AddRange(_recent);
                list.Add(Header("Todas las acciones"));
            }
            list.AddRange(_all);
        }
        else
        {
            list.AddRange(Match(_all, q));
        }
        _list.SetItems(list);
        if (IsHandleCreated) LayoutPalette();
    }

    private static PaletteItem Header(string title) => new(title, "", null, null, "", IsHeader: true);

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Down: _list.MoveSelection(+1); return true;
            case Keys.Up: _list.MoveSelection(-1); return true;
            case Keys.PageDown: _list.MoveSelection(+6); return true;
            case Keys.PageUp: _list.MoveSelection(-6); return true;
            case Keys.Enter:
                if (_list.Selected is { } item) Choose(item);
                return true;
            case Keys.Escape: Close(); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void Choose(PaletteItem item)
    {
        Chosen = item.Action;
        Close();
    }

    // ───────────────────────── Mostrar ─────────────────────────

    /// <summary>Muestra la paleta junto al cursor y devuelve la acción elegida (o null).</summary>
    public static async Task<TextAction?> ShowAsync(AppSettings settings, int chars, Action<ActionPalette>? onShown = null)
    {
        var tcs = new TaskCompletionSource<TextAction?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var form = new ActionPalette(settings, chars);
        form.FormClosed += (_, _) => tcs.TrySetResult(form.Chosen);

        // Se crea la ventana (para conocer la escala de esa pantalla) y se coloca junto al cursor.
        var cur = Cursor.Position;
        form.Location = cur;
        form.CreateControl();
        _ = form.Handle;
        var wa = Screen.FromPoint(cur).WorkingArea;
        int margin = Dpi.S(form, 8);
        form.Location = new Point(
            Math.Clamp(cur.X - form.Width / 2, wa.Left + margin, wa.Right - form.Width - margin),
            cur.Y + Dpi.S(form, 18) + form.Height <= wa.Bottom ? cur.Y + Dpi.S(form, 18) : Math.Max(wa.Top + margin, cur.Y - form.Height - Dpi.S(form, 10)));
        form.Show();
        Native.SetForegroundWindow(form.Handle);
        form.Activate();
        form._search.Focus();
        onShown?.Invoke(form);

        var chosen = await tcs.Task;
        SynchronizationContext.Current?.Post(_ => form.Dispose(), null); // fuera de sus propios eventos
        if (chosen != null) Remember(settings, chosen);
        return chosen;
    }

    /// <summary>Guarda la acción al principio de "recientes" (máximo 3).</summary>
    private static void Remember(AppSettings s, TextAction a)
    {
        var key = KeyFor(a, s);
        s.RecentActions.Remove(key);
        s.RecentActions.Insert(0, key);
        if (s.RecentActions.Count > 3) s.RecentActions.RemoveRange(3, s.RecentActions.Count - 3);
        try { SettingsStore.Save(s); } catch { /* no es importante */ }
    }
}

/// <summary>
/// Lista de la paleta dibujada a mano: filas compactas, desplazamiento suave con la rueda y una barra de
/// desplazamiento fina superpuesta (solo visible al pasar el ratón o al desplazarse).
/// </summary>
internal sealed class PaletteList : Control
{
    private const float RowHeight = 34, HeaderHeight = 26; // a 100 %
    private List<PaletteItem> _items = new();
    private int _selected = -1;
    private int _hover = -1;
    private float _scroll;        // desplazamiento actual (px)
    private float _scrollTarget;  // hacia dónde se anima
    private bool _showBar;
    private readonly System.Windows.Forms.Timer _anim = new() { Interval = 15 };
    private readonly System.Windows.Forms.Timer _hideBar = new() { Interval = 900 };

    public event Action<PaletteItem>? ItemChosen;

    public PaletteItem? Selected => _selected >= 0 && _selected < _items.Count && !_items[_selected].IsHeader ? _items[_selected] : null;
    public IReadOnlyList<PaletteItem> Items => _items;

    public PaletteList()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                 ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        SetStyle(ControlStyles.Selectable, false); // el foco se queda en el buscador
        _anim.Tick += (_, _) =>
        {
            float diff = _scrollTarget - _scroll;
            if (Math.Abs(diff) < 0.5f) { _scroll = _scrollTarget; _anim.Stop(); }
            else _scroll += diff * 0.35f;
            Invalidate();
        };
        _hideBar.Tick += (_, _) => { _hideBar.Stop(); if (!ClientRectangle.Contains(PointToClient(Cursor.Position))) { _showBar = false; Invalidate(); } };
    }

    private float H(PaletteItem i) => Dpi.F(this, i.IsHeader ? HeaderHeight : RowHeight);
    public int ContentHeight => (int)Math.Ceiling(_items.Sum(H));
    private float MaxScroll => Math.Max(0, ContentHeight - Height + Dpi.F(this, 8));

    public void SetItems(List<PaletteItem> items)
    {
        _items = items;
        _scroll = _scrollTarget = 0;
        _hover = -1;
        _selected = _items.FindIndex(i => !i.IsHeader);
        Invalidate();
    }

    public void MoveSelection(int delta)
    {
        if (_items.Count == 0 || _items.All(i => i.IsHeader)) return;
        int i = _selected < 0 ? 0 : _selected;
        int step = Math.Sign(delta), count = Math.Abs(delta);
        while (count > 0)
        {
            int next = i + step;
            while (next >= 0 && next < _items.Count && _items[next].IsHeader) next += step;
            if (next < 0 || next >= _items.Count) break; // sin dar la vuelta: más natural en listas largas
            i = next;
            count--;
        }
        _selected = i;
        EnsureVisible(i);
        Invalidate();
    }

    private float RowTop(int index) => Dpi.F(this, 4) + _items.Take(index).Sum(H);

    private void EnsureVisible(int index)
    {
        float top = RowTop(index), bottom = top + H(_items[index]);
        // Si es la primera fila de un grupo, que se vea también su título.
        if (index > 0 && _items[index - 1].IsHeader) top -= H(_items[index - 1]);
        if (top < _scrollTarget) ScrollTo(top - Dpi.F(this, 4));
        else if (bottom > _scrollTarget + Height) ScrollTo(bottom - Height + Dpi.F(this, 4));
    }

    private void ScrollTo(float y)
    {
        _scrollTarget = Math.Clamp(y, 0, MaxScroll);
        _anim.Start();
        if (MaxScroll > 0) { _showBar = true; _hideBar.Stop(); _hideBar.Start(); }
    }

    private int IndexAt(Point p)
    {
        float y = p.Y + _scroll - Dpi.F(this, 4);
        for (int i = 0; i < _items.Count; i++)
        {
            float h = H(_items[i]);
            if (y >= 0 && y < h) return _items[i].IsHeader ? -1 : i;
            y -= h;
        }
        return -1;
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        ScrollTo(_scrollTarget - e.Delta / 120f * Dpi.F(this, RowHeight) * 2);
        base.OnMouseWheel(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        int i = IndexAt(e.Location);
        if (i != _hover) { _hover = i; if (i >= 0) _selected = i; Invalidate(); }
        if (MaxScroll > 0 && !_showBar) { _showBar = true; Invalidate(); }
        base.OnMouseMove(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hover = -1;
        _hideBar.Stop(); _hideBar.Start();
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        int i = IndexAt(e.Location);
        if (i >= 0) ItemChosen?.Invoke(_items[i]);
        base.OnMouseClick(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var p = Theme.Current;
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
        using (var bg = new SolidBrush(p.Surface)) g.FillRectangle(bg, ClientRectangle);

        using var titleFont = Theme.UiFont(9.5f);
        using var headerFont = Theme.UiFont(7.5f, FontStyle.Bold);
        using var chipFont = Theme.UiFont(7.5f);
        using var iconFont = FluentIcons.Font(10f);
        using var text = new SolidBrush(p.Text);
        using var subtle = new SolidBrush(p.SubtleText);
        using var accent = new SolidBrush(p.Accent);
        var center = new StringFormat { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap };

        if (_items.Count == 0)
        {
            g.DrawString("No hay acciones con ese nombre", titleFont, subtle,
                new RectangleF(Dpi.F(this, 16), 0, Width, Dpi.F(this, RowHeight) + Dpi.F(this, 8)), center);
            return;
        }

        float y = Dpi.F(this, 4) - _scroll;
        float mx = Dpi.F(this, 6), pad = Dpi.F(this, 12);
        for (int i = 0; i < _items.Count; i++)
        {
            var it = _items[i];
            float h = H(it);
            if (y + h < 0) { y += h; continue; }
            if (y > Height) break;

            if (it.IsHeader)
            {
                g.DrawString(it.Title.ToUpperInvariant(), headerFont, subtle,
                    new RectangleF(mx + pad, y + Dpi.F(this, 4), Width, h - Dpi.F(this, 4)), center);
                y += h;
                continue;
            }

            var r = new RectangleF(mx, y + Dpi.F(this, 1.5f), Width - 2 * mx, h - Dpi.F(this, 3));
            bool sel = i == _selected;
            if (sel)
            {
                using var selBrush = new SolidBrush(p.SurfaceAlt);
                using var path = Rounded(r, Dpi.F(this, 5));
                g.FillPath(selBrush, path);
                using var bar = Rounded(new RectangleF(r.X, r.Y + r.Height * 0.28f, Dpi.F(this, 3), r.Height * 0.44f), Dpi.F(this, 1.5f));
                g.FillPath(accent, bar);
            }

            // Icono
            var iconRect = new RectangleF(r.X + pad - Dpi.F(this, 2), r.Y, Dpi.F(this, 22), r.Height);
            g.DrawString(it.Glyph, iconFont, sel ? accent : text, iconRect,
                new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });

            // Atajo (etiqueta a la derecha)
            float chipW = 0;
            if (it.Shortcut != null)
            {
                var sz = g.MeasureString(it.Shortcut, chipFont);
                chipW = sz.Width + Dpi.F(this, 10);
                var chip = new RectangleF(r.Right - pad - chipW, r.Y + (r.Height - Dpi.F(this, 18)) / 2, chipW, Dpi.F(this, 18));
                using var chipBg = new SolidBrush(sel ? p.Surface : p.SurfaceAlt);
                using var chipPath = Rounded(chip, Dpi.F(this, 4));
                g.FillPath(chipBg, chipPath);
                g.DrawString(it.Shortcut, chipFont, subtle, chip,
                    new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center });
            }

            // Título (se recorta con "…" si no cabe, nunca se monta sobre el atajo)
            float tx = iconRect.Right + Dpi.F(this, 8);
            var titleRect = new RectangleF(tx, r.Y, r.Right - pad - chipW - Dpi.F(this, 8) - tx, r.Height);
            g.DrawString(it.Title, titleFont, text, titleRect, center);
            y += h;
        }

        // Barra de desplazamiento fina y superpuesta
        if (MaxScroll > 0 && _showBar)
        {
            float trackH = Height - Dpi.F(this, 8);
            float thumbH = Math.Max(Dpi.F(this, 28), trackH * Height / (ContentHeight + Dpi.F(this, 8)));
            float thumbY = Dpi.F(this, 4) + (trackH - thumbH) * (_scroll / MaxScroll);
            var thumb = new RectangleF(Width - Dpi.F(this, 7), thumbY, Dpi.F(this, 4), thumbH);
            using var tb = new SolidBrush(Color.FromArgb(140, p.SubtleText));
            using var tp = Rounded(thumb, Dpi.F(this, 2));
            g.FillPath(tb, tp);
        }
    }

    private static GraphicsPath Rounded(RectangleF r, float radius)
    {
        var path = new GraphicsPath();
        float d = radius * 2;
        if (r.Width < d || r.Height < d) { path.AddRectangle(r); return path; }
        path.AddArc(r.X, r.Y, d, d, 180, 90);
        path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { _anim.Dispose(); _hideBar.Dispose(); }
        base.Dispose(disposing);
    }
}
