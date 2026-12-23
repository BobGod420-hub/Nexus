using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;

enum Effect { Unchanged = -1, Off, Static, Breathing, Spectrum, Wave, Reactive }
enum Rate { Unchanged = 0, Hz125 = 125, Hz500 = 500, Hz1000 = 1000 }
class Profile
{
    [Category("1   Automation"), Description("Foreground executable, e.g. notepad.exe. Leave blank for manual use.")]
    public string ApplicationName { get; set; } = "";
    [Category("2   Basilisk"), Description("One to five comma-separated values, 100–18000. Blank skips stages and DPI.")]
    public string Stages { get; set; } = "";
    [Category("2   Basilisk")] public int ActiveStage { get; set; } = 1;
    [Category("2   Basilisk"), Description("Local stage colors in order. Enable FollowStage to use for static light.")]
    public string Colors { get; set; } = "36DCC2,419BFF,BC74FF,FFA838,FF5864";
    [Category("2   Basilisk")] public bool FollowStage { get; set; }
    [Category("2   Basilisk")] public Rate Polling { get; set; }
    [Category("2   Basilisk"), Description("0 skips. Valid range 60–900 seconds.")]
    public int SleepSeconds { get; set; }
    [Category("3   Lighting")] public Effect Mouse { get; set; } = Effect.Unchanged;
    [Category("3   Lighting")] public string MouseRgb { get; set; } = "36DCC2";
    [Category("3   Lighting"), Description("-1 skips. Range 0–100.")]
    public int MouseBrightness { get; set; } = -1;
    [Category("3   Lighting")] public bool Sync { get; set; }
    [Category("3   Lighting")] public Effect Keyboard { get; set; } = Effect.Unchanged;
    [Category("3   Lighting")] public string KeyboardRgb { get; set; } = "419BFF";
    [Category("3   Lighting"), Description("-1 skips. Range 0–100.")]
    public int KeyboardBrightness { get; set; } = -1;
    [Category("4   Windows input"), Description("Block Windows keys while mappings are enabled.")]
    public bool GameMode { get; set; }
    [Browsable(false)] public string Bindings { get; set; } = "";
    [Browsable(false)] public string Macro { get; set; } = "";
    [Browsable(false)] public Dictionary<string,Dictionary<string,int>> DeviceValues {get;set;}=new();
    public int[] Values() => Stages.Length == 0 ? [] : Stages.Split(',').Select(int.Parse).ToArray();
    public string ColorForMouse() => FollowStage ? Colors.Split(',')[ActiveStage - 1] : MouseRgb;
    public void Validate()
    {
        if(DeviceValues==null||DeviceValues.Values.Any(d=>d==null))throw new InvalidDataException("Invalid device profile");
        var v = Values();
        if (v.Length > 5 || v.Any(x => x < 100 || x > 18000) || ActiveStage < 1 || ActiveStage > Math.Max(1, v.Length)
            || SleepSeconds != 0 && (SleepSeconds < 60 || SleepSeconds > 900)
            || MouseBrightness is < -1 or > 100 || KeyboardBrightness is < -1 or > 100
            || !Enum.IsDefined(Polling) || !Enum.IsDefined(Mouse) || !Enum.IsDefined(Keyboard)
            || ApplicationName == null || Colors.Split(',').Length < v.Length)
            throw new InvalidDataException("Check stage count, DPI, sleep and brightness ranges.");
        foreach (var c in Colors.Split(',').Append(MouseRgb).Append(KeyboardRgb).Append(ColorForMouse()))
            if (Convert.FromHexString(c).Length != 3) throw new InvalidDataException("Use RRGGBB colors.");
        Actions.Parse(Macro);
        Actions.Map(Bindings);
    }
}
static class Store
{
    public static readonly string Root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Nexus");
    public static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Converters = { new JsonStringEnumConverter() }, UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow };
    public static string Json<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static Profile Read(string json)
    {
        var p = JsonSerializer.Deserialize<Profile>(json, Options) ?? throw new InvalidDataException();
        p.Validate();
        return p;
    }
    public static void Save(string file, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file + ".tmp", json);
        File.Move(file + ".tmp", file, true);
    }
    public static string FileFor(string name)
    {
        if (!System.Text.RegularExpressions.Regex.IsMatch(name, @"\A[\w -]{1,48}\z") || name.Trim() != name)
            throw new ArgumentException("Profile names use letters, numbers, spaces, - or _.");
        return Path.Combine(Root, "Profiles", name + ".json");
    }
}
