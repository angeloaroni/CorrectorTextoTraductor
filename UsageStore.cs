using System.Text.Json;

namespace CorrectorTexto;

/// <summary>Uso acumulado de un proveedor (mes y día en curso) y último límite informado.</summary>
internal sealed class ProviderUsage
{
    public string Month { get; set; } = "";
    public int MonthRequests { get; set; }
    public int MonthFailures { get; set; }
    public long MonthChars { get; set; }
    public long MonthInputTokens { get; set; }
    public long MonthOutputTokens { get; set; }
    public double MonthCostUsd { get; set; }

    public string Day { get; set; } = "";
    public int DayRequests { get; set; }

    /// <summary>Peticiones restantes / totales según el propio proveedor (si las informa) y cuándo.</summary>
    public int? RemainingRequests { get; set; }
    public int? LimitRequests { get; set; }
    public DateTime? LimitAt { get; set; }

    /// <summary>Día en que ya se avisó de que quedaba poco límite (para avisar solo una vez al día).</summary>
    public string? WarnedDay { get; set; }
}

/// <summary>
/// Contador de uso por proveedor, guardado en %APPDATA%\CorrectorTexto\usage.json (solo en este PC).
/// </summary>
internal static class UsageStore
{
    public static string FilePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CorrectorTexto", "usage.json");

    /// <summary>Se dispara cuando el límite restante informado baja del 10 % (una vez al día por proveedor).</summary>
    public static event Action<string>? Warning;

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };
    private static readonly object Gate = new();

    public static Dictionary<string, ProviderUsage> Load()
    {
        lock (Gate)
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<Dictionary<string, ProviderUsage>>(File.ReadAllText(FilePath)) ?? new();
            }
            catch { /* archivo dañado: empezamos de cero */ }
            return new();
        }
    }

    private static void Save(Dictionary<string, ProviderUsage> data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(data, JsonOpts));
    }

    /// <summary>Registra una petición. Nunca lanza: un fallo al guardar el contador no debe romper la corrección.</summary>
    public static void Record(string providerId, string model, bool success, int chars, UsageInfo? usage, DateTime? now = null)
    {
        string? warning = null;
        try
        {
            lock (Gate)
            {
                var t = now ?? DateTime.Now;
                var data = Load();
                if (!data.TryGetValue(providerId, out var u)) data[providerId] = u = new ProviderUsage();
                Rollover(u, t);

                u.MonthRequests++;
                u.DayRequests++;
                if (!success) u.MonthFailures++;
                u.MonthChars += chars;

                if (usage != null)
                {
                    u.MonthInputTokens += usage.InputTokens ?? 0;
                    u.MonthOutputTokens += usage.OutputTokens ?? 0;
                    u.MonthCostUsd += Pricing.EstimateUsd(model, usage.InputTokens ?? 0, usage.OutputTokens ?? 0) ?? 0;

                    if (usage.RemainingRequests != null && usage.LimitRequests is > 0)
                    {
                        u.RemainingRequests = usage.RemainingRequests;
                        u.LimitRequests = usage.LimitRequests;
                        u.LimitAt = t;
                        if (usage.RemainingRequests < usage.LimitRequests * 0.10 && u.WarnedDay != u.Day)
                        {
                            u.WarnedDay = u.Day;
                            warning = $"{ProviderCatalog.ShortName(providerId)}: quedan {usage.RemainingRequests} de " +
                                      $"{usage.LimitRequests} peticiones gratuitas. Configura un proveedor de respaldo si aún no lo tienes.";
                        }
                    }
                }
                Save(data);
            }
        }
        catch { /* el contador es informativo */ }

        if (warning != null) Warning?.Invoke(warning);
    }

    /// <summary>Pone a cero el mes o el día si han cambiado.</summary>
    public static void Rollover(ProviderUsage u, DateTime now)
    {
        var month = now.ToString("yyyy-MM");
        var day = now.ToString("yyyy-MM-dd");
        if (u.Month != month)
        {
            u.Month = month;
            u.MonthRequests = u.MonthFailures = 0;
            u.MonthChars = u.MonthInputTokens = u.MonthOutputTokens = 0;
            u.MonthCostUsd = 0;
        }
        if (u.Day != day)
        {
            u.Day = day;
            u.DayRequests = 0;
        }
    }
}

/// <summary>Precio aproximado por millón de tokens (USD) de los modelos de Claude, para el coste estimado.</summary>
internal static class Pricing
{
    private static readonly Dictionary<string, (double In, double Out)> PerMillion = new()
    {
        ["claude-opus-5-5"] = (4.00, 20.00),
        ["claude-sonnet-5-5"] = (2.00, 10.00),
        ["claude-haiku-5-5"] = (0.10, 0.50),
        ["claude-opus-5"] = (5.00, 25.00),
        ["claude-sonnet-5"] = (2.00, 10.00),
    };

    /// <summary>Coste estimado, o null si el modelo no está en la tabla (p. ej. proveedores gratuitos).</summary>
    public static double? EstimateUsd(string model, long inputTokens, long outputTokens) =>
        PerMillion.TryGetValue(model, out var p) ? (inputTokens * p.In + outputTokens * p.Out) / 1_000_000.0 : null;
}
