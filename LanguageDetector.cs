using System.Text.RegularExpressions;

namespace CorrectorTexto;

/// <summary>
/// Detección de idioma local, rápida y sin coste: cuenta palabras muy frecuentes de cada idioma
/// y algunos caracteres típicos (ñ, ¿, ç, ã, ß…). Devuelve la etiqueta de Actions.TranslateTargets o null.
/// </summary>
internal static partial class LanguageDetector
{
    [GeneratedRegex(@"[\p{L}·']+")]
    private static partial Regex WordRegex();

    private static readonly Dictionary<string, HashSet<string>> StopWords = new()
    {
        ["Español"] = Set("el la los las de del que y en un una unos unas es son por para con no se su sus al lo como más pero ya este esta estos estas muy sin sobre también hasta hay donde desde todo nos ni ese eso esto yo él ella ellos nosotros usted ustedes qué cuál cuando porque está están ser fue era tiene tienen hacer puede gracias hola pedido envío"),
        ["Inglés"] = Set("the of and to in is you that it he was for on are as with his they i at be this have from or one had by but not what all were we when your can said there an each which she do how their if will up other about out many then them these so some her would make like him into time has more could people my than first been who its now get may our us thank please order shipping"),
        ["Portugués"] = Set("o os a as de do da dos das em no na nos nas um uma uns umas que e é com não para por mais como mas foi ao ele ela eles elas tem seu sua ou ser quando muito há já está eu também só pelo pela até isso entre era depois sem mesmo ter quem me esse essa você vocês tinha foram meu minha obrigado obrigada olá então são estão encomenda envio"),
        ["Francés"] = Set("le la les de des du un une et en est que qui dans pour par plus pas au aux sur ne se ce cette ces il ils elle elles sont avec ou son sa ses mais comme on tout nous vous je leur été peut être fait aussi bien très sans entre deux même donc dont où notre nos votre vos merci bonjour avez sommes êtes c'est j'ai commande livraison"),
        ["Alemán"] = Set("der die das und in den von zu mit sich des auf für ist im dem nicht ein eine als auch es an werden aus er hat dass sie nach wird bei einer um am sind noch wie einem über einen so zum war haben nur oder aber vor zur bis mehr durch man sehr ich danke bitte"),
        ["Italiano"] = Set("il lo la i gli le di e è che per un una in non sono del della dei delle si con da ma come più anche questo questa essere io hai ho ci al alla nel nella grazie ciao sei siamo"),
        ["Catalán"] = Set("el la els les de del i que en un una amb no és per com al més però també molt aquest aquesta són hi ha nosaltres vosaltres seu seva meu meva gràcies bon dia això"),
    };

    private static HashSet<string> Set(string words) => new(words.Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>Idioma más probable del texto, o null si no está claro.</summary>
    public static string? Detect(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        // Para textos largos basta con el principio.
        var sample = text.Length > 3000 ? text[..3000] : text;
        var lower = sample.ToLowerInvariant();

        var scores = StopWords.Keys.ToDictionary(k => k, _ => 0.0);
        foreach (Match m in WordRegex().Matches(lower))
            foreach (var (lang, words) in StopWords)
                if (words.Contains(m.Value)) scores[lang] += 1;

        // Caracteres y terminaciones muy característicos.
        void Bonus(string lang, double perHit, params string[] marks)
        {
            foreach (var mark in marks)
            {
                int i = 0;
                while ((i = lower.IndexOf(mark, i, StringComparison.Ordinal)) >= 0) { scores[lang] += perHit; i += mark.Length; }
            }
        }
        Bonus("Español", 2, "ñ", "¿", "¡", "ción ", "ción.", "ción,");
        Bonus("Portugués", 2, "ã", "õ", "ção", "ções", "lh", "nh");
        Bonus("Francés", 2, "œ", "è", "ê", "ë", "û", "eau", "aux ", "qu'", "d'", "l'");
        Bonus("Alemán", 2, "ß", "ä", "ö", "ü", "sch", "ung ");
        Bonus("Catalán", 2, "l·l", "ç ");
        Bonus("Inglés", 1, "'s ", "n't", "th");
        Bonus("Italiano", 1.5, "zione", "gli ", "ò", "ì");

        var ordered = scores.OrderByDescending(kv => kv.Value).ToList();
        var (best, bestScore) = (ordered[0].Key, ordered[0].Value);
        double second = ordered[1].Value;
        // Exigimos un mínimo y algo de ventaja sobre el segundo para no adivinar.
        if (bestScore < 2 || bestScore < second * 1.25) return null;
        return best;
    }
}
