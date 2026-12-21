// Uygulama içinden güncelleme: yeni sürüm var mı bakar, istenince indirir, dosyayı doğrular, maç bitince
// exe'yi yenisiyle değiştirip yeniden açar. Yeni sürüm açılamazsa eskisini geri koyar.
using System.Diagnostics;
using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;

static class Updater
{
    // Depo herkese açık olmalı: gizli depodan girişsiz indirilemez. Sürüme TFT-Danisman.zip eklenmeli (.rar okunamaz)
    const string Repo = "lakheis/tft-danisman";
    static readonly bool Dev = File.Exists(Path.Combine(AppContext.BaseDirectory, "TFT-Yardimci.dll")); // geliştirme kopyası kendini değiştirmesin
    // Deneme için sadece bu bilgisayardaki bir adres verilebilir
    static readonly string Feed = Environment.GetEnvironmentVariable("TFT_DENEME_GUNCELLEME") is { } f && f.StartsWith("http://127.0.0.1:") ? f : $"https://api.github.com/repos/{Repo}/releases/latest";
    static readonly string Work = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TFT-Danisman", "guncelleme");
    static readonly string[] Extras = ["tft-danisman.html", "OKU-BENI.txt"];
    static readonly HttpClient http = MakeHttp();
    static HttpClient MakeHttp()
    {
        var h = new HttpClient(new SocketsHttpHandler { ConnectTimeout = TimeSpan.FromSeconds(15) }) { Timeout = Timeout.InfiniteTimeSpan };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("TFT-Danisman"); return h;
    }

    // yok: güncel · var: yeni sürüm bekliyor · iniyor · bekliyor: indi, maçın bitmesi bekleniyor · kuruluyor · hata
    static readonly object gate = new();
    static string status = "yok", version = "", notes = "", error = "", url = "", digest = ""; static long size, got; static bool wanted;
    public static string UpdatedFrom = "";
    public static Func<bool> InMatch = () => false;
    public static Action<string> Found = _ => { };
    static readonly AutoResetEvent wake = new(false);

    public static object View() { lock (gate) return new { current = Log.Version, status, version, notes, error, percent = size > 0 ? (int)(got * 100 / size) : 0, from = UpdatedFrom }; }
    public static bool Available { get { lock (gate) return status is "var" or "hata" && version != ""; } }
    static void Set(string s, string err = "") { lock (gate) { status = s; error = err; } if (err != "") Log.Write("güncelleme: " + err); }
    // Güncelle düğmesi. Yeni sürüm bilinmiyorsa önce denetler
    public static void Request() { lock (gate) { if (status is "iniyor" or "bekliyor" or "kuruluyor") return; wanted = version != ""; } wake.Set(); }

    public static void Start() => new Thread(Loop) { IsBackground = true, Name = "güncelleme" }.Start();
    static void Loop()
    {
        CleanOld(); wake.WaitOne(4000);
        while (true)
        {
            bool ok = false;
            try { ok = Check(); } catch (Exception e) { Log.Write("güncelleme denetlenemedi: " + e.Message); }
            bool go; lock (gate) { go = wanted && version != ""; wanted = false; }
            if (go) try { Install(); } catch (Exception e) { Set("hata", Explain(e)); Log.Write("güncelleme: " + e); }
            // 3 saatte bir bak; internet yoksa 10 dakikada bir
            wake.WaitOne(ok ? TimeSpan.FromHours(3) : TimeSpan.FromMinutes(10));
        }
    }
    static string Explain(Exception e) => e switch
    {
        UnauthorizedAccessException => "Uygulamanın klasörüne yazılamıyor. Klasörü masaüstüne taşıyıp tekrar dene.",
        HttpRequestException or HttpIOException or OperationCanceledException or TimeoutException => "İnternetten indirilemedi, tekrar dene.",
        InvalidDataException => e.Message,
        IOException => "Dosya değiştirilemedi: " + e.Message,
        _ => "Güncellenemedi: " + e.Message,
    };

    static bool Check()
    {
        using var cts = new CancellationTokenSource(20000);
        using var res = http.GetAsync(Feed, cts.Token).GetAwaiter().GetResult();
        if (res.StatusCode == System.Net.HttpStatusCode.NotFound) return true; // henüz yayımlanmış sürüm yok
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(res.Content.ReadAsStringAsync(cts.Token).GetAwaiter().GetResult()); var r = doc.RootElement;
        var tag = (r.GetProperty("tag_name").GetString() ?? "").TrimStart('v', 'V');
        // Sadece daha yeni sürüm: eskiye düşürme yok
        if (!System.Version.TryParse(tag, out var nv) || nv <= System.Version.Parse(Log.Version)) { lock (gate) { version = ""; if (status is "var" or "hata") status = "yok"; } return true; }
        foreach (var a in r.GetProperty("assets").EnumerateArray())
        {
            if (!string.Equals(a.GetProperty("name").GetString(), "TFT-Danisman.zip", StringComparison.OrdinalIgnoreCase)) continue;
            var d = a.TryGetProperty("digest", out var dg) ? dg.GetString() ?? "" : "";
            if (!d.StartsWith("sha256:")) { Log.Write("güncelleme: dosyanın özeti yok, atlandı"); return true; }
            bool isNew; lock (gate) { isNew = version != tag; version = tag; digest = d[7..]; url = a.GetProperty("browser_download_url").GetString(); size = a.GetProperty("size").GetInt64(); notes = r.TryGetProperty("body", out var b) ? b.GetString() ?? "" : ""; if (notes.Length > 1500) notes = notes[..1500] + "…"; if (status != "hata" || isNew) { status = "var"; error = ""; } }
            if (isNew) { Log.Write($"yeni sürüm var: {tag}"); Found(tag); }
            return true;
        }
        return true;
    }

    static void Install()
    {
        var exe = Environment.ProcessPath; var dir = Path.GetDirectoryName(exe);
        if (Dev) throw new InvalidDataException("Bu bir geliştirme kopyası, kendini güncellemez.");
        // WinRAR'ın içinden açılmış: güncellense bile kapanınca silinir
        if (dir.Contains("\\Rar$", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Uygulama rar'ın içinden açılmış. Önce klasöre çıkar, oradan aç.");
        var probe = Path.Combine(dir, ".guncelleme-denemesi"); File.WriteAllText(probe, ""); File.Delete(probe); // indirmeden önce anla
        lock (gate) { got = 0; status = "iniyor"; error = ""; }
        if (Directory.Exists(Work)) Directory.Delete(Work, true); Directory.CreateDirectory(Work);
        var zip = Path.Combine(Work, "paket.zip"); Download(zip);
        Set("kuruluyor");
        // Paketten sadece bilinen dosyalar, klasör yolu dikkate alınmadan çıkarılır
        var fresh = new Dictionary<string, string>();
        using (var z = ZipFile.OpenRead(zip)) foreach (var e in z.Entries)
        {
            var name = e.Name; string target = name.Equals("TFT-Yardimci.exe", StringComparison.OrdinalIgnoreCase) ? exe : Extras.FirstOrDefault(x => x.Equals(name, StringComparison.OrdinalIgnoreCase)) is { } x ? Path.Combine(dir, x) : null;
            if (target == null || fresh.ContainsKey(target)) continue;
            var tmp = Path.Combine(Work, Path.GetFileName(target)); e.ExtractToFile(tmp, true); fresh[target] = tmp;
        }
        if (!fresh.ContainsKey(exe)) throw new InvalidDataException("İndirilen pakette uygulama yok.");
        // Maçın ortasında yeniden başlama: bitmesini bekle
        while (InMatch()) { lock (gate) status = "bekliyor"; Thread.Sleep(1000); }
        Set("kuruluyor"); LoadAll();
        Swap(fresh, exe);
    }
    static void Download(string file)
    {
        string u, want; long len; lock (gate) { u = url; want = digest; len = size; }
        using (var res = http.GetAsync(u, HttpCompletionOption.ResponseHeadersRead).WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult())
        {
            res.EnsureSuccessStatusCode();
            using var src = res.Content.ReadAsStreamAsync().GetAwaiter().GetResult(); using var dst = File.Create(file); var buf = new byte[1 << 16];
            while (true)
            {
                // 30 sn hiç veri gelmezse bağlantı kopmuştur
                using var cts = new CancellationTokenSource(30000); int n = src.ReadAsync(buf, cts.Token).AsTask().GetAwaiter().GetResult();
                if (n == 0) break; dst.Write(buf, 0, n); lock (gate) got += n;
                if (got > len) break;
            }
        }
        using var fs = File.OpenRead(file);
        if (fs.Length != len || !Convert.ToHexString(SHA256.HashData(fs)).Equals(want, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("İnen dosya eksik ya da bozuk, kurulmadı. Tekrar dene.");
    }
    // Tek dosyalık exe, kütüphanelerini gerektikçe kendi dosyasından okur. Dosyanın adı değişince okuyamaz
    // (yeni sürümü başlatmak bile başarısız oluyordu): değiştirmeden önce hepsini belleğe al
    static void LoadAll()
    {
        var seen = new HashSet<string>(); var todo = new Queue<System.Reflection.Assembly>(AppDomain.CurrentDomain.GetAssemblies());
        while (todo.TryDequeue(out var a))
            foreach (var n in a.GetReferencedAssemblies()) if (seen.Add(n.Name)) try { todo.Enqueue(System.Reflection.Assembly.Load(n)); } catch { }
    }
    // Çalışan exe silinemez ama adı değiştirilebilir: eskiyi .eski yap, yenisini yerine koy, yeniyi başlat.
    // Yeni kopya açılınca bu kopyayı kapatır (SingleInstance); kapatmazsa açılamamıştır, geri al.
    static void Swap(Dictionary<string, string> fresh, string exe)
    {
        var done = new List<string>(); Process child = null;
        try
        {
            foreach (var (target, src) in fresh)
            {
                File.Copy(src, target + ".yeni", true); File.Delete(target + ".eski");
                done.Add(target); if (File.Exists(target)) File.Move(target, target + ".eski");
                File.Move(target + ".yeni", target);
            }
            Log.Write($"güncelleniyor: {Log.Version} -> {version}");
            child = Process.Start(new ProcessStartInfo(exe) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe), ArgumentList = { "--guncellendi", Log.Version } });
            child.WaitForExit(60000);
            throw new InvalidDataException("Yeni sürüm açılamadı, eski sürüme geri dönüldü.");
        }
        catch
        {
            try { if (child is { HasExited: false }) { child.Kill(true); child.WaitForExit(5000); } } catch { }
            foreach (var t in done) for (int k = 0; k < 10; k++) try { if (File.Exists(t + ".eski")) File.Move(t + ".eski", t, true); break; } catch { Thread.Sleep(300); }
            foreach (var t in fresh.Keys) try { File.Delete(t + ".yeni"); } catch { }
            throw;
        }
    }
    // Güncellemeden kalanları temizle (eski kopya yeni kapanıyor olabilir: birkaç kez dene)
    static void CleanOld()
    {
        var exe = Environment.ProcessPath; var dir = Path.GetDirectoryName(exe);
        foreach (var t in Extras.Select(x => Path.Combine(dir, x)).Append(exe)) for (int k = 0; k < 10; k++) try { if (File.Exists(t + ".eski")) File.Delete(t + ".eski"); break; } catch { Thread.Sleep(500); }
        try { if (Directory.Exists(Work)) Directory.Delete(Work, true); } catch { }
    }
}
