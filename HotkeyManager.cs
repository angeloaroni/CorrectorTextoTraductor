namespace CorrectorTexto;

/// <summary>
/// Registra atajos globales con RegisterHotKey. Windows nos avisa solo cuando se pulsan:
/// no hay hook de teclado ni sondeo, así que el consumo en reposo es nulo.
/// </summary>
internal sealed class HotkeyManager : NativeWindow, IDisposable
{
    private readonly Dictionary<int, Action> _handlers = new();
    private int _nextId = 1;

    public HotkeyManager()
    {
        CreateHandle(new CreateParams()); // ventana invisible solo para recibir mensajes
    }

    /// <summary>Registra un atajo tipo "Ctrl+Alt+C". Devuelve false si está ocupado o es inválido.</summary>
    public bool Register(string shortcut, Action handler)
    {
        if (!TryParse(shortcut, out uint mods, out Keys key)) return false;
        int id = _nextId++;
        if (!Native.RegisterHotKey(Handle, id, mods | Native.MOD_NOREPEAT, (uint)key)) return false;
        _handlers[id] = handler;
        return true;
    }

    public void UnregisterAll()
    {
        foreach (var id in _handlers.Keys) Native.UnregisterHotKey(Handle, id);
        _handlers.Clear();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_HOTKEY && _handlers.TryGetValue((int)m.WParam, out var handler))
        {
            handler();
            return;
        }
        base.WndProc(ref m);
    }

    public static bool TryParse(string shortcut, out uint modifiers, out Keys key)
    {
        modifiers = 0;
        key = Keys.None;
        if (string.IsNullOrWhiteSpace(shortcut)) return false;

        foreach (var raw in shortcut.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl": case "control": modifiers |= Native.MOD_CONTROL; break;
                case "alt": modifiers |= Native.MOD_ALT; break;
                case "shift": case "mayús": case "mayus": modifiers |= Native.MOD_SHIFT; break;
                case "win": modifiers |= Native.MOD_WIN; break;
                default:
                    if (raw.Length == 1 && char.IsDigit(raw[0])) { key = Keys.D0 + (raw[0] - '0'); break; }
                    if (!Enum.TryParse(raw, true, out key)) return false;
                    break;
            }
        }
        // Exigimos al menos un modificador para no robar teclas normales.
        return key != Keys.None && modifiers != 0;
    }

    /// <summary>Convierte una pulsación (del formulario de ajustes) a texto "Ctrl+Alt+C".</summary>
    public static string Format(Keys keyData)
    {
        var parts = new List<string>();
        if (keyData.HasFlag(Keys.Control)) parts.Add("Ctrl");
        if (keyData.HasFlag(Keys.Alt)) parts.Add("Alt");
        if (keyData.HasFlag(Keys.Shift)) parts.Add("Shift");
        var k = keyData & Keys.KeyCode;
        if (k is Keys.ControlKey or Keys.Menu or Keys.ShiftKey or Keys.LWin or Keys.RWin or Keys.None)
            return string.Join("+", parts) + (parts.Count > 0 ? "+" : "");
        parts.Add(k is >= Keys.D0 and <= Keys.D9 ? ((char)('0' + (k - Keys.D0))).ToString() : k.ToString());
        return string.Join("+", parts);
    }

    public void Dispose()
    {
        UnregisterAll();
        DestroyHandle();
    }
}
