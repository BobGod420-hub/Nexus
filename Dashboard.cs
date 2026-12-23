using System.Diagnostics;
using Microsoft.Win32;

class Dashboard : Form
{
    readonly Device[] devices = [new Basilisk(), new Ornata()];
    readonly ComboBox names = new() { Width = 160 };
    readonly PropertyGrid grid = new() { Dock = DockStyle.Fill, ToolbarVisible = false };
    readonly TextBox macro = Editor(), bindings = Editor(), info = Editor();
    readonly Label state = new() { AutoSize = true, Padding = new(4, 8, 0, 4) };
    readonly CheckBox automatic = new() { Text = "Follow apps", AutoSize = true }, enabled = new() { Text = "Global mappings (F12 stops)", AutoSize = true };
    readonly NotifyIcon tray = new() { Icon = SystemIcons.Application, Text = "Nexus", Visible = true };
    readonly System.Windows.Forms.Timer timer = new() { Interval = 1500 };
    readonly Dictionary<string, Profile> profiles = new(StringComparer.OrdinalIgnoreCase);
    readonly string last = Path.Combine(Store.Root, "active.txt");
    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    Hooks? hooks;
    Profile active = new();
    string activeName = "Default", baseline = "Default", foreground = "";
    bool busy, exit, conflict = true, low;
    int tick;
    string battery = "—";
    static TextBox Editor() => new() { Multiline = true, ScrollBars = ScrollBars.Vertical, Dock = DockStyle.Fill, Font = new("Consolas", 10) };
    static Button Btn(string label, Action click)
    {
        var b = new Button { Text = label, AutoSize = true, Height = 33, FlatStyle = FlatStyle.Flat, BackColor = Color.FromArgb(39, 60, 78), ForeColor = Color.White };
        b.Click += (_, _) => { try { click(); } catch (Exception e) { MessageBox.Show(e.Message, "Nexus"); } };
        return b;
    }
    static FlowLayoutPanel Row(params Control[] controls)
    {
        var r = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Top, Padding = new(4) };
        r.Controls.AddRange(controls); return r;
    }
    public Dashboard()
    {
        Text = "Nexus   /   Device studio";
        Font = new("Segoe UI", 10);
        Size = new(1050, 760); MinimumSize = new(920, 680);
        BackColor = Color.FromArgb(18, 30, 43); ForeColor = Color.White;
        Padding = new(16);
        var tabs = new TabControl { Dock = DockStyle.Fill };
        var overview = new TabPage("Devices") { BackColor = BackColor };
        var inputs = new TabPage("Mappings & macro") { BackColor = BackColor };
        tabs.TabPages.AddRange([overview, inputs]);
        info.ReadOnly = true; info.BackColor = BackColor; info.ForeColor = Color.White; info.BorderStyle = BorderStyle.None;
        info.Text = "Read to inspect connected devices. Blank DPI and Unchanged skip writes.\r\nApply uses saved settings. Restore uses earliest backed-up values per setting.";
        overview.Controls.Add(info);
        overview.Controls.Add(Row(Btn("Read", () => Run("Read")), Btn("Apply saved", () => Activate(names.Text, true)),
            Btn("Restore originals", () => { if (MessageBox.Show("Restore earliest saved settings for both models?", "Nexus", MessageBoxButtons.YesNo) == DialogResult.Yes) Run("Restore"); })));
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4 };
        layout.RowStyles.Add(new(SizeType.AutoSize)); layout.RowStyles.Add(new(SizeType.Percent, 40));
        layout.RowStyles.Add(new(SizeType.AutoSize)); layout.RowStyles.Add(new(SizeType.Percent, 60));
        layout.Controls.Add(new Label { AutoSize = true, Text = "One per line • XButton1=macro   XButton2=dpi   F8=next\r\nF9=MediaPlayPause   MButton=A   F10=block" });
        layout.Controls.Add(bindings);
        layout.Controls.Add(Row(Btn("Record…", Record), new Label { AutoSize = true, Text = "down A ; wait 80 ; up A" }));
        layout.Controls.Add(macro); inputs.Controls.Add(layout);
        var split = new SplitContainer { Dock = DockStyle.Fill, Width = 980, SplitterDistance = 430, SplitterWidth = 12 };
        split.Panel1.Controls.Add(grid); split.Panel2.Controls.Add(tabs);
        var startup = new CheckBox { Text = "Start with Windows", AutoSize = true, Checked = Registry.CurrentUser.OpenSubKey(RunKey)?.GetValue("Nexus") != null };
        startup.CheckedChanged += (_, _) =>
        {
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(RunKey);
                if (startup.Checked) k.SetValue("Nexus", "\"" + Environment.ProcessPath + "\" --tray");
                else k.DeleteValue("Nexus", false);
            }
            catch (Exception e) { info.Text = e.Message; }
        };
        Controls.Add(split);
        Controls.Add(Row(names, Btn("Save as typed", Save), Btn("Import", Import), Btn("Export", Export), automatic, enabled, startup));
        Controls.Add(Row(new Label { Text = "NEXUS", AutoSize = true, Font = new("Segoe UI", 17, FontStyle.Bold), ForeColor = Color.Turquoise }, state));
        profiles["Default"] = new();
        var dir = Path.GetDirectoryName(Store.FileFor("Default"))!;
        if (Directory.Exists(dir)) foreach (var file in Directory.GetFiles(dir, "*.json"))
            try { profiles[Path.GetFileNameWithoutExtension(file)] = Store.Read(File.ReadAllText(file)); }
            catch (Exception e) { info.Text = "Skipped " + Path.GetFileName(file) + " • " + e.Message; }
        if (File.Exists(last) && profiles.ContainsKey(File.ReadAllText(last))) baseline = File.ReadAllText(last);
        activeName = baseline; active = Store.Read(Store.Json(profiles[baseline]));
        names.Items.AddRange(profiles.Keys.ToArray());
        names.SelectionChangeCommitted += (_, _) => Edit((string)names.SelectedItem!);
        Edit(baseline);
        enabled.CheckedChanged += (_, _) =>
        {
            hooks?.Dispose(); hooks = null;
            if (enabled.Checked) try
                {
                    if (conflict) throw new IOException("Resolve Synapse conflict first.");
                    hooks = new Hooks(this, Execute); Configure();
                }
                catch (Exception e) { enabled.Checked = false; MessageBox.Show(e.Message); }
        };
        automatic.CheckedChanged += (_, _) => foreground = "";
        tray.ContextMenuStrip = new();
        tray.ContextMenuStrip.Items.Add("Open Nexus", null, (_, _) => Reveal());
        tray.ContextMenuStrip.Items.Add("Disable mappings", null, (_, _) => enabled.Checked = false);
        tray.ContextMenuStrip.Items.Add("Exit", null, (_, _) => { exit = true; Close(); });
        tray.DoubleClick += (_, _) => Reveal();
        FormClosing += (_, e) =>
        {
            if (e.CloseReason == CloseReason.UserClosing && (!exit || busy || Actions.Playing))
            { e.Cancel = true; Hide(); exit = false; }
        };
        FormClosed += (_, _) => { timer.Stop(); hooks?.Dispose(); tray.Dispose(); };
        timer.Tick += (_, _) => Poll();
        Shown += async (_, _) =>
        {
            if (Environment.GetCommandLineArgs().Contains("--tray")) Hide(); Poll(); timer.Start();
            if (Environment.GetCommandLineArgs().Contains("--benchmark"))
            {
                await Task.Delay(5000);
                using var process = Process.GetCurrentProcess();
                var start = process.TotalProcessorTime;
                var clock = Stopwatch.StartNew();
                await Task.Delay(30000);
                process.Refresh();
                var cpu = (process.TotalProcessorTime - start).TotalSeconds * 100 / clock.Elapsed.TotalSeconds;
                File.WriteAllText("idle.txt", $"{state.Text} | {cpu:F3}% one core | {cpu / Environment.ProcessorCount:F3}% system | {process.WorkingSet64 / 1048576d:F1} MiB WS | {process.PrivateMemorySize64 / 1048576d:F1} MiB private");
                exit = true; Close();
            }
        };
    }
    void Reveal() { Show(); WindowState = FormWindowState.Normal; Activate(); }
    void Edit(string n)
    {
        names.Text = n;
        var copy = Store.Read(Store.Json(profiles[n]));
        grid.SelectedObject = copy; bindings.Text = copy.Bindings; macro.Text = copy.Macro;
    }
    Profile Draft()
    {
        var p = (Profile)grid.SelectedObject!;
        p.Bindings = bindings.Text; p.Macro = macro.Text; p.Validate(); return Store.Read(Store.Json(p));
    }
    void Save()
    {
        var n = names.Text; var p = Draft();
        Store.Save(Store.FileFor(n), Store.Json(p));
        if (!profiles.ContainsKey(n)) names.Items.Add(n);
        profiles[n] = p; info.Text = "Saved " + n + ". Apply saved to activate.";
    }
    void Import()
    {
        using var dialog = new OpenFileDialog { Filter = "Nexus JSON|*.json|Synapse 3 archive (experimental)|*.synapse3" };
        if (dialog.ShowDialog() != DialogResult.OK) return;
        bool legacy = dialog.FilterIndex == 2;
        using var stream = File.OpenRead(dialog.FileName);
        var p = legacy ? Legacy.Read(stream) : Store.Read(File.ReadAllText(dialog.FileName));
        names.Text = Path.GetFileNameWithoutExtension(dialog.FileName);
        grid.SelectedObject = p; bindings.Text = p.Bindings; macro.Text = p.Macro;
        info.Text = legacy ? "Experimental import • check DPI and polling. A single DPI replaces the stage list." : "Review imported mappings and macro before saving.";
    }
    void Export()
    {
        using var dialog = new SaveFileDialog { Filter = "Nexus JSON|*.json", FileName = names.Text };
        if (dialog.ShowDialog() == DialogResult.OK) File.WriteAllText(dialog.FileName, Store.Json(Draft()));
    }
    void Configure()
    {
        if (hooks != null) { hooks.Map = Actions.Map(active.Bindings); hooks.Game = active.GameMode; hooks.Suspended = conflict; }
    }
    void Activate(string n, bool manual)
    {
        if (busy) { info.Text = "Device operation in progress. Try again."; return; }
        if (!profiles.TryGetValue(n, out var p)) throw new InvalidOperationException("Save profile first.");
        if (manual) { Store.Save(last, n); baseline = n; }
        activeName = n; active = Store.Read(Store.Json(p)); Configure(); Run("Apply");
    }
    async void Execute(string action)
    {
        try
        {
            if (action == "disable") { enabled.Checked = false; Reveal(); return; }
            if (conflict || hooks == null) return;
            if (action == "next") Activate(profiles.Keys.ElementAt((profiles.Keys.ToList().IndexOf(activeName) + 1) % profiles.Count), true);
            else if (action == "dpi")
            {
                if (busy || active.Values().Length == 0) return;
                active.ActiveStage = active.ActiveStage % active.Values().Length + 1;
                var p = Store.Read(Store.Json(active));
                p.Polling = 0; p.SleepSeconds = 0; p.Keyboard = Effect.Unchanged; p.Sync = false;
                p.MouseBrightness = p.KeyboardBrightness = -1;
                if (!p.FollowStage) p.Mouse = Effect.Unchanged;
                Run("Apply", p);
            }
            else await (action == "macro" ? Actions.Play(Actions.Parse(active.Macro)) : Actions.Tap(action));
        }
        catch (Exception e) { info.Text = e.Message; }
    }
    async void Run(string action, Profile? custom = null)
    {
        if (busy) return;
        busy = true; info.Text = action + "…";
        try
        {
            var p = custom ?? active;
            info.Text = await Task.Run(() =>
            {
                var all = Endpoint.Scan().ToArray();
                return string.Join("\r\n\r\n", devices.Select(d =>
                {
                    try { var e = d.Find(all); return d.Name + "\r\n" + (e == null ? "Disconnected" : d.Run(e, p, action)); }
                    catch (Exception ex) { return d.Name + " • " + ex.Message; }
                }));
            });
        }
        catch (Exception e) { info.Text = e.Message; }
        finally { busy = false; }
    }
    bool polling, recording;
    async void Poll()
    {
        if (busy || polling || recording) return;
        polling = true;
        try
        {
            var result = await Task.Run(() =>
            {
                var all = Endpoint.Scan().ToArray();
                var mouse = devices[0].Find(all);
                bool blocked = Device.Conflict();
                int? level = null;
                if (!blocked && !busy && mouse != null && (tick++ % 20 == 0 || battery == "—"))
                    try { level = devices[0].Battery(mouse); } catch { level = -1; }
                return (blocked, level, usb: mouse != null, bt: all.Any(e => e.Path.Contains("pid&00ba") || e.Path.Contains("pid_00ba")), kb: devices[1].Find(all) != null);
            });
            conflict = result.blocked;
            if (hooks != null) hooks.Suspended = conflict || recording;
            if (!result.usb || conflict) battery = "—";
            else if (result.level is int v)
            {
                battery = v < 0 ? "Unavailable" : v + "%";
                if (v is >= 0 and <= 15 && !low) tray.ShowBalloonTip(5000, "Low battery", "Basilisk • " + battery, ToolTipIcon.Warning);
                if (v >= 0) low = v <= 15;
            }
            tray.Text = ("Nexus • " + battery + " • " + activeName)[..Math.Min(63, ("Nexus • " + battery + " • " + activeName).Length)];
            state.Text = $"{activeName}    /    Basilisk {(result.usb ? "USB " + battery : result.bt ? "Bluetooth • detection only" : "offline")}    /    Ornata {(result.kb ? "USB" : "offline")}    " + (conflict ? "⚠ Synapse detected • paused" : "");
            if (automatic.Checked && !conflict && !busy)
            {
                Hooks.GetWindowThreadProcessId(Hooks.GetForegroundWindow(), out var pid);
                if (pid == Environment.ProcessId || pid == 0) return;
                using var process = Process.GetProcessById(pid);
                var app = process.ProcessName + ".exe";
                if (app != foreground)
                {
                    foreground = app;
                    var n = profiles.FirstOrDefault(x => x.Value.ApplicationName.Equals(app, StringComparison.OrdinalIgnoreCase)).Key ?? baseline;
                    if (n != activeName) { busy = false; Activate(n, false); return; }
                }
            }
        }
        catch (Exception ex) { state.Text = ex.Message; }
        finally { polling = false; }
    }
    void Record()
    {
        using var pad = new Form { Text = "Record inside this window • close to finish", Size = new(500, 260), KeyPreview = true };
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
        if (events.Count > 0) macro.Lines = events.ToArray();
        Configure();
    }
}




