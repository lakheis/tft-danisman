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
        if (args.Length == 2 && args[0] == "--test")
        {
            // Kayıtlı bir ekran görüntüsünü okuyup sonucu yanına .json olarak yazar
            using var bmp = new Bitmap(args[1]); Reader.DumpDir = Path.GetDirectoryName(args[1]);
            File.WriteAllText(args[1] + ".json", JsonSerializer.Serialize(Reader.Read(bmp, true), new JsonSerializerOptions { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            return;
        }
        if (args.Length == 4 && args[0] == "--preview") { OverlayForm.Preview(args[1], args[2], args[3]); return; }
        Application.EnableVisualStyles();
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
    public static readonly RectangleF Level = new(276, 880, 140, 32), Gold = new(955, 878, 60, 36), Stage = new(708, 2, 64, 32);
    public static readonly RectangleF Traits = new(60, 200, 300, 630);
    public static readonly RectangleF Players = new(1760, 140, 160, 800);
}

static class Reader
{
    public static int Threshold = 165; public static string DumpDir; static int dumpN;
    static OcrEngine engine = OcrEngine.TryCreateFromLanguage(new Windows.Globalization.Language("tr")) ?? OcrEngine.TryCreateFromUserProfileLanguages();

    public static string Ocr(Bitmap src, RectangleF r, int scale = 3, string prefix = null)
    {
        float sx = src.Width / 1920f, sy = src.Height / 1080f;
        var rect = Rectangle.Round(new RectangleF(r.X * sx, r.Y * sy, r.Width * sx, r.Height * sy));
        rect.Intersect(new Rectangle(0, 0, src.Width, src.Height));
        if (rect.Width < 4 || rect.Height < 4) return "";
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
            byte v = lum > Threshold ? (byte)0 : (byte)255;
            bytes[i] = bytes[i + 1] = bytes[i + 2] = v; bytes[i + 3] = 255;
        }
        if (DumpDir != null) { var dbg = new Bitmap(b.Width, b.Height, PixelFormat.Format32bppPArgb); var dd = dbg.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppPArgb); Marshal.Copy(bytes, 0, dd.Scan0, bytes.Length); dbg.UnlockBits(dd); dbg.Save(Path.Combine(DumpDir, $"crop{dumpN++}.png")); }
        using var sb = SoftwareBitmap.CreateCopyFromBuffer(CryptographicBuffer.CreateFromByteArray(bytes), BitmapPixelFormat.Bgra8, b.Width, b.Height, BitmapAlphaMode.Premultiplied);
        var res = engine.RecognizeAsync(sb).AsTask().GetAwaiter().GetResult();
        var text = string.Join("\n", res.Lines.Select(l => l.Text));
        return prefix == null ? text : text.Replace(prefix, "").Trim();
    }

    public static Dictionary<string, object> Read(Bitmap bmp, bool withTraits) => new()
    {
        ["game"] = true,
        ["stage"] = Ocr(bmp, Zones.Stage, 3, "Tur"),
        ["level"] = Ocr(bmp, Zones.Level),
        ["gold"] = Ocr(bmp, Zones.Gold, 3, "Para"),
        ["shop"] = Zones.ShopNames.Select(r => Ocr(bmp, r)).ToArray(),
        ["traits"] = withTraits ? Ocr(bmp, Zones.Traits, 2).Split('\n') : null,
    };
}

class Helper
{
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint f);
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
    long scoutDue, scoutAt, lastPage;
    HookProc hook;

    public Helper(OverlayForm o) { overlay = o; }

    public void Start()
    {
        new Thread(Serve) { IsBackground = true }.Start();
        new Thread(ReadLoop) { IsBackground = true }.Start();
        hook = MouseHook;
        SetWindowsHookEx(14, hook, GetModuleHandle(null), 0);
        var t = new System.Windows.Forms.Timer { Interval = 300 };
        t.Tick += (_, _) => Track();
        t.Start();
        var tray = new NotifyIcon { Icon = SystemIcons.Information, Visible = true, Text = "TFT Yardımcı" };
        tray.ContextMenuStrip = new ContextMenuStrip();
        tray.ContextMenuStrip.Items.Add("Danışman sayfasını aç", null, (_, _) => OpenPage());
        tray.ContextMenuStrip.Items.Add("Çıkış", null, (_, _) => { tray.Visible = false; Application.Exit(); });
        tray.DoubleClick += (_, _) => OpenPage();
        // Sayfa zaten açıksa (birkaç saniye içinde /state isterse) yeni sekme açma
        Task.Delay(4000).ContinueWith(_ => { if (Now - lastPage > 4000) OpenPage(); });
    }
    static void OpenPage() => Process.Start(new ProcessStartInfo("http://127.0.0.1:8777/") { UseShellExecute = true });
    static long Now => Environment.TickCount64;

    static IntPtr FindGame()
    {
        foreach (var n in new[] { "TFTClient-Win64-Shipping", "League of Legends" })
            foreach (var p in Process.GetProcessesByName(n))
                if (p.MainWindowHandle != IntPtr.Zero) return p.MainWindowHandle;
        return IntPtr.Zero;
    }

    // Overlay'i oyun penceresinin üstünde tut; oyun önde değilse gizle
    void Track()
    {
        game = FindGame();
        bool show = false;
        if (game != IntPtr.Zero && !IsIconic(game) && GetClientRect(game, out var r))
        {
            var p = new Point(0, 0);
            ClientToScreen(game, ref p);
            gameRect = new Rectangle(p.X, p.Y, r.R, r.B);
            var fg = GetForegroundWindow();
            show = fg == game || fg == overlay.Handle;
        }
        overlay.SetPageAlive(Now - lastPage < 5000);
        overlay.Place(show ? gameRect : Rectangle.Empty);
    }

    IntPtr MouseHook(int code, IntPtr w, IntPtr l)
    {
        if (code >= 0 && w == (IntPtr)0x0201 && game != IntPtr.Zero && GetForegroundWindow() == game)
        {
            int x = Marshal.ReadInt32(l), y = Marshal.ReadInt32(l, 4);
            float rx = (x - gameRect.X) * 1920f / Math.Max(1, gameRect.Width), ry = (y - gameRect.Y) * 1080f / Math.Max(1, gameRect.Height);
            // Sağdaki oyuncu listesine tıklandı: tahta değişince trait panelini hemen oku
            if (Zones.Players.Contains(rx, ry)) scoutDue = Now + 800;
        }
        return CallNextHookEx(IntPtr.Zero, code, w, l);
    }

    void ReadLoop()
    {
        long lastTraits = 0;
        while (true)
        {
            try
            {
                var g = game;
                if (g == IntPtr.Zero || IsIconic(g) || gameRect.Width < 100)
                {
                    lock (gate) state = new() { ["game"] = false };
                }
                else
                {
                    var bmp = new Bitmap(gameRect.Width, gameRect.Height);
                    using (var gr = Graphics.FromImage(bmp)) { var dc = gr.GetHdc(); PrintWindow(g, dc, 3); /* 1: sadece oyun alanı (başlık çubuğu hariç), 2: GPU içeriği */ gr.ReleaseHdc(dc); }
                    bool scout = scoutDue != 0 && Now >= scoutDue;
                    bool traits = scout || Now - lastTraits > 2000;
                    var s = Reader.Read(bmp, traits);
                    if (traits) lastTraits = Now;
                    if (scout) { scoutDue = 0; scoutAt = Now; }
                    s["scoutAt"] = scoutAt;
                    s["now"] = Now;
                    lock (gate)
                    {
                        if (!traits && state.TryGetValue("traits", out var old)) s["traits"] = old;
                        state = s;
                        lastShot?.Dispose();
                        lastShot = bmp;
                    }
                }
            }
            catch (Exception e) { lock (gate) state["error"] = e.Message; }
            Thread.Sleep(450);
        }
    }

    void Serve()
    {
        var l = new HttpListener();
        l.Prefixes.Add("http://127.0.0.1:8777/");
        l.Start();
        while (true)
        {
            var c = l.GetContext();
            try
            {
                var path = c.Request.Url.AbsolutePath;
                byte[] body;
                string type = "application/json; charset=utf-8";
                if (path == "/state")
                {
                    lastPage = Now;
                    lock (gate) body = JsonSerializer.SerializeToUtf8Bytes(state);
                }
                else if (path == "/overlay" && c.Request.HttpMethod == "POST")
                {
                    using var sr = new StreamReader(c.Request.InputStream, Encoding.UTF8);
                    overlay.SetData(JsonSerializer.Deserialize<OverlayData>(sr.ReadToEnd(), new JsonSerializerOptions { PropertyNameCaseInsensitive = true }));
                    body = Encoding.UTF8.GetBytes("{}");
                }
                else if (path == "/shot.png")
                {
                    var ms = new MemoryStream();
                    lock (gate) lastShot?.Save(ms, ImageFormat.Png);
                    body = ms.ToArray();
                    type = "image/png";
                }
                else
                {
                    body = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "tft-danisman.html"));
                    type = "text/html; charset=utf-8";
                }
                c.Response.ContentType = type;
                c.Response.OutputStream.Write(body);
            }
            catch { c.Response.StatusCode = 500; }
            c.Response.Close();
        }
    }
}






