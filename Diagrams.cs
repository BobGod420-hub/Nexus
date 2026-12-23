using System.Drawing.Drawing2D;
partial class Dashboard
{
    void MouseArt(int x, int y, float scale, Color light, bool interactive = false)
    {
        var save = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(scale, scale);
        using var body = new GraphicsPath();
        body.AddBezier(48, 24, 71, 0, 142, -6, 177, 28);
        body.AddBezier(177, 28, 212, 68, 190, 126, 207, 192);
        body.AddBezier(207, 192, 232, 288, 180, 330, 110, 325);
        body.AddBezier(110, 325, 63, 321, 42, 302, 17, 272);
        body.AddBezier(17, 272, -3, 247, 6, 221, 24, 188);
        body.AddBezier(24, 188, 47, 146, 11, 69, 48, 24);
        using var shadow = new SolidBrush(C(0x0b0d12));
        using var bevel = new Pen(C(0x525b69), 2);
        g.FillPath(shadow, body); g.DrawPath(bevel, body);
        using var shell = new LinearGradientBrush(new Point(49, 72), new Point(178, 320), C(0x49515e), C(0x242931));
        using var top = new GraphicsPath();
        top.AddBezier(54, 149, 58, 203, 31, 255, 68, 296);
        top.AddBezier(68, 296, 105, 334, 194, 313, 196, 250);
        top.AddBezier(196, 250, 198, 193, 174, 180, 179, 128);
        top.AddBezier(179, 128, 127, 164, 92, 159, 54, 149);
        g.FillPath(shell, top); g.DrawPath(bevel, top);
        for (int i = 0; i < 2; i++)
        {
            using var plate = new GraphicsPath();
            if (i == 0) { plate.AddBezier(45, 133, 30, 35, 51, 19, 108, 11); plate.AddLine(108, 11, 100, 142); plate.AddLine(100, 142, 45, 133); }
            else { plate.AddBezier(128, 11, 181, 9, 200, 55, 181, 119); plate.AddLine(181, 119, 128, 143); plate.AddLine(128, 143, 128, 11); }
            using var key = new LinearGradientBrush(new Point(35, 0), new Point(190, 130), C(0x606977), C(0x282e38));
            g.FillPath(key, plate); g.DrawPath(bevel, plate);
        }
        Box(100, 36, 29, 71, bg, 13);
        for (int i = 18; i >= 9; i -= 3) Dot(114, 70, i, Color.FromArgb(25, light));
        Box(104, 45, 21, 50, light, 9); Box(108, 44, 13, 51, bg, 5);
        for (int i = 50; i < 93; i += 5) Line(110, i, 119, i, edge, 2);
        Box(105, 112, 18, 19, C(0x404854), 5);
        for (int i = 0; i < 2; i++) Box(28, 110 + 36 * i, 17, 31, zone == 2 + i && interactive ? mint : C(0x505c6c), 6);
        for (int row = 0; row < 8; row++) for (int col = 0; col < 4; col++) Dot(24 + col * 6 - row / 2, 205 + row * 6, 1, C(0x3e4650));
        for (int i = 0; i < 3; i++) Line(104 + i * 9, 260, 113 + i * 9, 239, light, 4);
        g.Restore(save);
        if (!interactive) return;
        void Target(int n, int a, int b, string label, int dx, int dy)
        {
            int cx = x + (int)(a * scale), cy = y + (int)(b * scale);
            var active = zone == n;
            Line(cx, cy, dx + 40, dy + 14, active ? mint : muted);
            Dot(cx, cy, 6, bg); Dot(cx, cy, 3, active ? mint : ink);
            Btn(label, dx, dy, 80, () => ChooseZone(n), false, active, 30);
            Hit(cx - 14, cy - 14, 28, 28, () => ChooseZone(n));
        }
        Target(0, 115, 68, "Wheel", 504, 228); Target(1, 119, 252, "Logo", 504, 433);
        Target(2, 35, 125, "Forward", 287, 264); Target(3, 34, 164, "Back", 287, 344);
        Target(4, 114, 122, "DPI", 504, 306);
    }
    void KeysArt(int x, int y, float scale, Color light, bool interactive = false)
    {
        var save = g.Save(); g.TranslateTransform(x, y); g.ScaleTransform(scale, scale);
        Box(0, 0, 700, 239, C(0x090c10), 11, C(0x586371));
        Box(7, 7, 686, 223, Color.FromArgb(65, light), 7);
        void Key(int a, int b, int w, int h, string label)
        {
            Box(a, b, w - 2, h - 2, C(0x11151c), 4);
            Box(a + 1, b + 1, w - 4, h - 6, C(0x303743), 4, C(0x454d59));
            T(label, a, b + (h - 24) / 2, 11, ink, false, w, true);
        }
        string[] labels = ["Esc 1 2 3 4 5 6 7 8 9 10 11 12", "~ 1 2 3 4 5 6 7 8 9 0 - + Back", "Tab Q W E R T Y U I O P [ ] |", "Caps A S D F G H J K L : ' Enter", "Shift Z X C V B N M , . / Shift", "Ctrl ◆ Alt _ Alt ◆ Fn Ctrl"];
        for (int r = 0; r < 6; r++)
        {
            var row = labels[r].Split(' '); int a = 13, b = 13 + 35 * r + (r > 0 ? 5 : 0);
            for (int i = 0; i < row.Length; i++)
            {
                int w = r switch { 0 => 34, 1 when i == 13 => 58, 2 when i == 0 || i == 13 => 44, 3 when i == 0 => 53, 3 when i == 12 => 62, 4 when i == 0 => 68, 4 when i == 11 => 76, 5 => i == 3 ? 188 : 37, _ => 30 };
                Key(a, b, w, 34, r == 0 && i > 0 ? "F" + i : row[i]); a += w;
            }
        }
        for (int i = 0; i < 9; i++)
        {
            int a = 472 + i % 3 * 30, b = 13 + i / 3 * 35 + (i >= 3 ? 5 : 0);

            Key(a, b, 30, 34, new[] { "Pr", "Sc", "Br", "Ins", "Hm", "↑", "Del", "End", "↓", "", "", "" }[i]);
        }
        Key(502, 158, 30, 34, "↑");
        for (int i = 0; i < 3; i++) Key(472 + i * 30, 193, 30, 34, new[] { "←", "↓", "→" }[i]);
        for (int i = 0; i < 20; i++)
        {
            if (i is 11 or 17 or 19) continue;
            Key(570 + i % 4 * 30, 53 + i / 4 * 35, i == 16 ? 60 : 30, i is 7 or 15 ? 69 : 34, "N/*-789+456+123E00.E"[i].ToString());
        }
        for (int i = 0; i < 3; i++) Dot(615 + i * 16, 28, 3, i == 0 ? light : edge);
        Box(30, 232, 637, 2, light, 1); g.Restore(save);
        if (!interactive) return;
        int[] stops = [0, 466, 566, 700];
        for (int i = 0; i < 3; i++)
        {
            int n = i, a = x + (int)(scale * stops[i]), w = (int)((stops[i + 1] - stops[i]) * scale);
            if (zone == n) Box(a, y, w, (int)(239 * scale), Color.FromArgb(20, mint), 6, mint);
            Hit(a, y, w, (int)(239 * scale), () => { zone = n; tab = 1; });
        }
    }
}
