[Flags]
enum Features { Lighting=1, Battery=2, Dpi=4, Polling=8, Sleep=16, Scroll=32, Buttons=64, Keyboard=128, Receiver=256, Profiles=512 }
record Reading(string Text, int Value=0, int[]? Stages=null, int? Rgb=null);

interface IDevice
{
    string Name { get; }
    string Vendor { get; }
    Features Capabilities { get; }
    IReadOnlyList<Effect> Effects { get; }
    IEnumerable<string> Settings { get; }
    bool HasChanges(Profile profile);
    Endpoint? Find(Endpoint[] endpoints);
    bool Blocked();
    string Run(Endpoint endpoint,Profile profile,string operation,Action<string,Reading>? report=null);
}
interface IBatteryDevice { int Battery(Endpoint endpoint); }
static class Plugins
{
    public static readonly IDevice[] Fixed = [new Basilisk(),new Ornata()];
    public static readonly HashSet<int> Vendors = [0x1532,0x046d,0x17ef];
}
