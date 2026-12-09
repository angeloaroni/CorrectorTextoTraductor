using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Win32;

namespace CorrectorTexto;

/// <summary>Configuración guardada de un proveedor (API key cifrada, modelo, URL).</summary>
internal sealed class ProviderConfig
{
    /// <summary>API key cifrada con DPAPI (solo descifrable por este usuario de Windows), en Base64.</summary>
    public string? ApiKeyProtected { get; set; }
    public string? Model { get; set; }
    public string? BaseUrl { get; set; }

    public string? GetApiKey()
    {
        if (string.IsNullOrEmpty(ApiKeyProtected)) return null;
        try
        {
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(ApiKeyProtected), null, DataProtectionScope.CurrentUser);
            return Encoding.UTF8.GetString(bytes);
        }
        catch { return null; }
    }

    public void SetApiKey(string? key)
    {
        ApiKeyProtected = string.IsNullOrWhiteSpace(key)
            ? null
            : Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(key.Trim()), null, DataProtectionScope.CurrentUser));
    }

    public ProviderConfig Clone() => new() { ApiKeyProtected = ApiKeyProtected, Model = Model, BaseUrl = BaseUrl };
}

/// <summary>Plantilla de notas para la ventana Responder ("Confirmar envío", "Pedir datos"…).</summary>
internal sealed class QuickReply
{
    public string Name { get; set; } = "";
    /// <summary>Notas en español; "…" marca los huecos a rellenar.</summary>
    public string Notes { get; set; } = "";

    public static List<QuickReply> Defaults() =>
    [
        new() { Name = "Confirmar envío", Notes = "Gracias por tu pedido. Ya está enviado y llegará en … días laborables. Número de seguimiento: …" },
        new() { Name = "Pedir datos", Notes = "Para poder ayudarte necesito: número de pedido …, y una foto o descripción del problema." },
        new() { Name = "Disculpa por retraso", Notes = "Sentimos el retraso. El pedido saldrá el … y te enviaremos el seguimiento en cuanto salga." },
        new() { Name = "Pedido recibido", Notes = "Hemos recibido tu pedido … y ya lo estamos preparando. Te avisaremos cuando salga." },
        new() { Name = "Agradecer", Notes = "Muchas gracias por tu mensaje y por confiar en nosotros. Quedamos a tu disposición para lo que necesites." },
    ];
}

internal sealed class AppSettings
{
    /// <summary>Proveedor activo (id de ProviderCatalog).</summary>
    public string Provider { get; set; } = "claude";
    public Dictionary<string, ProviderConfig> Providers { get; set; } = new();

    /// <summary>Esfuerzo para Claude (low = más rápido).</summary>
    public string Effort { get; set; } = "low";
    /// <summary>Idioma para LanguageTool ("auto", "es", "en-US"…).</summary>
    public string Language { get; set; } = "auto";
    public string HotkeyCorrect { get; set; } = "Ctrl+Alt+C";
    public string HotkeyImprove { get; set; } = "Ctrl+Alt+M";
    public string HotkeyFormal { get; set; } = "Ctrl+Alt+F";
    public string HotkeyMenu { get; set; } = "Ctrl+Alt+Space";
    public string HotkeyTranslate { get; set; } = "Ctrl+Alt+T";
    /// <summary>Tu idioma: los textos en otro idioma se traducen a este (etiqueta de Actions.TranslateTargets).</summary>
    public string TranslateTarget { get; set; } = "Español";
    /// <summary>Idiomas rápidos (teclas 1, 2, 3…) para traducir tus textos.</summary>
    public List<string> TranslateLanguages { get; set; } = ["Inglés", "Portugués", "Francés"];
    public int MaxChars { get; set; } = 8000;

    /// <summary>Proveedores de respaldo, en orden, si el principal falla.</summary>
    public List<string> Fallbacks { get; set; } = new();

    /// <summary>Cuándo mostrar la vista previa con cambios: "never", "menu" (solo desde el menú) o "always".</summary>
    public string PreviewMode { get; set; } = "menu";

    /// <summary>Palabras o expresiones que nunca se deben cambiar.</summary>
    public List<string> Dictionary { get; set; } = new();

    /// <summary>Si la selección es HTML, editar solo el texto visible y proteger el código.</summary>
    public bool HtmlAware { get; set; } = true;

    public List<CustomAction> CustomActions { get; set; } = new();

    /// <summary>Reglas por aplicación: excluir o tono preferido.</summary>
    public List<AppRule> AppRules { get; set; } = AppRule.Defaults();

    public string HotkeyReply { get; set; } = "Ctrl+Alt+R";
    /// <summary>Revisar antes de enviar (Ctrl+Alt+V no: en Word es "Pegado especial").</summary>
    public string HotkeyReview { get; set; } = "Ctrl+Alt+W";
    /// <summary>Corregir y explicar (sin atajo por defecto; está en la paleta).</summary>
    public string HotkeyExplain { get; set; } = "";

    /// <summary>Comprobar en GitHub si hay versión nueva (al arrancar y cada 24 h).</summary>
    public bool AutoUpdate { get; set; } = true;

    /// <summary>Términos con traducción fija por idioma.</summary>
    public List<GlossaryEntry> Glossary { get; set; } = new();

    /// <summary>Firma que se añade al final de las respuestas a clientes (nombre, cargo, empresa…).</summary>
    public string Signature { get; set; } = "";

    /// <summary>Respuestas rápidas de la ventana Responder.</summary>
    public List<QuickReply> QuickReplies { get; set; } = QuickReply.Defaults();
    public bool AddSignature { get; set; } = true;

    /// <summary>Guardar las últimas correcciones en el historial (solo en este PC).</summary>
    public bool HistoryEnabled { get; set; } = true;

    /// <summary>Acciones usadas recientemente en la paleta (claves de ActionPalette.KeyFor), la más reciente primero.</summary>
    public List<string> RecentActions { get; set; } = new();

    // Campos de la versión 1.0 (solo Claude). Se leen para migrar y ya no se escriben.
    [JsonPropertyName("ApiKeyProtected"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyApiKeyProtected { get; set; }
    [JsonPropertyName("Model"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? LegacyModel { get; set; }

    public ProviderConfig GetProvider(string id)
    {
        if (!Providers.TryGetValue(id, out var cfg))
            Providers[id] = cfg = new ProviderConfig();
        return cfg;
    }

    public void MigrateLegacy()
    {
        if (LegacyApiKeyProtected == null && LegacyModel == null) return;
        var c = GetProvider("claude");
        c.ApiKeyProtected ??= LegacyApiKeyProtected;
        c.Model ??= LegacyModel;
        LegacyApiKeyProtected = null;
        LegacyModel = null;
    }
}

internal static class SettingsStore
{
    /// <summary>Ruta de settings.json (configurable para que las pruebas no toquen los ajustes reales).</summary>
    public static string FilePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CorrectorTexto", "settings.json");
    private static readonly JsonSerializerOptions JsonOpts = new() { WriteIndented = true };

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "CorrectorTexto";

    public static AppSettings Load()
    {
        AppSettings s;
        try
        {
            s = File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings()
                : new AppSettings();
        }
        catch { s = new AppSettings(); /* archivo dañado: valores por defecto */ }
        s.MigrateLegacy();
        return s;
    }

    public static void Save(AppSettings s)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(s, JsonOpts));
    }

    public static bool GetStartWithWindows()
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey);
        return k?.GetValue(RunValue) is string;
    }

    /// <summary>
    /// Si "Iniciar con Windows" está activado pero apunta a otra ruta (p. ej. la antigua carpeta publish
    /// antes de usar el instalador), lo corrige para que arranque esta copia.
    /// </summary>
    public static void FixStartupPath()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            if (k?.GetValue(RunValue) is string current && Environment.ProcessPath is { } exe
                && !current.Trim('"').Equals(exe, StringComparison.OrdinalIgnoreCase))
                k.SetValue(RunValue, $"\"{exe}\"");
        }
        catch { /* sin acceso al registro: no es grave */ }
    }

    public static void SetStartWithWindows(bool enabled)
    {
        using var k = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) k.SetValue(RunValue, $"\"{Environment.ProcessPath}\"");
        else k.DeleteValue(RunValue, throwOnMissingValue: false);
    }
}
