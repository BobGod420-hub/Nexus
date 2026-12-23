using System.Diagnostics;
using Microsoft.Win32;

partial class Dashboard : Form
{
    readonly IDevice[] devices = Plugins.Fixed;
    readonly NotifyIcon tray = new() { Icon = SystemIcons.Application, Text = "Nexus", Visible = true };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 750 }, animate = new() { Interval = 80 };
    readonly Dictionary<string, Profile> profiles = new(StringComparer.OrdinalIgnoreCase);
    readonly string last = Path.Combine(Store.Root, "active.txt");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    Hooks? hooks;
    Profile p = new();
    string name = "Default", baseline = "Default", foreground = "", battery = "—";
    bool asleep, exit, conflict = true, low, automatic, startup, recording, dirty, drawer, bt, ready, polling;
    int page, tab, zone = 4, palette = -1, scroll;
    DateTime nextBattery;
    readonly bool[] online = [false, false];
    readonly Dictionary<string, Reading>[] actual = [new(), new()];
    readonly List<string> history = [];
    string status = "Looking for devices…";
    bool error;
    Action? retry;
    int pending;
    readonly Dictionary<string, (string message, Action retry)> failures = [];
    readonly Dictionary<string, string> running = [];
    readonly SemaphoreSlim io = new(1);
    readonly Dictionary<string, CancellationTokenSource> debounce = [];
    public Dashboard()
    {
        Text = "Nexus"; DoubleBuffered = true; ResizeRedraw = true; BackColor = bg;
        AutoScaleMode = AutoScaleMode.None; StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new(920, 625); ClientSize = new(W, H);
        if (Screen.PrimaryScreen?.WorkingArea is Rectangle bounds && Height > bounds.Height)
            ClientSize = new((bounds.Height - 46) * W / H, bounds.Height - 46);
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        startup = key?.GetValue("Nexus") != null;
        profiles["Default"] = new();
        var dir = Path.GetDirectoryName(Store.FileFor("Default"))!;
        if (Directory.Exists(dir)) foreach (var f in Directory.GetFiles(dir, "*.json"))
            try { profiles[Path.GetFileNameWithoutExtension(f)] = Store.Read(File.ReadAllText(f)); }
            catch (Exception e) { Notice("Skipped " + Path.GetFileName(f) + " • " + e.Message, true); }
        if (File.Exists(last) && profiles.ContainsKey(File.ReadAllText(last))) baseline = File.ReadAllText(last);
        name = baseline; p = Clone(profiles[name]);
        tray.ContextMenuStrip = new();
        tray.ContextMenuStrip.Items.Add("Open Nexus", null, (_, _) => Reveal());
        tray.ContextMenuStrip.Items.Add("Disable mappings", null, (_, _) => Mappings(false));
        tray.ContextMenuStrip.Items.Add("Exit", null, (_, _) => { exit = true; Close(); });
        tray.DoubleClick += (_, _) => Reveal();
        FormClosing += (_, e) =>
        {
            if (e.CloseReason != CloseReason.UserClosing) return;
            if (!exit) { e.Cancel = true; Hide(); return; }
            if (pending > 0 || Actions.Playing) { e.Cancel = true; exit = false; Reveal(); Notice("Wait for pending actions to finish before exiting.", true); return; }
            if (!Discard()) { e.Cancel = true; exit = false; }
        };
        FormClosed += (_, _) => { timer.Stop(); animate.Stop(); hooks?.Dispose(); tray.Dispose(); foreach (var f in fonts.Values) f.Dispose(); };
        timer.Tick += (_, _) => Poll();
        animate.Tick += (_, _) => { if (Visible && WindowState != FormWindowState.Minimized && (pending > 0 || tab == 1 && page is 1 or 2 && palette < 0)) Invalidate(); };
        Shown += async (_, _) =>
        {
            if (Environment.GetCommandLineArgs().Contains("--tray")) Hide();
            Poll(); timer.Start(); animate.Start();
            if (Environment.GetCommandLineArgs().Contains("--benchmark"))
            {
                await Task.Delay(5000);
                using var process = Process.GetCurrentProcess();
                var start = process.TotalProcessorTime;
                var clock = Stopwatch.StartNew();
                await Task.Delay(30000);
                process.Refresh();
                var cpu = (process.TotalProcessorTime - start).TotalSeconds * 100 / clock.Elapsed.TotalSeconds;
                File.WriteAllText("idle.txt", $"Logitech {logi.Count} paused {logiPaused} USB {online[0]}/{online[1]} conflict {conflict} battery {battery} | {cpu:F3}% one core | {cpu / Environment.ProcessorCount:F3}% system | {process.WorkingSet64 / 1048576d:F1} MiB WS | {process.PrivateMemorySize64 / 1048576d:F1} MiB private");
                exit = true; Close();
            }
        };
    }
    void Reveal() { Show(); WindowState = FormWindowState.Normal; Activate(); }
    static Profile Clone(Profile profile) => Store.Read(Store.Json(profile));
    void Notice(string msg, bool failed = false, Action? again = null)
    {
        status = DateTime.Now.ToString("HH:mm:ss") + "    " + msg; error = failed; retry = again;
        history.Insert(0, status); if (history.Count > 250) history.RemoveRange(250, history.Count - 250);
        Invalidate();
    }
    void Modified(string message = "Profile modified") { dirty = true; Notice(message); }
    bool Discard() => !dirty || MessageBox.Show(this, "Discard unsaved changes to " + name + "?", "Nexus", MessageBoxButtons.YesNo) == DialogResult.Yes;
    void Save(bool rename = false)
    {
        var n = rename ? Ask("Save profile as", name) : name;
        if (n == null) return;
        var copy = Clone(p);
        Store.Save(Store.FileFor(n), Store.Json(copy)); profiles[n] = copy;
        name = baseline = n; Store.Save(last, n); dirty = false; Notice("Saved " + n);
    }
    void Profiles()
    {
        var menu = new ContextMenuStrip { BackColor = card, ForeColor = ink, ShowImageMargin = false };
        foreach (var n in profiles.Keys) menu.Items.Add(n, null, (_, _) => Safe(() => Switch(n, true)));
        menu.Items.Add("Save as…", null, (_, _) => Safe(() => Save(true)));
        menu.Closed += (_, _) => menu.Dispose(); menu.Show(Cursor.Position);
    }
    void Switch(string n, bool manual)
    {
        if (pending != 0) throw new IOException("Wait for the current write to finish.");
        if (!Discard()) return;
        if (manual) { Store.Save(last, n); baseline = n; }
        failures.Clear(); name = n; p = Clone(profiles[n]); dirty = false; Configure(); ApplyProfile();
    }
    void ApplyProfile()
    {
        for (int i = 0; i < 2; i++) if (devices[i].HasChanges(p)) Queue(i, "Profile", Clone(p));
        ApplyLogitech();
        if (pending == 0) Notice("Local profile active • " + name);
    }
    void Import()
    {
        using var dialog = new OpenFileDialog { Filter = "Nexus JSON|*.json|Synapse 3 archive|*.synapse3" };
        if (pending > 0) throw new IOException("Wait for pending writes before importing.");
        if (!Discard() || dialog.ShowDialog() != DialogResult.OK) return;
        using var stream = File.OpenRead(dialog.FileName);
        var draft = dialog.FilterIndex == 2 ? Legacy.Read(stream) : Store.Read(File.ReadAllText(dialog.FileName));
        failures.Clear(); Mappings(false); p = draft; name = Path.GetFileNameWithoutExtension(dialog.FileName);
        Modified("Imported draft • review actions before enabling mappings");
    }
    void Export()
    {
        using var dialog = new SaveFileDialog { Filter = "Nexus JSON|*.json", FileName = name };
        if (dialog.ShowDialog() == DialogResult.OK) { File.WriteAllText(dialog.FileName, Store.Json(Clone(p))); Notice("Profile exported"); }
    }
    void Mappings(bool on)
    {
        hooks?.Dispose(); hooks = null;
        if (on) { if (conflict) throw new IOException("Close Synapse first."); hooks = new Hooks(this, Execute); Configure(); }
        Notice(on ? "Global mappings enabled • F12 to stop" : "Mappings disabled");
    }
    void Configure() { if (hooks != null) { hooks.Map = Actions.Map(p.Bindings); hooks.Game = p.GameMode; hooks.Suspended = conflict || recording; } }
    async void Execute(string action)
    {
        try
        {
            if (action == "disable") { Mappings(false); Reveal(); return; }
            if (conflict || hooks == null) return;
            if (action == "next") Switch(profiles.Keys.ElementAt((profiles.Keys.ToList().IndexOf(name) + 1) % profiles.Count), true);
            else if (action == "dpi") TestStage(Selected() % Stages().Length);
            else await (action == "macro" ? Actions.Play(Actions.Parse(p.Macro)) : Actions.Tap(action));
        }
        catch (Exception e) { Notice(e.Message, true); }
    }
    async void Queue(int index, string label, Profile target, string action = "Apply", int delay = 0)
    {
        string id = index + label;
        if (pending == 0) failures.Clear();
        if (debounce.Remove(id, out var prior)) prior.Cancel();
        using var token = new CancellationTokenSource();
        debounce[id] = token; pending++; failures.Remove(id);
        running[id] = devices[index].Name + "  /  " + label + " pending…";
        Notice(devices[index].Name + "  /  " + label + " pending…");
        try
        {
            if (delay > 0) await Task.Delay(delay, token.Token);
            while (drag != null) await Task.Delay(50, token.Token);
            await io.WaitAsync(token.Token);
            try
            {
                debounce.Remove(id);
                var readings = new Dictionary<string, Reading>();
                try
                {
                    var result = await Task.Run(() =>
                    {
                        var d = devices[index]; var e = d.Find(Endpoint.Scan().ToArray()) ?? throw new IOException("Disconnected • reconnect USB and retry");
                        return d.Run(e, target, action, (k, v) => readings[k] = v);
                    });
                    if (action == "Read")
                    {
                        foreach (var line in result.Split(Environment.NewLine)) history.Insert(0, devices[index].Name + "   " + line);
                        var missing = devices[index].Settings.Where(k => !readings.ContainsKey(k)).ToList();
                        if (missing.Count > 0) throw new IOException("Could not read " + string.Join(", ", missing) + " • see activity");
                        if (index == 0 && asleep) { asleep = false; nextBattery = DateTime.MinValue; }
                        result = "Read " + readings.Count + " settings";
                    }
                    var steps = result.Split(Environment.NewLine);
                    foreach (var step in steps.Skip(1)) history.Insert(0, devices[index].Name + "   " + step);
                    Notice(devices[index].Name + "   /   " + steps[0] + (steps.Length > 1 ? $" • {steps.Length} steps verified (see Activity)" : ""));
                }
                finally
                {
                    if (action == "Read") actual[index].Clear();
                    if (online[index]) foreach (var item in readings) actual[index][item.Key] = item.Value;
                }
            }
            finally { io.Release(); }
        }
        catch (OperationCanceledException) { }
        catch (Exception e)
        {
            if (e is ApplyException failed)
                foreach (var step in failed.Steps) history.Insert(0, devices[index].Name + "   " + step);
            var reason = devices[index].Name + "   /   " + label + " • " + e.Message;
            Action again = () => Queue(index, label, target, action);
            failures[id] = (reason, again);
            Notice(reason, true, again);
        }
        finally
        {
            if (debounce.GetValueOrDefault(id) == token) debounce.Remove(id);
            if (!debounce.ContainsKey(id)) running.Remove(id);
            pending--;
            if (pending == 0 && failures.Count > 0)
            {
                var lastError = failures.Last().Value;
                if (!error) Notice(lastError.message, true, lastError.retry);
            }
            Invalidate();
        }
    }
    void RefreshDevice(int i) => Queue(i, "Refresh", new(), "Read");
    async void Poll()
    {
        if (polling || recording) return;
        polling = true;
        try
        {
            var result = await Task.Run(() =>
            {
                var all = Endpoint.Scan().ToArray();
                return (all, logi:Logitech.Model.Detect(all).ToArray(),paused:all.Any(e=>e.Vendor is 0x046D or 0x17EF)&&Logitech.Conflicts.Active(), blocked: devices[0].Blocked(), links: devices.Select(d => d.Find(all)).ToArray());
            });
            if (IsDisposed) return;
            ScanLogitech(result.logi,result.paused);
            bool changed = !ready || result.blocked != conflict;
            bool resume = conflict && !result.blocked;
            conflict = result.blocked; ready = true;
            if (hooks != null) hooks.Suspended = conflict || recording;
            var bluetooth = result.all.Any(e => e.Path.Contains("pid&00ba") || e.Path.Contains("pid_00ba"));
            changed |= bt != bluetooth; bt = bluetooth;
            for (int i = 0; i < 2; i++)
            {
                bool connected = result.links[i] != null;
                bool reconnect = !online[i] && connected;
                if (online[i] != connected)
                {
                    changed = true; online[i] = connected;
                    if (!connected) { actual[i].Clear(); Notice(devices[i].Name + " disconnected • draft preserved", true); }
                }
                if (connected && !conflict && (reconnect || resume)) RefreshDevice(i);
            }
            if (conflict || !online[0]) { asleep = false; tray.Text = "Nexus"; battery = "—"; nextBattery = DateTime.MinValue; }
            else if (DateTime.UtcNow >= nextBattery)
            {
                nextBattery = DateTime.UtcNow.AddSeconds(30);
                Battery(result.links[0]!);
            }
            if (changed) Invalidate();
            if (automatic && !dirty && !conflict && pending == 0 && palette < 0 && Enabled)
            {
                Hooks.GetWindowThreadProcessId(Hooks.GetForegroundWindow(), out var pid);
                if (pid == Environment.ProcessId || pid == 0) return;
                using var process = Process.GetProcessById(pid);
                var app = process.ProcessName + ".exe";
                if (app != foreground)
                {
                    foreground = app;
                    var n = profiles.FirstOrDefault(x => x.Value.ApplicationName.Equals(app, StringComparison.OrdinalIgnoreCase)).Key ?? baseline;
                    if (n != name) Switch(n, false);
                }
            }
        }
        catch (Exception e) { Notice(e.Message, true); }
        finally { polling = false; }
    }
    async void Battery(Endpoint endpoint)
    {
        try
        {
            var v = await Task.Run(() => ((IBatteryDevice)devices[0]).Battery(endpoint));
            if (IsDisposed || conflict || !online[0]) return;
            if (asleep) { asleep = false; RefreshDevice(0); }
            battery = v + "%";
            if (v <= 15 && !low) tray.ShowBalloonTip(5000, "Low battery", "Basilisk • " + battery, ToolTipIcon.Warning);
            low = v <= 15;
        }
        catch
        {
            if (IsDisposed || conflict || !online[0]) return;
            asleep = true; battery = "Unavailable"; nextBattery = DateTime.UtcNow.AddSeconds(5);
        }
        if (!IsDisposed) { tray.Text = "Nexus • " + battery; Invalidate(); }
    }
    void Record()
    {
        using var pad = new Form { Text = "Record inside this window • close to finish", Size = new(500, 260), BackColor = card, KeyPreview = true };
        var events = new List<string>();
        var held = new HashSet<Keys>();
        var watch = new Stopwatch();
        void Capture(Keys k, bool up)
        {
            if (!(up ? held.Remove(k) : held.Add(k))) return;
            if (watch.ElapsedMilliseconds > 0) events.Add("wait " + Math.Min(10000, watch.ElapsedMilliseconds));
            events.Add((up ? "up " : "down ") + k); watch.Restart();
        }
        pad.KeyDown += (_, e) => { Capture(e.KeyCode, false); e.Handled = true; };
        pad.KeyUp += (_, e) => Capture(e.KeyCode, true);
        pad.MouseDown += (_, e) => Capture((Keys)((int)e.Button switch { 1048576 => 1, 2097152 => 2, 4194304 => 4, 8388608 => 5, _ => 6 }), false);
        pad.MouseUp += (_, e) => Capture(e.Button switch { MouseButtons.Left => Keys.LButton, MouseButtons.Right => Keys.RButton, MouseButtons.Middle => Keys.MButton, MouseButtons.XButton1 => Keys.XButton1, _ => Keys.XButton2 }, true);
        if (hooks != null) hooks.Suspended = true;
        recording = true; pad.ShowDialog(this); recording = false;
        foreach (var k in held.ToArray()) Capture(k, true);
        if (events.Count > 0) { var script = string.Join(Environment.NewLine, events); Actions.Parse(script); p.Macro = script; Modified("Macro recorded"); }
        Configure();
    }
}
