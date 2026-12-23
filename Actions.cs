using System.Runtime.InteropServices;
record Step(Keys Key, bool Up, int Delay);
static class Actions
{
    static Keys Key(string s)
    {
        if (!Enum.TryParse<Keys>(s, true, out var k) || !Enum.IsDefined(k) || (int)k is < 1 or > 254 || k == Keys.Cancel)
            throw new ArgumentException("Unknown key: " + s);
        return k;
    }
    public static List<Step> Parse(string script)
    {
        var result = new List<Step>();
        var held = new HashSet<Keys>();
        foreach (var line in script.Split(['\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var a = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (a.Length == 2 && a[0] == "wait" && int.TryParse(a[1], out var ms) && ms is >= 1 and <= 10000)
                result.Add(new(Keys.None, false, ms));
            else if (a.Length == 2 && a[0] is "down" or "up")
            {
                var k = Key(a[1]);
                if (!(a[0] == "down" ? held.Add(k) : held.Remove(k))) throw new ArgumentException("Unpaired " + line);
                result.Add(new(k, a[0] == "up", 0));
            }
            else throw new ArgumentException("Invalid macro: " + line);
        }
        if (held.Count > 0 || result.Count > 512 || result.Sum(s => s.Delay) > 60000) throw new ArgumentException("Release keys. Limit 512 events / 60 seconds.");
        return result;
    }
    public static Dictionary<Keys, string> Map(string lines)
    {
        var map = new Dictionary<Keys, string>();
        foreach (var line in lines.Split(['\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var a = line.Split('=', StringSplitOptions.TrimEntries);
            if (a.Length != 2) throw new ArgumentException("Use source=action");
            if (a[1] is not ("macro" or "dpi" or "block" or "next")) Key(a[1]);
            map.Add(Key(a[0]), a[1]);
        }
        return map;
    }

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    struct Input { [FieldOffset(0)] public int type; [FieldOffset(8)] public Data data; }
    [StructLayout(LayoutKind.Explicit, Size = 32)]
    struct Data
    {
        [FieldOffset(0)] public ushort key;
        [FieldOffset(4)] public uint keyFlags;
        [FieldOffset(8)] public uint button;
        [FieldOffset(12)] public uint mouseFlags;
    }
    [DllImport("user32")] static extern uint SendInput(uint count, Input[] input, int size);
    static void Send(Keys k, bool up)
    {
        uint mouse = k switch { Keys.LButton => 2, Keys.RButton => 8, Keys.MButton => 32, Keys.XButton1 or Keys.XButton2 => 128, _ => 0 };
        bool extended = (int)k is >= 33 and <= 46 or >= 166 and <= 183 || k is Keys.RControlKey or Keys.RMenu or Keys.LWin or Keys.RWin;
        var i = mouse == 0 ? new Input { type = 1, data = new() { key = (ushort)k, keyFlags = (up ? 2u : 0) | (extended ? 1u : 0) } } :
            new Input { data = new() { mouseFlags = mouse * (up ? 2u : 1), button = mouse == 128 ? k == Keys.XButton1 ? 1u : 2u : 0 } };
        if (SendInput(1, [i], Marshal.SizeOf<Input>()) != 1) throw new IOException("Windows refused input");
    }
    static bool playing;
    public static async Task Play(List<Step> script)
    {
        if (playing) return;
        playing = true;
        var held = new HashSet<Keys>();
        try
        {
            foreach (var s in script)
                if (s.Delay > 0) await Task.Delay(s.Delay);
                else { Send(s.Key, s.Up); if (s.Up) held.Remove(s.Key); else held.Add(s.Key); }
        }
        finally
        {
            playing = false;
            foreach (var key in held) try { Send(key, true); } catch (IOException) { }
        }
    }
    public static bool Playing => playing;
    public static Task Tap(string name) => Play(Parse($"down {name};up {name}"));
}
class Hooks : IDisposable
{
    delegate nint Callback(int code, nint msg, nint data);
    [DllImport("user32")] static extern nint SetWindowsHookExW(int id, Callback callback, nint module, int thread);
    [DllImport("user32")] static extern bool UnhookWindowsHookEx(nint hook);
    [DllImport("user32")] static extern nint CallNextHookEx(nint hook, int code, nint msg, nint data);
    [DllImport("user32")] public static extern nint GetForegroundWindow();
    [DllImport("user32")] public static extern int GetWindowThreadProcessId(nint hwnd, out int pid);
    [DllImport("kernel32")] static extern nint GetModuleHandleW(nint name);
    readonly Callback keyboard, mouse;
    readonly nint kh, mh;
    readonly HashSet<Keys> suppressed = [];
    public Dictionary<Keys, string> Map = [];
    public bool Game;
    public bool Suspended;
    public Hooks(Form form, Action<string> run)
    {
        nint Handle(int code, nint msg, nint data, bool pointer)
        {
            if (code >= 0 && (Marshal.ReadInt32(data, pointer ? 12 : 8) & (pointer ? 1 : 16)) == 0)
            {
                Keys key = pointer ? (int)msg switch
                {
                    513 or 514 => Keys.LButton,
                    516 or 517 => Keys.RButton,
                    519 or 520 => Keys.MButton,
                    523 or 524 => Marshal.ReadInt16(data, 10) == 1 ? Keys.XButton1 : Keys.XButton2,
                    _ => Keys.None
                } : (Keys)Marshal.ReadInt32(data);
                if (key != Keys.None)
                {
                    bool up = (int)msg is 257 or 261 or 514 or 517 or 520 or 524;
                    if (up && suppressed.Remove(key)) return 1;
                    if (!up && key == Keys.F12)
                    {
                        Suspended = true;
                        form.BeginInvoke(() => run("disable"));
                        return 0;
                    }
                    if (!up && !Suspended && GetForegroundWindow() != form.Handle)
                    {
                        var action = Game && key is Keys.LWin or Keys.RWin ? "block" : Map.GetValueOrDefault(key);
                        if (action != null)
                        {
                            if (suppressed.Add(key) && action != "block") form.BeginInvoke(() => run(action));
                            return 1;
                        }
                    }
                }
            }
            return CallNextHookEx(0, code, msg, data);
        }
        keyboard = (c, m, d) => Handle(c, m, d, false);
        mouse = (c, m, d) => Handle(c, m, d, true);
        kh = SetWindowsHookExW(13, keyboard, GetModuleHandleW(0), 0);
        mh = SetWindowsHookExW(14, mouse, GetModuleHandleW(0), 0);
        if (kh == 0 || mh == 0) { Dispose(); throw new IOException("Could not enable input hooks"); }
    }
    public void Dispose() { UnhookWindowsHookEx(kh); UnhookWindowsHookEx(mh); }
}


