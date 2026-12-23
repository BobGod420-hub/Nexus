using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.ComponentModel;

record Endpoint(string Path, int Feature, int UsagePage)
{
    public static IEnumerable<Endpoint> Scan()
    {
        HidD_GetHidGuid(out var guid);
        if (CM_Get_Device_Interface_List_SizeW(out int length, ref guid, 0, 0) != 0) yield break;
        var list = new char[length];
        if (CM_Get_Device_Interface_ListW(ref guid, 0, list, length, 0) != 0) yield break;
        foreach (var path in new string(list).ToLowerInvariant().Split('\0'))
        {
            if (!path.Contains("vid_1532") && !path.Contains("vid&00021532") && !path.Contains("vid&00011532")) continue;
            using var h = CreateFileW(path, 0, 3, 0, 3, 0, 0);
            if (!HidD_GetPreparsedData(h, out var p)) continue;
            var caps = new ushort[32];
            try { if (HidP_GetCaps(p, caps) >= 0) yield return new(path, caps[4], caps[1]); }
            finally { HidD_FreePreparsedData(p); }
        }
    }
    public SafeFileHandle Open()
    {
        if (Feature != 91 || UsagePage != 1) throw new IOException("No compatible vendor feature report");
        var h = CreateFileW(Path, 0, 3, 0, 3, 0, 0);
        if (h.IsInvalid) throw new Win32Exception();
        return h;
    }
    [DllImport("hid")] static extern void HidD_GetHidGuid(out Guid g);
    [DllImport("cfgmgr32")] static extern int CM_Get_Device_Interface_List_SizeW(out int n, ref Guid g, nint id, int flags);
    [DllImport("cfgmgr32", CharSet = CharSet.Unicode, ExactSpelling = true)] static extern int CM_Get_Device_Interface_ListW(ref Guid g, nint id, [Out] char[] list, int n, int flags);
    [DllImport("kernel32", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)] static extern SafeFileHandle CreateFileW(string path, uint access, int share, nint sa, int mode, int flags, nint template);
    [DllImport("hid")] static extern bool HidD_GetPreparsedData(SafeFileHandle h, out nint p);
    [DllImport("hid")] static extern bool HidD_FreePreparsedData(nint p);
    [DllImport("hid")] static extern int HidP_GetCaps(nint p, [Out] ushort[] caps);
}
interface IWire
{
    byte[] Exchange(byte group, byte cmd, byte len, params byte[] args);
}
class Wire(SafeFileHandle h) : IWire
{
    [DllImport("hid", SetLastError = true)] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int length);
    [DllImport("hid", SetLastError = true)] static extern bool HidD_GetFeature(SafeFileHandle h, [In, Out] byte[] buf, int length);
    public static byte Check(byte[] b)
    {
        byte x = 0;
        for (int i = 2; i < 88; i++) x ^= b[i];
        return x;
    }
    public static byte[] Frame(byte group, byte command, byte size, params byte[] args)
    {
        if (size > 80 || args.Length > size) throw new ArgumentException();
        var b = new byte[90];
        b[1] = 31; b[5] = size; b[6] = group; b[7] = command;
        args.CopyTo(b, 8); b[88] = Check(b);
        return b;
    }
    public byte[] Exchange(byte group, byte cmd, byte len, params byte[] args)
    {
        byte[] report = [0, .. Frame(group, cmd, len, args)];
        if (!HidD_SetFeature(h, report, 91)) throw new Win32Exception();
        Thread.Sleep(35);
        var answer = new byte[91];
        if (!HidD_GetFeature(h, answer, 91)) throw new Win32Exception();
        return Decode(answer[1..], group, cmd, len);
    }
    public static byte[] Decode(byte[] b, byte group, byte cmd, int len)
    {
        // The Ornata returns only the effect header for spectrum and off.
        if (b.Length == 90 && group == 15 && cmd == 130 && len == 12 && b[5] == 3 && b[8] == 1 && b[9] == 5 && b[10] is 0 or 3 && b[11..88].All(x => x == 0)) len = 3;
        if (b.Length != 90 || b[0] != 2 || b[1] != 31 || b[6] != group || b[7] != cmd ||
           b[88] != Check(b) || b[5] != len || b[2] != 0 || b[3] != 0 || b[4] != 0)
            throw new IOException($"Rejected response to {group:X2}/{cmd:X2}");
        return len == 3 && group == 15 && cmd == 130 ? b[8..20] : b[8..(8 + len)];
    }
}
