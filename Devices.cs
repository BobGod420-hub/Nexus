using System.Buffers.Binary;
using System.Diagnostics;
using System.Text.Json;


record Setting(string Name, byte Group, byte Id, byte Size, byte[] Prefix, byte[]? Desired)
{
    public byte[] Read(IWire w)
    {
        var a = w.Exchange(Group, (byte)(Id | 128), Size, Prefix);
        // 00B9 echoes storage 00 for the wheel. 02A2 omits the single-color
        // breathing selector, but returns the actual color count and RGB.
        if (Name == "Effect" && Prefix[1] == 1 && a[0] == 0 && a[1] == 1) a[0] = 1;
        if (Name == "Effect" && a is [1, 5, 2, 0, 0, 1, _, _, _, 0, 0, 0]) a[3] = 1;
        if (Name == "Effect") a = a[..(a[2] == 2 && a[5] == 2 ? 12 : a[2] is 1 or 2 or 5 ? 9 : 6)];
        Validate(a);
        return a;
    }
    public void Validate(byte[] a)
    {
        if (!a.AsSpan().StartsWith(Prefix) || !(Name switch
        {
            "Effect" => a.Length >= 6 && a[2] switch
            {
                0 or 3 or 4 => a.Length == 6,
                1 or 5 => a.Length == 9 && a[5] == 1,
                2 => a.Length == 9 && a[5] == 1 || a.Length == 12 && a[5] == 2,
                _ => false
            },
            "Polling" => a.Length == 1 && a[0] is 1 or 2 or 8,
            "Sleep" => a.Length == 2 && Number(a) is >= 60 and <= 900,
            "DPI" => a.Length == 7 && ValidPair(a[1..]),
            "Stages" => a.Length == 38 && a[2] is >= 1 and <= 5 && a[3] <= 1 && a[1] >= a[3] && a[1] < a[2] + a[3] &&
                Enumerable.Range(0, a[2]).All(i => a[3 + i * 7] == i + a[3] && ValidPair(a[(4 + i * 7)..])),
            "Brightness" => a.Length == 3,
            _ => false
        }))
            throw new IOException("Unknown state for " + Name);
    }
    public static int Number(byte[] a) => BinaryPrimitives.ReadUInt16BigEndian(a);
    static bool ValidPair(byte[] a) => Number(a) is >= 100 and <= 18000 && Number(a[2..]) is >= 100 and <= 18000;
    public Reading ReadingFor(byte[] a) => Name switch {
        "Stages" => new(Describe(a),a[1]-a[3]+1,Enumerable.Range(0,a[2]).Select(i=>Number(a[(4+7*i)..])).ToArray()),
        "Polling" => new(Describe(a),1000/a[0]),
        "Brightness" => new(Describe(a),(int)Math.Round(a[2]/2.55)),
        "Sleep" => new(Describe(a),Number(a)),
        "Effect" => new(Describe(a),a[2],Rgb:a.Length>=9 ? a[6]<<16|a[7]<<8|a[8] : null),
        _=>new(Describe(a))
    };
    public string Describe(byte[] a) => Name switch
    {
        "Stages" => string.Join(", ", Enumerable.Range(0, a[2]).Select(i => Number(a[(4 + i * 7)..]))) + " • active " + (a[1] - a[3] + 1),
        "DPI" => Number(a[1..]) + " × " + Number(a[3..]),
        "Brightness" => Math.Round(a[2] / 2.55) + "%",
        "Effect" => ((Effect)a[2]).ToString() + (a.Length >= 9 ? " #" + Convert.ToHexString(a[6..9]) : ""),
        "Sleep" => Number(a) + " s",
        _ => 1000 / a[0] + " Hz"
    };
}
abstract class RazerDevice(string name, string match, Features flags, byte led, byte brightness) : IDevice
{
    public abstract IReadOnlyList<Effect> Effects { get; }
    public string Name => name;
    public string Vendor => "Razer";
    public bool Blocked() => Conflict();
    public IEnumerable<string> Settings => Plan(new()).Select(k=>k.Name);
    public bool HasChanges(Profile p) => Plan(p).Any(k=>k.Desired!=null);
    string IDevice.Run(Endpoint e,Profile p,string action,Action<string,Reading>? report) =>
        Run(e,p,action,(k,v)=>report?.Invoke(k.Name,k.ReadingFor(v)));
    public Features Capabilities => flags;
    public Endpoint? Find(Endpoint[] all) => all.SingleOrDefault(e => e.Path.Contains(match) && e.Feature == 91 && e.UsagePage == 1);
    public static bool Conflict()
    {
        foreach (var n in new[] { "RazerAppEngine", "Razer Synapse", "Razer Synapse 3", "Razer Synapse Service", "RzSynapse", "Razer Central" })
        {
            var processes = Process.GetProcessesByName(n);
            foreach (var p in processes) p.Dispose();
            if (processes.Length > 0) return true;
        }
        return false;
    }
    public virtual IEnumerable<Setting> Plan(Profile p)
    {
        bool m = Capabilities.HasFlag(Features.Dpi) || p.Sync;
        var mode = m ? p.Mouse : p.Keyboard;
        var rgb = Convert.FromHexString(m ? p.ColorForMouse() : p.KeyboardRgb);
        var level = m ? p.MouseBrightness : p.KeyboardBrightness;
        byte[]? effect = mode switch
        {
            Effect.Unchanged => null,
            Effect.Static => [1, led, 1, 0, 0, 1, .. rgb],
            Effect.Breathing => [1, led, 2, 1, 0, 1, .. rgb],
            Effect.Reactive => [1, led, 5, 0, 2, 1, .. rgb],
            Effect.Wave => [1, led, 4, 1, 40, 0],
            _ => [1, led, (byte)mode, 0, 0, 0]
        };
        yield return new("Brightness", 15, 4, 3, [1, brightness], level < 0 ? null : [1, brightness, (byte)((level * 255 + 50) / 100)]);
        yield return new("Effect", 15, 2, 12, [1, led], effect);
    }
    readonly object gate = new();
    public int Battery(Endpoint e)
    {
        lock (gate) return BatteryCore(e);
    }
    static int BatteryCore(Endpoint e)
    {
        using var h = e.Open();
        return (int)Math.Round(new Wire(h).Exchange(7, 128, 2)[1] * 100.0 / 255);
    }
    public string Run(Endpoint e, Profile p, string action, Action<Setting, byte[]>? report = null)
    {
        lock (gate) return ApplyCore(e, p, action, report);
    }
    string ApplyCore(Endpoint e, Profile p, string action, Action<Setting, byte[]>? report = null)
    {
        if (Conflict()) throw new IOException("Exit Synapse and Razer App Engine first.");
        using var h = e.Open();
        return Transfer(new Wire(h), p, action, Path.Combine(Store.Root, "Backups", Name), Conflict, report);
    }
    internal string Transfer(IWire w, Profile p, string action, string folder, Func<bool> blocked, Action<Setting, byte[]>? report = null)
    {
        p.Validate();
        var log = new List<string>();
        var settings = Plan(p).ToArray();
        var before = new Dictionary<string, byte[]>();
        var original = new Dictionary<string, byte[]>();
        if (action == "Restore")
        {
            foreach (var file in Directory.GetFiles(folder, "*.json").Order())
                foreach (var pair in JsonSerializer.Deserialize<Dictionary<string, byte[]>>(File.ReadAllText(file))!)
                    original.TryAdd(pair.Key, pair.Value);
        }
        var changes = new List<(Setting key, byte[] value)>();
        var errors = new List<string>();
        var done = new List<string>();
        bool dpiBlocked = false;
        foreach (var key in settings)
        {
            var target = action == "Restore" ? original.GetValueOrDefault(key.Name) : key.Desired;
            if (action != "Read" && target == null) continue;
            try
            {
                if (action == "Restore" && target != null)
                {
                    // Upgrade earlier snapshots of the mouse broadcast LED to the wheel.
                    if (key.Name == "Effect" && led == 1 && target is [1, 0, ..]) target[1] = 1;
                    if (key.Name == "Effect" && led == 5 && target is [1, 5, 2, 0, 0, 1, _, _, _]) target[3] = 1;
                }
                if (key.Name == "Effect" && target is { Length: >= 3 } && !Effects.Contains((Effect)target[2]))
                    throw new IOException($"0F/02 • {(Effect)target[2]} is not supported on {Name}. No effect sent.");
                var old = key.Read(w);
                report?.Invoke(key, old);
                log.Add(key.Name + "   " + key.Describe(old));
                if (action == "Read" || target == null) continue;
                if (key.Name == "Stages" && action != "Restore" && old[3] == 1)
                {
                    target[1]++;
                    for (int i = 0; i < target[2]; i++) target[3 + 7 * i]++;
                }
                key.Validate(target);
                before.Add(key.Name, old);
                if (!old.SequenceEqual(target) || key.Name == "DPI" && changes.Any(c => c.key.Name == "Stages"))
                    changes.Add((key, target));
                else done.Add($"{key.Name} already matches {key.Describe(old)}");
            }
            catch (Exception ex)
            {
                if (action == "Read") log.Add(key.Name + "   " + ex.Message);
                else
                {
                    errors.Add($"{key.Name} skipped • {ex.Message}");
                    if (key.Name is "Stages" or "DPI") dpiBlocked = true;
                }
            }
        }
        if (action == "Read") return string.Join(Environment.NewLine, log);
        if (changes.Count > 0)
        {
            Directory.CreateDirectory(folder);
            var backup = Path.Combine(folder, DateTime.UtcNow.ToString("yyyyMMddHHmmssfffffff") + ".json");
            Store.Save(backup, Store.Json(before));
        }
        foreach (var (key, value) in changes)
        {
            if (blocked())
            {
                errors.Add("Synapse detected. Remaining writes paused.");
                break;
            }
            if (dpiBlocked && key.Name is "Stages" or "DPI")
            {
                errors.Add($"{key.Name} skipped • dependent DPI step failed");
                continue;
            }
            try
            {
                w.Exchange(key.Group, key.Id, (byte)value.Length, value);
                var actual = key.Read(w);
                report?.Invoke(key, actual);
                if (!actual.SequenceEqual(value)) throw new IOException($"Requested {key.Describe(value)} • device reported {key.Describe(actual)} ({Convert.ToHexString(actual)})");
                done.Add($"Verified {key.Name} {key.Describe(actual)}");
            }
            catch (Exception ex)
            {
                errors.Add($"{key.Name} failed • {ex.Message}");
                if (key.Name == "Stages") dpiBlocked = true;
            }
        }
        if (errors.Count != 0) throw new ApplyException(errors, done);
        return done.Count == 0 ? "No settings selected" : string.Join(Environment.NewLine, done);
    }
}
sealed class ApplyException(List<string> errors, List<string> done)
    : IOException((done.Count > 0 ? "Partial success • " : "") + errors[0] +
        (done.Count > 0 ? " • " + done[0] : ""))
{
    public IEnumerable<string> Steps => errors.Concat(done);
}
sealed class Ornata() : RazerDevice("Ornata V3 X", "vid_1532&pid_02a2&mi_02", Features.Lighting, 5, 5)
{
    public override IReadOnlyList<Effect> Effects { get; } = [Effect.Static, Effect.Breathing, Effect.Spectrum, Effect.Off];
}
sealed class Basilisk() : RazerDevice("Basilisk V3 X", "vid_1532&pid_00b9&mi_00", Features.Lighting | Features.Battery | Features.Sleep | Features.Polling | Features.Dpi, 1, 1), IBatteryDevice
{
    public override IReadOnlyList<Effect> Effects { get; } = [Effect.Static, Effect.Breathing, Effect.Spectrum, Effect.Wave, Effect.Reactive, Effect.Off];
    public override IEnumerable<Setting> Plan(Profile p)
    {
        var v = p.Values();
        byte[]? table = null, current = null;
        if (v.Length > 0)
        {
            table = new byte[38]; table[0] = 1; table[1] = (byte)(p.ActiveStage - 1); table[2] = (byte)v.Length;
            for (int i = 0; i < v.Length; i++)
            {
                byte hi = (byte)(v[i] >> 8), lo = (byte)v[i];
                byte[] row = [(byte)i, hi, lo, hi, lo, 0, 0];
                row.CopyTo(table, 3 + 7 * i);
                if (i == p.ActiveStage - 1) current = [1, .. row[1..]];
            }
        }
        yield return new("Stages", 4, 6, 38, [1], table);
        yield return new("DPI", 4, 5, 7, [1], current);
        yield return new("Polling", 0, 5, 1, [], p.Polling == 0 ? null : [(byte)(1000 / (int)p.Polling)]);
        yield return new("Sleep", 7, 3, 2, [], p.SleepSeconds == 0 ? null : [(byte)(p.SleepSeconds >> 8), (byte)p.SleepSeconds]);
        foreach (var s in base.Plan(p)) yield return s;
    }
}
