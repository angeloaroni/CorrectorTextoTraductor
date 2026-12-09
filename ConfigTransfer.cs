using System.Text.Json;

namespace CorrectorTexto;

/// <summary>
/// Configuración que se puede compartir con compañeros. NUNCA incluye API keys, proveedores ni datos personales
/// (firma, historial, uso).
/// </summary>
internal sealed class SharedConfig
{
    public string Formato { get; set; } = ConfigTransfer.FormatId;
    public int Version { get; set; } = 1;
    public DateTime Exportado { get; set; }
    public List<AppRule> AppRules { get; set; } = new();
    public List<string> Dictionary { get; set; } = new();
    public List<GlossaryEntry> Glossary { get; set; } = new();
    public List<CustomAction> CustomActions { get; set; } = new();
    public List<QuickReply> QuickReplies { get; set; } = new();
    public string? TranslateTarget { get; set; }
    public List<string>? TranslateLanguages { get; set; }
    public string? PreviewMode { get; set; }
    public bool? HtmlAware { get; set; }
}

/// <summary>Resumen de lo que añadió o cambió una importación.</summary>
internal sealed record ImportSummary(int Rules, int Words, int GlossaryTerms, int Actions)
{
    public override string ToString() =>
        $"{Rules} reglas de aplicaciones, {Words} palabras del diccionario, {GlossaryTerms} términos del glosario y {Actions} acciones propias";
}

internal static class ConfigTransfer
{
    public const string FormatId = "CorrectorTexto-config";
    public const string FileFilter = "Configuración de CorrectorTexto (*.ctconfig.json)|*.ctconfig.json|JSON (*.json)|*.json";

    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    public static SharedConfig FromSettings(AppSettings s) => new()
    {
        Exportado = DateTime.Now,
        AppRules = s.AppRules.Select(r => new AppRule { Match = r.Match, Mode = r.Mode }).ToList(),
        Dictionary = s.Dictionary.ToList(),
        Glossary = s.Glossary.Select(g => g.Clone()).ToList(),
        // Las acciones se comparten sin atajo: cada persona elige los suyos.
        CustomActions = s.CustomActions.Select(c => new CustomAction { Name = c.Name, Instruction = c.Instruction }).ToList(),
        QuickReplies = s.QuickReplies.Select(q => new QuickReply { Name = q.Name, Notes = q.Notes }).ToList(),
        TranslateTarget = s.TranslateTarget,
        TranslateLanguages = s.TranslateLanguages.ToList(),
        PreviewMode = s.PreviewMode,
        HtmlAware = s.HtmlAware,
    };

    public static void Export(AppSettings s, string path) =>
        File.WriteAllText(path, JsonSerializer.Serialize(FromSettings(s), JsonOpts));

    /// <summary>Lee un archivo exportado. Lanza UserFacingException si no es válido.</summary>
    public static SharedConfig Read(string path)
    {
        try
        {
            var cfg = JsonSerializer.Deserialize<SharedConfig>(File.ReadAllText(path));
            if (cfg?.Formato != FormatId)
                throw new UserFacingException("Ese archivo no es una configuración exportada de CorrectorTexto.");
            return cfg;
        }
        catch (JsonException ex)
        {
            throw new UserFacingException("El archivo de configuración está dañado o no es válido.", ex);
        }
    }

    /// <summary>
    /// Combina la configuración importada con la actual: añade lo que falta y actualiza lo que coincide.
    /// No toca API keys, proveedores, atajos, firma ni historial.
    /// </summary>
    public static ImportSummary Merge(AppSettings target, SharedConfig cfg)
    {
        int rules = 0, words = 0, terms = 0, actions = 0;

        foreach (var r in cfg.AppRules.Where(r => !string.IsNullOrWhiteSpace(r.Match)))
        {
            var existing = target.AppRules.FirstOrDefault(x => x.Match.Equals(r.Match, StringComparison.OrdinalIgnoreCase));
            if (existing == null) { target.AppRules.Add(new AppRule { Match = r.Match, Mode = r.Mode }); rules++; }
            else if (existing.Mode != r.Mode) { existing.Mode = r.Mode; rules++; }
        }

        foreach (var w in cfg.Dictionary.Where(w => !string.IsNullOrWhiteSpace(w)))
            if (!target.Dictionary.Contains(w, StringComparer.Ordinal)) { target.Dictionary.Add(w); words++; }

        foreach (var g in cfg.Glossary.Where(g => !string.IsNullOrWhiteSpace(g.Term)))
        {
            var existing = target.Glossary.FirstOrDefault(x => x.Term.Equals(g.Term, StringComparison.OrdinalIgnoreCase));
            if (existing == null) { target.Glossary.Add(g.Clone()); terms++; continue; }
            bool changed = false;
            foreach (var (lang, tr) in g.Translations.Where(t => !string.IsNullOrWhiteSpace(t.Value)))
                if (!existing.Translations.TryGetValue(lang, out var cur) || cur != tr) { existing.Translations[lang] = tr; changed = true; }
            if (changed) terms++;
        }

        foreach (var a in cfg.CustomActions.Where(a => !string.IsNullOrWhiteSpace(a.Name)))
        {
            var existing = target.CustomActions.FirstOrDefault(x => x.Name.Equals(a.Name, StringComparison.OrdinalIgnoreCase));
            if (existing == null) { target.CustomActions.Add(new CustomAction { Name = a.Name, Instruction = a.Instruction }); actions++; }
            else if (existing.Instruction != a.Instruction) { existing.Instruction = a.Instruction; actions++; } // conserva su atajo
        }

        foreach (var q in cfg.QuickReplies.Where(q => !string.IsNullOrWhiteSpace(q.Name)))
        {
            var existing = target.QuickReplies.FirstOrDefault(x => x.Name.Equals(q.Name, StringComparison.OrdinalIgnoreCase));
            if (existing == null) { target.QuickReplies.Add(new QuickReply { Name = q.Name, Notes = q.Notes }); actions++; }
            else if (existing.Notes != q.Notes) { existing.Notes = q.Notes; actions++; }
        }

        if (Actions.IsKnownLanguage(cfg.TranslateTarget)) target.TranslateTarget = cfg.TranslateTarget!;
        if (cfg.TranslateLanguages is { Count: > 0 })
            target.TranslateLanguages = cfg.TranslateLanguages.Where(Actions.IsKnownLanguage).Distinct().ToList();
        if (cfg.PreviewMode is "menu" or "always" or "never") target.PreviewMode = cfg.PreviewMode;
        if (cfg.HtmlAware is bool h) target.HtmlAware = h;

        return new ImportSummary(rules, words, terms, actions);
    }
}
