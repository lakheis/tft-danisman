// TFT Yardımcı: oyun penceresini okur (Windows OCR), tarayıcıdaki danışman sayfasına verir,
// sayfanın kararlarını oyunun üstüne çizer. Oyuna dokunmaz, tuşa basmaz.
using System.Diagnostics;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Security.Cryptography;

static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        if (args.Length > 1 && args[^1] == "video") { UnitFinder.Soft = true; args = args[..^1]; }
        if (args.Length == 2 && args[0] == "--test")
        {
            // Kayıtlı bir ekran görüntüsünü okuyup sonucu yanına .json olarak yazar
            using var bmp = new Bitmap(args[1]); Reader.DumpDir = Path.GetDirectoryName(args[1]);
            var res = Reader.Read(bmp, true); res["augs"] = Reader.OcrLines(bmp, Zones.Augments, 2);
            File.WriteAllText(args[1] + ".json", JsonSerializer.Serialize(res, new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            return;
        }
        if (args.Length == 3 && args[0] == "--oyuncu")
        {
            // Deneme: kayıtlı karelerde kimin boardına bakılıyor
            var o = new StringBuilder();
            foreach (var f in Directory.GetFiles(args[1], "*.png")) { using var pb = new Bitmap(f); var sw = Stopwatch.StartNew(); bool pn = Reader.InfoPanel(pb); int y = pn ? 0 : Reader.ViewedRow(pb); var ms = sw.Elapsed.TotalMilliseconds; o.AppendLine($"{Path.GetFileNameWithoutExtension(f)}: {(pn ? "bilgi kutusu açık" : y == 0 ? "kendim" : y + " " + Reader.PlayerName(pb, y))} (ok {ms:F1} ms, ad {sw.Elapsed.TotalMilliseconds - ms:F0} ms)"); }
            File.WriteAllText(args[2], o.ToString()); return;
        }
        if (args.Length == 3 && args[0] == "--rakamyap") { File.WriteAllText(args[2], Digits.Make(File.ReadAllLines(args[1]))); return; }
        if (args.Length == 3 && args[0] == "--altin") { UnitTest.Gold(args[1], args[2]); return; }
        if (args.Length == 4 && args[0] == "--sira") { UnitTest.Seq(args[1], args[2], args[3]); return; }
        if (args.Length == 3 && args[0] == "--dukkanolc") { UnitTest.ShopEval(args[1], args[2]); return; }
        if (args.Length == 3 && args[0] == "--dukkan") { UnitTest.Shop(args[1], args[2]); return; }
        if (args.Length == 3 && args[0] == "--birim") { UnitTest.Dump(args[1], args[2]); return; }
        if (args.Length == 3 && args[0] == "--modelyap") { UnitTest.MakeModels(args[1], args[2]); return; }
        if (args.Length == 3 && args[0] == "--temizle") { UnitTest.Clean(args[1], args[2]); return; }
        if (args.Length == 2 && args[0] == "--ad") { UnitTest.Names(args[1]); return; }
        if (args.Length == 2 && args[0] == "--modelsayfa") { UnitTest.ModelSheet(args[1]); return; }
        if (args.Length == 3 && args[0] == "--video") { UnitTest.Video(args[1], args[2]); return; }
        if (args.Length == 3 && args[0] == "--kutuphane") { UnitTest.LibCheck(args[1], args[2]); return; }
        if (args.Length == 6 && args[0] == "--canli") { UnitTest.Live(args[1], args[2], args[3], args[4], args[5]); return; }
        if (args.Length == 4 && args[0] == "--adaylar") { UnitTest.Cands(args[1], args[2], args[3]); return; }
        if (args.Length == 5 && args[0] == "--modelolc") { UnitTest.EvalModels(args[1], args[2], args[3], args[4]); return; }
        if (args.Length == 5 && args[0] == "--web") { UnitTest.Web(args[1], args[2], args[3], args[4]); return; }
        if (args.Length == 4 && args[0] == "--tohum") { UnitTest.Seed(args[1], args[2], args[3]); return; }
        if (args.Length == 3 && args[0] == "--oynat") { UnitTest.Play(args[1], args[2]); return; }
        if (args.Length == 4 && args[0] == "--esles") { UnitTest.Eval(args[1], args[2], args[3]); return; }
        if (args.Length == 4 && args[0] == "--preview") { OverlayForm.Preview(args[1], args[2], args[3]); return; }
        if (args.Length == 9 && args[0] == "--ocr")
        {
            // Deneme: --ocr kare.png x y w h ölçek eşik çıktı.txt
            using var bmp = new Bitmap(args[1]); Reader.Threshold = int.Parse(args[7]);
            File.WriteAllText(args[8], Reader.Ocr(bmp, new RectangleF(float.Parse(args[2]), float.Parse(args[3]), float.Parse(args[4]), float.Parse(args[5])), int.Parse(args[6])));
            return;
        }
        if (args.Length == 3 && args[0] == "--stage") { using var sb = new Bitmap(args[1]); File.WriteAllText(args[2], Reader.StageText(sb) + "\n" + string.Join("\n", Reader.StageBlobs(sb).Select(r => r.ToString()))); return; }
        if (args.Length == 3 && args[0] == "--bench") { Helper.Bench(args[1], args[2]); return; }
        // Yanlış yazılmış bir deneme komutu uygulamayı açmasın (açılan kopya, kullanıcının açık uygulamasını kapatır)
        if (args.Length > 0 && args[0].StartsWith("--") && args[0] != "--guncellendi") { Console.WriteLine("bilinmeyen komut: " + args[0]); return; }
        // Hata kaydı, ekran ölçeği (%125/%150 dizüstülerde ekran yanlış okunmasın), tek kopya
        Log.Hook();
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        if (args.Length == 2 && args[0] == "--guncellendi") Updater.UpdatedFrom = args[1];
        if (!TestMode.On) SingleInstance.TakeOver();
        Log.Write("başladı · " + Environment.OSVersion);
        if (!Reader.OcrOk) Log.Write("Windows OCR dili yok: ekran okunamaz");
        var overlay = new OverlayForm();
        var helper = new Helper(overlay);
        helper.Start();
        Application.Run(overlay);
    }
}

// 1920x1080 oyun ekranından ölçülen alanlar; başka çözünürlükte oranla ölçeklenir
static class Zones
{
    public static readonly RectangleF[] ShopNames = Enumerable.Range(0, 5).Select(i => new RectangleF(486 + i * 201.3f, 1044, 145, 28)).ToArray();
    public static readonly RectangleF[] ShopCards = Enumerable.Range(0, 5).Select(i => new RectangleF(482 + i * 201.3f, 928, 192, 146)).ToArray();
    public static readonly RectangleF Level = new(268, 876, 150, 40), Gold = new(955, 878, 60, 36), Xp = new(400, 885, 42, 22), Stage = new(560, 0, 480, 34); // geri sayım saati (sağda) dışarıda: her saniye yeniden okunmasın
    // Sol trait paneli (canlı kareden ölçüldü): satırlar y 258'den başlar, 53 px aralıkla; yazı x 98-238, altıgen simge x 66-90
    public const float TraitX = 98, TraitY = 258, TraitStep = 53;
    public static readonly RectangleF Players = new(1760, 140, 160, 800);
    public static readonly RectangleF Augments = new(300, 220, 1320, 580); // eklenti seçim kartlarının olduğu orta bant
}

// Bir alanın küçük gri özeti: görüntü değişti mi / durdu mu diye bakmak için (OCR'dan çok daha ucuz)
static class Sig
{
    public static byte[] Of(Bitmap b, RectangleF r)
    {
        float sx = b.Width / 1920f, sy = b.Height / 1080f;
        var rect = Rectangle.Round(new RectangleF(r.X * sx, r.Y * sy, r.Width * sx, r.Height * sy));
        rect.Intersect(new Rectangle(0, 0, b.Width, b.Height));
        const int W = 40, H = 8;
        var res = new byte[W * H];
        if (rect.Width < 4 || rect.Height < 4) return res;
        using var small = new Bitmap(W, H);
        using (var g = Graphics.FromImage(small)) { g.InterpolationMode = InterpolationMode.Bilinear; g.DrawImage(b, new Rectangle(0, 0, W, H), rect, GraphicsUnit.Pixel); }
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) { var c = small.GetPixel(x, y); res[y * W + x] = (byte)((c.R * 30 + c.G * 59 + c.B * 11) / 100); }
        return res;
    }
    public static int Diff(byte[] a, byte[] b)
    {
        if (a == null || b == null) return int.MaxValue;
        int d = 0; for (int i = 0; i < a.Length; i++) d += Math.Abs(a[i] - b[i]);
        return d / a.Length;
    }
}

static class Reader
{
    public static int Threshold = 165; public static string DumpDir; static int dumpN;
    static OcrEngine engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("tr")) ?? OcrEngine.TryCreateFromUserProfileLanguages();

    public static bool OcrOk => engine != null;

    // Tur yazısı ("2-1"): üst çubuk ortalanır ve içindeki simge sayısına göre genişler; yazının yeri maçtan maça
    // 700-860 arasında kayıyor. Önce yazıyı renginden bul (krem: ~205,190,145), sonra sadece o parçayı oku.
    // Bulunamazsa eski sabit alan denemeleri yedek.
    static readonly (RectangleF r, int th)[] StageTries =
    {
        (new(700, 2, 130, 32), 165), (new(700, 2, 130, 32), 120), (new(690, 2, 150, 32), 165),
        (new(740, 2, 80, 32), 120), (new(708, 2, 64, 32), 165), (new(760, 2, 60, 32), 140),
    };
    static readonly System.Text.RegularExpressions.Regex StageRx = new(@"([1-9])\s*[-–—~_.]\s*([1-9])");
    static string StageMatch(string t) { var m = StageRx.Match(t ?? ""); return m.Success ? m.Groups[1].Value + "-" + m.Groups[2].Value : null; }
    public static List<RectangleF> StageBlobs(Bitmap bmp)
    {
        // 1920x1080 ölçüsünde tarama bandı: x 560-1100, y 0-24
        float sx = bmp.Width / 1920f, sy = bmp.Height / 1080f;
        var band = Rectangle.Intersect(new Rectangle((int)(560 * sx), 0, (int)(540 * sx), Math.Max(1, (int)(24 * sy))), new Rectangle(0, 0, bmp.Width, bmp.Height));
        var cols = new int[band.Width];
        var data = bmp.LockBits(band, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
        try
        {
            unsafe
            {
                for (int y = 0; y < band.Height; y++)
                {
                    byte* row = (byte*)data.Scan0 + y * data.Stride;
                    for (int x = 0; x < band.Width; x++)
                    {
                        int b = row[x * 4], g = row[x * 4 + 1], r = row[x * 4 + 2];
                        // krem/beyaz yazı: parlak, kırmızı > mavi ama altın simgeler kadar doygun değil
                        if (r > 140 && g > 125 && b > 85 && r - b < 110 && r >= b && (r + g + b) > 420) cols[x]++;
                    }
                }
            }
        }
        finally { bmp.UnlockBits(data); }
        var list = new List<RectangleF>();
        int st = -1, en = -1, gap = 0;
        void Flush()
        {
            if (st < 0) return;
            float x0 = band.X + st, w = en - st + 1;
            // "1-4" ~27 px genişlik (1080p); simgeler ~12-16, uzun yazılar daha geniş
            if (w >= 16 * sx && w <= 60 * sx) list.Add(new RectangleF(x0 / sx - 6, 0, w / sx + 12, 26));
            st = -1;
        }
        for (int x = 0; x < cols.Length; x++)
        {
            if (cols[x] >= (st < 0 ? 2 : 1)) { if (st < 0) st = x; en = x; gap = 0; } // \"-\" çizgisi 1 piksel kalınlığında
            else if (st >= 0 && ++gap > (int)(5 * sx) + 1) Flush();
        }
        Flush();
        // Genişliği "X-Y"ye en yakın olan önce
        return list.OrderBy(r => Math.Abs(r.Width - 39)).ToList();
    }
    static readonly (int l, int r, int sc, int th)[] StageReads =
    {
        (60, 80, 4, 120), (60, 80, 3, 165), (40, 60, 4, 150), (20, 40, 4, 165), (60, 80, 4, 165),
        (40, 60, 3, 150), (20, 40, 3, 120), (40, 60, 4, 120), (60, 80, 3, 120), (20, 40, 4, 120),
    };
    public static string StageText(Bitmap bmp)
    {
        try
        {
            // Windows OCR bu küçük yazıyı tek başına (dar kesitte) okuyamıyor; çevresinden pay verince okuyor.
            // Birleşimler örnek ekranlarda en çok tutandan en aza sıralı.
            foreach (var r in StageBlobs(bmp).Take(3))
            {
                float x0 = r.X + 6, w = r.Width - 12;
                foreach (var (l, rt, sc, th) in StageReads)
                    if (StageMatch(Ocr(bmp, new RectangleF(x0 - l, 2, w + l + rt, 30), sc, null, th)) is { } s) return s;
            }
        }
        catch { }
        foreach (var (r, th) in StageTries)
            if (StageMatch(Ocr(bmp, r, 3, "Tur", th)) is { } s) return s;
        return "";
    }

    // Seviye ("7. Svy"): küçük yazı tek ayarla her ekranda okunmuyor; örnek ekranlarda tutan birleşimleri sırayla dene
    static readonly (RectangleF r, int sc, int th)[] LevelTries =
    {
        (new(270, 878, 110, 36), 3, 165), (new(270, 878, 110, 36), 3, 150), (new(270, 878, 110, 36), 4, 120),
        (new(276, 880, 140, 32), 3, 165), (new(276, 880, 140, 32), 4, 190),
    };
    static readonly System.Text.RegularExpressions.Regex LevelRx = new(@"(?<!\d)(10|[1-9])(?!\d)\s*[.,]?\s*[A-Za-zÇçŞşİı]");
    public static string LevelText(Bitmap bmp)
    {
        foreach (var (r, sc, th) in LevelTries)
        {
            var m = LevelRx.Match(Ocr(bmp, r, sc, null, th));
            if (m.Success) return m.Groups[1].Value + ". Svy";
        }
        return "";
    }

    public static string Ocr(Bitmap src, RectangleF r, int scale = 3, string prefix = null, int threshold = 0)
    {
        var res = Run(src, r, scale, prefix, engine, out _, threshold);
        if (res == null) return "";
        var text = string.Join("\n", res.Lines.Select(l => l.Text));
        return prefix == null ? text : text.Replace(prefix, "").Trim();
    }

    // Altın: rakamların şeklinden. 1920x1080'de şekiller kesin, okunamadıysa sayı görünmüyordur; başka çözünürlükte OCR yedek
    public static string Gold(Bitmap bmp) => Digits.Read(bmp) ?? (bmp.Width == 1920 ? "" : Ocr(bmp, Zones.Gold, 3, "Para"));
    // Dükkan kartının adı. Yıldız yükseltecek kart yanıp söner: soluk anında yazı sabit eşiğin altında kalıyor, ayrıca
    // "Jax", "Zoe" gibi çok kısa adları Windows OCR tek başına görünce atlıyor. Önce olağan okuma; olmazsa eşiği yazının
    // o anki parlaklığına göre seç, gerekirse önüne bir kelime yazıp dene.
    public static string ShopName(Bitmap bmp, RectangleF r)
    {
        var t = Ocr(bmp, r); if (t.Count(char.IsLetter) >= 2) return t;
        int th = TextLevel(bmp, r); if (th == 0) return t;
        foreach (var (sc, h, pre) in new[] { (3, th, null), (3, th, "Para"), (4, th, "Para"), (4, th + 12, null) })
        { var x = Ocr(bmp, r, sc, pre, h).Replace("\n", " ").Trim(); if (x.Count(char.IsLetter) >= 2) return x; }
        return t;
    }
    // Yazı ile zemin arasındaki orta parlaklık; alanda yazı yoksa (düz ya da resimli zemin) 0
    static int TextLevel(Bitmap bmp, RectangleF r)
    {
        float sx = bmp.Width / 1920f, sy = bmp.Height / 1080f; var h = new int[256]; int n = 0;
        for (float y = r.Y + 4; y < r.Bottom - 4; y++) for (float x = r.X + 2; x < r.Right; x++) { var c = bmp.GetPixel((int)(x * sx), (int)(y * sy)); h[(c.R * 30 + c.G * 59 + c.B * 11) / 100]++; n++; }
        int At(double q) { int s = 0; for (int i = 0; i < 256; i++) { s += h[i]; if (s >= n * q) return i; } return 255; }
        int mid = At(0.5), top = At(0.985); if (top - mid < 35) return 0;
        int th = (mid + top) / 2, lit = 0; for (int i = th; i < 256; i++) lit += h[i];
        return lit < n * 0.25 ? th : 0;
    }

    // Satırları ekrandaki yerleriyle (1920x1080 ölçüsünde) döndürür: eklenti kartları gibi
    // yeri bilinmeyen yazıların altına işaret koymak için
    // Her iş parçacığına ayrı OCR motoru (eklenti ve trait okuması aynı anda çalışabilir)
    static readonly ThreadLocal<OcrEngine> engines = new(() => OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("tr")) ?? OcrEngine.TryCreateFromUserProfileLanguages());
    public static List<Dictionary<string, object>> OcrLines(Bitmap src, RectangleF r, int scale = 2, int threshold = 0)
    {
        var res = Run(src, r, scale, null, engines.Value, out var map, threshold);
        var list = new List<Dictionary<string, object>>();
        if (res == null) return list;
        foreach (var l in res.Lines)
        {
            float x0 = float.MaxValue, y0 = float.MaxValue, x1 = 0, y1 = 0;
            foreach (var w in l.Words) { x0 = Math.Min(x0, (float)w.BoundingRect.X); y0 = Math.Min(y0, (float)w.BoundingRect.Y); x1 = Math.Max(x1, (float)(w.BoundingRect.X + w.BoundingRect.Width)); y1 = Math.Max(y1, (float)(w.BoundingRect.Y + w.BoundingRect.Height)); }
            var a = map(x0, y0); var b = map(x1, y1);
            list.Add(new() { ["t"] = l.Text, ["x"] = (int)a.X, ["y"] = (int)a.Y, ["w"] = (int)(b.X - a.X), ["h"] = (int)(b.Y - a.Y) });
        }
        return list;
    }

    // Kimin boardına bakılıyor? Başkasına bakarken (tıklayarak, kısayolla ya da elendikten sonra) sağdaki listede onun satırının
    // sağ kenarında altın bir ok çıkar; kendi boardundayken ok yoktur. Dönen: okun yüksekliği, ok yoksa 0
    public static int ViewedRow(Bitmap bmp)
    {
        float sx = bmp.Width / 1920f, sy = bmp.Height / 1080f; int run = 0, gap = 0, best = 0, at = 0;
        for (int y = 150; y < 960; y++)
        {
            int hit = 0; for (int x = 1909; x <= 1917; x += 2) { var c = bmp.GetPixel((int)(x * sx), (int)(y * sy)); if (Cream(c)) hit++; }
            if (hit >= 4) { run++; gap = 0; if (run > best) { best = run; at = y - run / 2; } } else if (++gap > 1) run = 0;
        }
        if (best is < 10 or > 44) return 0;
        // Ok sola doğru sivrilir: ucunda ince, sağ kenarda kalın (başka altın süsler ok sanılmasın)
        int H(int x) { int n = 0; for (int y = at - 26; y <= at + 26; y++) if (y >= 0 && y < 1080 && Cream(bmp.GetPixel((int)(x * sx), (int)(y * sy)))) n++; return n; }
        return H(1916) - H(1902) >= 8 && H(1902) <= 16 ? at : 0;
    }
    // Bir şampiyona sağ tıklayınca sağda açılan bilgi kutusu oyuncu listesini kapatır (içindeki altın süsler ok, trait adı
    // oyuncu adı sanılıyordu). Kutunun sol kenarı baştan aşağı aynı altın renkte düz bir çizgidir.
    public static bool InfoPanel(Bitmap bmp)
    {
        float sx = bmp.Width / 1920f, sy = bmp.Height / 1080f;
        for (int x = (int)(1600 * sx); x < 1760 * sx; x++)
        {
            int k = 0;
            for (; k < 8; k++) { var c = bmp.GetPixel(x, (int)((230 + k * 55) * sy)); if (Math.Abs(c.R - 116) > 14 || Math.Abs(c.G - 93) > 14 || Math.Abs(c.B - 51) > 14) break; }
            if (k == 8) return true;
        }
        return false;
    }
    // Bilgi kutusundaki şampiyon adı (resmin altındaki şerit)
    public static string PanelName(Bitmap bmp)
    {
        foreach (var (sc, th) in new[] { (3, 150), (3, 120), (4, 180) }) { var t = Ocr(bmp, new RectangleF(1684, 347, 176, 30), sc, null, th).Replace("\n", " ").Trim(); if (t.Count(char.IsLetter) >= 2) return t; }
        return "";
    }
    static bool Cream(Color c) => c.R > 105 && c.G > c.R * 0.68f && c.G < c.R * 0.97f && c.B > c.R * 0.25f && c.B < c.R * 0.80f;
    // O satırdaki oyuncunun adı (portrenin solunda yazar). Liste cana göre sıralandığı için satırın yeri değil adı kimliktir.
    // Okunamazsa boş; kendi satırında ad yazmaz.
    public static string PlayerName(Bitmap bmp, float y)
    {
        foreach (var (sc, th) in new[] { (3, 150), (3, 120), (2, 165), (4, 180) })
        {
            var l = OcrLines(bmp, new RectangleF(1640, y - 32, 176, 64), sc, th).Where(o => ((string)o["t"]).Count(char.IsLetter) >= 3).OrderBy(o => Math.Abs((int)o["y"] + (int)o["h"] / 2 - y)).FirstOrDefault();
            if (l != null) return ((string)l["t"]).Trim();
        }
        return "";
    }

    // Alanı büyüt, siyah-beyaza çevir, OCR'la; map: OCR görüntüsündeki noktayı 1920x1080'e çevirir
    static OcrResult Run(Bitmap src, RectangleF r, int scale, string prefix, OcrEngine eng, out Func<float, float, PointF> map, int threshold = 0)
    {
        float sx = src.Width / 1920f, sy = src.Height / 1080f;
        var rect = Rectangle.Round(new RectangleF(r.X * sx, r.Y * sy, r.Width * sx, r.Height * sy));
        rect.Intersect(new Rectangle(0, 0, src.Width, src.Height));
        map = null;
        if (rect.Width < 4 || rect.Height < 4) return null;
        const int pad = 16;
        int pw = prefix == null ? 0 : rect.Height * scale * 3;
        using var b = new Bitmap(pw + rect.Width * scale + 2 * pad, rect.Height * scale + 2 * pad, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(b))
        {
            g.Clear(Color.Black);
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.DrawImage(src, new Rectangle(pad + pw, pad, rect.Width * scale, rect.Height * scale), rect, GraphicsUnit.Pixel);
            // Windows OCR tek başına rakamları kaçırıyor: önüne bir kelime yaz, sonra sil
            if (prefix != null) using (var f = new Font("Arial", rect.Height * scale * 0.5f, FontStyle.Bold, GraphicsUnit.Pixel)) g.DrawString(prefix, f, Brushes.White, pad, pad + rect.Height * scale * 0.2f);
        }
        var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadWrite, PixelFormat.Format32bppPArgb);
        var bytes = new byte[d.Stride * b.Height];
        Marshal.Copy(d.Scan0, bytes, 0, bytes.Length);
        b.UnlockBits(d);
        // Oyundaki yazılar açık renk: parlak pikseller siyah yazı, gerisi beyaz zemin olsun
        for (int i = 0; i < bytes.Length; i += 4)
        {
            int lum = (bytes[i] * 11 + bytes[i + 1] * 59 + bytes[i + 2] * 30) / 100;
            byte v = lum > (threshold > 0 ? threshold : Threshold) ? (byte)0 : (byte)255;
            bytes[i] = bytes[i + 1] = bytes[i + 2] = v; bytes[i + 3] = 255;
        }
        if (DumpDir != null) { var dbg = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppPArgb); var dd = dbg.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb); Marshal.Copy(bytes, 0, dd.Scan0, bytes.Length); dbg.UnlockBits(dd); dbg.Save(Path.Combine(DumpDir, $"crop{dumpN++}.png")); }
        using var sb = SoftwareBitmap.CreateCopyFromBuffer(CryptographicBuffer.CreateFromByteArray(bytes), BitmapPixelFormat.Bgra8, b.Width, b.Height, BitmapAlphaMode.Premultiplied);
        int ox = pad + pw;
        map = (px, py) => new PointF(((px - ox) / scale + rect.X) / sx, ((py - pad) / scale + rect.Y) / sy);
        return eng.RecognizeAsync(sb).AsTask().GetAwaiter().GetResult();
    }

    // Trait paneli satır satır: aktif traitin altıgeni renkli (doygun), pasifinki gri. Aktifler "*" ile başlar.
    // Trait paneli: satır satır oku. Kısa adlar (Caz, R&B) ve bazı satırlar tek ayarla okunmuyor: birkaç ayar dene.
    // Okunamayan satırda panelin altındaki "+N" (gizli traitler var) işaretine bak: varsa "#more" ekle, sayfa
    // eksik panelden şampiyon çıkarmasın.
    static readonly (int sc, int th)[] TraitTries = { (3, 120), (4, 150), (3, 90), (4, 200), (4, 120) };
    // "+N" kutusu: koyu kare içinde küçük beyaz yazı (OCR okuyamıyor; piksellerden: çoğu koyu, birkaç düz beyaz)
    static bool PlusBox(Bitmap bmp, float y, float sx, float sy)
    {
        int w = 0, d = 0, t = 0;
        for (int x = 64; x <= 100; x += 2) for (int yy = (int)y + 8; yy <= y + 40; yy += 2)
        {
            var c = bmp.GetPixel((int)(x * sx), (int)(yy * sy)); int mx = Math.Max(c.R, Math.Max(c.G, c.B)), mn = Math.Min(c.R, Math.Min(c.G, c.B));
            if (mn > 185 && mx - mn < 35) w++; if (mx < 60) d++; t++;
        }
        return w >= 8 && w <= 40 && d * 100 >= 75 * t;
    }
    public static string[] Traits(Bitmap bmp)
    {
        float sx = bmp.Width / 1920f, sy = bmp.Height / 1080f;
        var rows = new List<string>(); int empty = 0; bool partial = false;
        for (int k = 0; k < 11 && empty < 2; k++)
        {
            float y = Zones.TraitY + k * Zones.TraitStep;
            string t = ""; bool some = false;
            foreach (var (sc, th) in TraitTries)
            {
                t = Ocr(bmp, new RectangleF(Zones.TraitX, y, 140, 48), sc, null, th).Replace("\n", " ").Trim();
                if (t.Any(char.IsLetterOrDigit)) some = true;
                if (t.Count(char.IsLetter) >= 2) break;
            }
            // Çok kısa ad ("Bis") tek başına hiç okunmuyor: önüne bir kelime yazıp yeniden dene
            if (t.Count(char.IsLetter) < 2)
                foreach (var (sc, th) in new[] { (3, 120), (4, 150), (3, 90) })
                {
                    t = Ocr(bmp, new RectangleF(Zones.TraitX, y, 140, 48), sc, "Para", th).Replace("\n", " ").Trim();
                    if (t.Count(char.IsLetter) >= 2) break;
                }
            if (t.Count(char.IsLetter) < 2)
            {
                if (PlusBox(bmp, y, sx, sy)) { rows.Add("#more"); break; }
                if (some) partial = true; // satırda bir şey yazıyor ama ad çıkmadı
                empty++; continue;
            }
            // Panel yukarıdan aşağı kesintisizdir: okunan satırdan önce boş satır varsa o satır okunamamıştır
            if (empty > 0) partial = true;
            empty = 0;
            int sat = 0, n = 0;
            for (int px = 66; px <= 90; px += 3) for (int py = (int)y + 12; py <= y + 36; py += 3)
                { var c = bmp.GetPixel((int)(px * sx), (int)(py * sy)); sat += Math.Max(c.R, Math.Max(c.G, c.B)) - Math.Min(c.R, Math.Min(c.G, c.B)); n++; }
            rows.Add((sat / n >= 35 ? "*" : "") + t);
        }
        if (partial && !rows.Contains("#more")) rows.Add("#more"); // eksik panelden şampiyon çıkarılmasın
        return rows.ToArray();
    }

    public static Dictionary<string, object> Read(Bitmap bmp, bool withTraits) => new()
    {
        ["game"] = true,
        ["stage"] = StageText(bmp),
        ["level"] = LevelText(bmp),
        ["gold"] = Gold(bmp),
        ["shop"] = Zones.ShopNames.Select(r => ShopName(bmp, r)).ToArray(),
        ["traits"] = withTraits ? Traits(bmp) : null,
    };
}

class Helper
{
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr h, uint a);
    // Overlay ekran görüntüsü/kopyalamaya girmesin: okurken kendi çizdiğimizi okumayalım (Windows 10 2004+)
    public static bool ExcludeFromCapture(IntPtr h, bool on = true) => SetWindowDisplayAffinity(h, on ? 0x11u : 0u);
    [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref Point p);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")] static extern IntPtr SetWindowsHookEx(int id, HookProc fn, IntPtr mod, uint thread);
    [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr h, int code, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")] static extern IntPtr GetModuleHandle(string n);
    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    delegate IntPtr HookProc(int code, IntPtr w, IntPtr l);

    readonly OverlayForm overlay;
    readonly object gate = new();
    Dictionary<string, object> state = new() { ["game"] = false };
    Bitmap lastShot;
    IntPtr game;
    Rectangle gameRect;
    int viewY; long viewAt = -100000; // hangi satırdaki oyuncunun boardına bakılıyor (0: kendi boardum), ne zamandan beri
    long scoutAt, lastPage, lastPing, lastRevive;
    volatile bool openRequested; long matchSeen = -100000; // maçta olunan son an (güncelleme maçı bölmesin)
    HookProc hook;

    IntPtr ovh; // overlay penceresi (fare iş parçacığından Handle okunmasın)
    public Helper(OverlayForm o) { overlay = o; }

    public void Start()
    {
        ovh = overlay.Handle;
        new Thread(Serve) { IsBackground = true }.Start();
        new Thread(ReadLoop) { IsBackground = true }.Start();
        new Thread(AugLoop) { IsBackground = true }.Start();
        new Thread(UnitLoop) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "birim" }.Start();
        // Fare kancası kendi iş parçacığında: katman çizilirken bile fare beklemez, Windows kancayı kapatmaz
        new Thread(() => { hook = MouseHook; SetWindowsHookEx(14, hook, GetModuleHandle(null), 0); Application.Run(); }) { IsBackground = true, Name = "fare" }.Start();
        var t = new System.Windows.Forms.Timer { Interval = 300 };
        t.Tick += (_, _) => { try { Track(); } catch (Exception e) { LogOnce("takip: " + e.Message); } };
        t.Start();
        var tray = new NotifyIcon { Icon = SystemIcons.Information, Visible = true, Text = "TFT Yardımcı v" + Log.Version };
        tray.ContextMenuStrip = new ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Danışman penceresini aç", null, (_, _) => OpenPage());
        tray.ContextMenuStrip.Items.Add("Panel yerlerini sıfırla", null, (_, _) => overlay.ResetPanels());
        tray.ContextMenuStrip.Items.Add("Hata bildir (masaüstüne kaydet)", null, (_, _) => Task.Run(() => SaveReport(true)));
        // Yeni sürüm: bildirim çıkar, menüden de kurulabilir
        var upd = tray.ContextMenuStrip.Items.Add("Güncellemeleri denetle", null, (_, _) => { Updater.Request(); OpenPage(); });
        Updater.InMatch = () => Now - matchSeen < 60000;
        Updater.Found = v => { try { overlay.BeginInvoke(() => { upd.Text = $"Güncelle (v{v})"; if (!Updater.InMatch()) tray.ShowBalloonTip(8000, "TFT Danışman", $"Yeni sürüm hazır: v{v}. Güncellemek için tıkla.", ToolTipIcon.Info); }); } catch { } };
        tray.BalloonTipClicked += (_, _) => OpenPage();
        Application.ApplicationExit += (_, _) => tray.Visible = false;
        Updater.Start();
        tray.ContextMenuStrip.Items.Add("Çıkış", null, (_, _) => { tray.Visible = false; Application.Exit(); });
        tray.DoubleClick += (_, _) => OpenPage();
        StartBrain();
    }
    // Danışman sayfası uygulamanın kendi penceresinde (WebView2). Maç sürerken açıldıysa pencere simge durumunda,
    // odak almadan açılır: tam ekran oyun alta inmesin. WebView2 yoksa eski yol: tarayıcıda aç.
    BrainForm brain;
    async void StartBrain(bool forceQuiet = false)
    {
        try
        {
            bool quiet = FindGame() != IntPtr.Zero;
            // İlk denemede WebView2 açılmazsa (takıldı, veri klasörü kilitli/bozuk) temiz bir klasörle bir kez daha dene
            foreach (var folder in TestMode.On ? new[] { "WebView2-deneme" } : new[] { "WebView2", "WebView2-yedek" })
            {
                var b = brain = new BrainForm(quiet || forceQuiet);
                b.Start();
                if (await b.Init(folder)) return;
                brain = null; b.Dispose();
            }
            Log.Write("danışman penceresi açılamadı, tarayıcı kullanılacak");
        }
        catch (Exception e) { Log.Write("danışman penceresi: " + e); brain = null; }
        // Sayfa zaten açıksa (birkaç saniye içinde /state isterse) yeni sekme açma
        await Task.Delay(4000);
        if (Now - lastPage > 4000) OpenPage();
    }
    void OpenPage()
    {
        if (brain is { Ready: true, IsDisposed: false })
        {
            brain.Open();
            brain.Activate(); return;
        }
        try { Process.Start(new ProcessStartInfo(TestMode.Url) { UseShellExecute = true }); } catch (Exception e) { Log.Write("tarayıcı açılamadı: " + e.Message); }
    }
    string lastLogged;
    void LogOnce(string m) { if (m != lastLogged) { lastLogged = m; Log.Write(m); } }

    // "Hata bildir": o anki oyun görüntüsü, okunanlar, sayfanın hesabı (hangi şampiyon neden "sende"), son birkaç dakikanın
    // okumaları ve hata kaydı tek bir zip olarak masaüstüne konur. Hiçbir yere gönderilmez; kullanıcı isterse kendisi yollar.
    readonly Queue<(DateTime t, string s)> history = new(); // gate ile korunur
    volatile string pageState; int reporting;
    static readonly JsonSerializerOptions Pretty = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    // Yollarda Windows kullanıcı adı geçmesin
    static string Clean(string s) => System.Text.RegularExpressions.Regex.Replace(s ?? "", @"(?i)([a-z]:(?:\\{1,2}|/)users(?:\\{1,2}|/))[^\\/""\r\n]+", "$1kullanici");
    string SaveReport(bool reveal)
    {
        if (Interlocked.Exchange(ref reporting, 1) == 1) return null; // çift tıklama
        try
        {
            Bitmap shot = null; string now; string[] past;
            lock (gate) { if (lastShot != null && game != IntPtr.Zero) shot = Copy(lastShot); now = JsonSerializer.Serialize(state, Pretty); past = history.Select(h => $"{h.t:HH:mm:ss.f} {h.s}").ToArray(); }
            // Sayfadan kendi hesabını iste (en çok 2,5 sn; sayfa kapalıysa onsuz kaydet)
            pageState = null; Act("report"); for (int i = 0; i < 50 && pageState == null; i++) Thread.Sleep(50);
            var ocr = string.Join(", ", OcrEngine.AvailableRecognizerLanguages.Select(l => l.LanguageTag));
            var scr = string.Join("; ", Screen.AllScreens.Select(s => $"{s.Bounds} {(s.Primary ? "ana" : "")}"));
            var info = $"sürüm {Log.Version}\nWindows {Environment.OSVersion}\nekranlar {scr}\nölçek %{overlay.DeviceDpi * 100 / 96}\n" +
                $"oyun penceresi {(game == IntPtr.Zero ? "bulunamadı" : gameRect.ToString())}\nOCR dilleri {ocr}\n" +
                $"danışman {(brain is { Ready: true } ? "uygulama penceresinde" : "tarayıcıda")} · son sayfa bağlantısı {(Now - lastPage) / 1000} sn önce · sayfa hesabı {(pageState == null ? "alınamadı" : "var")}\n";
            byte[] png = null; if (shot != null) using (shot) { var ms = new MemoryStream(); shot.Save(ms, ImageFormat.Png); png = ms.ToArray(); }
            byte[] prepPng = null; lock (prepGate) if (prepShot != null) { var ms = new MemoryStream(); prepShot.Save(ms, ImageFormat.Png); prepPng = ms.ToArray(); }
            var where = $"arena ışığı %{units.Light}\n" + string.Join("\n", units.Units.ToArray().Select(u => $"{u.Uid} {u.Bar.X},{u.Bar.Y} {u.Bar.Star}★ {(u.Bar.Bench ? "yedek" : "board")} {u.Id ?? "?"}{(u.Named ? " (adı okundu)" : "")}{(u.Hidden ? " (örtülü)" : "")} " + string.Join(" ", u.Top.Take(4).Select(t => $"{t.id}={t.s:F2}"))));
            string log = ""; try { if (File.Exists(Log.File)) log = string.Join("\n", File.ReadLines(Log.File).TakeLast(400)); } catch { }
            var name = $"TFT-Danisman-hata-{DateTime.Now:yyyyMMdd-HHmmss}.zip";
            foreach (var dir in new[] { TestMode.On ? AppContext.BaseDirectory : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), Log.Dir })
                try
                {
                    var path = Path.Combine(dir, name);
                    using (var z = System.IO.Compression.ZipFile.Open(path, System.IO.Compression.ZipArchiveMode.Create))
                    {
                        void Add(string n, byte[] d) { using var o = z.CreateEntry(n).Open(); o.Write(d); }
                        void Txt(string n, string t) => Add(n, Encoding.UTF8.GetBytes(Clean(t)));
                        if (png != null) Add("oyun.png", png); if (prepPng != null) Add("hazirlik.png", prepPng); Txt("birimler.txt", where);
                        Txt("durum.json", now); Txt("sayfa.json", pageState ?? "{}"); Txt("panel.json", lastOverlay); Txt("gecmis.txt", string.Join("\n", past)); Txt("hata.log", log); Txt("bilgi.txt", info);
                    }
                    Log.Write("hata bildirimi kaydedildi: " + name);
                    overlay.Toast("✓ Masaüstüne kaydedildi");
                    if (reveal) Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
                    return name;
                }
                catch (Exception e) { Log.Write("hata bildirimi (" + (dir == Log.Dir ? "uygulama klasörü" : "masaüstü") + "): " + e.Message); }
            overlay.Toast("Kaydedilemedi"); return null;
        }
        catch (Exception e) { Log.Write("hata bildirimi: " + e); overlay.Toast("Kaydedilemedi"); return null; }
        finally { reporting = 0; }
    }
    static long Now => Environment.TickCount64;

    // Oyun penceresi: yeni TFT istemcisi (lobi) ve oyun ayrı pencereler olabilir. İlk bulunanı değil en uygununu al:
    // önde olan > görünür ve simge durumunda olmayan > oyunun kendisi (League of Legends)
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    // TFT_DENEME_OYUN: geliştirirken gerçek oyun yerine deneme penceresini oku
    static readonly string[] GameNames = Environment.GetEnvironmentVariable("TFT_DENEME_OYUN") is { Length: > 0 } t ? [t] : ["League of Legends", "TFTClient-Win64-Shipping"];
    static IntPtr FindGame()
    {
        IntPtr best = IntPtr.Zero; int bestScore = -1; var fg = GetForegroundWindow();
        foreach (var n in GameNames)
            foreach (var p in Process.GetProcessesByName(n))
                using (p)
                {
                    IntPtr h; try { h = p.MainWindowHandle; } catch { continue; }
                    if (h == IntPtr.Zero) continue;
                    int score = (h == fg ? 8 : 0) + (IsWindowVisible(h) ? 4 : 0) + (!IsIconic(h) ? 2 : 0) + (n == "League of Legends" ? 1 : 0);
                    if (score > bestScore) { bestScore = score; best = h; }
                }
        return best;
    }

    // Overlay'i oyun penceresinin üstünde tut; oyun önde değilse gizle
    void Track()
    {
        game = FindGame();
        if (game != IntPtr.Zero && stageNow != "") matchSeen = Now;
        bool show = false;
        if (game != IntPtr.Zero && !IsIconic(game) && GetClientRect(game, out var r))
        {
            var p = new Point(0, 0);
            ClientToScreen(game, ref p);
            gameRect = new Rectangle(p.X, p.Y, r.R, r.B);
            var fg = GetForegroundWindow();
            show = fg == game || fg == overlay.Handle;
        }
        // Danışman penceresi bir şekilde kapandıysa yeniden aç; sayfası 12 sn sessizse canlandır (en çok 30 sn de bir)
        // Sayfa veri indirirken /state istemez ama /ping yollar: yavaş internette yarıda kesip baştan başlatma
        long heard = Math.Max(lastPage, lastPing);
        if (brain is { Ready: true } bf && (bf.IsDisposed || bf.Broken) && Now - lastRevive > 10000)
        {
            lastRevive = Now; Log.Write("danışman penceresi kapanmış, yeniden açılıyor");
            bool min = bf.IsDisposed || bf.Minimized;
            brain = null; if (!bf.IsDisposed) bf.Dispose();
            StartBrain(min);
        }
        if (brain is { Ready: true, IsDisposed: false, Broken: false } && Now - brain.ReadyAt > 20000 && Now - heard > 12000 && Now - lastRevive > 30000)
        { lastRevive = Now; Log.Write($"danışman sayfası {(Now - heard) / 1000} sn sessiz, yeniden yükleniyor"); brain.Revive(); }
        if (openRequested) { openRequested = false; OpenPage(); }
        overlay.SetPageAlive(Now - lastPage < 8000);
        // Dükkan görünüyor ama tur okunamıyorsa bunu söyle (çözünürlük/arayüz farkı); yoksa sadece bekliyoruz
        overlay.SetStatus(!Reader.OcrOk ? "TFT Yardımcı · Windows'ta yazı okuma (OCR) dili yok: Ayarlar > Dil'den Türkçe ya da İngilizce ekle" : stageNow != "" ? "TFT Yardımcı · danışman hazırlanıyor (veri yükleniyor)" : Now - shopSeen < 5000 ? "TFT Yardımcı · tur okunamıyor (sorun raporu: tepsi simgesi)" : "TFT Yardımcı açık · maç bekleniyor");
        overlay.Place(show ? gameRect : Rectangle.Empty);
    }

    bool swallowUp;
    // Kancada çıkan bir hata fareyi kilitlemesin ya da kancayı düşürmesin
    IntPtr MouseHook(int code, IntPtr w, IntPtr l)
    {
        try { return MouseHookCore(code, w, l); }
        catch (Exception e) { LogOnce("fare: " + e.Message); return CallNextHookEx(IntPtr.Zero, code, w, l); }
    }
    IntPtr MouseHookCore(int code, IntPtr w, IntPtr l)
    {
        // Sürükleme bitti (fare oyunun dışında bırakılsa da)
        if (code >= 0 && w == (IntPtr)0x0202 && overlay.Dragging) { overlay.DragEnd(); swallowUp = false; return (IntPtr)1; }
        if (code >= 0 && (w == (IntPtr)0x0201 || w == (IntPtr)0x0202 || w == (IntPtr)0x0200) && game != IntPtr.Zero && overlay.Shown)
        {
            int x = Marshal.ReadInt32(l), y = Marshal.ReadInt32(l, 4);
            float rx = (x - gameRect.X) * 1920f / Math.Max(1, gameRect.Width), ry = (y - gameRect.Y) * 1080f / Math.Max(1, gameRect.Height);
            if (w == (IntPtr)0x0200 && overlay.Dragging) overlay.DragMove(rx, ry); // fare hareketi yutulmaz, imleç gitsin
            var fg = GetForegroundWindow();
            if (fg == game || fg == ovh)
            {
                if (w == (IntPtr)0x0204 && fg == game) press = new(rx, ry, Now); // sağ tık: birimin bilgi kutusu
                if (w == (IntPtr)0x0200) { if (!overlay.Dragging) overlay.Hover(rx, ry); } // kilitli şampiyon açıklaması
                else if (w == (IntPtr)0x0201)
                {
                    // Katmandaki bir düğmeye tıklandı: sayfaya ilet, tıklamayı oyuna geçirme
                    var hit = overlay.HitTest(rx, ry);
                    if (hit != null) { if (hit == "report") Task.Run(() => SaveReport(false)); else Act(hit); swallowUp = true; return (IntPtr)1; }
                    // Panelin boş yeri: sürüklemeye başla
                    if (overlay.DragStart(rx, ry)) { swallowUp = true; return (IntPtr)1; }
                    // Sağdaki oyuncu listesine tıklandı (kime bakıldığı ekrandaki oktan anlaşılır, bu sadece yedek bilgi)
                    press = new(rx, ry, Now); // birim tutuldu: bilgi kutusu açılırsa adı okunur
                    if (Zones.Players.Contains(rx, ry)) scoutAt = lastActive = Now;
                }
                else if (swallowUp) { swallowUp = false; return (IntPtr)1; }
            }
        }
        return CallNextHookEx(IntPtr.Zero, code, w, l);
    }

    // Her alan için: görüntü durunca (animasyon bitince) ve değiştiyse yeniden OCR yap
    class Watch
    {
        public RectangleF R; public Func<Bitmap, string> Read; public string Text = ""; public bool Moving;
        // Every > 0: görüntü hiç durmuyorsa (yanıp sönen kart) da bu aralıkla okunur
        public int Every; byte[] prev, done; long at;
        public bool Update(Bitmap b, long now)
        {
            var s = Sig.Of(b, R);
            bool stable = Sig.Diff(s, prev) <= 3; prev = s; Moving = !stable;
            if (!stable && (Every == 0 || now - at < Every)) return false;
            if (stable && Sig.Diff(s, done) <= 2 && now - at < 2500) return false;
            done = s; at = now;
            var t = Read(b);
            if (t == Text) return false;
            Text = t; return true;
        }
    }
    static bool IsName(string t) => t.Count(char.IsLetter) >= 2;
    // Satın alınmış kartın yuvası: resim yok, düz koyu (parlaklık sapması çok düşük). Kararan kartta resim durur.
    public static bool SlotEmpty(Bitmap bmp, int i)
    {
        float sx = bmp.Width / 1920f, sy = bmp.Height / 1080f; int x0 = 483 + i * 202;
        double sum = 0, sq = 0; int n = 0;
        for (int x = x0 + 20; x < x0 + 170; x += 6) for (int y = 940; y < 1035; y += 6)
        {
            var c = bmp.GetPixel((int)(x * sx), (int)(y * sy)); double l = 0.3 * c.R + 0.59 * c.G + 0.11 * c.B;
            sum += l; sq += l * l; n++;
        }
        double m = sum / n; return Math.Sqrt(Math.Max(0, sq / n - m * m)) < 12;
    }
    readonly Dictionary<int, (string name, long first, long since)> maybeBuy = new();

    readonly List<Dictionary<string, object>> events = new(), actions = new();
    long evId, actId;
    readonly long boot = DateTime.UtcNow.Ticks;
    // Danışman sayfası dosyası değişince sayfa kendini yeniler (F5 gerekmez)
    long pageStamp, pageChecked;
    long PageStamp()
    {
        if (Now - pageChecked > 2000) { pageChecked = Now; try { pageStamp = File.GetLastWriteTimeUtc(Path.Combine(AppContext.BaseDirectory, "tft-danisman.html")).Ticks; } catch { } }
        return pageStamp;
    }
    public void Act(string a) { lock (gate) { actions.Add(new() { ["id"] = ++actId, ["a"] = a }); if (actions.Count > 20) actions.RemoveAt(0); } }

    void ReadLoop()
    {
        var cards = Zones.ShopNames.Select(r => new Watch { R = r, Every = 400, Read = b => Reader.ShopName(b, r) }).ToArray();
        var stage = new Watch { R = Zones.Stage, Read = Reader.StageText };
        var level = new Watch { R = Zones.Level, Read = Reader.LevelText };
        var gold = new Watch { R = Zones.Gold, Read = Reader.Gold };
        byte[] xpSig = null; int xpN = 0; // seviye yanındaki XP sayısı kaç kez değişti (sayfa roll'u XP almaktan ayırır)
        long lastTraits = 0, viewRead = 0; string[] traits = null; string viewing = "";
        while (true)
        {
            long frame = Now; // kare başı (her yakalama ~16 ms sürer)
            Bitmap bmp = null;
            try
            {
                var g = game;
                Dictionary<string, object> s;
                if (g == IntPtr.Zero || IsIconic(g) || gameRect.Width < 100)
                    s = new() { ["game"] = false, ["open"] = g != IntPtr.Zero };
                else
                {
                    bmp = new Bitmap(gameRect.Width, gameRect.Height);
                    using (var gr = Graphics.FromImage(bmp)) { var dc = gr.GetHdc(); PrintWindow(g, dc, 3); /* 1: sadece oyun alanı (başlık çubuğu hariç), 2: GPU içeriği */ gr.ReleaseHdc(dc); }
                    // Dükkan: kartın adı kayboldu → alınmış olabilir. Ama altın yetmeyince kart kararır ve adı okunamaz hale
                    // gelir, yenilerken kartlar bir an boş görünür. O yüzden: yuva gerçekten boşalmış olmalı (alınan kartın
                    // yerinde düz koyu bir yuva kalır; kararan kartın resmi durur) ve 350 ms boyunca boş kalmalı.
                    var old = cards.Select(c => c.Text).ToArray();
                    var emptied = new List<int>(); int other = 0;
                    for (int i = 0; i < 5; i++)
                        if (cards[i].Update(bmp, Now)) { if (IsName(old[i]) && !IsName(cards[i].Text)) emptied.Add(i); else other++; }
                    if (emptied.Count is > 0 and <= 2 && other <= 2)
                        foreach (var i in emptied) maybeBuy[i] = (old[i], Now, 0);
                    else if (emptied.Count > 2) maybeBuy.Clear(); // sürükleme: bütün kartlar gizlendi
                    foreach (var i in maybeBuy.Keys.ToArray())
                    {
                        var (name, first, since) = maybeBuy[i];
                        if (IsName(cards[i].Text) || Now - first > 2500) { maybeBuy.Remove(i); continue; }
                        if (!SlotEmpty(bmp, i)) { maybeBuy[i] = (name, first, 0); continue; } // henüz boş görünmüyor
                        if (since == 0) { maybeBuy[i] = (name, first, Now); continue; }
                        if (Now - since < 350) continue;
                        maybeBuy.Remove(i);
                        lock (gate) { events.Add(new() { ["id"] = ++evId, ["kind"] = "buy", ["text"] = name }); if (events.Count > 30) events.RemoveAt(0); }
                        units.Bought(evId, first);
                    }
                    var xs = Sig.Of(bmp, Zones.Xp); if (Sig.Diff(xs, xpSig) > 3) { if (xpSig != null) xpN++; xpSig = xs; }
                    bool ch = stage.Update(bmp, Now) | level.Update(bmp, Now) | gold.Update(bmp, Now) | emptied.Count > 0 | other > 0;
                    var sm = System.Text.RegularExpressions.Regex.Match(stage.Text ?? "", @"\d-\d"); if (sm.Success) curStage = sm.Value;
                    stageNow = sm.Success ? sm.Value : ""; shopSeen = cards.Any(c => IsName(c.Text)) ? Now : shopSeen;
                    // Ekranda bir şey değişiyorsa hızlı (60 ms), durgunsa yavaş (150 ms) yakala: oyunu ve işlemciyi yormasın
                    if (ch || cards.Any(c => c.Moving) || stage.Moving || gold.Moving || level.Moving) lastActive = Now;
                    // Trait paneli bakılan oyuncunundur: kimin olduğu aynı kareden okunur, ikisi hep birlikte değişir.
                    // Bakılan değişince panel yerine otursun diye 350 ms bekle, sonra hemen oku
                    bool covered = Reader.InfoPanel(bmp); int vy = covered ? viewY : Reader.ViewedRow(bmp); // bilgi kutusu listeyi kapatıyorsa son bilinen geçerli
                    // Oyuncu bir birimi tuttu ya da sağ tıkladı, bilgi kutusu açıldı: adı orada yazıyor
                    if (covered && press is { } pr && Now - pr.T is > 60 and < 2500 && vy == 0)
                    {
                        var nm2 = Reader.PanelName(bmp);
                        if (IsName(nm2)) { press = null; long uid = units.Pressed(pr.X, pr.Y, pr.T); if (uid != 0) lock (gate) { events.Add(new() { ["id"] = ++evId, ["kind"] = "panel", ["text"] = nm2, ["uid"] = uid }); if (events.Count > 30) events.RemoveAt(0); } }
                    }
                    if (!covered && press is { } po && Now - po.T > 2500) press = null;
                    if ((vy == 0) != (viewY == 0) || Math.Abs(vy - viewY) > 20) { viewAt = Now; lastActive = Now; }
                    viewY = vy;
                    if (frame - viewAt >= 350 && (viewRead != viewAt || Now - lastTraits > 1000))
                    {
                        traits = Reader.Traits(bmp); if (!covered) viewing = vy == 0 ? "" : Reader.PlayerName(bmp, vy) is { Length: > 0 } nm ? nm : "?"; viewRead = viewAt; lastTraits = Now;
                    }
                    s = new() { ["game"] = true, ["stage"] = stage.Text, ["level"] = level.Text, ["gold"] = gold.Text, ["shop"] = cards.Select(c => c.Text).ToArray(), ["traits"] = traits, ["xpN"] = xpN, ["scoutAt"] = scoutAt, ["viewing"] = viewing, ["viewAt"] = viewRead, ["front"] = GetForegroundWindow() == g };
                    lock (gate) { lastShot?.Dispose(); lastShot = bmp; }
                }
                lock (gate)
                {
                    s["units"] = unitRows; s["prep"] = prep && viewY == 0; s["covered"] = units.Covering; s["learned"] = models.Known; s["seen"] = lib.Known;
                    s["boot"] = boot; s["augs"] = augLines; s["page"] = PageStamp(); s["brain"] = Now - lastBrain < 4000;
                    s["events"] = events.ToArray(); s["actions"] = actions.ToArray();
                    // Bir şey değiştiyse sürümü artır ve bekleyen sayfayı hemen uyandır
                    var key = JsonSerializer.Serialize(s);
                    if (key != lastKey) { lastKey = key; ver++; history.Enqueue((DateTime.Now, key)); if (history.Count > 400) history.Dequeue(); Monitor.PulseAll(gate); }
                    s["ver"] = ver; s["now"] = Now;
                    state = s;
                }
            }
            catch (Exception e)
            {
                LogOnce("okuma: " + e);
                // Yarım kalan kareyi bırak (her biri ~8 MB): hata tekrarlarsa bellek şişmesin
                lock (gate) { state["error"] = e.Message; if (bmp != null && bmp != lastShot) bmp.Dispose(); }
            }
            int period = Now - lastActive < 1500 ? 60 : 150;
            Thread.Sleep((int)Math.Clamp(period - (Now - frame), 10, period));
        }
    }

    // Eklenti ekranı: orta bandı yerleriyle oku (ayrı iş parçacığında; dükkan okumasını yavaşlatmasın).
    // Hangi satırın eklenti adı olduğuna sayfa karar verir.
    volatile List<Dictionary<string, object>> augLines = new();
    volatile string curStage = "", stageNow = ""; long lastActive, shopSeen;
    // Eklenti seçimi sadece 2-1, 3-2 ve 4-2 turlarında çıkar; diğer turlarda okuma yapma
    static bool AugRound(string s) => s is "2-1" or "3-2" or "4-2";
    void AugLoop()
    {
        while (true)
        {
            try
            {
                Bitmap shot = null;
                if (AugRound(curStage)) lock (gate) if (lastShot != null && game != IntPtr.Zero) shot = Copy(lastShot);
                if (shot == null) { if (augLines.Count > 0) augLines = new(); }
                else using (shot) augLines = Reader.OcrLines(shot, Zones.Augments, 2);
            }
            catch (Exception e) { LogOnce("eklenti okuma: " + e.Message); }
            Thread.Sleep(400);
        }
    }

    // Board ve yedekteki birimleri resimlerinden tanı (ayrı, düşük öncelikli iş parçacığı; yarım saniyede bir)
    // (Deneme penceresiyle çalışırken gerçek öğrenilenlere dokunma)
    static readonly UnitLibrary lib = new(Environment.GetEnvironmentVariable("TFT_DENEME_OYUN") is { Length: > 0 } ? Path.Combine(AppContext.BaseDirectory, "deneme-birimler.bin")
        : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TFT-Danisman", "birimler.bin"));
    static readonly ModelLibrary models = new();
    readonly UnitTracker units = new(lib, models) { Info = Log.Write };
    record Press(float X, float Y, long T); volatile Press press;
    volatile object[] unitRows = []; volatile bool prep;
    long othersAt = -100000;
    // Gerçek kopya: Clone() aynı belleği paylaşıyor, iki iş parçacığı birden okuyunca "already locked" hatası veriyordu
    // Hata bildirimi için: birimlerin en son görüldüğü hazırlık karesi (bildirim çoğu zaman dövüşte yapılıyor, orada birimler okunmaz)
    Bitmap prepShot; readonly object prepGate = new();
    static Bitmap Copy(Bitmap b)
    {
        var all = new Rectangle(0, 0, b.Width, b.Height); var c = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppArgb);
        var s = b.LockBits(all, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); var d = c.LockBits(all, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        try { var row = new byte[Math.Abs(s.Stride) * b.Height]; Marshal.Copy(s.Scan0, row, 0, row.Length); Marshal.Copy(row, 0, d.Scan0, row.Length); }
        finally { b.UnlockBits(s); c.UnlockBits(d); }
        return c;
    }
    void UnitLoop()
    {
        try { using var seed = typeof(Helper).Assembly.GetManifestResourceStream("birimler-temel.bin"); if (seed != null) lib.Load(seed); } catch (Exception e) { Log.Write("temel birimler: " + e.Message); }
        try { using var m = typeof(Helper).Assembly.GetManifestResourceStream("modeller.bin"); if (m != null) models.Load(m); } catch (Exception e) { Log.Write("şampiyon modelleri: " + e.Message); }
        lib.LoadFile(p => UnitTracker.Genuine(models, p, p.Id)); units.LoadGround(Path.Combine(lib.Folder, "zemin.bin"));
        Log.Write($"resimden tanınabilen şampiyon: {models.Ids.Union(lib.Ids).Count()} (oyundan öğrenilen {lib.Known})");
        while (true)
        {
            try
            {
                Bitmap shot = null;
                if (stageNow != "") lock (gate) if (lastShot != null && game != IntPtr.Zero) shot = Copy(lastShot);
                bool p = false;
                // Başkasının boardına bakarken birimler okunmaz: rakibin şampiyonları "sende" sanılmasın
                if (shot != null) using (shot) { if (viewY != 0 || !Reader.InfoPanel(shot) && Reader.ViewedRow(shot) != 0) othersAt = Now; else if (Now - othersAt > 700) p = units.Step(Frame.Of(shot), Now); if (p) { var c = Copy(shot); lock (prepGate) { prepShot?.Dispose(); prepShot = c; } } }
                if (units.Changed)
                {
                    units.Changed = false;
                    unitRows = units.Units.Select(u => (object)new Dictionary<string, object> { ["uid"] = u.Uid, ["id"] = u.Id, ["star"] = u.Bar.Star, ["bench"] = u.Bar.Bench, ["named"] = u.Named, ["c"] = u.Top.Select(q => new object[] { q.id, Math.Round(q.s, 2) }).ToArray() }).ToArray();
                }
                prep = p;
            }
            catch (Exception e) { LogOnce("birim okuma: " + e); }
            Thread.Sleep(450);
        }
    }

    // Ölçüm: her adımın kaç ms sürdüğünü yazar (yakalama gerçek TFT penceresinden, OCR kayıtlı kareden)
    public static void Bench(string png, string outFile)
    {
        var sb = new StringBuilder();
        var sw = new Stopwatch();
        void T(string name, int n, Action a) { a(); sw.Restart(); for (int i = 0; i < n; i++) a(); sb.AppendLine($"{name}: {sw.Elapsed.TotalMilliseconds / n:F1} ms"); }
        var g = FindGame();
        if (g != IntPtr.Zero && GetClientRect(g, out var r))
            T("yakalama (PrintWindow)", 10, () => { using var b = new Bitmap(r.R, r.B); using var gr = Graphics.FromImage(b); var dc = gr.GetHdc(); PrintWindow(g, dc, 3); gr.ReleaseHdc(dc); });
        else sb.AppendLine("yakalama: TFT açık değil");
        using var bmp = new Bitmap(png);
        T("imza (1 alan)", 50, () => Sig.Of(bmp, Zones.ShopNames[0]));
        T("OCR 1 kart adı", 10, () => Reader.Ocr(bmp, Zones.ShopNames[0]));
        T("OCR 5 kart sırayla", 5, () => { foreach (var z in Zones.ShopNames) Reader.Ocr(bmp, z); });
        T("OCR altın", 10, () => Reader.Ocr(bmp, Zones.Gold, 3, "Para"));
        T("OCR trait paneli", 5, () => Reader.Traits(bmp));
        T("OCR eklenti bandı", 3, () => Reader.OcrLines(bmp, Zones.Augments, 2));
        File.WriteAllText(outFile, sb.ToString());
    }

    string lastOverlay = "{}", lastKey = "";
    long ver;
    void Serve()
    {
        // Bağlantı noktası bir an meşgulse (eski kopya yeni kapanıyor) ya da dinleyici düşerse vazgeçme: tekrar dene
        while (true)
        {
            HttpListener l = null;
            try
            {
                l = new HttpListener();
                l.Prefixes.Add(TestMode.Url);
                l.Start();
                // Her istek ayrı iş parçacığında: bekleyen /state isteği katman güncellemesini (/overlay) tıkamasın
                while (true) { var c = l.GetContext(); ThreadPool.QueueUserWorkItem(_ => Handle(c)); }
            }
            catch (Exception e) { LogOnce("sunucu: " + e.Message); try { l?.Close(); } catch { } Thread.Sleep(1000); }
        }
    }
    long lastBrain;
    // Sayfa exe'nin yanındaki dosyadan; dosya yoksa (exe rar'ın içinden ya da tek başına açıldı) exe'nin içindeki kopyadan
    static byte[] Page()
    {
        var f = Path.Combine(AppContext.BaseDirectory, "tft-danisman.html");
        if (File.Exists(f)) return File.ReadAllBytes(f);
        using var s = typeof(Helper).Assembly.GetManifestResourceStream("tft-danisman.html"); using var ms = new MemoryStream();
        s.CopyTo(ms); return ms.ToArray();
    }
    void Handle(HttpListenerContext c)
    {
            try
            {
                var path = c.Request.Url.AbsolutePath;
                byte[] body;
                string type = "application/json; charset=utf-8";
                if (path == "/state")
                {
                    // ?since=N: yeni bir şey olana kadar (en çok 1 sn) bekle. Sayfa arka planda olsa bile
                    // tarayıcının zamanlayıcı yavaşlatmasına takılmadan anında haber alır.
                    lastPage = Now;
                    if (c.Request.QueryString["brain"] == "1") lastBrain = Now;
                    long.TryParse(c.Request.QueryString["since"], out var since);
                    if (c.Request.QueryString["since"] == null) since = -1;
                    lock (gate)
                    {
                        var until = Now + 1000;
                        while (ver <= since && Now < until) Monitor.Wait(gate, (int)Math.Max(1, until - Now));
                        body = JsonSerializer.SerializeToUtf8Bytes(state);
                    }
                }
                else if (path == "/log" && c.Request.HttpMethod == "POST") { using var lr = new StreamReader(c.Request.InputStream, Encoding.UTF8); LogOnce(lr.ReadToEnd()); body = "{}"u8.ToArray(); }
                else if (path == "/ping") { lastPing = Now; body = "{}"u8.ToArray(); } // sayfa yaşıyor, veri indiriyor
                // Sayfa alımı altınla doğruladı: o alımla yedeğe gelen birimin resmi bu şampiyonundur
                else if (path == "/learn") { if (long.TryParse(c.Request.QueryString["ev"], out var lev) && c.Request.QueryString["u"] is { Length: > 3 and < 60 } lu) units.Confirm(lev, lu); body = "{}"u8.ToArray(); }
                else if (path == "/named") { if (long.TryParse(c.Request.QueryString["uid"], out var nev) && c.Request.QueryString["u"] is { Length: > 3 and < 60 } nu) units.NamedIs(nev, nu); body = "{}"u8.ToArray(); }
                // Güncelleme: GET durumu verir, POST başlatır. Özel başlık şartı: başka bir web sitesi bunu tetikleyemesin
                else if (path == "/update")
                {
                    if (c.Request.HttpMethod == "POST" && c.Request.Headers["X-TFT"] == "1") Updater.Request();
                    body = JsonSerializer.SerializeToUtf8Bytes(Updater.View());
                }
                // Hata bildir: pencere düğmesi başlatır (özel başlık şartı /update'teki gibi); sayfa kendi hesabını /report-state ile verir
                else if (path == "/report")
                {
                    var file = c.Request.HttpMethod == "POST" && c.Request.Headers["X-TFT"] == "1" ? SaveReport(c.Request.QueryString["ac"] == "1") : null;
                    body = JsonSerializer.SerializeToUtf8Bytes(new Dictionary<string, object> { ["file"] = file });
                }
                else if (path == "/report-state" && c.Request.HttpMethod == "POST") { using var pr = new StreamReader(c.Request.InputStream, Encoding.UTF8); pageState = pr.ReadToEnd(); body = "{}"u8.ToArray(); }
                else if (path == "/act") { Act(c.Request.QueryString["a"] ?? ""); body = "{}"u8.ToArray(); } // deneme: panele tıklamış gibi
                else if (path == "/open") { openRequested = true; body = "{}"u8.ToArray(); } // maç sonu raporu: danışman penceresini öne getir
                else if (path == "/overlay" && c.Request.HttpMethod == "POST")
                {
                    using var sr = new StreamReader(c.Request.InputStream, Encoding.UTF8);
                    lastOverlay = sr.ReadToEnd();
                    overlay.SetData(JsonSerializer.Deserialize<OverlayData>(lastOverlay, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }));
                    body = Encoding.UTF8.GetBytes("{}");
                }
                else if (path == "/overlay") body = Encoding.UTF8.GetBytes(lastOverlay); // test: son çizilen veri
                else if (path == "/shot.png")
                {
                    var ms = new MemoryStream();
                    lock (gate) lastShot?.Save(ms, ImageFormat.Png);
                    body = ms.ToArray();
                    type = "image/png";
                }
                else
                {
                    body = Page();
                    type = "text/html; charset=utf-8";
                }
                c.Response.ContentType = type;
                c.Response.OutputStream.Write(body);
            }
            catch { try { c.Response.StatusCode = 500; } catch { } }
            try { c.Response.Close(); } catch { }
    }
}






