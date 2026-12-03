namespace CorrectorTexto;

/// <summary>
/// Obtiene el texto seleccionado en la aplicación activa (simulando Ctrl+C) y lo reemplaza
/// (simulando Ctrl+V), guardando y restaurando lo que el usuario tenía en el portapapeles.
/// Debe usarse desde el hilo de interfaz (STA).
/// </summary>
internal static class SelectionService
{
    /// <summary>Espera a que el usuario suelte Ctrl/Alt/Shift/Win del atajo (si no, Ctrl+C llegaría como Ctrl+Alt+C).</summary>
    public static async Task WaitForModifiersReleasedAsync(int timeoutMs = 1500)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < timeoutMs &&
               (Native.IsKeyDown(Keys.ControlKey) || Native.IsKeyDown(Keys.Menu) ||
                Native.IsKeyDown(Keys.ShiftKey) || Native.IsKeyDown(Keys.LWin) || Native.IsKeyDown(Keys.RWin)))
        {
            await Task.Delay(15);
        }
    }

    /// <summary>Copia la selección de la app activa y deja el portapapeles como estaba.</summary>
    public static async Task<string?> CaptureSelectionAsync()
    {
        var backup = BackupClipboard();
        try { return await CopySelectionAsync(); }
        finally { RestoreClipboard(backup); }
    }

    /// <summary>Pega el texto sobre la selección de la app activa y deja el portapapeles como estaba.</summary>
    public static async Task ReplaceSelectionAsync(string text)
    {
        var backup = BackupClipboard();
        try { await PasteTextAsync(text); }
        finally { RestoreClipboard(backup); }
    }

    /// <summary>Devuelve el foco a la ventana donde estaba el texto (tras el menú o la vista previa).</summary>
    public static async Task RestoreFocusAsync(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !Native.IsWindow(hwnd)) return;
        if (Native.GetForegroundWindow() == hwnd) return;
        Native.SetForegroundWindow(hwnd);
        for (int i = 0; i < 20 && Native.GetForegroundWindow() != hwnd; i++) await Task.Delay(15);
        await Task.Delay(80); // margen para que la app recupere el foco del cuadro de texto
    }

    /// <summary>
    /// Formatos que se guardan y restauran. Solo datos "planos" (texto, RTF, HTML, archivos, imágenes):
    /// los formatos OLE de Office (objetos incrustados, enlaces, metarchivos, "DataObject"…) NO se copian,
    /// porque volver a ponerlos en el portapapeles hace fallar a Windows (ole32.dll) y cierra la app
    /// (pasaba al copiar en Outlook/Word).
    /// </summary>
    internal static readonly string[] SafeFormats =
    [
        DataFormats.UnicodeText, DataFormats.Text, DataFormats.Rtf, DataFormats.Html,
        DataFormats.FileDrop, DataFormats.Bitmap, "PNG", DataFormats.CommaSeparatedValue,
    ];

    /// <summary>Copia propia de lo que hay en el portapapeles (solo formatos seguros).</summary>
    public static DataObject? BackupClipboard()
    {
        // Otras aplicaciones (Office, gestores de portapapeles…) pueden tener el portapapeles abierto un instante:
        // reintentamos en vez de perder formatos.
        for (int attempt = 0; attempt < 5; attempt++)
        {
            try
            {
                var current = Clipboard.GetDataObject();
                if (current == null) return null;
                var available = current.GetFormats(false);
                var backup = new DataObject();
                foreach (var fmt in SafeFormats)
                {
                    if (!available.Contains(fmt)) continue;
                    for (int i = 0; i < 4; i++)
                    {
                        try
                        {
                            var copy = OwnedCopy(current.GetData(fmt, false));
                            if (copy != null) { backup.SetData(fmt, false, copy); break; }
                        }
                        catch (System.Runtime.InteropServices.ExternalException) { /* ocupado: reintentar */ }
                        catch { break; } // formato que no se puede leer: se ignora
                        Thread.Sleep(25);
                    }
                }
                return backup;
            }
            catch (System.Runtime.InteropServices.ExternalException) { Thread.Sleep(25); }
            catch { return null; }
        }
        return null;
    }

    /// <summary>
    /// Duplica el dato para no guardar referencias a objetos de otra aplicación
    /// (que pueden dejar de existir cuando esa aplicación cambia el portapapeles).
    /// </summary>
    internal static object? OwnedCopy(object? data) => data switch
    {
        string s => s,
        string[] a => a.ToArray(),
        MemoryStream ms => new MemoryStream(ms.ToArray()),
        Stream st => CopyStream(st),
        Image img => new Bitmap(img),
        _ => null, // cualquier otro tipo (objetos COM, etc.) no se guarda
    };

    private static MemoryStream? CopyStream(Stream s)
    {
        try
        {
            var m = new MemoryStream();
            if (s.CanSeek) s.Position = 0;
            s.CopyTo(m);
            m.Position = 0;
            return m;
        }
        catch { return null; }
    }

    public static void RestoreClipboard(DataObject? backup)
    {
        Retry(() =>
        {
            if (backup == null || backup.GetFormats().Length == 0) Clipboard.Clear();
            else Clipboard.SetDataObject(backup, true);
        });
    }

    /// <summary>Simula Ctrl+C y devuelve el texto copiado, o null si no había selección.</summary>
    public static async Task<string?> CopySelectionAsync()
    {
        uint before = Native.GetClipboardSequenceNumber();
        Native.SendCtrlCombo(Keys.C);

        // Esperamos a que la aplicación destino actualice el portapapeles.
        for (int i = 0; i < 40; i++)
        {
            await Task.Delay(15);
            if (Native.GetClipboardSequenceNumber() != before) break;
        }
        if (Native.GetClipboardSequenceNumber() == before) return null;

        await Task.Delay(30); // margen para que termine de escribir todos los formatos
        string? text = null;
        Retry(() => { text = Clipboard.ContainsText() ? Clipboard.GetText() : null; });
        return string.IsNullOrEmpty(text) ? null : text;
    }

    /// <summary>Pone el texto en el portapapeles y simula Ctrl+V sobre la selección.</summary>
    public static async Task PasteTextAsync(string text)
    {
        Retry(() => Clipboard.SetText(text, TextDataFormat.UnicodeText));
        await Task.Delay(30);
        Native.SendCtrlCombo(Keys.V);
        // Algunas apps (navegadores, Electron) leen el portapapeles de forma diferida.
        await Task.Delay(250);
    }

    private static void Retry(Action action)
    {
        for (int i = 0; i < 10; i++)
        {
            try { action(); return; }
            catch (System.Runtime.InteropServices.ExternalException) { Thread.Sleep(20); } // portapapeles bloqueado
        }
    }
}
