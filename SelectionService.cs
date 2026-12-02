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

    /// <summary>Copia del portapapeles actual (todos los formatos que se puedan leer).</summary>
    public static DataObject? BackupClipboard()
    {
        try
        {
            var current = Clipboard.GetDataObject();
            if (current == null) return null;
            var backup = new DataObject();
            foreach (var fmt in current.GetFormats(false))
            {
                try
                {
                    var data = current.GetData(fmt, false);
                    if (data != null) backup.SetData(fmt, false, data);
                }
                catch { /* algunos formatos no se pueden leer; se ignoran */ }
            }
            return backup;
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
