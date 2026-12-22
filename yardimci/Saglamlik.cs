// Uygulamanın "bazen çalışmıyor" durumlarına karşı: hata kaydı, tek kopya, kendi penceresinde danışman sayfası
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class Log
{
    public const string Version = "1.2.3";
    // Exe'nin yanına yazılamıyorsa (ör. Program Files) kullanıcının AppData klasörüne yaz
    public static readonly string Dir = PickDir();
    public static string File => Path.Combine(Dir, "hata.log");
    static readonly object gate = new();
    static string PickDir()
    {
        foreach (var d in new[] { AppContext.BaseDirectory, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TFT-Danisman") })
            try { Directory.CreateDirectory(d); var t = Path.Combine(d, ".yazma-denemesi"); System.IO.File.WriteAllText(t, ""); System.IO.File.Delete(t); return d; } catch { }
        return Path.GetTempPath();
    }
    public static void Write(string msg)
    {
        try
        {
            lock (gate)
            {
                // Dosya büyümesin: 1 MB'ı geçince eskisini at
                var f = new FileInfo(File);
                if (f.Exists && f.Length > 1_000_000) f.Delete();
                System.IO.File.AppendAllText(File, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} v{Version} {msg}{Environment.NewLine}");
            }
        }
        catch { }
    }
    // Hiçbir hata uygulamayı sessizce kapatmasın: kaydet; arka plan iş parçacıklarındakiler yine de süreci düşürür,
    // o yüzden döngüler kendi içinde de yakalıyor
    public static void Hook()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Write("ÇÖKME: " + e.ExceptionObject);
        Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
        Application.ThreadException += (_, e) => Write("arayüz hatası: " + e.Exception);
        TaskScheduler.UnobservedTaskException += (_, e) => { Write("görev hatası: " + e.Exception); e.SetObserved(); };
    }
}

// Geliştirirken (TFT_DENEME_OYUN) ayrı kapı ve ayrı veri: kullanıcının açık uygulamasını kapatmadan yan yana çalışır
static class TestMode
{
    public static readonly bool On = Environment.GetEnvironmentVariable("TFT_DENEME_OYUN") is { Length: > 0 };
    public static readonly string Url = On ? "http://127.0.0.1:8790/" : "http://127.0.0.1:8777/";
}

static class SingleInstance
{
    // Önceki bir kopya (ör. eski sürüm) açık kalmışsa yenisi bağlantı noktasını alamaz ve hiçbir şey çalışmaz.
    // Yeni açılan kazanır: eskileri kapat.
    public static void TakeOver()
    {
        var me = Process.GetCurrentProcess();
        foreach (var p in Process.GetProcessesByName(me.ProcessName))
        {
            if (p.Id == me.Id) continue;
            try { Log.Write($"eski kopya kapatılıyor (pid {p.Id})"); p.Kill(); p.WaitForExit(3000); } catch (Exception e) { Log.Write("eski kopya kapatılamadı: " + e.Message); }
        }
    }
}

// Danışman sayfasını tarayıcı yerine uygulamanın kendi penceresinde çalıştırır: tarayıcı sekmeyi uyutsa,
// kapatsa ya da hiç açmasa bile danışman çalışır. Pencere kapatılınca gizlenir, uygulama çalışmaya devam eder.
class BrainForm : Form
{
    readonly WebView2 web = new() { Dock = DockStyle.Fill, DefaultBackgroundColor = Color.FromArgb(11, 13, 18) };
    // Sayfa gelene kadar ne olduğunu yaz: pencere hiçbir zaman boş gri kalmasın
    readonly Label info = new() { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.FromArgb(232, 236, 243), BackColor = Color.FromArgb(11, 13, 18), Font = new Font("Segoe UI", 13), Text = "TFT Danışman açılıyor…" };
    public bool Ready { get; private set; }
    // WebView2'nin tarayıcı işlemi tamamen kapandı: bu pencere kurtarılamaz, yenisi açılmalı
    public bool Broken { get; private set; }
    public bool Minimized => IsIconic(Handle);
    readonly bool quiet;
    protected override bool ShowWithoutActivation => quiet;
    public BrainForm(bool quiet)
    {
        this.quiet = quiet;
        Text = "TFT Danışman";
        Icon = SystemIcons.Information;
        BackColor = Color.FromArgb(11, 13, 18);
        Width = 1280; Height = 860;
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(web); Controls.Add(info); info.BringToFront();
        // Kapatınca gizleme: gizli WebView2 sayfası durur (yardımcıyla bağlantı kopar, katman donar). Simge durumuna al.
        FormClosing += (_, e) => { if (e.CloseReason is CloseReason.UserClosing or CloseReason.TaskManagerClosing) { e.Cancel = true; ShowWindow(Handle, 7); } };
    }
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    [DllImport("user32.dll")] static extern bool SetWindowPlacement(IntPtr h, ref Placement p);
    [StructLayout(LayoutKind.Sequential)] struct Placement { public int Length, Flags, Show, MinX, MinY, MaxX, MaxY, L, T, R, B; }
    public long ReadyAt { get; private set; }
    // Pencere mutlaka WinForms'un Show()'u ile gösterilir. Sadece Win32 ShowWindow ile açılırsa WinForms (ve WebView2)
    // pencereyi gizli sanıyor: sayfa çalışıyor ama hiç çizilmiyor, sonradan açılan pencere boş gri kalıyordu.
    // Oyun açıkken: ekranın dışında, odak almadan göster ve hemen simge durumuna al; geri açılınca ekranın ortasına gelir.
    public void Start()
    {
        if (!quiet) { Show(); return; }
        StartPosition = FormStartPosition.Manual; Location = new Point(-20000, -20000);
        Show();
        var a = Screen.PrimaryScreen.WorkingArea; int w = Math.Min(Width, a.Width), h = Math.Min(Height, a.Height);
        int x = (a.Width - w) / 2, y = (a.Height - h) / 2;
        var p = new Placement { Length = Marshal.SizeOf<Placement>(), Show = 7, L = x, T = y, R = x + w, B = y + h };
        SetWindowPlacement(Handle, ref p);
    }
    public void Open() { if (IsIconic(Handle) || !IsWindowVisible(Handle)) ShowWindow(Handle, 9); SetForegroundWindow(Handle); } // 9: geri yükle
    // Sayfa bir sebeple durduysa (sayfa takıldı): yeniden yükle; o da olmuyorsa pencere yenilensin
    public void Revive()
    {
        try
        {
            if (!IsWindowVisible(Handle)) ShowWindow(Handle, 7);
            web.CoreWebView2.Navigate(Url);
        }
        catch (Exception e) { Log.Write("danışman yeniden yüklenemedi: " + e.Message); Broken = true; }
    }
    static string Url => TestMode.Url;
    void Info(string t) { info.Text = t; info.Visible = true; info.BringToFront(); }
    async Task Setup(string folder)
    {
        var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TFT-Danisman", folder);
        // Pencere gizliyken/arkadayken de sayfa yavaşlatılmasın
        var opt = new CoreWebView2EnvironmentOptions("--disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows");
        var env = await CoreWebView2Environment.CreateAsync(null, data, opt);
        await web.EnsureCoreWebView2Async(env);
    }
    public async Task<bool> Init(string folder)
    {
        try
        {
            // WebView2 bazen hiç cevap vermiyor (ör. veri klasörü kilitli ya da güncelleniyor): sonsuza kadar bekleme
            var setup = Setup(folder);
            if (await Task.WhenAny(setup, Task.Delay(25000)) != setup) throw new TimeoutException("25 sn içinde açılmadı");
            await setup;
            var core = web.CoreWebView2;
            core.Settings.AreDevToolsEnabled = true;
            core.ProcessFailed += (_, e) =>
            {
                Log.Write("danışman sayfası çöktü: " + e.ProcessFailedKind);
                // Tarayıcı işlemi gittiyse bu pencere bir daha çalışmaz; sadece sayfa gittiyse yeniden yükle
                if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) Broken = true;
                else if (e.ProcessFailedKind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive) try { BeginInvoke(Revive); } catch { }
            };
            core.NavigationCompleted += async (_, e) =>
            {
                if (e.IsSuccess) { info.Visible = false; return; }
                if (e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return; // yerine yeni yükleme başladı
                Log.Write("danışman sayfası yüklenemedi: " + e.WebErrorStatus + " " + e.HttpStatusCode);
                Info("Sayfa yüklenemedi, tekrar deneniyor…");
                await Task.Delay(1500);
                if (!IsDisposed && !Broken) Revive();
            };
            core.Navigate(Url);
            Ready = true; ReadyAt = Environment.TickCount64;
            return true;
        }
        catch (Exception e)
        {
            Log.Write($"WebView2 açılamadı ({folder}): " + e.Message);
            return false;
        }
    }
}
