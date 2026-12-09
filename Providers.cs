namespace CorrectorTexto;

/// <summary>Cualquier motor capaz de corregir / reescribir un texto.</summary>
internal interface ITextProcessor
{
    /// <summary>false si el motor solo corrige (no puede "mejorar" ni "formalizar").</summary>
    bool SupportsRewrite { get; }
    Task<ProcessOutput> ProcessAsync(ProcessRequest req, CancellationToken ct = default);
}

/// <summary>Consumo de una petición, según lo que informe el proveedor (null = no lo informa).</summary>
internal sealed record UsageInfo(int? InputTokens, int? OutputTokens, int? RemainingRequests = null, int? LimitRequests = null);

/// <summary>Resultado de un motor: el texto y, si lo hay, el consumo.</summary>
internal sealed record ProcessOutput(string Text, UsageInfo? Usage = null);

internal enum ProviderKind { Claude, OpenAICompatible, LanguageTool }

/// <summary>Descripción de un proveedor disponible en Ajustes.</summary>
internal sealed record ProviderInfo(
    string Id,
    string DisplayName,
    ProviderKind Kind,
    string DefaultModel,
    string[] SuggestedModels,
    string DefaultBaseUrl,
    bool NeedsApiKey,
    bool BaseUrlEditable,
    string? KeyUrl,
    string Notes);

internal static class ProviderCatalog
{
    public static readonly ProviderInfo[] All =
    [
        new("claude", "Claude (Anthropic) — de pago, máxima calidad", ProviderKind.Claude,
            "claude-opus-5-5", ["claude-opus-5-5", "claude-sonnet-5-5", "claude-haiku-5-5"],
            "", true, false, "https://console.anthropic.com/settings/keys",
            "Pago por uso. Con claude-haiku-5-5 suelen ser céntimos al mes."),

        new("gemini", "Google Gemini — capa gratuita", ProviderKind.OpenAICompatible,
            "gemini-flash-latest", ["gemini-flash-latest", "gemini-flash-lite-latest", "gemini-pro-latest"],
            "https://generativelanguage.googleapis.com/v1beta/openai/", true, false,
            "https://aistudio.google.com/apikey",
            "Gratis con límites. En la capa gratuita Google puede usar tus textos para mejorar sus productos."),

        new("groq", "Groq — capa gratuita, muy rápido", ProviderKind.OpenAICompatible,
            "openai/gpt-oss-120b", ["openai/gpt-oss-120b", "openai/gpt-oss-20b"],
            "https://api.groq.com/openai/v1/", true, false, "https://console.groq.com/keys",
            "Gratis con límites de peticiones por minuto/día."),

        new("openrouter", "OpenRouter — modelos gratuitos", ProviderKind.OpenAICompatible,
            "openrouter/free", ["openrouter/free"],
            "https://openrouter.ai/api/v1/", true, false, "https://openrouter.ai/keys",
            "«openrouter/free» elige un modelo gratuito al azar; calidad y velocidad variables. Límite diario de peticiones."),

        new("ollama", "Ollama — IA local en tu PC (gratis, consume mucha RAM)", ProviderKind.OpenAICompatible,
            "llama3.2", ["llama3.2", "qwen2.5", "gemma3"],
            "http://localhost:11434/v1/", false, true, "https://ollama.com/download",
            "Privado y sin internet, pero el modelo usa varios GB de RAM mientras está cargado."),

        new("custom", "Otro compatible con OpenAI (URL propia)", ProviderKind.OpenAICompatible,
            "", [],
            "https://", true, true, null,
            "Cualquier servicio con endpoint /chat/completions compatible con OpenAI."),

        new("languagetool", "LanguageTool — gratis, solo ortografía y gramática", ProviderKind.LanguageTool,
            "", [],
            "https://api.languagetool.org/v2/", false, true, null,
            "Gratis y sin cuenta (límite ~20 peticiones/min). Solo sirve para Corregir, no para Mejorar ni Formal."),
    ];

    public static ProviderInfo Get(string? id) =>
        All.FirstOrDefault(p => p.Id == id) ?? All[0];

    /// <summary>Crea el motor de un proveedor concreto. Lanza UserFacingException si falta algo.</summary>
    public static ITextProcessor Create(AppSettings s, string providerId)
    {
        var info = Get(providerId);
        var cfg = s.GetProvider(info.Id);
        var key = ResolveKey(s, info);

        if (info.NeedsApiKey && string.IsNullOrWhiteSpace(key))
            throw new UserFacingException($"Falta la API key de {ShortName(info)}. Configúrala en Ajustes.");

        var model = string.IsNullOrWhiteSpace(cfg.Model) ? info.DefaultModel : cfg.Model.Trim();
        var baseUrl = info.BaseUrlEditable && !string.IsNullOrWhiteSpace(cfg.BaseUrl) ? cfg.BaseUrl.Trim() : info.DefaultBaseUrl;

        return info.Kind switch
        {
            ProviderKind.Claude => new ClaudeService(key!, model, s.Effort),
            ProviderKind.OpenAICompatible => string.IsNullOrWhiteSpace(model)
                ? throw new UserFacingException($"Indica el nombre del modelo de {ShortName(info)} en Ajustes.")
                : new OpenAICompatibleService(baseUrl, key, model),
            ProviderKind.LanguageTool => new LanguageToolService(baseUrl, s.Language),
            _ => throw new InvalidOperationException()
        };
    }

    /// <summary>¿El proveedor principal tiene lo mínimo para funcionar?</summary>
    public static bool IsConfigured(AppSettings s) => IsConfigured(s, s.Provider);

    public static bool IsConfigured(AppSettings s, string providerId)
    {
        var info = Get(providerId);
        return !info.NeedsApiKey || !string.IsNullOrWhiteSpace(ResolveKey(s, info));
    }

    private static string? ResolveKey(AppSettings s, ProviderInfo info)
    {
        var key = s.GetProvider(info.Id).GetApiKey();
        if (info.Id == "claude" && string.IsNullOrEmpty(key))
            key = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY");
        return key;
    }

    /// <summary>Modelo que se usará para un proveedor (el guardado o el de por defecto).</summary>
    public static string ModelFor(AppSettings s, string providerId)
    {
        var info = Get(providerId);
        var m = s.GetProvider(info.Id).Model;
        return string.IsNullOrWhiteSpace(m) ? info.DefaultModel : m.Trim();
    }

    public static string ShortName(ProviderInfo info) => info.DisplayName.Split('—')[0].Trim();
    public static string ShortName(string id) => ShortName(Get(id));
}

/// <summary>Resultado de procesar: el texto y qué proveedor lo hizo (y cuáles fallaron antes).</summary>
internal sealed record ProcessResult(string Text, string ProviderName, IReadOnlyList<string> Failures);

/// <summary>
/// Prueba el proveedor principal y, si falla (sin internet, límite gratuito, error del servicio,
/// HTML alterado…), los de respaldo en el orden elegido en Ajustes.
/// </summary>
internal sealed class ProcessorChain
{
    private readonly AppSettings _settings;

    public ProcessorChain(AppSettings settings) => _settings = settings;

    public IEnumerable<string> ProviderOrder() =>
        new[] { _settings.Provider }.Concat(_settings.Fallbacks).Distinct();

    /// <summary>¿Algún proveedor configurado de la cadena puede hacer esta acción?</summary>
    public bool CanRun(TextAction action) => ProviderOrder().Any(id =>
        ProviderCatalog.IsConfigured(_settings, id) &&
        (action.CorrectOnly || ProviderCatalog.Get(id).Kind != ProviderKind.LanguageTool));

    /// <param name="accept">Si se indica, la respuesta debe superar esta comprobación (p. ej. JSON válido):
    /// cada proveedor tiene 2 intentos y, si no, se prueba el siguiente.</param>
    public async Task<ProcessResult> RunAsync(ProcessRequest req, CancellationToken ct = default, Func<string, bool>? accept = null)
    {
        var failures = new List<string>();
        foreach (var id in ProviderOrder())
        {
            var info = ProviderCatalog.Get(id);
            var name = ProviderCatalog.ShortName(info);
            if (!req.Action.CorrectOnly && info.Kind == ProviderKind.LanguageTool) continue; // solo corrige
            if (!ProviderCatalog.IsConfigured(_settings, id)) continue;

            int chars = req.Text.Length + (req.Context?.Length ?? 0);
            try
            {
                var proc = ProviderCatalog.Create(_settings, id);
                var output = await proc.ProcessAsync(req, ct);
                UsageStore.Record(id, ProviderCatalog.ModelFor(_settings, id), true, chars, output.Usage);
                if (accept != null && !accept(output.Text))
                {
                    output = await proc.ProcessAsync(req, ct); // segundo intento
                    UsageStore.Record(id, ProviderCatalog.ModelFor(_settings, id), true, chars, output.Usage);
                    if (!accept(output.Text)) throw new UserFacingException("la IA no devolvió una respuesta con el formato esperado");
                }
                if (req.IsHtml && !HtmlTools.SameMarkup(req.Text, output.Text))
                    throw new UserFacingException("modificó el código HTML");
                return new ProcessResult(output.Text, name, failures);
            }
            catch (UserFacingException ex)
            {
                // Solo cuenta como fallo de petición si llegó a enviarse (no por falta de configuración).
                if (!ex.Message.StartsWith("Falta la API key") && ex.Message != "modificó el código HTML")
                    UsageStore.Record(id, ProviderCatalog.ModelFor(_settings, id), false, chars, null);
                failures.Add($"{name}: {ex.Message}");
            }
        }

        if (failures.Count == 0)
            throw new UserFacingException(req.Action.CorrectOnly
                ? "No hay ningún proveedor configurado. Revisa Ajustes."
                : "LanguageTool solo corrige. Para esta acción configura otro proveedor (o uno de respaldo) en Ajustes.");
        // Siempre indicamos qué proveedor falló, para saber dónde arreglarlo.
        if (failures.Count == 1)
            throw new UserFacingException(failures[0]);
        throw new UserFacingException("Fallaron todos los proveedores:\n" + string.Join("\n", failures));
    }
}

internal static class TextUtil
{
    /// <summary>Quita etiquetas &lt;texto&gt; o bloques ``` si el modelo los devolviera.</summary>
    public static string Clean(string s)
    {
        s = s.Trim('\r', '\n');
        if (s.StartsWith("```"))
        {
            int nl = s.IndexOf('\n');
            if (nl > 0 && s.EndsWith("```")) s = s[(nl + 1)..^3];
        }
        s = s.Trim('\r', '\n');
        if (s.StartsWith("<texto>")) s = s["<texto>".Length..];
        if (s.EndsWith("</texto>")) s = s[..^"</texto>".Length];
        return s.Trim('\r', '\n');
    }

    /// <summary>Mantiene los espacios / saltos de línea iniciales y finales de la selección original.</summary>
    public static string PreserveEdges(string original, string result)
    {
        int lead = original.Length - original.TrimStart().Length;
        int trail = original.Length - original.TrimEnd().Length;
        return original[..lead] + result.Trim() + original[(original.Length - trail)..];
    }

    public static string Wrap(string text) => $"<texto>\n{text}\n</texto>";

    /// <summary>Mensaje de usuario para la IA: el texto, y el mensaje del cliente como contexto si lo hay.</summary>
    public static string UserContent(ProcessRequest req) => req.Context == null
        ? Wrap(req.Text)
        : $"<mensaje_cliente>\n{req.Context}\n</mensaje_cliente>\n\n<notas_respuesta>\n{req.Text}\n</notas_respuesta>";

    /// <summary>Ajuste final del texto devuelto por una IA.</summary>
    public static string Finish(ProcessRequest req, string result) =>
        req.RawOutput || req.Context != null ? result.Trim() : PreserveEdges(req.Text, result);
}
