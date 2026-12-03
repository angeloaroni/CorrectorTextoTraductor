namespace CorrectorTexto;

/// <summary>Ventana "Uso": peticiones por proveedor hoy y este mes, fallos, tokens, límite restante y coste estimado.</summary>
internal sealed class UsageForm : ThemedForm
{
    public UsageForm()
    {
        Text = "CorrectorTexto — Uso";
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.Sizable;
        MinimizeBox = false;
        Font = Theme.UiFont(9.5f);
        Size = new Size(820, 320);
        MinimumSize = new Size(600, 220);

        var list = new ListView { Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, GridLines = true, HeaderStyle = ColumnHeaderStyle.Nonclickable };
        list.Columns.Add("Proveedor", 130);
        list.Columns.Add("Hoy", 60, HorizontalAlignment.Right);
        list.Columns.Add("Este mes", 80, HorizontalAlignment.Right);
        list.Columns.Add("Fallos (mes)", 90, HorizontalAlignment.Right);
        list.Columns.Add("Tokens (mes)", 110, HorizontalAlignment.Right);
        list.Columns.Add("Límite restante", 170);
        list.Columns.Add("Coste estimado", 110, HorizontalAlignment.Right);

        foreach (var row in BuildRows(UsageStore.Load(), DateTime.Now))
            list.Items.Add(new ListViewItem(row));
        if (list.Items.Count == 0)
            list.Items.Add(new ListViewItem(["(sin uso todavía)", "", "", "", "", "", ""]));

        var note = new Label
        {
            Dock = DockStyle.Bottom, AutoSize = false, Height = 52, Padding = new Padding(8, 6, 8, 0), ForeColor = Theme.Current.SubtleText,
            Text = "El límite restante solo aparece si el proveedor lo informa (p. ej. Groq), con la hora del último dato. " +
                   "El coste es una estimación para Claude; los proveedores gratuitos no tienen coste. " +
                   "Los datos se guardan solo en este PC.",
        };
        Controls.Add(list);
        Controls.Add(note);
    }

    /// <summary>Filas de la tabla (separado para poder probarlo).</summary>
    public static List<string[]> BuildRows(Dictionary<string, ProviderUsage> data, DateTime now)
    {
        var rows = new List<string[]>();
        foreach (var info in ProviderCatalog.All)
        {
            if (!data.TryGetValue(info.Id, out var u)) continue;
            UsageStore.Rollover(u, now); // si es de otro mes/día, se muestra a cero
            if (u.MonthRequests == 0 && u.RemainingRequests == null) continue;

            var tokens = u.MonthInputTokens + u.MonthOutputTokens;
            string limit = u.RemainingRequests != null && u.LimitRequests != null
                ? $"{u.RemainingRequests} de {u.LimitRequests} ({u.LimitAt:dd/MM HH:mm})"
                : "—";
            string cost = info.Kind == ProviderKind.Claude ? $"≈ {u.MonthCostUsd:0.00} $" : "gratis / —";
            rows.Add([ProviderCatalog.ShortName(info), u.DayRequests.ToString(), u.MonthRequests.ToString(),
                      u.MonthFailures.ToString(), tokens > 0 ? tokens.ToString("N0") : "—", limit, cost]);
        }
        return rows;
    }
}
