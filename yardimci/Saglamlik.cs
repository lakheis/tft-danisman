// Uygulamanın "bazen çalışmıyor" durumlarına karşı: hata kaydı, tek kopya, kendi penceresinde danışman sayfası
using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

static class Log
{
    public const string Version = "1.1.6";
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
    readonly WebView2 web = new() { Dock = DockStyle.Fill };
    public bool Ready { get; private set; }
    public BrainForm()
    {
        Text = "TFT Danışman";
        Icon = SystemIcons.Information;
        Width = 1280; Height = 860;
        StartPosition = FormStartPosition.CenterScreen;
        Controls.Add(web);
        // Kapatınca gizleme: gizli WebView2 sayfası durur (yardımcıyla bağlantı kopar, katman donar). Simge durumuna al.
        FormClosing += (_, e) => { if (e.CloseReason is CloseReason.UserClosing or CloseReason.TaskManagerClosing) { e.Cancel = true; ShowWindow(Handle, 7); } };
    }
    // Pencere WinForms'un Show()'u yerine hep Win32 ile gösterilir (oyundan odak çalmasın diye simge durumunda,
    // etkinleştirmeden açılıyor; WinForms bunu "görünmez" sanıyor, o yüzden Show()/Hide() burada karıştırılmaz).
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
    public long ReadyAt { get; private set; }
    public void Open() { ShowWindow(Handle, 9); SetForegroundWindow(Handle); } // 9: geri yükle
    // Sayfa bir sebeple durduysa (pencere gizlendi, sayfa takıldı): simge durumunda görünür yap ve yeniden yükle
    public void Revive()
    {
        try
        {
            if (!IsWindowVisible(Handle)) ShowWindow(Handle, 7);
            web.CoreWebView2?.Reload();
        }
        catch (Exception e) { Log.Write("danışman yeniden yüklenemedi: " + e.Message); }
    }
    public async Task<bool> Init()
    {
        try
        {
            var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TFT-Danisman", "WebView2");
            // Pencere gizliyken/arkadayken de sayfa yavaşlatılmasın
            var opt = new CoreWebView2EnvironmentOptions("--disable-background-timer-throttling --disable-renderer-backgrounding --disable-backgrounding-occluded-windows");
            var env = await CoreWebView2Environment.CreateAsync(null, data, opt);
            await web.EnsureCoreWebView2Async(env);
            web.CoreWebView2.Settings.AreDevToolsEnabled = true;
            web.CoreWebView2.ProcessFailed += (_, e) =>
            {
                // Sayfanın işlemi çökerse yeniden yükle
                Log.Write("danışman sayfası çöktü: " + e.ProcessFailedKind);
                try { BeginInvoke(() => web.CoreWebView2.Reload()); } catch { }
            };
            web.CoreWebView2.Navigate("http://127.0.0.1:8777/");
            Ready = true; ReadyAt = Environment.TickCount64;
            return true;
        }
        catch (Exception e)
        {
            Log.Write("WebView2 açılamadı, tarayıcı kullanılacak: " + e.Message);
            return false;
        }
    }
}
