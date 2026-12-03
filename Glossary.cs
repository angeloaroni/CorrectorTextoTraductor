namespace CorrectorTexto;

/// <summary>Un término de tu idioma con su traducción fija en otros idiomas (p. ej. «molde» → inglés «mould»).</summary>
internal sealed class GlossaryEntry
{
    /// <summary>Término en tu idioma (Ajustes → Traducción → Tu idioma).</summary>
    public string Term { get; set; } = "";
    /// <summary>Traducción por idioma (clave = etiqueta de Actions.TranslateTargets, p. ej. "Inglés").</summary>
    public Dictionary<string, string> Translations { get; set; } = new();

    public GlossaryEntry Clone() => new() { Term = Term, Translations = new(Translations) };
}

internal static class Glossary
{
    /// <summary>
    /// Regla para las instrucciones de la IA al traducir/redactar en <paramref name="target"/>, o null si no aplica.
    /// Hacia otro idioma: tu término → su traducción. Hacia tu idioma: cualquier traducción → tu término.
    /// </summary>
    public static string? RuleFor(string target, string native, IEnumerable<GlossaryEntry> entries)
    {
        var valid = entries.Where(e => !string.IsNullOrWhiteSpace(e.Term)).ToList();
        List<string> pairs;
        if (target == native)
        {
            pairs = valid.SelectMany(e => e.Translations
                    .Where(t => !string.IsNullOrWhiteSpace(t.Value) && t.Key != native)
                    .Select(t => $"«{t.Value.Trim()}» ({t.Key.ToLowerInvariant()}) → «{e.Term.Trim()}»"))
                .ToList();
        }
        else
        {
            pairs = valid.Where(e => e.Translations.TryGetValue(target, out var t) && !string.IsNullOrWhiteSpace(t))
                .Select(e => $"«{e.Term.Trim()}» → «{e.Translations[target].Trim()}»")
                .ToList();
        }
        if (pairs.Count == 0) return null;
        return "Glosario obligatorio de la empresa: traduce SIEMPRE estos términos exactamente así " +
               "(adaptando solo plural, mayúsculas o género si la frase lo exige): " + string.Join("; ", pairs) + ".";
    }
}
