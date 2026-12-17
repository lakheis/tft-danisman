// Oyunun üstüne çizilen yarı saydam katman (Blitz/Mobalytics tarzı paneller)
using System.Collections.Concurrent;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;

class OverlayData
{
    public List<CardMark> Cards { get; set; } = new();
    public CompInfo Comp { get; set; }
    public GamePlan Plan { get; set; }
}
class CardMark { public bool Buy { get; set; } public string Label { get; set; } }
class UnitIcon { public string Icon { get; set; } public string Name { get; set; } public int Cost { get; set; } public bool Owned { get; set; } public List<string> Items { get; set; } }
class CompInfo
{
    public string Name { get; set; }
    public string Tier { get; set; }
    public string Stats { get; set; }
    public List<UnitIcon> Units { get; set; } = new();
    public string BoardTitle { get; set; }
    public List<UnitIcon> Board { get; set; } = new();
    public List<string> Lines { get; set; } = new();
}
class PlanStep { public string At { get; set; } public string Text { get; set; } public bool Cur { get; set; } }
class GamePlan
{
    public string Title { get; set; }
    public string Now { get; set; }
    public string Econ { get; set; }
    public List<PlanStep> Steps { get; set; } = new();
}

// İkonları bir kez indirip saklar; indirme bitince katmanı yeniden çizer
static class Icons
{
    static readonly ConcurrentDictionary<string, Image> cache = new();
    static readonly ConcurrentDictionary<string, bool> loading = new();
    static readonly HttpClient http = new();
    public static Action Loaded;
    public static Image Get(string url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        if (cache.TryGetValue(url, out var img)) return img;
        if (loading.TryAdd(url, true))
            Task.Run(async () =>
            {
                try { cache[url] = Image.FromStream(new MemoryStream(await http.GetByteArrayAsync(url))); Loaded?.Invoke(); }
                catch { }
            });
        return null;
    }
}

class OverlayForm : Form
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint key);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref Point pd, ref Size sz, IntPtr src, ref Point ps, int key, ref Blend b, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte Op, Flags, Alpha, Format; }

    static readonly Color Bg = Color.FromArgb(228, 13, 16, 23), Line = Color.FromArgb(255, 42, 48, 62), Gold = Color.FromArgb(245, 184, 61),
        Txt = Color.FromArgb(234, 237, 243), Muted = Color.FromArgb(140, 150, 170), Bad = Color.FromArgb(248, 113, 113), Good = Color.FromArgb(74, 222, 128), Blue = Color.FromArgb(96, 165, 250);
    static readonly Color[] CostColor = { Color.Gray, Color.FromArgb(156, 163, 175), Color.FromArgb(34, 197, 94), Color.FromArgb(59, 130, 246), Color.FromArgb(168, 85, 247), Color.FromArgb(245, 158, 11) };

    OverlayData data = new();
    bool hidden, pageAlive;
    public void SetPageAlive(bool value) { if (value != pageAlive) { pageAlive = value; Redraw(); } }

    public OverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Bounds = Rectangle.Empty;
        Load += (_, _) => RegisterHotKey(Handle, 1, 0x2 | 0x4, (uint)Keys.O); // Ctrl+Shift+O: gizle/göster
        Icons.Loaded = () => BeginInvoke(Redraw);
    }
    // Katmanlı, tıklamayı oyuna geçiren, odak çalmayan pencere
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000; return cp; }
    }
    protected override bool ShowWithoutActivation => true;
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) { hidden = !hidden; if (hidden) Visible = false; }
        base.WndProc(ref m);
    }

    public void SetData(OverlayData d) => BeginInvoke(() => { data = d ?? new(); Redraw(); });

    public void Place(Rectangle r)
    {
        bool vis = !r.IsEmpty && !hidden;
        bool moved = vis && Bounds != r;
        if (moved) Bounds = r;
        if (vis != Visible) Visible = vis;
        if (vis && moved) Redraw();
        else if (vis && !drawnOnce) Redraw();
    }
    bool drawnOnce;

    void Redraw()
    {
        if (!Visible || Width < 50 || Height < 50) return;
        drawnOnce = true;
        using var bmp = new Bitmap(Width, Height, PixelFormat.Format32bppArgb);
        using (var g = Graphics.FromImage(bmp))
        {
            g.Clear(Color.Transparent);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.ScaleTransform(Width / 1920f, Height / 1080f); // her şey 1920x1080 ölçüsünde çizilir
            DrawAll(g);
        }
        var screen = GetDC(IntPtr.Zero);
        var mem = CreateCompatibleDC(screen);
        var hb = bmp.GetHbitmap(Color.FromArgb(0));
        var old = SelectObject(mem, hb);
        var size = bmp.Size; var src = Point.Empty; var dst = Location;
        var blend = new Blend { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
        UpdateLayeredWindow(Handle, screen, ref dst, ref size, mem, ref src, 0, ref blend, 2);
        SelectObject(mem, old); DeleteObject(hb); DeleteDC(mem); ReleaseDC(IntPtr.Zero, screen);
    }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    static void Panel(Graphics g, RectangleF r)
    {
        using var p = Round(r, 10);
        using (var b = new SolidBrush(Bg)) g.FillPath(b, p);
        using (var pen = new Pen(Line, 1.5f)) g.DrawPath(pen, p);
    }
    static void Pill(Graphics g, string text, Font f, Color back, Color fore, float x, float y, out float w)
    {
        var sz = g.MeasureString(text, f);
        w = sz.Width + 10;
        using (var p = Round(new RectangleF(x, y, w, sz.Height + 2), (sz.Height + 2) / 2)) using (var b = new SolidBrush(back)) g.FillPath(b, p);
        using var fb = new SolidBrush(fore);
        g.DrawString(text, f, fb, x + 5, y + 1);
    }
    static void Unit(Graphics g, UnitIcon u, float x, float y, float s)
    {
        var r = new RectangleF(x, y, s, s);
        var img = Icons.Get(u.Icon);
        using (var clip = Round(r, 6))
        {
            var st = g.Save();
            g.SetClip(clip);
            if (img != null)
            {
                var ia = new ImageAttributes();
                if (!u.Owned) ia.SetColorMatrix(new ColorMatrix { Matrix33 = 0.38f });
                g.DrawImage(img, Rectangle.Round(r), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
            }
            else using (var b = new SolidBrush(Color.FromArgb(40, 46, 60))) g.FillRectangle(b, r);
            g.Restore(st);
            using var pen = new Pen(CostColor[Math.Clamp(u.Cost, 0, 5)], u.Owned ? 2.5f : 1.5f);
            g.DrawPath(pen, clip);
        }
        if (u.Owned) using (var b = new SolidBrush(Good)) g.FillEllipse(b, x + s - 9, y - 3, 12, 12);
        if (u.Items != null)
            for (int i = 0; i < u.Items.Count && i < 3; i++)
            {
                var it = Icons.Get(u.Items[i]);
                if (it != null) g.DrawImage(it, x + i * (s / 3), y + s + 2, s / 3 - 1, s / 3 - 1);
            }
    }
    static float Wrap(Graphics g, string text, Font f, Color c, float x, float y, float w)
    {
        using var b = new SolidBrush(c);
        var h = g.MeasureString(text, f, (int)w).Height;
        g.DrawString(text, f, b, new RectangleF(x, y, w, h + 2));
        return h;
    }

    // Test: bir oyun karesinin üstüne katmanı çizip kaydeder
    public static void Preview(string shot, string json, string outPng)
    {
        var f = new OverlayForm { data = System.Text.Json.JsonSerializer.Deserialize<OverlayData>(File.ReadAllText(json), new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true }), pageAlive = true };
        using var bmp = new Bitmap(shot);
        for (int pass = 0; pass < 2; pass++)
        {
            using var g = Graphics.FromImage(bmp);
            if (pass == 0) { f.DrawAll(g); Thread.Sleep(2500); continue; } // ilk geçiş ikonları indirtir
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }
        using var clean = new Bitmap(shot);
        using (var g = Graphics.FromImage(clean)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.ScaleTransform(clean.Width / 1920f, clean.Height / 1080f); f.DrawAll(g); }
        clean.Save(outPng);
    }

    void DrawAll(Graphics g)
    {
        using var small = new Font("Segoe UI", 12.5f, GraphicsUnit.Pixel);
        using var body = new Font("Segoe UI Semibold", 14f, GraphicsUnit.Pixel);
        using var head = new Font("Segoe UI", 17f, FontStyle.Bold, GraphicsUnit.Pixel);
        using var badge = new Font("Segoe UI", 15f, FontStyle.Bold, GraphicsUnit.Pixel);

        if (!pageAlive)
        {
            Panel(g, new RectangleF(1290, 56, 460, 40));
            Wrap(g, "TFT Yardımcı: danışman sayfası kapalı (tepsi simgesine çift tıkla)", body, Muted, 1302, 66, 440);
            return;
        }

        // Dükkan: alınacak kartlar
        for (int i = 0; i < Math.Min(5, data.Cards.Count); i++)
        {
            var m = data.Cards[i];
            if (!m.Buy) continue;
            var c = Zones.ShopCards[i];
            var col = m.Label == "AL" ? Gold : m.Label == "★2" ? Good : Blue;
            using (var p = Round(c, 6)) using (var pen = new Pen(col, 4)) g.DrawPath(pen, p);
            var sz = g.MeasureString(m.Label, badge);
            Pill(g, m.Label, badge, col, Color.FromArgb(15, 15, 20), c.X + (c.Width - sz.Width - 10) / 2, c.Y - 15, out _);
        }

        // Sağ üst: hedef komp
        var comp = data.Comp;
        if (comp != null)
        {
            float x = 1290, y = 56, w = 462, pad = 12, cy = y + pad;
            float rows = 150 + (comp.Board.Count > 0 ? 62 : 0) + comp.Lines.Count * 19;
            Panel(g, new RectangleF(x, y, w, rows));
            Pill(g, "HEDEF KOMP", small, Color.FromArgb(38, 44, 58), Muted, x + pad, cy, out var pw);
            if (!string.IsNullOrEmpty(comp.Tier))
            {
                var tc = comp.Tier == "S" ? Bad : comp.Tier == "A" ? Gold : comp.Tier == "B" ? Good : Blue;
                Pill(g, comp.Tier, small, tc, Color.Black, x + pad + pw + 6, cy, out _);
            }
            cy += 20;
            Wrap(g, comp.Name, head, Txt, x + pad, cy, w - 2 * pad); cy += 24;
            Wrap(g, comp.Stats, small, Muted, x + pad, cy, w - 2 * pad); cy += 20;
            float s = 42, gap = (w - 2 * pad - s * 9) / 8;
            for (int i = 0; i < comp.Units.Count && i < 10; i++) Unit(g, comp.Units[i], x + pad + i * (s + Math.Max(gap, 4)), cy, s);
            cy += s + 22;
            if (comp.Board.Count > 0)
            {
                Wrap(g, comp.BoardTitle, small, Gold, x + pad, cy, w); cy += 16;
                for (int i = 0; i < comp.Board.Count && i < 11; i++) Unit(g, comp.Board[i], x + pad + i * 37, cy, 32);
                cy += 44;
            }
            foreach (var l in comp.Lines)
            {
                cy += Wrap(g, l, body, l.StartsWith("⚠") ? Bad : Txt, x + pad, cy, w - 2 * pad) + 2;
            }
        }

        // Sol alt: oyun planı
        var plan = data.Plan;
        if (plan != null)
        {
            float x = 10, w = 258, pad = 10;
            var steps = plan.Steps;
            int cur = Math.Max(0, steps.FindIndex(s => s.Cur));
            var show = steps.Skip(Math.Max(0, cur - 1)).Take(4).ToList();
            float h = 64 + g.MeasureString(plan.Now ?? "", body, (int)(w - 2 * pad)).Height + show.Count * 32;
            float y = 1024 - h;
            Panel(g, new RectangleF(x, y, w, h));
            float cy = y + pad;
            Pill(g, "OYUN PLANI", small, Color.FromArgb(38, 44, 58), Muted, x + pad, cy, out var pw);
            Wrap(g, plan.Title, body, Gold, x + pad + pw + 6, cy, w - pw - 2 * pad); cy += 22;
            using (var p = Round(new RectangleF(x + pad - 4, cy - 2, w - 2 * pad + 8, g.MeasureString(plan.Now ?? "", body, (int)(w - 2 * pad)).Height + 6), 6))
            using (var b = new SolidBrush(Color.FromArgb(60, Gold))) g.FillPath(b, p);
            cy += Wrap(g, plan.Now ?? "", body, Txt, x + pad, cy, w - 2 * pad) + 8;
            Wrap(g, plan.Econ ?? "", small, Muted, x + pad, cy, w - 2 * pad); cy += 18;
            foreach (var s in show)
            {
                var col = s.Cur ? Gold : Muted;
                Wrap(g, s.At, small, col, x + pad, cy + 1, 30);
                Wrap(g, s.Text, small, s.Cur ? Txt : Muted, x + pad + 30, cy, w - 2 * pad - 30);
                cy += 32;
            }
        }
    }
}



