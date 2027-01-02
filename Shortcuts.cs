using System.Runtime.InteropServices;
using System.Windows.Input;

static class Shortcuts
{
    public static bool Mouse(Keys key) => (key & Keys.KeyCode) is
        Keys.LButton or Keys.RButton or Keys.MButton or Keys.XButton1 or Keys.XButton2;

    public static bool Allowed(Keys key, bool twice=false)
    {
        if (twice && (key & ~Keys.Shift)==Keys.Oemtilde) return true;
        var code = key & Keys.KeyCode;
        if ((key & ~(Keys.Control | Keys.Alt | Keys.Shift | Keys.KeyCode)) != 0) return false;
        if (code is Keys.LButton or Keys.RButton) return (key & Keys.Modifiers) != 0;
        if (Mouse(key) || code is Keys.CapsLock or Keys.PageUp or Keys.PageDown or Keys.Home or Keys.End
            or Keys.Insert or Keys.Pause or Keys.Scroll or Keys.Left or Keys.Right or Keys.Up or Keys.Down
            or >= Keys.F1 and <= Keys.F11 or >= Keys.F13 and <= Keys.F24
            or >= Keys.NumPad0 and <= Keys.Divide) return true;
        // Ctrl+C is emitted by the selection command itself.
        if (key == (Keys.Control | Keys.C) || (key & (Keys.Control | Keys.Alt)) == 0) return false;
        return code is >= Keys.A and <= Keys.Z or >= Keys.D0 and <= Keys.D9
            or Keys.Space or Keys.Tab or Keys.Enter or Keys.Back or Keys.Delete
            or >= Keys.OemSemicolon and <= Keys.Oemtilde or >= Keys.OemOpenBrackets and <= Keys.OemQuotes
            or Keys.Oem102;
    }

    public static string Label(Keys key)
    {
        if (key == Keys.None) return "Отключено";
        var label = (key & Keys.KeyCode) switch
        {
            Keys.PageDown => "Page Down",
            Keys.CapsLock => "Caps Lock",
            Keys.Oemtilde => "~ / Ё",
            Keys.PageUp => "Page Up",
            Keys.LButton => "ЛКМ",
            Keys.RButton => "ПКМ",
            Keys.MButton => "Мышь 3",
            Keys.XButton1 => "Мышь 4",
            Keys.XButton2 => "Мышь 5",
            _ => null
        };
        if (label == null) return new KeysConverter().ConvertToString(key)!;
        return (key.HasFlag(Keys.Control) ? "Ctrl+" : "") + (key.HasFlag(Keys.Alt) ? "Alt+" : "")
            + (key.HasFlag(Keys.Shift) ? "Shift+" : "") + label;
    }

    public static Keys Button(MouseButton button) => button switch
    {
        MouseButton.Left => Keys.LButton,
        MouseButton.Right => Keys.RButton,
        MouseButton.Middle => Keys.MButton,
        MouseButton.XButton1 => Keys.XButton1,
        MouseButton.XButton2 => Keys.XButton2,
        _ => Keys.None
    };
}

// Installed only while at least one mouse binding is active. The hook runs on
// the message loop thread. Clipboard and playback work happen after PostMessage.
sealed class MouseShortcuts : IDisposable
{
    public const int MessageId = 0x8001;
    delegate nint MouseProc(int code, nint message, nint data);
    [DllImport("user32.dll", SetLastError=true)]
    static extern nint SetWindowsHookExW(int type, MouseProc callback, nint module, uint thread);
    [DllImport("user32.dll")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32.dll")] static extern nint CallNextHookEx(nint hook, int code, nint message, nint data);
    [DllImport("user32.dll")] static extern short GetAsyncKeyState(Keys key);
    [DllImport("kernel32.dll")] static extern nint GetModuleHandleW(nint name);
    [DllImport("user32.dll")] static extern bool PostMessageW(nint hwnd, int message, nint wParam, nint lParam);

    readonly MouseProc callback;
    readonly nint target;
    readonly HashSet<Keys> swallowed = [];
    nint hook;
    public HashSet<Keys> Bindings { get; private set; } = [];
    public Func<bool>? Capturing { get; set; }

    public MouseShortcuts(nint target)
    {
        this.target = target;
        callback = OnMouse;
    }

    public void Configure(HashSet<Keys> bindings)
    {
        if (bindings.Count > 0 && hook == 0)
        {
            hook = SetWindowsHookExW(14, callback, GetModuleHandleW(0), 0);
            if (hook == 0) throw new InvalidOperationException(
                $"Не удалось включить кнопки мыши (ошибка Windows {Marshal.GetLastWin32Error()}).");
        }
        Bindings = bindings;
        if (bindings.Count == 0) Dispose();
    }

    internal static Keys Decode(int msg, int data) => msg switch
    {
        0x201 or 0x202 => Keys.LButton,
        0x204 or 0x205 => Keys.RButton,
        0x207 or 0x208 => Keys.MButton,
        0x20B or 0x20C => (data >>> 16) switch { 1 => Keys.XButton1, 2 => Keys.XButton2, _ => Keys.None },
        _ => Keys.None
    };

    static bool Down(Keys key) => GetAsyncKeyState(key) < 0;
    nint OnMouse(int code, nint message, nint data)
    {
        int msg = (int)message;
        if (code == 0 && msg is 0x201 or 0x202 or 0x204 or 0x205 or 0x207 or 0x208 or 0x20B or 0x20C)
        {
            // MSLLHOOKSTRUCT begins with POINT followed by mouseData and flags.
            if ((Marshal.ReadInt32(data, 12) & 1) == 0)
            {
                var button = Decode(msg, Marshal.ReadInt32(data, 8));
                if (msg is 0x202 or 0x205 or 0x208 or 0x20C)
                {
                    if (swallowed.Remove(button)) return 1;
                }
                else if (button != Keys.None && Capturing?.Invoke() != true && !Down(Keys.LWin) && !Down(Keys.RWin))
                {
                    var key = button;
                    if (Down(Keys.ControlKey)) key |= Keys.Control;
                    if (Down(Keys.Menu)) key |= Keys.Alt;
                    if (Down(Keys.ShiftKey)) key |= Keys.Shift;
                    if (Bindings.Contains(key) && PostMessageW(target, MessageId, (int)key, 0))
                    {
                        swallowed.Add(button);
                        return 1;
                    }
                }
            }
        }
        return CallNextHookEx(hook, code, message, data);
    }

    public void Dispose()
    {
        if (hook != 0) UnhookWindowsHookEx(hook);
        hook = 0;
        swallowed.Clear();
    }
}
