// Birimleri maç boyunca izler: boş zemini öğrenir, dükkandan alınan birimin resmini adıyla kaydeder (kendi kendine
// öğrenme), sonra board ve yedekteki her birimi resminden tanır. Emin değilse "bilmiyorum" der, tahmin yürütmez.
using System.IO.Compression;

// Öğrenilmiş birim resimleri. Diskte durur; yeni sürümde de kaybolmasın diye exe'nin yanında değil kullanıcı klasöründe
class UnitLibrary
{
    const int MaxPer = 6; const uint Magic = 0x31524254; // "TBR1"
    readonly string path; readonly object gate = new();
    readonly Dictionary<string, List<UnitPic>> by = new();
    readonly Dictionary<UnitPic, int[]> hist = new();
    public UnitLibrary(string file) { path = file; }
    public string Folder => Path.GetDirectoryName(path);
    public int Known { get { lock (gate) return by.Count; } }
    public string[] Ids { get { lock (gate) return by.Keys.ToArray(); } }
    public void Load(Stream s)
    {
        using var r = new BinaryReader(new GZipStream(s, CompressionMode.Decompress));
        if (r.ReadUInt32() != Magic) throw new InvalidDataException("birim dosyası tanınmadı");
        int n = r.ReadInt32(); const int N = UnitPic.N * UnitPic.N;
        for (int i = 0; i < n; i++)
        {
            var p = new UnitPic { Id = r.ReadString(), C = r.ReadBytes(N * 3) };
            for (int k = 0; k < N; k++) { byte b = r.ReadByte(); p.V[k] = (b & 1) != 0; p.F[k] = (b & 2) != 0; if (p.F[k]) p.Count++; }
            lock (gate) Put(p);
        }
    }
    public void LoadFile() { try { if (File.Exists(path)) using (var f = File.OpenRead(path)) Load(f); } catch (Exception e) { Log.Write("öğrenilen birimler okunamadı: " + e.Message); } }
    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)); var tmp = path + ".yeni";
            lock (gate)
            {
                using (var w = new BinaryWriter(new GZipStream(File.Create(tmp), CompressionLevel.Fastest)))
                {
                    w.Write(Magic); w.Write(by.Values.Sum(l => l.Count));
                    foreach (var p in by.Values.SelectMany(l => l)) { w.Write(p.Id); w.Write(p.C); for (int k = 0; k < p.V.Length; k++) w.Write((byte)((p.V[k] ? 1 : 0) | (p.F[k] ? 2 : 0))); }
                }
                File.Move(tmp, path, true); // yarım kalan yazma eski dosyayı bozmasın
            }
        }
        catch (Exception e) { Log.Write("öğrenilen birimler yazılamadı: " + e.Message); }
    }
    bool Put(UnitPic p)
    {
        if (!by.TryGetValue(p.Id, out var l)) by[p.Id] = l = new();
        if (l.Count >= MaxPer) return false;
        l.Add(p); hist[p] = Hist(p); return true;
    }
    // Yeni örnek: aynısı varsa ekleme; başka bir şampiyona çok benziyorsa etiket şüpheli, ekleme
    public string Add(UnitPic p)
    {
        lock (gate)
        {
            foreach (var (id, l) in by) if (id != p.Id && l.Any(o => UnitMatch.Score(o, p) < 0.3f)) return "başkasına benziyor: " + id;
            if (by.TryGetValue(p.Id, out var own) && own.Any(o => UnitMatch.Score(o, p) < 0.2f)) return "zaten var";
            return Put(p) ? null : "dolu";
        }
    }
    // Renk özeti (4x4x4 kutu, binde): ayrıntılı karşılaştırmadan önce uzak adayları ele
    public static int[] Hist(UnitPic p)
    {
        var h = new int[64]; int n = 0;
        for (int i = 0; i < p.F.Length; i++) if (p.F[i]) { h[(p.C[i * 3] >> 6) * 16 + (p.C[i * 3 + 1] >> 6) * 4 + (p.C[i * 3 + 2] >> 6)]++; n++; }
        for (int i = 0; i < 64; i++) h[i] = h[i] * 1000 / Math.Max(1, n);
        return h;
    }
    public float ScoreAs(string id, UnitPic q) { lock (gate) return by.TryGetValue(id, out var l) ? l.Min(p => UnitMatch.Score(p, q)) : 1; }
    // Zeminsiz arama: küçük şablonlar her yere benziyor, onlar aday olamaz ama ikinci sayılır (farkı düşürür)
    public (string id, float s, float margin) BestRaw(UnitPic raw)
    {
        List<UnitPic> all; lock (gate) all = by.Values.SelectMany(l => l.Take(3)).ToList();
        string id = null; float s = 1, second = 1; int cells = 0;
        foreach (var g in all.GroupBy(p => p.Id))
        {
            float v = 1; int c = 0; foreach (var p in g) { var x = UnitMatch.ScoreRaw(p, raw); if (x < v) { v = x; c = p.Count; } }
            if (v < s) { second = s; s = v; id = g.Key; cells = c; } else if (v < second) second = v;
        }
        return cells >= 110 ? (id, s, second - s) : (null, 1, 0);
    }
    public float ScoreRawAs(string id, UnitPic raw) { lock (gate) return by.TryGetValue(id, out var l) ? l.Min(p => UnitMatch.ScoreRaw(p, raw)) : 1; }
    // En benzeyen şampiyon ve ikincinin farkı
    public (string id, float s, float margin) Best(UnitPic q)
    {
        List<UnitPic> cand; var h = Hist(q);
        lock (gate) cand = hist.OrderBy(kv => { int d = 0; for (int i = 0; i < 64; i++) d += Math.Abs(kv.Value[i] - h[i]); return d; }).Take(40).Select(kv => kv.Key).ToList();
        string id = null; float s = 1, second = 1;
        foreach (var g in cand.GroupBy(p => p.Id)) { var v = g.Min(p => UnitMatch.Score(p, q)); if (v < s) { second = s; s = v; id = g.Key; } else if (v < second) second = v; }
        return (id, s, second - s);
    }
}

// Setin bütün şampiyonlarının 3B model resimleri (oyundaki kamera açısı ve kostümle), her ölçekte küçültülmüş.
// Oyundan öğrenilmiş örnek olmasa da tanımayı sağlar; ışık ve duruş farklı olduğu için kabul kuralı ayrıdır.
class ModelLibrary
{
    const uint Magic = 0x314C444D; const float Lo = 0.34f, Step = 1.12f; const int Scales = 10, Top = 32;
    record Model(string Id, UnitPic[] P, int[] H);
    readonly List<Model> all = new();
    public int Known => all.Count;
    public IEnumerable<string> Ids => all.Select(m => m.Id);
    // İkinci adaydan belirgin farklı olmalı: ölçümde yanlışların farkı en çok 0,02 idi
    public static bool Sure(float s, float margin) => s < 0.58f && margin > 0.07f;
    public void Add(string id, Bitmap b) { var p = Enumerable.Range(0, Scales).Select(i => FromWeb(b, Lo * MathF.Pow(Step, i))).ToArray(); all.Add(new(id, p, UnitLibrary.Hist(p[Scales / 2]))); }
    public void Save(Stream s)
    {
        using var w = new BinaryWriter(new GZipStream(s, CompressionLevel.SmallestSize)); w.Write(Magic); w.Write(all.Count);
        foreach (var m in all) { w.Write(m.Id); foreach (var p in m.P) { for (int i = 0; i < p.F.Length; i++) w.Write(p.F[i]); for (int i = 0; i < p.F.Length; i++) if (p.F[i]) { w.Write(p.C[i * 3]); w.Write(p.C[i * 3 + 1]); w.Write(p.C[i * 3 + 2]); } } }
    }
    public void Load(Stream s)
    {
        using var r = new BinaryReader(new GZipStream(s, CompressionMode.Decompress)); if (r.ReadUInt32() != Magic) throw new InvalidDataException("model dosyası tanınmadı");
        for (int n = r.ReadInt32(); n > 0; n--)
        {
            var id = r.ReadString(); var ps = new UnitPic[Scales];
            for (int k = 0; k < Scales; k++) { var p = ps[k] = new UnitPic { Id = id }; Array.Fill(p.V, true); for (int i = 0; i < p.F.Length; i++) if (p.F[i] = r.ReadBoolean()) p.Count++; for (int i = 0; i < p.F.Length; i++) if (p.F[i]) { p.C[i * 3] = r.ReadByte(); p.C[i * 3 + 1] = r.ReadByte(); p.C[i * 3 + 2] = r.ReadByte(); } }
            all.Add(new(id, ps, UnitLibrary.Hist(ps[Scales / 2])));
        }
    }
    // Renk özetiyle en olası 32 şampiyona, onların birkaç ölçeğine bak; en iyilerin komşu ölçeklerini de dene
    public (string id, float s, float margin) Best(UnitPic unit)
    {
        var q = Center(unit); var h = UnitLibrary.Hist(q);
        var c = all.OrderBy(m => { int d = 0; for (int i = 0; i < 64; i++) d += Math.Abs(m.H[i] - h[i]); return d; }).Take(Top)
            .Select(m => { var v = new float[Scales]; Array.Fill(v, 9f); for (int i = 1; i < Scales; i += 3) v[i] = At(m, i, q); return (m, v); }).ToList();
        foreach (var (m, v) in c.OrderBy(x => x.v.Min()).Take(8)) for (int step = 0; step < 4; step++)
        {
            int b = Array.IndexOf(v, v.Min()); bool any = false;
            foreach (int j in new[] { b - 1, b + 1 }) if (j >= 0 && j < Scales && v[j] > 8) { v[j] = At(m, j, q); any = true; }
            if (!any) break;
        }
        var o = c.Select(x => (x.m.Id, s: x.v.Min())).OrderBy(x => x.s).ToList();
        return o.Count < 2 ? (null, 1, 0) : (o[0].Id, o[0].s, o[1].s - o[0].s);
    }
    public float ScoreAs(string id, UnitPic unit) { var m = all.Find(x => x.Id == id); if (m == null) return 1; var q = Center(unit); return Enumerable.Range(0, Scales).Min(i => At(m, i, q)); }
    static float At(Model m, int i, UnitPic q) => m.P[i].Count < 40 ? 1 : UnitMatch.Score(m.P[i], q);
    // Yeşil zeminli model resmini oyundaki ölçüye küçült (ölçek: resim pikseli başına oyun pikseli), ağırlık merkezi ortada
    public static UnitPic FromWeb(Bitmap b, float scale)
    {
        int w = b.Width, h = b.Height; var fg = new bool[w * h]; var px = new Color[w * h]; double sx = 0, sy = 0; int n = 0;
        for (int y = 3; y < h - 3; y++) for (int x = 3; x < w - 3; x++)
        {
            var c = b.GetPixel(x, y); px[y * w + x] = c;
            if (c.R < 45 && Math.Abs(c.G - 172) < 32 && Math.Abs(c.B - 64) < 30) continue;
            fg[y * w + x] = true; sx += x; sy += y; n++;
        }
        var p = new UnitPic(); if (n == 0) return p; sx /= n; sy /= n; float st = UnitPic.Step / scale;
        for (int cy = 0; cy < UnitPic.N; cy++) for (int cx = 0; cx < UnitPic.N; cx++)
        {
            int x0 = (int)(sx + (cx - 22) * st), y0 = (int)(sy + (cy - 22) * st), x1 = (int)(sx + (cx - 21) * st), y1 = (int)(sy + (cy - 21) * st), r = 0, g = 0, bb = 0, k = 0, t = 0;
            for (int y = y0; y < Math.Max(y1, y0 + 1); y++) for (int x = x0; x < Math.Max(x1, x0 + 1); x++) { t++; if (x < 0 || y < 0 || x >= w || y >= h || !fg[y * w + x]) continue; var c = px[y * w + x]; r += c.R; g += c.G; bb += c.B; k++; }
            int i = cy * UnitPic.N + cx; p.V[i] = true; if (k * 2 < t || k == 0) continue;
            p.F[i] = true; p.Count++; p.C[i * 3] = (byte)(r / k); p.C[i * 3 + 1] = (byte)(g / k); p.C[i * 3 + 2] = (byte)(bb / k);
        }
        return p;
    }
    // Birim resmini ağırlık merkezi ortaya gelecek şekilde kaydır
    public static UnitPic Center(UnitPic q)
    {
        const int N = UnitPic.N; int sx = 0, sy = 0, n = 0; for (int i = 0; i < N * N; i++) if (q.F[i]) { sx += i % N; sy += i / N; n++; }
        return Shift(q, sx / Math.Max(1, n) - 22, sy / Math.Max(1, n) - 22);
    }
    static UnitPic Shift(UnitPic q, int dx, int dy)
    {
        const int N = UnitPic.N; var p = new UnitPic { Id = q.Id, Count = q.Count };
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { int xx = x + dx, yy = y + dy, i = y * N + x; if (xx < 0 || yy < 0 || xx >= N || yy >= N) { p.V[i] = true; continue; } int j = yy * N + xx; p.V[i] = q.V[j]; p.F[i] = q.F[j]; for (int k = 0; k < 3; k++) p.C[i * 3 + k] = q.C[j * 3 + k]; }
        return p;
    }
}

class UnitTracker
{
    public const float Accept = 0.47f, Margin = 0.09f;
    readonly UnitLibrary lib; readonly ModelLibrary models;
    public UnitTracker(UnitLibrary l, ModelLibrary m) { lib = l; models = m; }
    // Kim bu? Önce oyundan öğrenilmiş örnekler, sonra 3B modeller. İkisi emin olup farklı şey söylüyorsa: bilmiyorum
    (string id, bool learn) Identify(UnitPic q, bool raw)
    {
        if (raw) { var (ri, rs, rm) = lib.BestRaw(q); return rs < 0.33f && rm >= Margin ? (ri, false) : (null, false); }
        var (a, sa, ma) = lib.Best(q); bool okA = a != null && sa < Accept && ma >= Margin;
        if (okA && sa < 0.25f) return (a, false); // birebir aynı görüntü
        var (b, sb, mb) = models.Best(q); bool okB = b != null && ModelLibrary.Sure(sb, mb);
        if (okA && okB && a != b) return (null, false);
        // Çok eminken bu görüntüyü örnek olarak da sakla: farklı duruş ve ışıkta tanıma giderek sağlamlaşır
        if (okB) return (b, sb < 0.50f && mb > 0.12f);
        return okA ? (a, sa is < 0.40f and > 0.24f && ma > 0.18f) : (null, false);
    }
    public class Seen { public UnitBar Bar; public string Id; public string Cand; public int Votes, Misses; public long Checked; }
    // Son hazırlık anında görülen kendi birimlerim (dövüşte ve rakip tahtasında güncellenmez)
    public List<Seen> Units = new();
    public bool Changed; public Action<string> Info = _ => { };

    // Deneme için: bu birim neden tanındı/tanınmadı
    public string Explain(Frame f, UnitBar b) { var q = Cut(f, b); if (q == null) return $"{b.X},{b.Y}: zemini bilinmiyor"; var r = models.Best(q); return $"{b.X},{b.Y}: {q.Count} hücre, model {r.id} {r.s:F3} fark {r.margin:F3}"; }

    // --- boş zemin: 24 px'lik kareler; üstünde birim olmayan ve iki okumada aynı kalan kare zemindir ---
    // Zemini diske yaz/oku: uygulama maç ortasında yeniden açılınca da birimler zeminden ayrılabilsin
    string groundFile; long groundSaved; int groundCount; bool groundTrusted = true;
    public void LoadGround(string file)
    {
        groundFile = file;
        try
        {
            if (!File.Exists(file)) return;
            using var r = new BinaryReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress)); if (r.ReadInt32() != 0x31474254) return;
            for (int i = 0; i < known.Length; i++) known[i] = r.ReadBoolean();
            for (int i = 0; i < known.Length; i++) if (known[i]) for (int y = 0; y < T; y++) r.BaseStream.ReadExactly(bg.P, ((Y0 + i / TX * T + y) * Frame.W + X0 + i % TX * T) * 4, T * 4);
            groundCount = known.Count(k => k); groundTrusted = false;
        }
        catch (Exception e) { Array.Clear(known); Log.Write("zemin okunamadı: " + e.Message); }
    }
    void SaveGround(long now)
    {
        int n = known.Count(k => k); if (groundFile == null || now - groundSaved < 60000 || n <= groundCount) return;
        groundSaved = now; groundCount = n;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(groundFile));
            using (var w = new BinaryWriter(new GZipStream(File.Create(groundFile + ".yeni"), CompressionLevel.Fastest)))
            {
                w.Write(0x31474254); foreach (var k in known) w.Write(k);
                for (int i = 0; i < known.Length; i++) if (known[i]) for (int y = 0; y < T; y++) w.Write(bg.P, ((Y0 + i / TX * T + y) * Frame.W + X0 + i % TX * T) * 4, T * 4);
            }
            File.Move(groundFile + ".yeni", groundFile, true);
        }
        catch (Exception e) { Log.Write("zemin yazılamadı: " + e.Message); }
    }
    const int T = 24, X0 = 336, Y0 = 168, TX = 54, TY = 32;
    readonly Frame bg = new(); readonly bool[] known = new bool[TX * TY]; readonly int[] prevSum = new int[TX * TY]; long foreignSince;
    static int TileSum(Frame f, int tx, int ty, Frame other)
    {
        int s = 0; for (int y = 2; y < T; y += 4) for (int x = 2; x < T; x += 4) { var c = f.At(X0 + tx * T + x, Y0 + ty * T + y); if (other == null) s += c.r + c.g * 3 + c.b * 7; else { var o = other.At(X0 + tx * T + x, Y0 + ty * T + y); s += Math.Abs(c.r - o.r) + Math.Abs(c.g - o.g) + Math.Abs(c.b - o.b); } }
        return s;
    }
    static bool Covered(List<UnitBar> bars, int tx, int ty)
    {
        int x = X0 + tx * T, y = Y0 + ty * T;
        foreach (var b in bars) if (x + T > b.X - 26 && x < b.X + 90 && y + T > b.Y - 16 && y < b.Y + 130) return true; // yedekte yuvalar 122 px arayla
        return false;
    }
    // Başka bir arenaya mı bakıyoruz (rakip tahtası, dövüş için ışınlanma)? Bilinen zeminin çoğu değiştiyse evet
    bool Foreign(Frame f, List<UnitBar> bars)
    {
        int n = 0, diff = 0;
        for (int ty = 0; ty < TY; ty++) for (int tx = 0; tx < TX; tx++) { if (!known[ty * TX + tx] || Covered(bars, tx, ty)) continue; n++; if (TileSum(f, tx, ty, bg) > 36 * 60) diff++; }
        return n > 60 && diff * 2 > n;
    }
    void LearnGround(Frame f, List<UnitBar> bars)
    {
        for (int ty = 0; ty < TY; ty++) for (int tx = 0; tx < TX; tx++)
        {
            int i = ty * TX + tx, s = TileSum(f, tx, ty, null); bool still = Math.Abs(s - prevSum[i]) < 36 * 22; prevSum[i] = s;
            if (!still || Covered(bars, tx, ty)) continue;
            for (int y = 0; y < T; y++) Buffer.BlockCopy(f.P, ((Y0 + ty * T + y) * Frame.W + X0 + tx * T) * 4, bg.P, ((Y0 + ty * T + y) * Frame.W + X0 + tx * T) * 4, T * 4);
            known[i] = true;
        }
    }
    // Birimin zeminden ayrılmış resmi; zemininin çoğu bilinmiyorsa null
    UnitPic Cut(Frame f, UnitBar b)
    {
        var p = UnitPic.Of(f, b.X, b.Y); var e = UnitPic.Of(bg, b.X, b.Y, false); int bad = 0;
        for (int cy = 0; cy < UnitPic.N; cy++) for (int cx = 0; cx < UnitPic.N; cx++)
        {
            int tx = (b.X + UnitPic.OffX + cx * 3 - X0) / T, ty = (b.Y + UnitPic.OffY + cy * 3 - Y0) / T;
            if (tx >= 0 && ty >= 0 && tx < TX && ty < TY && known[ty * TX + tx]) continue;
            // Zemini bilinmeyen hücre: görünmüyor say
            p.V[cy * UnitPic.N + cx] = false; bad++;
        }
        if (bad * 5 > UnitPic.N * UnitPic.N * 2) return null;
        // Komşu birimlerin önüne taşan can barları ve gövdeleri karışmasın
        foreach (var o in frameBars) if (o != b && Math.Abs(o.X - b.X) < 150 && Math.Abs(o.Y - b.Y) < 170) p.Hide(o.X - b.X - 18, o.Y - b.Y - 5, 88, 18);
        return p.Subtract(e) >= 60 ? p : null;
    }
    // Zemini hiç boş görülmemiş birim (uygulama maç ortasında açıldı): ham resim
    UnitPic Raw(Frame f, UnitBar b)
    {
        var p = UnitPic.Of(f, b.X, b.Y);
        foreach (var o in frameBars) if (o != b && Math.Abs(o.X - b.X) < 150 && Math.Abs(o.Y - b.Y) < 170) p.Hide(o.X - b.X - 18, o.Y - b.Y - 5, 88, 18);
        return p;
    }
    List<UnitBar> frameBars = new();

    // --- alımdan öğrenme ---
    record Obs(long T, List<UnitBar> Mine);
    readonly List<Obs> past = new();
    record Buy(long Ev, long At); readonly List<Buy> buys = new();
    readonly Dictionary<long, UnitPic> samples = new(); readonly Dictionary<long, string> names = new(); readonly object gate = new();
    // Dükkandan bir kart alındı (ad henüz doğrulanmadı): yedekte beliren yeni birimin resmini sakla
    public void Bought(long ev, long at) { lock (gate) buys.Add(new(ev, at)); }
    // Sayfa alımı altınla doğruladı ve şampiyonu eşleştirdi: resim artık adlı bir örnek
    public void Confirm(long ev, string id) { lock (gate) { names[ev] = id; if (names.Count > 60) names.Remove(names.Keys.Min()); } Commit(); }
    void Commit()
    {
        var ready = new List<UnitPic>();
        lock (gate) foreach (var ev in samples.Keys.Where(names.ContainsKey).ToList()) { samples[ev].Id = names[ev]; ready.Add(samples[ev]); samples.Remove(ev); names.Remove(ev); }
        bool any = false;
        foreach (var p in ready) { var why = lib.Add(p); if (why == null) any = true; Info($"öğrenme {p.Id}: {why ?? "eklendi"} ({p.Count} hücre, toplam {lib.Known} şampiyon)"); }
        if (any) { lib.Save(); foreach (var u in Units) if (u.Id == null) u.Checked = 0; Changed = true; }
    }
    static bool Same(UnitBar a, UnitBar b) => Math.Abs(a.X - b.X) <= 8 && Math.Abs(a.Y - b.Y) <= 8;
    void LearnBuys(Frame f, List<UnitBar> mine, long now)
    {
        List<Buy> due; lock (gate) { buys.RemoveAll(b => now - b.At > 4000); due = buys.ToList(); if (samples.Count > 40) samples.Remove(samples.Keys.Min()); }
        if (due.Count != 1) return; // aynı anda iki alım: hangisi hangisi bilinmez
        var b = due[0]; var before = past.LastOrDefault(o => o.T < b.At - 50); var last = past.LastOrDefault();
        if (before == null || now - before.T > 8000 || last == null || last.T <= b.At) return;
        // Birim sayısı tam bir arttı ve yeni gelen yedekte: taşınan ya da birleşen (2★) birimle karışmasın
        if (mine.Count != before.Mine.Count + 1) return;
        var fresh = mine.Where(m => m.Bench && !before.Mine.Any(o => Same(o, m))).ToList();
        if (fresh.Count != 1 || fresh[0].Star != 1 || !last.Mine.Any(o => Same(o, fresh[0]))) return; // iki okumada aynı yerde
        var p = Cut(f, fresh[0]); if (p == null) return;
        lock (gate) { buys.Remove(b); samples[b.Ev] = p; }
        Commit();
    }

    long firstStep;
    public void Reset() { Array.Clear(known); groundCount = 0; groundTrusted = true; past.Clear(); Units = new(); foreignSince = 0; lock (gate) { buys.Clear(); samples.Clear(); names.Clear(); } Changed = true; }

    // Bir kareyi işle (yarım saniyede bir). Dönen: hazırlık anı mı (birimler güncellendi mi)
    public bool Step(Frame f, long now)
    {
        var bars = frameBars = UnitFinder.Find(f); var mine = bars.Where(b => b.Mine).ToList();
        // Yedekteki birimlerin barı sadece hazırlıkta görünür; canı eksik birim varsa dövüş sürüyor
        if (!mine.Any(b => b.Bench) || mine.Any(b => b.Hp < 0.97f)) return false;
        if (Foreign(f, bars)) { if (foreignSince == 0) foreignSince = now; if (now - foreignSince > (groundTrusted ? 60000 : 8000)) Reset(); return false; } // diskteki zemin başka bir arenaya aitse çabuk vazgeç
        foreignSince = 0; if (!groundTrusted && now - (firstStep == 0 ? firstStep = now : firstStep) > 8000) groundTrusted = true;
        LearnGround(f, bars); SaveGround(now); LearnBuys(f, mine, now);
        past.Add(new(now, mine)); if (past.Count > 20) past.RemoveAt(0);

        var next = new List<Seen>();
        foreach (var b in mine) { var o = Units.FirstOrDefault(u => Same(u.Bar, b) && u.Bar.Star == b.Star && !next.Contains(u)); if (o != null) { o.Bar = b; next.Add(o); } else { next.Add(new Seen { Bar = b }); Changed = true; } }
        if (next.Count != Units.Count) Changed = true;
        Units = next;
        int full = 0;
        foreach (var u in next.OrderBy(u => u.Checked))
        {
            if (now - u.Checked < (u.Id != null ? 2500 : u.Votes > 0 ? 300 : 2000)) continue;
            if (full >= 2) break; // işlemciyi yormasın: bir turda en çok iki arama
            var q = Cut(f, u.Bar); bool raw = q == null; if (raw) q = Raw(f, u.Bar);
            u.Checked = now;
            // Hâlâ o mu (iki birim yer değiştirmiş olabilir)? Örneğine çok benziyorsa aramaya gerek yok
            if (u.Id != null && (raw ? lib.ScoreRawAs(u.Id, q) < 0.33f : lib.ScoreAs(u.Id, q) < 0.38f)) { u.Misses = 0; continue; }
            full++;
            var (id, learn) = Identify(q, raw);
            if (u.Id != null)
            {
                if (id == u.Id || id == null && !raw && (lib.ScoreAs(u.Id, q) < Accept || models.ScoreAs(u.Id, q) < 0.60f)) { u.Misses = 0; continue; }
                if (++u.Misses < 2) continue; // üst üste iki kez tutmadı: baştan tanı
                u.Id = null; u.Votes = 0; u.Misses = 0; Changed = true;
            }
            if (id == null) { u.Votes = 0; continue; }
            u.Votes = u.Cand == id ? u.Votes + 1 : 1; u.Cand = id;
            if (u.Votes < (raw ? 3 : 2)) continue;
            u.Id = id; Changed = true;
            if (learn) { q.Id = id; if (lib.Add(q) == null) lib.Save(); }
        }
        return true;
    }
}
