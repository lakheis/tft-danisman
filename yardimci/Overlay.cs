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
    public List<AugMark> Augs { get; set; } = new();
    public Dictionary<string, ItemInfo> ItemInfo { get; set; } = new(); // eşya simgesinin adresi → adı ve parçaları
}
class ItemInfo { public string Name { get; set; } public List<ItemPart> Parts { get; set; } = new(); }
class ItemPart { public string Name { get; set; } public string Icon { get; set; } }
// Eklenti seçim ekranında bir kartın altına konacak tier harfi (konum 1920x1080 ölçüsünde)
class AugMark { public float X { get; set; } public float Y { get; set; } public string Tier { get; set; } public string Name { get; set; } public bool Comp { get; set; } }
class CardMark { public bool Buy { get; set; } public string Label { get; set; } }
class UnitIcon { public string Icon { get; set; } public string Name { get; set; } public int Cost { get; set; } public bool Owned { get; set; } public List<string> Items { get; set; } public string Lock { get; set; } /* kilitliyse açılma koşulu */ public int Stars { get; set; } /* reroll hedefi: 3 */ }
class CompInfo
{
    public string Id { get; set; }
    public string Name { get; set; }
    public string Tier { get; set; }
    public string Stats { get; set; }
    public List<UnitIcon> Units { get; set; } = new();
    public List<LevelRow> Levels { get; set; } = new();
    public List<string> Lines { get; set; } = new();
    public bool Locked { get; set; }      // bu komp seçildi (takipte)
    public bool Expanded { get; set; }    // komp listesi açık
    public List<AltComp> Alts { get; set; } = new();
}
class LevelRow { public int Level { get; set; } public bool Cur { get; set; } public string Info { get; set; } public List<UnitIcon> Units { get; set; } = new(); public int More { get; set; } public bool Open { get; set; } public List<LevelAlt> Alts { get; set; } = new(); }
class LevelAlt { public string Info { get; set; } public List<UnitIcon> Units { get; set; } = new(); }
class AltComp { public string Id { get; set; } public string Name { get; set; } public string Tier { get; set; } public string Stats { get; set; } public string Warn { get; set; } public bool Sel { get; set; } public bool Target { get; set; } public List<UnitIcon> Units { get; set; } = new(); }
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
                // İnmediyse 15 sn sonra tekrar denenebilsin (yoksa simge uygulama kapanana kadar boş kalıyordu)
                catch { await Task.Delay(15000); loading.TryRemove(url, out _); Loaded?.Invoke(); }
            });
        return null;
    }
}

class OverlayForm : Form
{
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint key);
    [DllImport("user32.dll", SetLastError = true)] static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref Point pd, ref Size sz, IntPtr src, ref Point ps, int key, ref Blend b, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Blend { public byte Op, Flags, Alpha, Format; }

    static readonly Color Bg = Color.FromArgb(228, 13, 16, 23), Line = Color.FromArgb(255, 42, 48, 62), Gold = Color.FromArgb(245, 184, 61),
        Txt = Color.FromArgb(234, 237, 243), Muted = Color.FromArgb(140, 150, 170), Bad = Color.FromArgb(248, 113, 113), Good = Color.FromArgb(74, 222, 128), Blue = Color.FromArgb(96, 165, 250);
    static readonly Color[] CostColor = { Color.Gray, Color.FromArgb(156, 163, 175), Color.FromArgb(34, 197, 94), Color.FromArgb(59, 130, 246), Color.FromArgb(168, 85, 247), Color.FromArgb(245, 158, 11) };

    volatile OverlayData data = new();
    bool hidden, pageAlive;
    public void SetPageAlive(bool value) { if (value != pageAlive) { pageAlive = value; RequestRedraw(); } }
    // Maç dışındayken (ya da tur okunamıyorsa) küçük bir durum yazısı: uygulamanın açık olduğu ve neyi beklediği görünsün
    volatile string status;
    public void SetStatus(string s) { if (s != status) { status = s; RequestRedraw(); } }

    public OverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        Bounds = Rectangle.Empty;
        Load += (_, _) => RegisterHotKey(Handle, 1, 0x2 | 0x4, (uint)Keys.O); // Ctrl+Shift+O: gizle/göster
        Icons.Loaded = RequestRedraw;
    }
    // Katmanlı, tıklamayı oyuna geçiren, odak çalmayan pencere
    protected override CreateParams CreateParams
    {
        get { var cp = base.CreateParams; cp.ExStyle |= 0x80000 | 0x20 | 0x80 | 0x08000000; return cp; }
    }
    protected override bool ShowWithoutActivation => true;
    protected override void WndProc(ref Message m)
    {
        if (m.Msg == 0x0312) { hidden = !hidden; if (hidden) { Visible = false; shown = false; } }
        base.WndProc(ref m);
    }

    public void SetData(OverlayData d)
    {
        data = d ?? new(); RequestRedraw();
        PreloadParts(d);
    }
    // Tarif kutusundaki parça simgeleri önceden insin: üzerine gelince boş görünmesin
    static void PreloadParts(OverlayData d)
    {
        if (d?.ItemInfo != null) foreach (var i in d.ItemInfo.Values) foreach (var p in i.Parts ?? new()) Icons.Get(p.Icon);
    }

    // Fare kancası ayrı iş parçacığında: görünürlüğü oradan okunabilsin diye ayrıca tutulur
    volatile bool shown;
    public bool Shown => shown && !hidden;
    public void Place(Rectangle r)
    {
        bool vis = !r.IsEmpty && !hidden;
        bool moved = vis && Bounds != r;
        if (moved) Bounds = r;
        if (vis != Visible) Visible = vis;
        shown = vis;
        // Oyun öne gelince katmanın üstüne çıkabiliyor: her seferinde tekrar en üste al (odak çalmadan)
        if (vis) SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010 | 0x0040);
        if (vis && moved) Redraw();
        else if (vis && !drawnOnce) Redraw();
    }
    bool drawnOnce;

    // Peş peşe gelen çizim isteklerini birleştir: bir çizim bitmeden yenisi kuyruğa girmez
    int redrawPending;
    public void RequestRedraw()
    {
        if (!IsHandleCreated) return;
        if (Interlocked.Exchange(ref redrawPending, 1) == 0)
            try { BeginInvoke(() => { redrawPending = 0; Redraw(); }); } catch { redrawPending = 0; }
    }

    // Çizim yüzeyi bir kez oluşturulur ve tekrar kullanılır (her çizimde 8 MB'lık tampon açmamak için)
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo bi, uint usage, out IntPtr bits, IntPtr sec, uint off);
    [StructLayout(LayoutKind.Sequential)] struct BitmapInfo { public int Size, Width, Height; public short Planes, BitCount; public int Compression, SizeImage, XPels, YPels, ClrUsed, ClrImportant; }
    IntPtr memDC, dib, oldObj; Bitmap surf; Size surfSize;
    Bitmap Surface(int w, int h)
    {
        if (surf != null && surfSize.Width == w && surfSize.Height == h) return surf;
        if (surf != null) { surf.Dispose(); SelectObject(memDC, oldObj); DeleteObject(dib); DeleteDC(memDC); }
        var screen = GetDC(IntPtr.Zero); memDC = CreateCompatibleDC(screen); ReleaseDC(IntPtr.Zero, screen);
        var bi = new BitmapInfo { Size = 40, Width = w, Height = -h, Planes = 1, BitCount = 32 };
        dib = CreateDIBSection(memDC, ref bi, 0, out var bits, IntPtr.Zero, 0);
        oldObj = SelectObject(memDC, dib);
        surfSize = new Size(w, h);
        return surf = new Bitmap(w, h, w * 4, PixelFormat.Format32bppPArgb, bits);
    }
    void Render(int w, int h)
    {
        var bmp = Surface(w, h);
        using var g = Graphics.FromImage(bmp);
        g.CompositingMode = CompositingMode.SourceCopy; g.Clear(Color.Transparent); g.CompositingMode = CompositingMode.SourceOver;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        g.InterpolationMode = InterpolationMode.HighQualityBilinear;
        g.ScaleTransform(w / 1920f, h / 1080f); // her şey 1920x1080 ölçüsünde çizilir
        DrawAll(g);
    }
    void Redraw()
    {
        if (!Visible || Width < 50 || Height < 50) return;
        drawnOnce = true;
        Render(Width, Height);
        var size = surfSize; var src = Point.Empty; var dst = Location;
        var blend = new Blend { Op = 0, Flags = 0, Alpha = 255, Format = 1 };
        UpdateLayeredWindow(Handle, IntPtr.Zero, ref dst, ref size, memDC, ref src, 0, ref blend, 2);
    }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        var p = new GraphicsPath(); float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure(); return p;
    }
    static RectangleF lastPanel; // son çizilen panel (sürükleme alanı)
    static void Panel(Graphics g, RectangleF r)
    {
        lastPanel = r;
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
    // Reroll hedefi: simgenin üst kenarında, ortada üç altın yıldız (koyu kenarlı, Blitz'teki gibi)
    static void Stars(Graphics g, float cx, float cy, float r)
    {
        float gap = r * 1.75f;
        using var fill = new SolidBrush(Color.FromArgb(252, 211, 77));
        using var edge = new Pen(Color.FromArgb(230, 20, 16, 8), Math.Max(1.2f, r / 4)) { LineJoin = System.Drawing.Drawing2D.LineJoin.Round };
        for (int i = -1; i <= 1; i++)
        {
            var p = new PointF[10];
            for (int k = 0; k < 10; k++)
            {
                double a = -Math.PI / 2 + k * Math.PI / 5, rr = k % 2 == 0 ? r : r * 0.45;
                p[k] = new PointF(cx + i * gap + (float)(Math.Cos(a) * rr), cy + (float)(Math.Sin(a) * rr));
            }
            g.DrawPolygon(edge, p); g.FillPolygon(fill, p);
        }
    }
    void Unit(Graphics g, UnitIcon u, float x, float y, float s)
    {
        var r = new RectangleF(x, y, s, s);
        var img = Scaled(u.Icon, s, u.Owned ? 1f : 0.38f, 6);
        using (var clip = Round(r, 6))
        {
            if (img != null) g.DrawImage(img, x, y, s, s);
            else using (var b = new SolidBrush(Color.FromArgb(40, 46, 60))) g.FillPath(b, clip);
            using var pen = new Pen(CostColor[Math.Clamp(u.Cost, 0, 5)], u.Owned ? 2.5f : 1.5f);
            g.DrawPath(pen, clip);
        }
        if (u.Owned) using (var b = new SolidBrush(Good)) g.FillEllipse(b, x + s - 9, y - 3, 12, 12);
        if (u.Stars >= 3) { float sr = Math.Max(3.2f, s * 0.14f); Stars(g, x + s / 2, y + sr + 1, sr); }
        if (u.Lock != null)
        {
            // Kilit: koyu daire içinde asma kilit; üzerine gelince açılma koşulu
            float k = Math.Max(14, s * 0.5f), kx = x + (s - k) / 2, ky = y + (s - k) / 2;
            using (var b = new SolidBrush(Color.FromArgb(215, 10, 12, 18))) g.FillEllipse(b, kx - 3, ky - 3, k + 6, k + 6);
            using (var pen = new Pen(Gold, Math.Max(1.5f, k / 9))) g.DrawArc(pen, kx + k * 0.28f, ky + k * 0.05f, k * 0.44f, k * 0.5f, 180, 180);
            using (var b = new SolidBrush(Gold)) g.FillRectangle(b, kx + k * 0.2f, ky + k * 0.4f, k * 0.6f, k * 0.45f);
            tips.Add((new RectangleF(x, y, s, s), $"{u.Name} ({u.Cost} altın){(u.Stars >= 3 ? " · hedef 3★" : "")} · kilitli\nAçmak için: {u.Lock}"));
        }
        // Üzerine gelince adı (kilitli olanınki yukarıda, açılma koşuluyla)
        else tips.Add((new RectangleF(x, y, s, s), $"{u.Name} ({u.Cost} altın){(u.Stars >= 3 ? " · hedef 3★" : "")}{(u.Owned ? " · sende var" : "")}"));
        if (u.Items != null)
            for (int i = 0; i < u.Items.Count && i < 3; i++)
            {
                var it = Scaled(u.Items[i], s / 3 - 1, 1f, 0);
                if (it != null) g.DrawImage(it, x + i * (s / 3), y + s + 2, s / 3 - 1, s / 3 - 1);
                // Üzerine gelince tarifi. Simge küçük: alttan biraz pay ver
                if (data?.ItemInfo?.ContainsKey(u.Items[i]) == true) tips.Add((new RectangleF(x + i * (s / 3), y + s, s / 3, s / 3 + 5), ItemTip + u.Items[i]));
            }
    }
    // Simgeyi bir kez istenen boyda, köşeleri yuvarlatılmış ve (sende yoksa) soluk hazırla; sonra hep onu çiz
    static readonly ConcurrentDictionary<(string, int, float, int), Bitmap> scaled = new();
    static Bitmap Scaled(string url, float size, float alpha, int rad)
    {
        int n = Math.Max(4, (int)Math.Round(size));
        if (string.IsNullOrEmpty(url)) return null;
        if (scaled.TryGetValue((url, n, alpha, rad), out var bm)) return bm;
        var src = Icons.Get(url);
        if (src == null) return null;
        using var tmp = new Bitmap(n, n, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(tmp))
        {
            g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            using var ia = new ImageAttributes();
            if (alpha < 1) ia.SetColorMatrix(new ColorMatrix { Matrix33 = alpha });
            g.DrawImage(src, new Rectangle(0, 0, n, n), 0, 0, src.Width, src.Height, GraphicsUnit.Pixel, ia);
        }
        var res = new Bitmap(n, n, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(res))
        {
            if (rad == 0) g.DrawImageUnscaled(tmp, 0, 0);
            else { g.SmoothingMode = SmoothingMode.AntiAlias; using var tb = new TextureBrush(tmp); using var p = Round(new RectangleF(0, 0, n, n), rad); g.FillPath(tb, p); }
        }
        return scaled[(url, n, alpha, rad)] = res;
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
        PreloadParts(f.data);
        using var bmp = new Bitmap(shot);
        for (int pass = 0; pass < 2; pass++)
        {
            using var g = Graphics.FromImage(bmp);
            if (pass == 0) { f.DrawAll(g); Thread.Sleep(2500); continue; } // ilk geçiş ikonları indirtir
            g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
        }
        // Önizlemede bir açıklama göster: TFT_DENEME_ESYA=n ise n'inci eşyanınki, yoksa ilki
        var shownTip = int.TryParse(Environment.GetEnvironmentVariable("TFT_DENEME_ESYA"), out var en) ? f.tips.Where(q => q.t.StartsWith(ItemTip, StringComparison.Ordinal)).Skip(en).Take(1).ToList() : f.tips;
        if (shownTip.Count > 0) f.tip = shownTip[0];
        using var clean = new Bitmap(shot);
        using (var g = Graphics.FromImage(clean)) { g.SmoothingMode = SmoothingMode.AntiAlias; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit; g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.ScaleTransform(clean.Width / 1920f, clean.Height / 1080f); f.DrawAll(g); }
        clean.Save(outPng);
        // Süre ölçümü: gerçek çizimdeki gibi (yüzey + çizim)
        f.Render(1920, 1080);
        var sw = System.Diagnostics.Stopwatch.StartNew();
        for (int i = 0; i < 20; i++) f.Render(1920, 1080);
        File.WriteAllText(outPng + ".txt", $"çizim: {sw.ElapsedMilliseconds / 20.0} ms");
    }

    // Tıklanabilir alanlar (1920x1080 ölçüsünde); fare kancası buradan bakar
    readonly List<(RectangleF r, string a)> hits = new();
    // Fare kancası ayrı iş parçacığında çalışır: çizimin bıraktığı değişmez kopyalara bakar
    volatile (RectangleF r, string a)[] hitSnap = [];
    volatile (RectangleF r, string t)[] tipSnap = [];
    volatile (RectangleF r, string id)[] panelSnap = [];
    public string HitTest(float x, float y)
    {
        if (!Shown) return null;
        foreach (var h in hitSnap) if (h.r.Contains(x, y)) return h.a;
        return null;
    }
    // Üzerine gelince açıklama (kilitli şampiyonlar); fare kancası her harekette çağırır,
    // sadece açıklama değişince yeniden çizer
    readonly List<(RectangleF r, string t)> tips = new();
    sealed record Tip(RectangleF R, string T);
    volatile Tip tipBox;
    (RectangleF r, string t)? tip { get => tipBox == null ? null : (tipBox.R, tipBox.T); set => tipBox = value == null ? null : new Tip(value.Value.r, value.Value.t); }
    public void Hover(float x, float y)
    {
        if (!Shown) return;
        Tip found = null;
        foreach (var t in tipSnap) if (t.r.Contains(x, y)) { found = new Tip(t.r, t.t); break; }
        if (found == tipBox || (found != null && found.Equals(tipBox))) return;
        tipBox = found;
        RequestRedraw(); // kanca hemen dönsün (Windows yavaş kancayı devre dışı bırakır)
    }
    const string ItemTip = "\u0001"; // bu işaretle başlayan açıklama yazı değil, eşya simgesinin adresidir
    // Eşya kutusu: üstte adı, altında yapıldığı iki parça simgeleri ve adlarıyla
    void DrawItemTip(Graphics g, Font f, RectangleF r, ItemInfo it)
    {
        const float pad = 10, ic = 28, gap = 6; var parts = it.Parts ?? new();
        using var bold = new Font(f, FontStyle.Bold);
        string none = "Parçalardan yapılmaz (özel eşya)"; float plus = g.MeasureString("+", bold).Width;
        var ws = parts.Select(p => g.MeasureString(p.Name, f).Width).ToArray(); var head = g.MeasureString(it.Name, bold); float line = g.MeasureString("Ag", f).Height;
        float row = parts.Count > 0 ? ws.Sum() + parts.Count * (ic + gap) + (parts.Count - 1) * (plus + 2 * gap) : g.MeasureString(none, f).Width;
        float w = Math.Max(head.Width, row) + 2 * pad, h = 2 * pad + head.Height + 5 + (parts.Count > 0 ? ic : line);
        float x = Math.Clamp(r.X + r.Width / 2 - w / 2, 4, Math.Max(4, 1916 - w)), y = r.Bottom + 8; if (y + h > 1076) y = r.Y - h - 8;
        using (var p = Round(new RectangleF(x, y, w, h), 8)) { using (var b = new SolidBrush(Color.FromArgb(245, 20, 23, 32))) g.FillPath(b, p); using (var pen = new Pen(Gold, 1.5f)) g.DrawPath(pen, p); }
        using var txb = new SolidBrush(Txt); using var gold = new SolidBrush(Gold);
        g.DrawString(it.Name, bold, gold, x + pad, y + pad); float px = x + pad, py = y + pad + head.Height + 5;
        if (parts.Count == 0) { g.DrawString(none, f, txb, px, py); return; }
        for (int i = 0; i < parts.Count; i++)
        {
            if (i > 0) { g.DrawString("+", bold, gold, px + gap, py + (ic - line) / 2); px += plus + 2 * gap; }
            var im = Scaled(parts[i].Icon, ic, 1f, 5); if (im != null) g.DrawImage(im, px, py, ic, ic);
            g.DrawString(parts[i].Name, f, txb, px + ic + gap, py + (ic - line) / 2); px += ic + gap + ws[i];
        }
    }
    void DrawTip(Graphics g, Font f)
    {
        var tb = tipBox; if (tb == null) return;
        var (r, t) = (tb.R, tb.T);
        if (t.StartsWith(ItemTip, StringComparison.Ordinal)) { if (data?.ItemInfo?.TryGetValue(t[ItemTip.Length..], out var info) == true) DrawItemTip(g, f, r, info); return; }
        const float pad = 10;
        // Kısa yazıda (şampiyon adı) kutu yazı kadar dar olsun
        float w = Math.Min(300, g.MeasureString(t, f).Width + 2 * pad + 2);
        var sz = g.MeasureString(t, f, (int)(w - 2 * pad));
        float h = sz.Height + 2 * pad;
        float x = Math.Clamp(r.X + r.Width / 2 - w / 2, 4, 1916 - w), y = r.Bottom + 8;
        if (y + h > 1076) y = r.Y - h - 8;
        var box = new RectangleF(x, y, w, h);
        using (var p = Round(box, 8)) { using (var b = new SolidBrush(Color.FromArgb(245, 20, 23, 32))) g.FillPath(b, p); using (var pen = new Pen(Gold, 1.5f)) g.DrawPath(pen, p); }
        using var txb = new SolidBrush(Txt);
        g.DrawString(t, f, txb, new RectangleF(x + pad, y + pad, w - 2 * pad, sz.Height + 2));
    }
    static Color TierColor(string t) => t == "S" ? Bad : t == "A" ? Gold : t == "B" ? Good : t == "C" ? Blue : Muted;
    static void Text1(Graphics g, string text, Font f, Color c, RectangleF r)
    {
        using var b = new SolidBrush(c);
        using var sf = new StringFormat(StringFormatFlags.NoWrap) { Trimming = StringTrimming.EllipsisCharacter, LineAlignment = StringAlignment.Center };
        g.DrawString(text ?? "", f, b, r, sf);
    }
    void Button(Graphics g, RectangleF r, string text, Font f, Color back, Color fore, string action)
    {
        using (var p = Round(r, 6)) using (var b = new SolidBrush(back)) g.FillPath(b, p);
        using var fb = new SolidBrush(fore);
        using var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
        g.DrawString(text, f, fb, r, sf);
        hits.Add((r, action));
    }

    // İmzalar: elle atılmış gibi (kart imzaları tarzı). Her dizi bir kalem darbesi; noktalardan yumuşak eğri geçer.
    // Aşağı inen darbeler kalın, uçlar incelerek biter; altında hafif parıltı. Bir kez resme çizilir, sonra o kullanılır.
    sealed class SigArt
    {
        readonly float[][] strokes; readonly Color color;
        List<(PointF[] pts, float[] w)> segs; RectangleF bounds; Bitmap bmp; float bmpScale;
        public SigArt(Color c, params float[][] s) { color = c; strokes = s; }
        void Build()
        {
            segs = new(); var all = new List<PointF>();
            using var m = new Matrix(); m.Shear(-0.3f, 0);
            foreach (var s in strokes)
            {
                var pts = Enumerable.Range(0, s.Length / 2).Select(i => new PointF(s[2 * i], s[2 * i + 1])).ToArray();
                using var p = new GraphicsPath();
                if (pts.Length > 2) p.AddCurve(pts, 0.5f); else p.AddLine(pts[0], pts[1]);
                p.Transform(m); p.Flatten(null, 0.08f);
                var fp = p.PathPoints; all.AddRange(fp);
                // Kalınlık: uçlarda incelir, aşağı inerken kalınlaşır (dolma kalem baskısı)
                var w = new float[fp.Length];
                for (int i = 0; i < fp.Length; i++)
                {
                    float t = fp.Length < 2 ? 0.5f : i / (float)(fp.Length - 1);
                    float taper = MathF.Min(1, MathF.Min(t, 1 - t) * 7f);
                    var d = fp[Math.Min(i + 1, fp.Length - 1)]; var a = fp[Math.Max(i - 1, 0)];
                    float dx = d.X - a.X, dy = d.Y - a.Y, len = MathF.Max(0.001f, MathF.Sqrt(dx * dx + dy * dy));
                    w[i] = (0.9f + 1.5f * MathF.Max(0, dy / len)) * (0.25f + 0.75f * taper);
                }
                segs.Add((fp, w));
            }
            float x0 = all.Min(q => q.X), x1 = all.Max(q => q.X), y0 = all.Min(q => q.Y), y1 = all.Max(q => q.Y);
            bounds = new RectangleF(x0, y0, x1 - x0, y1 - y0);
        }
        public float Width(float scale) { if (segs == null) Build(); return bounds.Width * scale; }
        public void Draw(Graphics g, float cx, float cy, float scale)
        {
            if (segs == null) Build();
            const float k = 2f, mg = 4;
            float bw = bounds.Width * scale + 2 * mg, bh = bounds.Height * scale + 2 * mg;
            if (bmp == null || bmpScale != scale)
            {
                bmp?.Dispose(); bmpScale = scale;
                bmp = new Bitmap((int)(bw * k), (int)(bh * k), PixelFormat.Format32bppPArgb);
                using var sg = Graphics.FromImage(bmp);
                sg.SmoothingMode = SmoothingMode.AntiAlias;
                sg.ScaleTransform(k, k); sg.TranslateTransform(mg, mg); sg.ScaleTransform(scale, scale); sg.TranslateTransform(-bounds.X, -bounds.Y);
                foreach (var (wd, a) in new[] { (6f, 22), (3.5f, 38) })
                    using (var pen = new Pen(Color.FromArgb(a, color), wd) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                        foreach (var (pts, _) in segs) if (pts.Length > 1) sg.DrawLines(pen, pts);
                using var pen2 = new Pen(color, 1) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                foreach (var (pts, w) in segs)
                    for (int i = 1; i < pts.Length; i++) { pen2.Width = (w[i - 1] + w[i]) / 2; sg.DrawLine(pen2, pts[i - 1], pts[i]); }
            }
            g.DrawImage(bmp, cx - bw / 2, cy - bh / 2, bw, bh);
        }
    }
    static readonly SigArt SigLakheis = new(Color.FromArgb(236, 32, 52),
        new float[] { -6,3, 1,-2, 6,-14, 9,-27, 7,-31, 4,-27, 4,-14, 5,-3, 8,0, 12,-4, 16,-9, 13,-10, 9,-6, 10,-1, 14,-2, 17,-8, 17,-3, 19,0,
            23,-9, 27,-26, 26,-31, 23,-27, 22,-14, 21,-2, 21,0, 24,-7, 29,-10, 29,-6, 24,-5, 27,-3, 31,0,
            35,-11, 39,-27, 38,-31, 35,-27, 34,-14, 33,0, 36,-8, 40,-10, 42,-6, 42,-1, 45,0,
            49,-4, 52,-8, 49,-9, 46,-5, 47,-1, 51,0, 54,-4, 56,-9, 56,-3, 58,0,
            62,-5, 65,-10, 63,-6, 66,-3, 63,0, 58,1 },
        new float[] { 58,1, 46,5, 24,8, 6,8, -4,6, 2,4, 20,3, 45,2, 70,-2, 86,-9 },
        new float[] { 55.5f,-15, 57.5f,-16.5f });
    static readonly SigArt SigSquirrel = new(Color.FromArgb(168, 85, 247),
        new float[] { -4,2, 2,-4, 6,-10, 4,-8, 7,-3, 4,0, 0,-1, 5,-2, 10,-7, 13,-9, 10,-9, 8,-5, 9,-1, 13,-3, 14,-9, 13,0, 12,9, 10,14, 8,11, 11,5, 16,0,
            18,-5, 19,-9, 19,-3, 21,0, 24,-4, 25,-9, 25,-3, 27,0, 29,-5, 30,-9, 30,-3, 32,0,
            34,-6, 36,-9, 38,-7, 40,-9, 40,-4, 41,0, 43,-6, 45,-9, 47,-7, 49,-9, 49,-4, 50,0,
            53,-3, 57,-6, 55,-9, 52,-6, 53,-1, 57,0, 61,-8, 65,-26, 63,-31, 60,-27, 60,-13, 61,-2, 64,0, 68,-3 },
        new float[] { 68,-3, 74,-6, 72,-9, 66,-4, 50,3, 25,7, 4,8, -8,5, -6,2, 6,3, 30,4, 60,2, 82,-4, 92,-11 },
        new float[] { 29.5f,-14, 31.5f,-15.5f });
    // Başlıktaki boşluğa (soldaki rozetlerle sağdaki düğme arası) iki imzayı yan yana sığdır: solda squirrel, sağda lakheis
    static void Signatures(Graphics g, float left, float right, float cy)
    {
        float span = right - left, gap = 10;
        float scale = Math.Min(0.72f, (span - gap - 8) / (SigSquirrel.Width(1) + SigLakheis.Width(1)));
        float ws = SigSquirrel.Width(scale), wl = SigLakheis.Width(scale), x0 = left + (span - ws - wl - gap) / 2;
        SigSquirrel.Draw(g, x0 + ws / 2, cy, scale);
        SigLakheis.Draw(g, x0 + ws + gap + wl / 2, cy, scale);
    }

    void DrawComp(Graphics g, CompInfo c, Font small, Font body, Font head)
    {
        float x = 1290, y = 56, w = 462, pad = 12, iw = w - 2 * pad;
        // Küçükken sadece şimdiki ve sonraki seviyenin boardu, açıkken hepsi
        var levels = c.Expanded ? c.Levels : c.Levels.Where((l, i) => l.Cur || (i > 0 && c.Levels[i - 1].Cur)).ToList();
        float linesH = c.Lines.Sum(l => g.MeasureString(l, body, (int)iw).Height + 2);
        float h = pad + 28 + (c.Expanded ? 22 + c.Alts.Count * 42 + 10 : 0) + 26 + 20 + 66 + (levels.Count > 0 ? 20 + levels.Count * 38 + levels.Where(l => l.Open).Sum(l => 6 + l.Alts.Count * 32) : 0) + (c.Expanded ? 42 : 0) + linesH + 28 + pad;
        Panel(g, new RectangleF(x, y, w, h));
        float cy = y + pad;

        Pill(g, c.Expanded ? "KOMP SEÇ" : "HEDEF KOMP", small, Color.FromArgb(38, 44, 58), Muted, x + pad, cy + 2, out var pw);
        float leftEnd = x + pad + pw;
        if (c.Locked) { Pill(g, "SEÇİLDİ", small, Good, Color.Black, x + pad + pw + 6, cy + 2, out var lw); leftEnd += 6 + lw; }
        Button(g, new RectangleF(x + w - pad - 118, cy, 118, 24), c.Expanded ? "▲ Küçült" : "▼ Diğer komplar", small, Color.FromArgb(52, 60, 78), Txt, c.Expanded ? "collapse" : "expand");
        Signatures(g, leftEnd + 6, x + w - pad - 118 - 6, cy + 11);
        cy += 28;

        if (c.Expanded)
        {
            Text1(g, "ŞUNLARA DA GİDEBİLİRSİN · incelemek için tıkla", small, Gold, new RectangleF(x + pad, cy, iw, 18)); cy += 22;
            foreach (var a in c.Alts)
            {
                var row = new RectangleF(x + pad - 5, cy, iw + 10, 40);
                using (var p = Round(row, 6)) using (var b = new SolidBrush(a.Sel ? Color.FromArgb(70, Blue) : Color.FromArgb(26, 32, 44))) g.FillPath(b, p);
                if (a.Sel) using (var p = Round(row, 6)) using (var pen = new Pen(Blue, 1.5f)) g.DrawPath(pen, p);
                hits.Add((row, "alt:" + a.Id));
                Pill(g, a.Tier ?? "?", small, TierColor(a.Tier), Color.Black, x + pad, cy + 3, out var tw);
                int n = Math.Min(a.Units.Count, 9);
                float iconX = x + w - pad - n * 25;
                Text1(g, (a.Target ? "ÖNERİ · " : "") + a.Name, body, a.Target ? Gold : Txt, new RectangleF(x + pad + tw + 5, cy + 1, iconX - (x + pad + tw + 5) - 4, 20));
                Text1(g, string.IsNullOrEmpty(a.Warn) ? a.Stats : a.Warn, small, string.IsNullOrEmpty(a.Warn) ? Muted : Bad, new RectangleF(x + pad, cy + 21, iconX - x - pad - 4, 17));
                for (int i = 0; i < n; i++) Unit(g, a.Units[i], iconX + i * 25, cy + 8, 23);
                cy += 42;
            }
            using (var pen = new Pen(Line, 1)) g.DrawLine(pen, x + pad, cy + 3, x + w - pad, cy + 3);
            cy += 10;
        }

        Pill(g, c.Tier ?? "?", small, TierColor(c.Tier), Color.Black, x + pad, cy + 4, out var tw2);
        Text1(g, c.Name, head, Txt, new RectangleF(x + pad + tw2 + 6, cy, iw - tw2 - 6, 24)); cy += 26;
        Text1(g, c.Stats, small, Muted, new RectangleF(x + pad, cy, iw, 18)); cy += 20;
        float s = 42, gap = Math.Max(4, (iw - s * 9) / 8);
        for (int i = 0; i < c.Units.Count && i < 10; i++) Unit(g, c.Units[i], x + pad + i * (s + gap), cy, s);
        cy += 66;

        if (levels.Count > 0)
        {
            Text1(g, "SEVİYEYE GÖRE BOARD · ▼ diğer dizilimler · tıkla, seç", small, Gold, new RectangleF(x + pad, cy, iw, 18)); cy += 20;
            foreach (var lv in levels)
            {
                var row = new RectangleF(x + pad - 5, cy, iw + 10, 36);
                if (lv.Cur) using (var p = Round(row, 6)) using (var b = new SolidBrush(Color.FromArgb(55, Gold))) g.FillPath(b, p);
                Text1(g, $"Svy {lv.Level}", body, lv.Cur ? Gold : Muted, new RectangleF(x + pad, cy, 50, 36));
                for (int i = 0; i < lv.Units.Count && i < 10; i++) Unit(g, lv.Units[i], x + pad + 52 + i * 33, cy + 3, 30);
                float used = 52 + Math.Min(lv.Units.Count, 10) * 33;
                // Bu seviyede gerçek maçlarda oynanan diğer dizilimler (şampiyonu bulamayana): aç/kapa
                float bw = lv.More > 0 ? 46 : 0;
                if (bw > 0) Button(g, new RectangleF(x + w - pad - bw, cy + 7, bw, 22), (lv.Open ? "▲ " : "▼ +") + (lv.Open ? "" : lv.More.ToString()), small, lv.Open ? Blue : Color.FromArgb(52, 60, 78), Txt, "lvl:" + lv.Level);
                if (!string.IsNullOrEmpty(lv.Info) && iw - used - bw > 50) Text1(g, lv.Info, small, Muted, new RectangleF(x + pad + used, cy, iw - used - bw - 4, 36));
                cy += 38;
                if (lv.Open && lv.Alts.Count > 0)
                {
                    var box = new RectangleF(x + pad + 40, cy - 2, iw - 40, lv.Alts.Count * 32 + 4);
                    using (var p = Round(box, 6)) using (var b = new SolidBrush(Color.FromArgb(26, 32, 44))) g.FillPath(b, p);
                    using (var pen = new Pen(Blue, 2)) g.DrawLine(pen, box.X, box.Y + 4, box.X, box.Bottom - 4);
                    for (int k = 0; k < lv.Alts.Count; k++)
                    {
                        var a = lv.Alts[k];
                        // Dizilime tıklayınca o seviyenin boardu bu olur
                        hits.Add((new RectangleF(box.X, cy, box.Width, 32), $"pick:{lv.Level}:{k}"));
                        for (int i = 0; i < a.Units.Count && i < 10; i++) Unit(g, a.Units[i], box.X + 8 + i * 29, cy + 2, 26);
                        float u2 = 8 + Math.Min(a.Units.Count, 10) * 29;
                        if (!string.IsNullOrEmpty(a.Info) && box.Width - u2 > 50) Text1(g, a.Info, small, Muted, new RectangleF(box.X + u2, cy, box.Width - u2 - 4, 30));
                        cy += 32;
                    }
                    cy += 6;
                }
            }
        }

        if (c.Expanded)
        {
            var r = new RectangleF(x + pad, cy + 4, iw, 32);
            if (c.Locked) Button(g, r, "Seçimi bırak · otomatik öneriye dön", body, Color.FromArgb(52, 60, 78), Txt, "auto");
            else Button(g, r, "Bu kompu kullan", body, Gold, Color.FromArgb(15, 15, 20), "use");
            cy += 42;
        }

        foreach (var l in c.Lines)
            cy += Wrap(g, l, body, l.StartsWith("⚠") ? Bad : Txt, x + pad, cy, iw) + 2;

        // Sağ altta: hatayı bildir. Basınca birkaç saniye sonucu yazar
        var msg = toast; float bh = msg == null ? 96 : 190;
        Button(g, new RectangleF(x + w - pad - bh, cy + 5, bh, 22), msg ?? "Hata bildir", small, msg == null ? Color.FromArgb(38, 44, 58) : Good, msg == null ? Muted : Color.Black, "report");
    }
    volatile string toast;
    public void Toast(string t)
    {
        toast = t; RequestRedraw();
        Task.Delay(4000).ContinueWith(_ => { if (toast == t) { toast = null; RequestRedraw(); } });
    }

    void DrawAll(Graphics g)
    {
        hits.Clear(); tips.Clear(); panels.Clear();
        try { DrawLayers(g); }
        finally
        {
            // Açıklama en üstte çizilir; altındaki simge artık yoksa kapanır
            var tb = tipBox; if (tb != null && !tips.Any(t => t.t == tb.T)) tipBox = null;
            using var f = new Font("Segoe UI Semibold", 14f, GraphicsUnit.Pixel);
            DrawTip(g, f);
            hitSnap = hits.ToArray(); tipSnap = tips.ToArray(); panelSnap = panels.ToArray();
        }
    }
    void DrawLayers(Graphics g)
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

        if (data.Comp == null && (data.Augs == null || data.Augs.Count == 0) && status is { } st)
        {
            var sz = g.MeasureString(st, small);
            Panel(g, new RectangleF(1750 - sz.Width - 24, 56, sz.Width + 24, 28));
            g.DrawString(st, small, new SolidBrush(Muted), 1750 - sz.Width - 12, 62);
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

        // Eklenti seçimi: her kartın altına büyük tier harfi
        if (data.Augs != null)
            using (var big = new Font("Segoe UI", 30f, FontStyle.Bold, GraphicsUnit.Pixel))
                foreach (var a in data.Augs)
                {
                    var col = TierColor(a.Tier);
                    var sz = g.MeasureString(a.Tier, big);
                    var r = new RectangleF(a.X - 34, a.Y, 68, 46);
                    using (var p = Round(r, 10)) { using (var b = new SolidBrush(Color.FromArgb(235, 13, 16, 23))) g.FillPath(b, p); using (var pen = new Pen(col, 3)) g.DrawPath(pen, p); }
                    using (var b = new SolidBrush(col)) using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center }) g.DrawString(a.Tier, big, b, r, sf);
                    if (a.Comp)
                    {
                        var t = "KOMPUNA UYGUN";
                        var tw = g.MeasureString(t, small).Width + 10;
                        Pill(g, t, small, Good, Color.Black, a.X - tw / 2, r.Bottom + 4, out _);
                    }
                }

        // Sağ üst: hedef komp (tıklanabilir: komp listesi, seç, küçült)
        if (data.Comp != null) Movable(g, "comp", () => DrawComp(g, data.Comp, small, body, head));

        // Sol alt: oyun planı
        var plan = data.Plan;
        if (plan != null) Movable(g, "plan", () =>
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
        });
    }

    // ---- Sürüklenebilir paneller: panelin boş yerinden tut, istediğin yere bırak; yer dosyaya kaydedilir ----
    readonly List<(RectangleF r, string id)> panels = new();
    readonly ConcurrentDictionary<string, PointF> offs = LoadOffs();
    static string OffsPath => Path.Combine(AppContext.BaseDirectory, "panel-yerleri.json");
    static ConcurrentDictionary<string, PointF> LoadOffs()
    {
        try
        {
            var d = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, float[]>>(File.ReadAllText(OffsPath));
            return new(d.Select(k => KeyValuePair.Create(k.Key, new PointF(k.Value[0], k.Value[1]))));
        }
        catch { return new(); }
    }
    void Movable(Graphics g, string id, Action draw)
    {
        var off = offs.GetValueOrDefault(id);
        int h0 = hits.Count, t0 = tips.Count; lastPanel = RectangleF.Empty;
        var st = g.Save(); g.TranslateTransform(off.X, off.Y);
        try { draw(); }
        finally
        {
            g.Restore(st);
            static RectangleF O(RectangleF r, PointF o) => new(r.X + o.X, r.Y + o.Y, r.Width, r.Height);
            for (int i = h0; i < hits.Count; i++) hits[i] = (O(hits[i].r, off), hits[i].a);
            for (int i = t0; i < tips.Count; i++) tips[i] = (O(tips[i].r, off), tips[i].t);
            if (!lastPanel.IsEmpty) panels.Add((O(lastPanel, off), id));
        }
    }
    volatile string dragId; PointF dragFrom, dragOff; RectangleF dragRect;
    public bool DragStart(float x, float y)
    {
        if (!Shown) return false;
        foreach (var p in panelSnap)
            if (p.r.Contains(x, y)) { dragId = p.id; dragFrom = new(x, y); dragOff = offs.GetValueOrDefault(p.id); dragRect = p.r; return true; }
        return false;
    }
    public bool Dragging => dragId != null;
    public void DragMove(float x, float y)
    {
        var id = dragId; if (id == null) return;
        // Panel ekranın dışına taşmasın
        float dx = Math.Clamp(x - dragFrom.X, -dragRect.X, 1920 - dragRect.Right), dy = Math.Clamp(y - dragFrom.Y, -dragRect.Y, 1080 - dragRect.Bottom);
        offs[id] = new(dragOff.X + dx, dragOff.Y + dy);
        // Her fare hareketinde değil, bir önceki çizim bitince yeniden çiz
        RequestRedraw();
    }
    public void DragEnd()
    {
        if (dragId == null) return;
        dragId = null;
        var copy = offs.ToDictionary(k => k.Key, k => new[] { k.Value.X, k.Value.Y });
        Task.Run(() => { try { File.WriteAllText(OffsPath, System.Text.Json.JsonSerializer.Serialize(copy)); } catch { } });
    }
    public void ResetPanels() { offs.Clear(); try { File.Delete(OffsPath); } catch { } RequestRedraw(); }
}



