using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
partial class Dashboard
{
    const int W = 1220, H = 790;
    static Color C(int rgb) => Color.FromArgb(255, Color.FromArgb(rgb));
    static Color Hex(string s) => C(int.Parse(s, NumberStyles.HexNumber));
    static readonly Color bg = C(0x101216), side = C(0x15181e), card = C(0x1b1f26), edge = C(0x313741), ink = C(0xf1f4f8), muted = C(0xa6b0bf),
        mint = C(0x65e5c4), tint = C(0x1b3936), warn = C(0xffb091), field = C(0x242a34);
    Graphics g = null!;
    readonly Dictionary<(int, bool), Font> fonts = [];
    readonly List<(Rectangle area, Action<Point> click, bool slider)> hits = [];
    Action<Point>? drag;
    Point cursor = new(-1, -1);
    float ScaleFactor => Math.Min(ClientSize.Width / (float)W, ClientSize.Height / (float)H);
    Point Local(Point p) => new((int)((p.X - (ClientSize.Width - W * ScaleFactor) / 2) / ScaleFactor), (int)((p.Y - (ClientSize.Height - H * ScaleFactor) / 2) / ScaleFactor));
    void Hit(int x, int y, int w, int h, Action a) => hits.Add((new(x, y, w, h), _ => a(), false));
    void Safe(Action a) { try { a(); } catch (Exception e) { Notice(e.Message, true); } Invalidate(); }
    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        ClickAt(Local(e.Location));
    }
    void ClickAt(Point point)
    {
        var hit = hits.LastOrDefault(h => h.area.Contains(point));
        if (hit.click == null) return;
        if (hit.slider) drag = hit.click;
        Safe(() => hit.click(point));
    }
    protected override void OnMouseMove(MouseEventArgs e)
    {
        cursor = Local(e.Location);
        Cursor = hits.Any(h => h.area.Contains(cursor)) ? Cursors.Hand : Cursors.Default;
        if (drag != null) Safe(() => drag(cursor));
    }
    protected override void OnMouseUp(MouseEventArgs e) { drag = null; }
    protected override void OnMouseCaptureChanged(EventArgs e) { drag = null; }
    protected override void OnMouseWheel(MouseEventArgs e) { if (drawer) { scroll = Math.Clamp(scroll - Math.Sign(e.Delta) * 3, 0, Math.Max(0, history.Count - 7)); Invalidate(); } }
    static GraphicsPath Round(int x, int y, int w, int h, int radius)
    {
        int d = Math.Min(Math.Min(w, h), radius * 2);
        var p = new GraphicsPath();
        if (d <= 1) p.AddRectangle(new Rectangle(x, y, w, h));
        else
        {
            p.AddArc(x, y, d, d, 180, 90); p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90); p.AddArc(x, y + h - d, d, d, 90, 90); p.CloseFigure();
        }
        return p;
    }
    void Box(int x, int y, int w, int h, Color c, int r = 12, Color? border = null)
    {
        if (w <= 0 || h <= 0) return;
        using var shape = Round(x, y, w, h, r);
        using var brush = new SolidBrush(c); g.FillPath(brush, shape);
        if (border is Color outline) { using var pen = new Pen(outline); g.DrawPath(pen, shape); }
    }
    void Line(int x, int y, int x2, int y2, Color c, float width = 1)
    {
        using var pen = new Pen(c, width) { StartCap = LineCap.Round, EndCap = LineCap.Round };
        g.DrawLine(pen, x, y, x2, y2);
    }
    void Dot(int x, int y, int r, Color c) { using var b = new SolidBrush(c); g.FillEllipse(b, x - r, y - r, 2 * r, 2 * r); }
    void T(string text, int x, int y, int size = 15, Color? color = null, bool bold = false, int width = 0, bool center = false, int height = 0)
    {
        if (!fonts.TryGetValue((size, bold), out var f)) fonts[(size, bold)] = f = new Font(bold ? "Segoe UI Semibold" : "Segoe UI", size, GraphicsUnit.Pixel);
        using var brush = new SolidBrush(color ?? ink);
        using var format = new StringFormat
        {
            Alignment = center ? StringAlignment.Center : StringAlignment.Near,
            LineAlignment = StringAlignment.Center,
            Trimming = StringTrimming.EllipsisCharacter,
            FormatFlags = height > 0 ? 0 : StringFormatFlags.NoWrap
        };
        g.DrawString(text, f, brush, new RectangleF(x, y, width == 0 ? W - x : width, height == 0 ? size + 10 : height), format);
    }
    void Btn(string text, int x, int y, int w, Action action, bool primary = false, bool selected = false, int h = 36)
    {
        Box(x, y, w, h, primary ? mint : selected ? tint : field, 8, selected ? mint : null);
        T(text, x, y + (h - 24) / 2, 14, primary ? bg : selected ? mint : ink, true, w, true);
        Hit(x, y, w, h, action);
    }
    void Toggle(string text, int x, int y, int width, bool value, Action<bool> set)
    {
        T(text, x, y, text.Length > 16 && width < 220 ? 13 : 15, ink, true, width - 48);
        int right = x + width - 42;
        Box(right, y + 1, 42, 23, value ? mint : C(0x424957), 12);
        Dot(right + (value ? 30 : 12), y + 12, 8, value ? bg : ink);
        Hit(x, y - 5, width, 34, () => set(!value));
    }
    void Slider(int x, int y, int width, int min, int max, int value, Color color, Action<int> change, int step = 1)
    {
        int fill = (int)Math.Round(width * Math.Clamp((value - min) / (double)(max - min), 0, 1));
        Box(x, y - 3, width, 6, edge, 3); Box(x, y - 3, fill, 6, color, 3);
        Dot(x + fill, y, 8, ink); Dot(x + fill, y, 5, color);
        hits.Add((new(x - 8, y - 14, width + 16, 28), pt => change(Math.Clamp((int)Math.Round((pt.X - x) * (max - min) / (double)width / step) * step + min, min, max)), true));
    }
    void Mark(int x, int y)
    {
        for (int i = 0; i < 3; i++) Line(x + 9 * i, y + 22, x + 9 * i + 9, y, mint, 5);
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        int dark = 1;
        DwmSetWindowAttribute(Handle, 20, ref dark, 4);
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        g = e.Graphics; g.Clear(bg); hits.Clear();
        g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        var s = ScaleFactor;
        if (s <= 0) return;
        g.TranslateTransform((ClientSize.Width - W * s) / 2, (ClientSize.Height - H * s) / 2); g.ScaleTransform(s, s);
        Shell();
        if (page == 0) Overview(); else if (page <= 2) DevicePage(); else if (page == 3) MacroPage(); else if(page==5)LogitechPage();else Preferences();
        Footer();
        if (palette >= 0) Picker();
    }
    string? Ask(string title, string value, bool multi = false)
    {
        using var dialog = new Form { Text = "Nexus", ClientSize = new(460, multi ? 355 : 170), StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, BackColor = card, ForeColor = ink, Font = new("Segoe UI", 11) };
        var box = new TextBox { Multiline = multi, Text = value, BorderStyle = BorderStyle.None, BackColor = field, ForeColor = ink, Bounds = new(24, 60, 412, multi ? 215 : 30), AcceptsReturn = multi };
        var ok = new Button { Text = "Done", BackColor = mint, ForeColor = bg, FlatStyle = FlatStyle.Flat, Bounds = new(325, dialog.ClientSize.Height - 57, 110, 36), DialogResult = DialogResult.OK };
        dialog.Controls.AddRange([new Label { Text = title, Bounds = new(22, 18, 420, 32) }, box, ok]);
        int dark = 1; DwmSetWindowAttribute(dialog.Handle, 20, ref dark, 4);
        if (!multi) dialog.AcceptButton = ok;
        box.SelectAll();
        return dialog.ShowDialog(this) == DialogResult.OK ? box.Text : null;
    }
}
