static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args.Contains("--test")) return Tests.Run();
        ApplicationConfiguration.Initialize();
        try
        {
            if (Path.GetFileName(Environment.ProcessPath) == "NexusSetup.exe")
            {
                var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Nexus");
                if (MessageBox.Show("Install Nexus in " + dir + " and add a Start menu shortcut?", "Nexus setup", MessageBoxButtons.OKCancel) != DialogResult.OK) return 0;
                Directory.CreateDirectory(dir);
                string target = Path.Combine(dir, "Nexus.exe");
                File.Copy(Environment.ProcessPath!, target, true);
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
                dynamic shortcut = shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "Nexus.lnk"));
                shortcut.TargetPath = target;
                shortcut.Save();
                MessageBox.Show("Open Nexus from Start.", "Setup complete");
                return 0;
            }
            using var mutex = new Mutex(true, @"Local\Nexus.DeviceStudio", out var first);
            if (!first) return 0;
            Application.Run(new Dashboard());
            return 0;
        }
        catch (Exception e) { MessageBox.Show(e.Message, "Nexus"); return 1; }
    }
}
static class Tests
{
    public static int Run()
    {
        int count = 0;
        void Check(bool ok) { if (!ok) throw new Exception("Test " + (count + 1)); count++; }
        void Reject(Action f) { try { f(); } catch { count++; return; } throw new Exception("Invalid input accepted"); }
        try
        {
            var b = Wire.Frame(7, 128, 2);
            Check(b.Length == 90 && b[88] == 0x85 && b[1] == 31 && b[89] == 0);
            b[0] = 2; b[9] = 200; b[88] ^= 200;
            Check(Wire.Decode(b, 7, 128, 2)[1] == 200);
            b[8] ^= 1; Reject(() => Wire.Decode(b, 7, 128, 2));
            Reject(() => Wire.Frame(0, 0, 81));
            var p = new Profile { Stages = "800,1600", ActiveStage = 2, Polling = Rate.Hz500, Mouse = Effect.Static, Sync = true, Bindings = "F7=macro", Macro = "down A;wait 50;up A" };
            Check(Store.Json(Store.Read(Store.Json(p))) == Store.Json(p));
            var plan = new Basilisk().Plan(p).ToArray();
            foreach (var s in plan.Where(s => s.Desired != null)) s.Validate(s.Desired!);
            Check(Convert.ToHexString(plan[0].Desired![..17]) == "0101020003200320000001064006400000");
            Check(plan[2].Desired![0] == 2);
            Check(Convert.ToHexString(new Ornata().Plan(p).Last().Desired!) == "01050100000136DCC2");
            Check(Actions.Map(p.Bindings)[Keys.F7] == "macro");
            var steps = Actions.Parse(p.Macro);
            Check(steps.Count == 3 && steps[1].Delay == 50 && steps[2].Up);
            Check(Actions.Parse("down LButton;up LButton")[0].Key == Keys.LButton);
            Reject(() => Actions.Parse("down A"));
            Reject(() => Actions.Parse("wait -1"));
            Reject(() => Actions.Map("F8=badkey"));
            Reject(() => Store.Read("{\"Stages\":\"19000\"}"));
            using var archive = new MemoryStream();
            using (var zip = new System.IO.Compression.ZipArchive(archive, System.IO.Compression.ZipArchiveMode.Create, true))
            {
                using var xml = new StreamWriter(zip.CreateEntry("mouse.xml").Open());
                xml.Write("<Settings><DPI>1600</DPI><PollingRate>500</PollingRate></Settings>");
            }
            archive.Position = 0;
            var legacy = Legacy.Read(archive);
            Check(legacy.Stages == "1600" && legacy.Polling == Rate.Hz500);
            var folder = Path.Combine(Path.GetTempPath(), "NexusTest-" + Guid.NewGuid());
            var fake = new MockWire(folder);
            var device = new Basilisk();
            var poll = new Profile { Polling = Rate.Hz500 };
            Reject(() => device.Transfer(fake, poll, "Apply", folder, () => true));
            Check(fake.Writes == 0);
            device.Transfer(fake, poll, "Apply", folder, () => false);
            Check(fake.Writes == 1 && fake.Rate == 2 && fake.BackedUp);
            device.Transfer(fake, poll, "Restore", folder, () => false);
            Check(fake.Writes == 2 && fake.Rate == 1);
            fake.IgnoreWrites = true;
            try
            {
                device.Transfer(fake, poll, "Apply", folder, () => false);
                throw new Exception("Unverified write marked successful");
            }
            catch (IOException ex) { Check(ex.Message.Contains("Requested 500 Hz") && ex.Message.Contains("device reported 1000 Hz")); }
            var shortReply = Wire.Frame(15, 130, 3, 1, 5, 3);
            shortReply[0] = 2;
            Check(Wire.Decode(shortReply, 15, 130, 12)[2] == 3);
            shortReply[10] = 1; shortReply[88] = Wire.Check(shortReply);
            Reject(() => Wire.Decode(shortReply, 15, 130, 12));
            shortReply[10] = 3;
            Reject(() => Wire.Decode(shortReply, 15, 130, 12));
            var blue = Wire.Frame(15, 130, 9, 1, 5, 1, 0, 0, 1, 0x41, 0x9B, 0xFF);
            blue[0] = 2;
            var decoded = Wire.Decode(blue, 15, 130, 12);
            Check(blue[88] == 165 && decoded.Length == 12 && Convert.ToHexString(decoded[..9]) == "010501000001419BFF");
            foreach (var offset in new[] { 5, 9, 13, 17 })
            {
                var invalid = blue.ToArray();
                invalid[offset] ^= 1;
                invalid[88] = Wire.Check(invalid);
                Reject(() => Wire.Decode(invalid, 15, 130, 12));
            }
            var effect = new Basilisk().Plan(new()).Last();
            Check(effect.Read(new EffectReply(1)).SequenceEqual(new byte[] { 1, 1, 3, 0, 0, 0 }));
            Reject(() => effect.Read(new EffectReply(8)));
            fake.Rate = 255;
            Reject(() => device.Transfer(fake, poll, "Apply", folder, () => false));
            Check(fake.Writes == 3);
            LightingTests.Run(folder, Check);
            Logitech.ProtocolTests.Run(Check);
            Logitech.FeatureTests.Run(Check);
            foreach (var file in Directory.GetFiles(folder, "*.json")) File.Delete(file);
            Directory.Delete(folder);
            File.WriteAllText("test-result.txt", count + " passed"); return 0;
        }
        catch (Exception e) { File.WriteAllText("test-result.txt", e.ToString()); return 1; }
    }
}


class MockWire(string folder) : IWire
{
    public bool IgnoreWrites;
    public int Writes;
    public byte Rate = 1;
    public bool BackedUp;
    public byte[] Exchange(byte group, byte cmd, byte len, params byte[] args)
    {
        if (group != 0 || len != 1 || cmd is not (5 or 133)) throw new InvalidOperationException();
        if (cmd == 5)
        {
            Writes++;
            BackedUp = Directory.GetFiles(folder, "*.json").Any(file => File.ReadAllText(file).Contains("Polling"));
            if (!IgnoreWrites) Rate = args[0];
        }
        return [Rate];
    }
}

sealed class EffectReply(byte led) : IWire
{
    public byte[] Exchange(byte group, byte cmd, byte len, params byte[] args) => [0, led, 3, 0, 0, 0, 0, 0, 0, 0, 0, 0];
}
