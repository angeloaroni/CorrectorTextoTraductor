using Microsoft.Toolkit.Uwp.Notifications;

namespace CorrectorTexto;

/// <summary>
/// Notificaciones de Windows 10/11 con botones ("Actualizar ahora", "Abrir Ajustes"…).
/// El componente de Windows solo se carga al mostrar la primera notificación, para no gastar memoria en reposo.
/// Si las notificaciones fallan (desactivadas, Windows antiguo), TryShow devuelve false y se usa el aviso clásico.
/// </summary>
internal static class Toasts
{
    private static bool _initialized;
    private static bool _broken;
    private static SynchronizationContext? _ui;

    /// <summary>Se dispara en el hilo de la interfaz con la acción del botón pulsado ("update", "settings"…).</summary>
    public static event Action<string>? Activated;

    /// <summary>Prepara la recepción de clics. Llamarlo desde el hilo de la interfaz.</summary>
    public static void EnsureInitialized()
    {
        if (_initialized) return;
        _ui = SynchronizationContext.Current;
        ToastNotificationManagerCompat.OnActivated += e =>
        {
            var args = ToastArguments.Parse(e.Argument);
            if (!args.TryGetValue("action", out string? action)) action = "open";
            if (_ui != null) _ui.Post(_ => Activated?.Invoke(action), null);
            else Activated?.Invoke(action);
        };
        _initialized = true;
    }

    /// <summary>Muestra una notificación con botones. false = no se pudo (usar el aviso clásico).</summary>
    public static bool TryShow(string title, string text, params (string Label, string Action)[] buttons)
    {
        if (_broken) return false;
        try
        {
            EnsureInitialized();
            BuildContent(title, text, buttons).Show();
            return true;
        }
        catch
        {
            _broken = true; // no se reintenta en esta sesión
            return false;
        }
    }

    /// <summary>Contenido de la notificación (separado para poder probarlo sin mostrarla).</summary>
    public static ToastContentBuilder BuildContent(string title, string text, params (string Label, string Action)[] buttons)
    {
        var b = new ToastContentBuilder()
            .AddArgument("action", "open")
            .AddText(title)
            .AddText(text);
        foreach (var (label, action) in buttons)
            b.AddButton(new ToastButton().SetContent(label).AddArgument("action", action));
        return b;
    }

    /// <summary>Al desinstalar: quita el registro de notificaciones de la app.</summary>
    public static void Cleanup()
    {
        try { ToastNotificationManagerCompat.Uninstall(); } catch { /* nada que limpiar */ }
    }
}
