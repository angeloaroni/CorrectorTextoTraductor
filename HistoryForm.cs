namespace CorrectorTexto;

/// <summary>Ventana "Historial": últimas correcciones, traducciones y respuestas, con su original.</summary>
internal sealed class HistoryForm : Form
{
    private readonly ListView _list;
    private readonly RichTextBox _original;
    private readonly RichTextBox _result;
    private List<HistoryEntry> _entries;

    public HistoryForm()
    {
        Text = "CorrectorTexto — Historial";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        Font = new Font("Segoe UI", 9.5f);
        Size = new Size(860, 600);
        MinimumSize = new Size(600, 400);
        KeyPreview = true;

        _list = new ListView
        {
            Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, HideSelection = false,
            MultiSelect = false, HeaderStyle = ColumnHeaderStyle.Nonclickable,
        };
        _list.Columns.Add("Fecha", 120);
        _list.Columns.Add("Acción", 170);
        _list.Columns.Add("Resultado", 520);
        _list.SelectedIndexChanged += (_, _) => ShowSelected();

        _original = Box();
        _result = Box();
        var details = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2 };
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        details.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        details.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        details.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        details.Controls.Add(Header("Original"), 0, 0);
        details.Controls.Add(Header("Resultado"), 1, 0);
        details.Controls.Add(_original, 0, 1);
        details.Controls.Add(_result, 1, 1);

        var split = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, SplitterDistance = 230 };
        split.Panel1.Controls.Add(_list);
        split.Panel2.Controls.Add(details);

        var copyResult = new Button { Text = "Copiar resultado", AutoSize = true };
        copyResult.Click += (_, _) => Copy(_result.Text);
        var copyOriginal = new Button { Text = "Copiar original", AutoSize = true };
        copyOriginal.Click += (_, _) => Copy(_original.Text);
        var clear = new Button { Text = "Borrar historial", AutoSize = true };
        clear.Click += (_, _) =>
        {
            if (MessageBox.Show("¿Borrar todo el historial de este PC? No se puede deshacer.", "Historial",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            HistoryStore.Clear();
            Reload();
        };
        var close = new Button { Text = "Cerrar", AutoSize = true, DialogResult = DialogResult.Cancel };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(6) };
        bottom.Controls.AddRange([close, clear, copyOriginal, copyResult]);

        Controls.Add(split);
        Controls.Add(bottom);
        CancelButton = close;

        _entries = new();
        Reload();
    }

    private static Label Header(string t) => new() { Text = t, AutoSize = true, Font = new Font("Segoe UI", 9.5f, FontStyle.Bold), Margin = new Padding(3, 6, 3, 3) };

    private static RichTextBox Box() => new()
    {
        Dock = DockStyle.Fill, ReadOnly = true, BackColor = SystemColors.Window, Font = new Font("Segoe UI", 10.5f), DetectUrls = false,
    };

    private void Reload()
    {
        _entries = HistoryStore.Load();
        _list.Items.Clear();
        foreach (var e in _entries)
            _list.Items.Add(new ListViewItem([e.Time.ToString("dd/MM HH:mm"), e.Action, OneLine(e.Result)]));
        if (_list.Items.Count > 0) _list.Items[0].Selected = true;
        else
        {
            _original.Text = "";
            _result.Text = "El historial está vacío. Aquí aparecerán tus últimas 50 correcciones, traducciones y respuestas.";
        }
    }

    private void ShowSelected()
    {
        if (_list.SelectedIndices.Count == 0) return;
        var e = _entries[_list.SelectedIndices[0]];
        _original.Text = e.Original;
        _result.Text = e.Result;
    }

    private static string OneLine(string s)
    {
        s = s.Replace("\r", " ").Replace("\n", " ");
        return s.Length > 120 ? s[..120] + "…" : s;
    }

    private void Copy(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        Clipboard.SetText(text, TextDataFormat.UnicodeText);
        Text = "CorrectorTexto — Historial (copiado)";
    }
}
