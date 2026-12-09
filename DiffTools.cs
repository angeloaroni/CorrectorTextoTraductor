using System.Text.RegularExpressions;

namespace CorrectorTexto;

internal enum DiffKind { Same, Removed, Added }

/// <summary>Diferencias palabra a palabra entre el texto original y el corregido.</summary>
internal static partial class DiffTools
{
    [GeneratedRegex(@"\w+|\s+|[^\w\s]")]
    private static partial Regex TokenRegex();

    private const long MaxCells = 4_000_000; // ~16 MB como máximo durante el cálculo

    /// <summary>Devuelve los tramos del diff, o null si el texto es demasiado largo para compararlo.</summary>
    public static List<(DiffKind Kind, string Text)>? Diff(string a, string b)
    {
        var x = TokenRegex().Matches(a).Select(m => m.Value).ToArray();
        var y = TokenRegex().Matches(b).Select(m => m.Value).ToArray();

        // Recortamos prefijo y sufijo comunes para reducir el trabajo.
        int pre = 0;
        while (pre < x.Length && pre < y.Length && x[pre] == y[pre]) pre++;
        int suf = 0;
        while (suf < x.Length - pre && suf < y.Length - pre && x[^(suf + 1)] == y[^(suf + 1)]) suf++;

        int n = x.Length - pre - suf, m = y.Length - pre - suf;
        if ((long)(n + 1) * (m + 1) > MaxCells) return null;

        // LCS clásico.
        var lcs = new int[n + 1, m + 1];
        for (int i = n - 1; i >= 0; i--)
            for (int j = m - 1; j >= 0; j--)
                lcs[i, j] = x[pre + i] == y[pre + j] ? lcs[i + 1, j + 1] + 1 : Math.Max(lcs[i + 1, j], lcs[i, j + 1]);

        var result = new List<(DiffKind, string)>();
        void Add(DiffKind k, string t)
        {
            if (result.Count > 0 && result[^1].Item1 == k) result[^1] = (k, result[^1].Item2 + t);
            else result.Add((k, t));
        }

        for (int i = 0; i < pre; i++) Add(DiffKind.Same, x[i]);
        int p = 0, q = 0;
        while (p < n && q < m)
        {
            if (x[pre + p] == y[pre + q]) { Add(DiffKind.Same, x[pre + p]); p++; q++; }
            else if (lcs[p + 1, q] >= lcs[p, q + 1]) { Add(DiffKind.Removed, x[pre + p]); p++; }
            else { Add(DiffKind.Added, y[pre + q]); q++; }
        }
        while (p < n) { Add(DiffKind.Removed, x[pre + p]); p++; }
        while (q < m) { Add(DiffKind.Added, y[pre + q]); q++; }
        for (int i = x.Length - suf; i < x.Length; i++) Add(DiffKind.Same, x[i]);
        return GroupNearbyChanges(result);
    }

    /// <summary>
    /// Une los cambios separados solo por espacios en un único bloque "se quita" + "se añade".
    /// Así una frase reescrita se lee entera ("~~Necesito el pago YA~~ ¿Podrían realizar el pago…")
    /// en lugar de palabras rojas y verdes intercaladas.
    /// </summary>
    public static List<(DiffKind Kind, string Text)> GroupNearbyChanges(List<(DiffKind Kind, string Text)> diff)
    {
        var output = new List<(DiffKind, string)>();
        int i = 0;
        while (i < diff.Count)
        {
            if (diff[i].Kind == DiffKind.Same) { output.Add(diff[i]); i++; continue; }
            var removed = new System.Text.StringBuilder();
            var added = new System.Text.StringBuilder();
            int j = i;
            while (j < diff.Count)
            {
                var (kind, text) = diff[j];
                if (kind == DiffKind.Removed) removed.Append(text);
                else if (kind == DiffKind.Added) added.Append(text);
                else if (string.IsNullOrWhiteSpace(text) && j + 1 < diff.Count && diff[j + 1].Kind != DiffKind.Same)
                {
                    removed.Append(text);
                    added.Append(text);
                }
                else break;
                j++;
            }
            if (removed.Length > 0) output.Add((DiffKind.Removed, removed.ToString()));
            if (added.Length > 0) output.Add((DiffKind.Added, added.ToString()));
            i = j;
        }
        return output;
    }
}
