partial class Dashboard
{
    bool HasStages => p.Stages != "" || actual[0].ContainsKey("Stages");
    int[] Stages()
    {
        if (p.Stages != "") return p.Values();
        if (actual[0].TryGetValue("Stages", out var a)) return Enumerable.Range(0, a[2]).Select(i => Setting.Number(a[(4 + 7 * i)..])).ToArray();
        throw new IOException("Read the stage table before editing DPI.");
    }
    int Selected() => p.Stages != "" ? p.ActiveStage : actual[0].TryGetValue("Stages", out var a) ? a[1] - a[3] + 1 : 1;
    string[] Swatches() => p.Colors.Split(',').Concat(new[] { "36DCC2", "419BFF", "BC74FF", "FFA838", "FF5864" }).Take(5).ToArray();
    void Stage(int index, int value)
    {
        var v = Stages(); v[index] = Math.Clamp(value, 100, 18000);
        p.ActiveStage = Selected(); p.Stages = string.Join(",", v); p.Colors = string.Join(",", Swatches());
        SendStages();
    }
    void TestStage(int index)
    {
        p.Stages = string.Join(",", Stages()); p.ActiveStage = index + 1; p.Colors = string.Join(",", Swatches());
        SendStages();
        if (p.FollowStage) SendEffect(true);
    }
    void SendStages()
    {
        dirty = true;
        Queue(0, "DPI", new() { Stages = p.Stages, ActiveStage = p.ActiveStage }, delay: 300);
    }
    void Performance()
    {
        Box(604, 185, 584, 480, card, 16, edge);
        T("DPI stages", 624, 199, 21, ink, true);
        if (!HasStages)
        {
            T("Stage table unavailable", 633, 319, 20, ink, true);
            T("Reconnect or wake the mouse, then refresh to read its settings.", 633, 370, 15, muted, false, 480, false, 60);
            Btn("Refresh", 633, 462, 125, () => RefreshDevice(0), true);
            return;
        }
        var stages = Stages(); var colors = Swatches();
        T("100 – 18,000 DPI", 791, 204, 13, muted);
        if (stages.Length > 1) Btn("−", 1078, 199, 36, () => ResizeStages(-1), h: 32);
        if (stages.Length < 5) Btn("+", 1126, 199, 36, () => ResizeStages(1), h: 32);
        for (int i = 0; i < stages.Length; i++)
        {
            int n = i, y = 246 + 49 * i; bool chosen = Selected() == n + 1;
            bool confirmed = !asleep && online[0] && actual[0].TryGetValue("Stages", out var deviceStages) && deviceStages[1] - deviceStages[3] == n && Setting.Number(deviceStages[(4 + n * 7)..]) == stages[n];
            if (chosen) Box(616, y - 4, 559, 45, tint, 9);
            T((n + 1).ToString("00"), 628, y + 5, 14, chosen ? mint : muted, true);
            Dot(677, y + 18, 11, Hex(colors[n]));
            Hit(662, y + 3, 30, 30, () => OpenPicker(n));
            Slider(712, y + 18, 245, 100, 18000, stages[n], chosen ? mint : muted, v => Stage(n, v), 50);
            Btn(stages[n].ToString(), 978, y, 83, () =>
            {
                var raw = Ask("Stage " + (n + 1) + "   /   DPI from 100 to 18,000", Stages()[n].ToString());
                if (raw == null) return;
                if (!int.TryParse(raw, out var v) || v is < 100 or > 18000) throw new IOException("Enter 100–18,000 DPI.");
                Stage(n, v);
            });
            Btn(confirmed ? "Active" : "Test", 1074, y, 89, () => TestStage(n), false, chosen);
        }
        Toggle("Use stage color for lighting", 625, 494, 537, p.FollowStage, v => { p.FollowStage = v; Modified(); if (v) SendEffect(); });
        Line(625, 531, 1163, 531, edge);
        T("Polling rate", 625, 549, 15, ink, true);
        int selected = p.Polling != 0 ? (int)p.Polling : actual[0].TryGetValue("Polling", out var a) ? 1000 / a[0] : 0;
        int j = 0;
        foreach (int hz in new[] { 125, 500, 1000 })
        {
            Btn(hz + " Hz", 811 + j++ * 119, 544, 113, () => { p.Polling = (Rate)hz; dirty = true; Queue(0, "Polling", new() { Polling = p.Polling }, delay: 180); }, false, hz == selected);
        }
        int seconds = p.SleepSeconds != 0 ? p.SleepSeconds : actual[0].TryGetValue("Sleep", out var sleep) ? Setting.Number(sleep) : 0;
        T("Sleep after", 625, 602, 15, ink, true);
        Slider(816, 616, 240, 1, 15, Math.Max(1, seconds / 60), mint, v => { p.SleepSeconds = v * 60; dirty = true; Queue(0, "Sleep", new() { SleepSeconds = p.SleepSeconds }, delay: 400); });
        T(seconds == 0 ? "—" : (seconds / 60d).ToString("0.#") + " min", 1086, 603, 15, mint, true);
    }
    void ResizeStages(int delta)
    {
        var list = Stages().ToList();
        if (delta > 0) list.Add(Math.Min(18000, list.Last() + 400)); else list.RemoveAt(list.Count - 1);
        p.ActiveStage = Math.Min(list.Count, Selected()); p.Stages = string.Join(",", list); p.Colors = string.Join(",", Swatches()); SendStages();
    }
    int LightIndex => p.Sync || page == 1 ? 0 : 1;
    string Rgb(int i) => i == 0 ? p.ColorForMouse() : p.KeyboardRgb;
    Effect Mode(int i)
    {
        var draft = i == 0 ? p.Mouse : p.Keyboard;
        return draft == Effect.Unchanged && actual[i].TryGetValue("Effect", out var a) ? (Effect)a[2] : draft;
    }
    Color Light(int i)
    {
        if ((i == 0 ? p.Mouse : p.Keyboard) == Effect.Unchanged && actual[i].TryGetValue("Effect", out var a) && a.Length >= 9) return C(a[6] << 16 | a[7] << 8 | a[8]);
        return Hex(Rgb(i));
    }
    IReadOnlyList<Effect> AvailableEffects => p.Sync ? devices[0].Effects.Intersect(devices[1].Effects).ToArray() : devices[LightIndex].Effects;
    void Sync(bool v)
    {
        if (v && Mode(0) != Effect.Unchanged && !devices[1].Effects.Contains(Mode(0)))
        {
            Notice($"0F/02 • {Mode(0)} is not supported on the keyboard. Choose a shared effect before linking.", true);
            return;
        }
        p.Sync = v;
        Modified(v ? "Lighting linked" : "Lighting unlinked");
        if (v) { SendEffect(); if (p.MouseBrightness >= 0) Brightness(p.MouseBrightness); }
    }
    void SendEffect(bool mouseOnly = false)
    {
        dirty = true;
        if (mouseOnly || p.Sync || page == 1 || page == 0)
        {
            if (p.FollowStage)
            {
                if (p.Stages == "") { p.ActiveStage = Selected(); p.Stages = string.Join(",", Stages()); p.Colors = string.Join(",", Swatches()); }
                p.Mouse = Effect.Static;
            }
            if (p.Mouse == Effect.Unchanged) p.Mouse = Mode(0) == Effect.Unchanged ? Effect.Static : Mode(0);
            Queue(0, "Lighting", new() { Mouse = p.Mouse, MouseRgb = p.ColorForMouse() }, delay: 320);
        }
        if (p.Sync || !mouseOnly && page == 2) Queue(1, "Lighting", new() { Keyboard = p.Sync ? p.Mouse : p.Keyboard, KeyboardRgb = p.Sync ? p.ColorForMouse() : p.KeyboardRgb }, delay: 320);
    }
    void Brightness(int v)
    {
        dirty = true;
        if (LightIndex == 0) { p.MouseBrightness = v; Queue(0, "Brightness", new() { MouseBrightness = v }, delay: 300); }
        if (p.Sync || LightIndex == 1) { if (!p.Sync) p.KeyboardBrightness = v; Queue(1, "Brightness", new() { KeyboardBrightness = v }, delay: 300); }
    }
    static Color Rainbow(double time)
    {
        int component(double offset) => (int)(140 + 112 * Math.Sin(time + offset));
        return Color.FromArgb(component(0), component(2.094), component(4.189));
    }
    void Lighting()
    {
        bool m = page == 1; int index = LightIndex;
        int x = m ? 604 : 280, y = m ? 185 : 384, w = m ? 584 : 908;
        Box(x, y, w, m ? 480 : 281, card, 15, edge);
        T("Lighting", x + 20, y + 13, 20, ink, true);
        Toggle("Sync devices", x + w - 210, y + 17, 189, p.Sync, Sync);
        var modes = AvailableEffects;
        int cell = (w - 32) / modes.Count;
        int j = 0;
        var color = Light(index);
        foreach (var mode in modes)
        {
            int a = x + 18 + cell * j++, b = y + (m ? 73 : 56);
            bool on = Mode(index) == mode;
            Box(a, b, cell - 6, 80, on ? tint : field, 9, on ? mint : edge);
            double t = Environment.TickCount64 / 420d;
            for (int k = 0; k < 8; k++)
            {
                var light = mode switch
                {
                    Effect.Wave => Rainbow(t + k * .56),
                    Effect.Spectrum => Rainbow(t),
                    Effect.Breathing => Color.FromArgb((int)(135 + 110 * Math.Sin(t)), color),
                    Effect.Reactive => Color.FromArgb((int)(30 + 220 * Math.Max(0, Math.Cos(t * 2 - k * .3))), color),
                    Effect.Off => edge,
                    _ => color
                };
                Box(a + (cell - 6) / 2 - 27 + 7 * k, b + 17, 5, 21, light, 2);
            }
            T(mode.ToString(), a, b + 46, 13, on ? mint : ink, true, cell - 6, true);
            Hit(a, b, cell - 6, 80, () =>
            {
                if (index == 0) { p.Mouse = mode; p.FollowStage = false; } else p.Keyboard = mode;
                SendEffect();
            });
        }
        int cy = y + (m ? 190 : 165);
        T("Color", x + 21, cy, 15, ink, true);
        Box(x + 96, cy - 5, 153, 37, field, 7);
        Dot(x + 117, cy + 13, 10, color); T("#" + (color.ToArgb() & 0xffffff).ToString("X6"), x + 136, cy, 15, ink, true);
        Hit(x + 96, cy - 5, 153, 37, () => OpenPicker(5));
        int level = index == 0 ? p.MouseBrightness : p.KeyboardBrightness;
        if (level < 0 && actual[index].TryGetValue("Brightness", out var a1)) level = (int)Math.Round(a1[2] / 2.55);
        int bx = m ? x + 21 : x + 342, by = m ? cy + 78 : cy;
        T("Brightness", bx, by, 15, ink, true);
        Slider(bx + 118, by + 14, 325, 0, 100, Math.Max(0, level), mint, Brightness);
        T(level < 0 ? "—" : level + "%", bx + 463, by, 15, mint, true);
        if (m) { Line(x + 22, 521, 1164, 521, edge); T("Reported by device", x + 21, 545, 15, muted); T(Value(0, "Effect") + "   ·   " + Value(0, "Brightness"), x + 21, 577, 19, ink, true); }
        T(p.Sync ? "Linked devices show shared effects only." : m ? "Scroll wheel only. No programmable logo on this model." : "One backlight zone. Wave and Reactive are unsupported.", x + 20, m ? 624 : 615, 13, muted);
    }
    Color sample;
    void OpenPicker(int n) { palette = n; sample = n == 5 ? Light(LightIndex) : Hex(Swatches()[n]); }
    void SetColor(Color c)
    {
        sample = c; string hex = (c.ToArgb() & 0xffffff).ToString("X6");
        if (palette < 5)
        {
            var colors = Swatches(); colors[palette] = hex; p.Colors = string.Join(",", colors);
            Modified("Stage color changed");
            if (p.FollowStage && palette + 1 == Selected()) SendEffect();
        }
        else
        {
            int i = LightIndex;
            var mode = AvailableEffects.Contains(Mode(i)) && Mode(i) is Effect.Breathing or Effect.Reactive ? Mode(i) : Effect.Static;
            if (i == 0) { p.MouseRgb = hex; p.Mouse = mode; p.FollowStage = false; } else { p.KeyboardRgb = hex; p.Keyboard = mode; }
            SendEffect();
        }
    }
    void Picker()
    {
        hits.Clear(); if (retry != null && pending == 0) Hit(1090, 691, 84, 36, retry); Box(0, 0, W, 677, Color.FromArgb(179, 5, 7, 10), 0);
        Box(389, 110, 462, 466, card, 20, edge);
        T(palette == 5 ? "Lighting color" : "Stage " + (palette + 1) + " color", 418, 132, 22, ink, true);
        Btn("Done", 735, 132, 87, () => palette = -1, true);
        Box(418, 194, 404, 76, sample, 12);
        int j = 0;
        foreach (var h in new[] { "FF5864", "FF943D", "FFE26F", "65E5C4", "3EBCFF", "736BFF", "CF73FC", "FFFFFF" })
        {
            int x = 439 + j++ * 51; Dot(x, 307, 16, Hex(h)); Hit(x - 18, 289, 36, 36, () => SetColor(Hex(h)));
        }
        int[] values = [sample.R, sample.G, sample.B];
        for (int i = 0; i < 3; i++)
        {
            int n = i, y = 347 + i * 46;
            T("RGB"[i].ToString(), 422, y, 16, ink, true);
            Slider(464, y + 14, 289, 0, 255, values[i], new[] { C(0xff5864), mint, C(0x419bff) }[i], v =>
            {
                SetColor(Color.FromArgb(n == 0 ? v : sample.R, n == 1 ? v : sample.G, n == 2 ? v : sample.B));
            });
            T(values[i].ToString(), 777, y, 15, ink, true);
        }
        T("HEX", 420, 509, 14, muted, true);
        Btn("#" + (sample.ToArgb() & 0xffffff).ToString("X6"), 473, 503, 148, () =>
        {
            var value = Ask("Hex color • RRGGBB", (sample.ToArgb() & 0xffffff).ToString("X6"))?.Trim().TrimStart('#');
            if (value == null) return;
            if (value.Length != 6) throw new IOException("Enter six hex digits.");
            SetColor(Hex(value));
        });
        T(palette == 5 ? "Live preview" : "Stage palette", 680, 509, 14, mint, true);
    }
}
