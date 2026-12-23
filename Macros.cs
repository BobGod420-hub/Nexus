partial class Dashboard
{
    void EditBindings()
    {
        var script = Ask("Bindings • one per line, e.g. F8=macro", p.Bindings, true);
        if (script == null) return;
        Actions.Map(script); p.Bindings = script; Configure(); Modified("Bindings updated");
    }
    void Bindings()
    {
        bool m = page == 1; int x = m ? 604 : 280, y = m ? 185 : 385;
        Box(x, y, m ? 584 : 908, m ? 480 : 280, card, 16, edge);
        string source = m ? zone == 2 ? "XButton2" : "XButton1" : "F8";
        T(m ? zone == 2 ? "Forward button" : "Back button" : "Key assignments", x + 22, y + 21, 21, ink, true);
        T("Quick assignment   /   " + source, x + 22, y + 65, 15, muted);
        int j = 0;
        foreach (var option in new[] { "macro", "dpi", "next", "MediaPlayPause", "block" })
        {
            int i = j++;
            Btn(new[] { "Macro", "Cycle DPI", "Next profile", "Play / pause", "Block" }[i], x + 20 + i * 109, y + 105, 103, () =>
            {
                var map = Actions.Map(p.Bindings); map[Enum.Parse<Keys>(source)] = option;
                p.Bindings = string.Join(Environment.NewLine, map.Select(k => k.Key + "=" + k.Value));
                Configure(); Modified(source + " → " + option);
            }, false, Actions.Map(p.Bindings).GetValueOrDefault(Enum.Parse<Keys>(source)) == option);
        }
        Toggle("Global mappings", x + 22, y + 169, 520, hooks != null, Mappings);
        Btn("Edit assignments", x + 22, y + 218, 181, EditBindings);
        Btn("Macro studio", x + 215, y + 218, 152, () => Navigate(3));
        if (m) T("Mappings affect all Windows devices. F12 stops.", x + 22, y + 300, 15, muted);
    }
    void MacroPage()
    {
        var steps = Actions.Parse(p.Macro);
        Box(280, 185, 550, 480, card, 16, edge); Box(846, 185, 342, 480, card, 16, edge);
        T("Sequence", 303, 205, 20, ink, true);
        Btn("Edit steps", 555, 204, 117, () =>
        {
            var draft = Ask("Steps • down A; wait 80; up A", p.Macro, true);
            if (draft != null) { Actions.Parse(draft); p.Macro = draft; Modified("Sequence updated"); }
        });
        Btn("●  Record", 685, 204, 120, Record, true);
        T(steps.Count + " events    /    " + steps.Sum(s => s.Delay) + " ms of delays", 303, 251, 14, muted);
        if (steps.Count == 0)
        {
            for (int i = 0; i < 19; i++) { int h = 12 + (int)(34 * (1 + Math.Sin(i * 1.35)) * .5); Box(453 + i * 11, 390 - h / 2, 5, h, mint, 3); }
            T("Record your first sequence", 300, 432, 20, ink, true, 510, true);
            T("Capture keystrokes, clicks and pauses.", 300, 470, 15, muted, false, 510, true);
        }
        int j = 0;
        foreach (var s in steps.Take(7))
        {
            int y = 294 + j++ * 49; Box(302, y, 505, 42, field, 7);
            T(j.ToString("00"), 318, y + 8, 14, muted);
            T(s.Delay > 0 ? "Pause" : s.Up ? "Release" : "Press", 386, y + 8, 15, ink, true);
            T(s.Delay > 0 ? s.Delay + " ms" : s.Key.ToString(), 650, y + 8, 15, mint, true);
        }
        if (steps.Count > 7) T("Open Edit steps for all events.", 305, 635, 13, muted);
        T("Assignments", 868, 205, 20, ink, true);
        Toggle("Global mappings", 868, 262, 294, hooks != null, Mappings);
        T("All Windows input devices  ·  F12 stops", 868, 298, 14, muted);
        Line(868, 342, 1164, 342, edge);
        int k = 0;
        foreach (var pair in Actions.Map(p.Bindings).Take(5))
        {
            T(pair.Key.ToString(), 870, 360 + k * 43, 15, ink, true, 135);
            T(pair.Value, 1012, 360 + k++ * 43, 15, mint, true, 148);
        }
        if (k == 0) T("No assignments yet", 868, 366, 15, muted);
        Btn("Edit assignments", 868, 601, 294, EditBindings);
    }
}
