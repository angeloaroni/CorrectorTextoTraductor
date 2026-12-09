namespace CorrectorTexto;

internal static class Program
{
    /// <summary>Lo asigna la bandeja para avisar de errores inesperados con una notificación.</summary>
    public static Action<string>? ReportError;

    public static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CorrectorTexto", "errores.log");

    /// <summary>true si Windows abrió la app al pulsar una notificación.</summary>
    public static bool LaunchedFromToast { get; private set; }

    [STAThread]
    private static void Main(string[] args)
    {
        // El desinstalador llama con este argumento para quitar el registro de notificaciones.
        if (args.Contains("--cleanup-notifications"))
        {
            Toasts.Cleanup();
            return;
        }
        LaunchedFromToast = args.Any(a => a.Equals("-ToastActivated", StringComparison.OrdinalIgnoreCase));

        // Instancia única: si ya está abierta, no arrancamos otra.
        using var mutex = new Mutex(true, @"Local\CorrectorTexto_SingleInstance", out bool isNew);
        if (!isNew)
        {
            // Desde una notificación, la copia abierta ya recibe el clic: salimos sin molestar.
            if (!LaunchedFromToast)
                MessageBox.Show("CorrectorTexto ya se está ejecutando (mira el icono junto al reloj).",
                    "CorrectorTexto", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        // Un error inesperado no debe mostrar el cuadro técnico de .NET ni cerrar la app:
        // se guarda en errores.log y se avisa con una notificación.
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => HandleUnexpected(e.Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { Log(e.Exception); e.SetObserved(); };

        ApplicationConfiguration.Initialize();
        Application.Run(new TrayApp());
    }

    public static void HandleUnexpected(Exception ex)
    {
        Log(ex);
        ReportError?.Invoke($"Error inesperado: {ex.Message}\nDetalles en %APPDATA%\\CorrectorTexto\\errores.log");
    }

    public static void Log(Exception ex)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            // Mantenemos el registro pequeño.
            if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 512 * 1024) File.Delete(LogPath);
            File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] v{Application.ProductVersion}\n{ex}\n\n");
        }
        catch { /* si no se puede escribir el registro, no hacemos nada más */ }
    }
}
