partial class Dashboard
{
    void Navigate(int n) { page = n; tab = n == 2 ? 1 : 0; zone = n == 1 ? 4 : 0; palette = -1; drawer = false; }
    string Link(int n) => !ready ? "Detecting…" : online[n] ? n == 0 ? asleep ? "2.4 GHz   ·   No reply" : "2.4 GHz   ·   " + battery : "Wired USB" : n == 0 && bt ? "Bluetooth   ·   view only" : "Disconnected";
    string Value(int i, string key)
    {
        if (!online[i] || conflict || i == 0 && asleep || !actual[i].TryGetValue(key, out var a)) return "—";
        return a.Text;
    }
    void Shell()
    {
        Box(0, 0, 248, H, side, 0); Line(248, 0, 248, H, edge);
        Mark(28, 32); T("NEXUS", 73, 23, 26, ink, true);
        void Nav(int n, int y, string text, string icon)
        {
            if (page == n) Box(16, y, 216, 46, tint, 10);
            T(icon, 31, y + 6, 21, page == n ? mint : muted); T(text, 66, y + 10, 16, page == n ? mint : ink, true); Hit(16, y, 216, 46, () => Navigate(n));
        }
        Nav(0, 97, "Overview", "⊞");
        T("DEVICES", 28, 173, 12, muted, true);
        for (int i = 0; i < 2; i++)
        {
            int n = i, y = 208 + i * 113;
            bool selected = page == i + 1;
            Box(16, y, 216, 100, selected ? tint : card, 12, selected ? mint : edge);
            Dot(36, y + 23, 4, online[i] ? mint : warn); T(devices[i].Name, 49, y + 10, 16, ink, true);
            T(i == 0 ? "HyperSpeed" : "Keyboard", 32, y + 35, 13, muted);
            T(Link(i), 32, y + 62, 14, online[i] ? mint : warn, true, 190);
            Hit(16, y, 216, 100, () => Navigate(n + 1));
        }
        Nav(5, 433, $"Logitech  ·  {logi.Count}", "◇");
        Nav(3, 491, "Macro studio", "≋"); Nav(4, 543, "Preferences", "⚙");
        Line(26, 609, 218, 609, edge);
        Toggle("Follow apps", 28, 637, 190, automatic, v => { automatic = v; foreground = ""; Notice(v ? "Following saved profiles when the draft is clean" : "Follow apps paused"); });
        Toggle("Start with Windows", 28, 690, 190, startup, v =>
        {
            using var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(RunKey);
            if (v) k.SetValue("Nexus", "\"" + Environment.ProcessPath + "\" --tray"); else k.DeleteValue("Nexus", false);
            startup = v; Notice(v ? "Windows startup enabled" : "Windows startup disabled");
        });
        T("LOCAL   /   " + (dirty ? "UNSAVED" : "SAVED"), 29, 750, 12, dirty ? warn : muted, true);
        T(page switch { 0 => "Overview", 1 => "Basilisk V3 X HyperSpeed", 2 => "Ornata V3 X", 3 => "Macro studio", 5 => "Logitech devices", _ => "Preferences" }, 280, 25, 29, ink, true);
        if(page==0 && logi.Count>0)Btn(logi[0].Name+(logi.Count>1?"  +"+(logi.Count-1):"")+"   →",910,80,278,()=>Navigate(5));
        T("PROFILE", 815, 33, 12, muted, true);
        Btn((dirty ? "●  " : "") + name + "   ▾", 885, 24, 185, Profiles, false, dirty, 40);
        Btn("Save", 1081, 24, 107, () => Save(), true, false, 40);
        if (page is 1 or 2)
        {
            string[] tabs = page == 1 ? ["Performance", "Lighting", "Buttons"] : ["Controls", "Lighting", "Keys"];
            for (int i = 0; i < 3; i++)
            {
                int n = i, x = 280 + i * 144;
                T(tabs[i], x, 88, 16, tab == i ? mint : muted, true);
                if (tab == i) Line(x, 121, x + 110, 121, mint, 3);
                Hit(x, 83, 133, 40, () => { tab = n; if (page == 1) zone = n == 0 ? 4 : n == 1 ? 0 : 2; });
            }
            Btn("Refresh", 1082, 80, 106, () => RefreshDevice(page - 1));
        }
        else T(page switch { 0 => "Your devices, live settings and shortcuts.", 5 => "Connected devices and receiver slots   /   Hardware verification pending", 3 => "Record a sequence and assign it to a key or button.", _ => "Profile behavior, files and recovery." }, 280, 81, 16, muted);
        int index = page == 2 ? 1 : 0;
        string banner = page is 0 or 5 && logiPaused ? "Logitech access paused. Exit Options+, G HUB and their background agents to resume." : !ready ? "Detecting devices…" : conflict && page!=5 ? "Synapse is running. Close it and Razer App Engine to resume device access." :
            page <= 1 && asleep ? "Receiver connected, mouse not responding. Move it to wake or check the battery." : page <= 2 && !online[index] ? index == 0 && bt ? "Bluetooth detected. Connect the 2.4 GHz receiver to change settings." : "Disconnected. Reconnect the " + (index == 0 ? "USB receiver" : "keyboard cable") + " to resume. Your draft is preserved." :
            page == 0 && !online[1] ? "Ornata disconnected. Reconnect the USB cable to resume." : "";
        if (banner != "") { Box(280, 134, 908, 38, C(0x392920), 8); T(banner, 296, 140, 14, warn, true); }
        else
        {
            Dot(289, 151, 4, mint);
            T(page switch { 1 => "Live changes   /   Device readings shown below", 2 => "One shared backlight   /   Select a region to preview", 3 => "Recording is limited to the capture window", 4 => "Stored on this PC", 5 => "Tier 2 · protocol tested only      /      Tier 3 · detection only", _ => "Connected devices   /   " + online.Count(v => v) + " of 2 Razer   ·   "+logi.Count+" Logitech" }, 301, 138, 14, muted);
        }
    }
    void Footer()
    {
        Box(280, 684, 908, 50, error ? C(0x352624) : card, 10);
        if (pending > 0)
        {
            using var pen = new Pen(mint, 3); g.DrawArc(pen, 298, 700, 17, 17, Environment.TickCount64 % 1000 * 0.36f, 255);
        }
        else T(error ? "!" : "✓", 298, 692, 20, error ? warn : mint, true);
        T(pending > 0 && running.Count > 0 ? running.First().Value : status, 329, 687, 14, error ? warn : ink, false, retry == null ? 840 : 737, false, 44);
        if (retry != null && pending == 0) Btn("Retry", 1090, 691, 84, retry);
        if (drawer)
        {
            hits.Clear(); Box(266, 415, 937, 323, side, 14, edge);
            T("Activity", 288, 431, 21, ink, true); T("Scroll for older entries", 940, 435, 14, muted);
            for (int i = 0; i < 7 && scroll + i < history.Count; i++) T(history[scroll + i], 289, 470 + i * 37, 13, ink, false, 889, false, 36);
        }
        T(drawer ? "⌄   Hide activity" : "⌃   Activity", 282, 747, 15, muted, true);
        T(history.Count + " entries", 1082, 747, 14, muted);
        Hit(268, 738, 930, 50, () => { drawer = !drawer; scroll = 0; });
    }
    void Overview()
    {
        for (int i = 0; i < 2; i++)
        {
            int n = i, x = 280 + 462 * i;
            Box(x, 185, 446, 358, card, 16, edge);
            T(i == 0 ? "Basilisk V3 X HyperSpeed" : "Ornata V3 X", x + 22, 203, 21, ink, true);
            T(Link(i), x + 23, 237, 14, online[i] ? mint : warn);
            for (int a = 0; a < 15; a++) for (int b = 0; b < 7; b++) Dot(x + 27 + a * 28, 281 + b * 26, 1, edge);
            if (i == 0) MouseArt(x + 153, 264, .63f, Light(0)); else KeysArt(x + 29, 302, .55f, Light(1));
            T(i == 0 ? Value(0, "DPI") + " DPI   ·   " + Value(0, "Polling") : Value(1, "Effect") + "   ·   " + Value(1, "Brightness"), x + 22, 482, 15, ink, true, 270);
            Btn("Configure  →", x + 294, 477, 130, () => Navigate(n + 1), true);
        }
        Box(280, 560, 908, 105, card, 14, edge);
        T("Quick controls", 302, 575, 18, ink, true);
        T("Changes to settings are live. Save to keep the profile.", 302, 609, 14, muted);
        Toggle("Sync lighting", 675, 601, 205, p.Sync, Sync);
        Toggle("Game mode", 934, 601, 222, p.GameMode, Game);
    }
    void Game(bool value) { p.GameMode = value; Configure(); Modified(value && hooks == null ? "Game mode set in draft • enable global mappings in Macro studio" : "Game mode changed"); }
    void DevicePage()
    {
        if (page == 1)
        {
            Box(280, 185, 308, 480, card, 16, edge);
            T("CONTROL MAP", 301, 202, 12, muted, true);
            MouseArt(348, 235, .81f, Light(0), true);
            T(new[] { "Scroll wheel", "Logo", "Forward button", "Back button", "DPI control" }[zone], 292, 530, 18, ink, true, 284, true);
            T(zone <= 1 ? "Scroll wheel lighting" : zone == 4 ? "Select a stage to test" : "Windows button mapping", 291, 563, 14, muted, false, 284, true);
            Line(302, 602, 565, 602, edge);
            T(Value(0, "DPI") + " DPI   ·   " + Value(0, "Polling"), 286, 618, 14, mint, true, 296, true);
        }
        else
        {
            Box(280, 185, 908, 185, card, 15, edge);
            KeysArt(306, 202, .635f, Light(1), true);
            T(new[] { "Main keys", "Navigation", "Number pad" }[zone], 785, 214, 21, ink, true);
            T("All regions share one lighting channel.", 785, 250, 15, muted);
            T("Device   " + Value(1, "Effect") + "   ·   " + Value(1, "Brightness"), 785, 290, 15, mint, true, 380);
        }
        if (tab == 1) Lighting();
        else if (tab == 2) Bindings();
        else if (page == 1) Performance();
        else
        {
            Box(280, 386, 908, 279, card, 14, edge);
            T("Keyboard behavior", 306, 407, 21, ink, true);
            Toggle("Game mode", 306, 462, 840, p.GameMode, Game);
            T("Blocks Windows keys outside Nexus while global mappings are enabled.", 306, 493, 14, muted);
            Toggle("Global mappings", 306, 543, 840, hooks != null, Mappings);
            T("Applies to all keyboards and mice. Press F12 to stop.", 306, 574, 14, muted);
            Btn("Edit media keys", 306, 612, 168, () => tab = 2);
        }
    }
    void ChooseZone(int n) { zone = n; tab = n < 2 ? 1 : n == 4 ? 0 : 2; }
    void Preferences()
    {
        Box(280, 185, 908, 480, card, 15, edge);
        T("Profile automation", 307, 209, 21, ink, true);
        T("Foreground app", 307, 266, 16, ink, true);
        Btn(p.ApplicationName == "" ? "Choose executable…" : p.ApplicationName, 722, 259, 322, () =>
        {
            using var pick = new OpenFileDialog { Filter = "Applications|*.exe" };
            if (pick.ShowDialog() == DialogResult.OK) { p.ApplicationName = Path.GetFileName(pick.FileName); Modified(); }
        });
        Btn("Clear", 1056, 259, 100, () => { p.ApplicationName = ""; Modified(); });
        T("Follow apps pauses while a profile has unsaved changes.", 307, 304, 14, muted);
        Line(306, 356, 1156, 356, edge);
        T("Profile files", 307, 378, 19, ink, true);
        Btn("Import", 307, 425, 126, Import); Btn("Export", 445, 425, 126, Export); Btn("Save as…", 583, 425, 126, () => Save(true));
        Btn("Apply entire profile", 928, 425, 226, ApplyProfile);
        Line(306, 495, 1156, 495, edge);
        T("Restore original settings", 307, 518, 19, ink, true);
        T("Use the earliest backup for each setting. Your saved profiles stay intact.", 307, 552, 15, muted);
        for (int i = 0; i < 2; i++)
        {
            int n = i; Btn("Restore " + devices[i].Name, 307 + i * 230, 600, 213, () =>
            {
                if (MessageBox.Show(this, "Restore original settings for " + devices[n].Name + "?", "Nexus", MessageBoxButtons.YesNo) == DialogResult.Yes) Queue(n, "Restore", new(), "Restore");
            });
        }
    }
}
