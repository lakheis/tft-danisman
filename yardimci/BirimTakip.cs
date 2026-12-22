// Birimleri maç boyunca izler: boş zemini öğrenir, dükkandan alınan birimin resmini adıyla kaydeder (kendi kendine
// öğrenme), sonra board ve yedekteki her birimi resminden tanır. Emin değilse "bilmiyorum" der, tahmin yürütmez.
using System.IO.Compression;

// Öğrenilmiş birim resimleri. Diskte durur; yeni sürümde de kaybolmasın diye exe'nin yanında değil kullanıcı klasöründe
class UnitLibrary
{
    const int MaxPer = 6; const uint Magic = 0x32524254, Old = 0x31524254; // "TBR2": her örneği denetlenmiş; "TBR1": eski, denetlenmeli
    readonly string path; readonly object gate = new();
    readonly Dictionary<string, List<UnitPic>> by = new();
    readonly Dictionary<UnitPic, int[]> hist = new();
    public UnitLibrary(string file) { path = file; }
    public string Folder => Path.GetDirectoryName(path);
    public int Known { get { lock (gate) return by.Count; } }
    public string[] Ids { get { lock (gate) return by.Keys.ToArray(); } }
    // check: eski biçimdeki dosyanın her örneği bununla denetlenir (yanlış adla öğrenilmiş resimler atılır)
    public void Load(Stream s, Func<UnitPic, bool> check = null)
    {
        using var r = new BinaryReader(new GZipStream(s, CompressionMode.Decompress));
        uint mg = r.ReadUInt32(); if (mg != Magic && mg != Old) throw new InvalidDataException("birim dosyası tanınmadı"); if (mg == Magic) check = null;
        int n = r.ReadInt32(); var gone = new List<string>(); const int N = UnitPic.N * UnitPic.N;
        for (int i = 0; i < n; i++)
        {
            var p = new UnitPic { Id = r.ReadString(), C = r.ReadBytes(N * 3) };
            for (int k = 0; k < N; k++) { byte b = r.ReadByte(); p.V[k] = (b & 1) != 0; p.F[k] = (b & 2) != 0; if (p.F[k]) p.Count++; }
            if (check != null && !check(p)) { gone.Add(p.Id); continue; }
            lock (gate) Put(p);
        }
        if (gone.Count > 0) Log.Write($"yanlış öğrenilmiş {gone.Count} resim atıldı: " + string.Join(", ", gone.Distinct()));
    }
    public void LoadFile(Func<UnitPic, bool> check = null) { try { if (File.Exists(path)) { using (var f = File.OpenRead(path)) Load(f, check); if (check != null) Save(); } } catch (Exception e) { Log.Write("öğrenilen birimler okunamadı: " + e.Message); } }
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
    public UnitPic[] Pics() { lock (gate) return by.Values.SelectMany(l => l).ToArray(); }
    // Her şampiyonun bu resme uzaklığı (öğrenilmiş örneklerden)
    public Dictionary<string, float> All(UnitPic q) { Dictionary<string, UnitPic[]> c; lock (gate) c = by.ToDictionary(k => k.Key, k => k.Value.ToArray()); return c.ToDictionary(k => k.Key, k => k.Value.Min(p => UnitMatch.Score(p, q))); }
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
    const uint Magic = 0x314C444D; const float Lo = 0.34f, Step = 1.12f; const int Scales = 10, Top = 32, HeadRow = 3;
    record Model(string Id, UnitPic[] P, int[] H)
    {
        // Her ölçekte modelin en üst satırı (başı)
        public readonly int[] T = P.Select(p => { for (int y = 0; y < UnitPic.N; y++) { int n = 0; for (int x = 14; x < 31; x++) if (p.F[y * UnitPic.N + x]) n++; if (n >= 2) return y; } return 0; }).ToArray();
    }
    volatile List<Model> all = new(); // yüklenirken başka iş parçacığı okuyabilir: liste hazır olunca tek seferde değişir
    // Bazı şampiyonların birden çok görünüşü var (Seraphine yıldız oldukça, Lulu 2 yıldızda): aynı ad, birden çok resim
    public int Known => all.Select(m => m.Id).Distinct().Count();
    public IEnumerable<UnitPic> Pics => all.Select(m => m.P[6]); // deneme sayfası için
    public IEnumerable<string> Ids => all.Select(m => m.Id).Distinct();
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
        var list = new List<Model>();
        for (int n = r.ReadInt32(); n > 0; n--)
        {
            var id = r.ReadString(); var ps = new UnitPic[Scales];
            for (int k = 0; k < Scales; k++) { var p = ps[k] = new UnitPic { Id = id }; Array.Fill(p.V, true); for (int i = 0; i < p.F.Length; i++) if (p.F[i] = r.ReadBoolean()) p.Count++; for (int i = 0; i < p.F.Length; i++) if (p.F[i]) { p.C[i * 3] = r.ReadByte(); p.C[i * 3 + 1] = r.ReadByte(); p.C[i * 3 + 2] = r.ReadByte(); } }
            list.Add(new(id, ps, UnitLibrary.Hist(ps[Scales / 2])));
        }
        all = list;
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
        var o = c.GroupBy(x => x.m.Id).Select(g => (Id: g.Key, s: g.Min(x => x.v.Min()))).OrderBy(x => x.s).ToList();
        return o.Count < 2 ? (null, 1, 0) : (o[0].Id, o[0].s, o[1].s - o[0].s);
    }
    // Her şampiyonun bu resme uzaklığı (3B modellerden): önce üç ölçek, sonra en iyi 40'ın komşu ölçekleri
    public Dictionary<string, float> All(UnitPic unit)
    {
        var q = Center(unit); var c = new (Model m, float[] v)[all.Count]; var byBar = new System.Collections.Concurrent.ConcurrentDictionary<int, UnitPic>();
        // İki hizalama: ağırlık merkezi, bir de can barı (baş hep barın hemen altında; gövdenin yarısı seçilemeyince merkez kayıyor)
        float At2(Model m, int i)
        {
            return Math.Min(At(m, i, q), At(m, i, byBar.GetOrAdd(HeadRow - m.T[i], d => Shift(unit, 0, d))));
        }
        Parallel.For(0, all.Count, new ParallelOptions { MaxDegreeOfParallelism = 3 }, i => { var v = new float[Scales]; Array.Fill(v, 9f); for (int k = 1; k < Scales; k += 3) v[k] = At2(all[i], k); c[i] = (all[i], v); });
        Parallel.ForEach(c.OrderBy(x => x.v.Min()).Take(40), new ParallelOptions { MaxDegreeOfParallelism = 3 }, x =>
        {
            for (int step = 0; step < 4; step++)
            {
                int b = Array.IndexOf(x.v, x.v.Min()); bool any = false;
                foreach (int j in new[] { b - 1, b + 1 }) if (j >= 0 && j < Scales && x.v[j] > 8) { x.v[j] = At2(x.m, j); any = true; }
                if (!any) break;
            }
        });
        return c.GroupBy(x => x.m.Id).ToDictionary(g => g.Key, g => g.Min(x => x.v.Min()));
    }
    public float ScoreAs(string id, UnitPic unit) { var q = Center(unit); return all.Where(x => x.Id == id).SelectMany(m => Enumerable.Range(0, Scales).Select(i => Math.Min(At(m, i, q), At(m, i, Shift(unit, 0, HeadRow - m.T[i]))))).DefaultIfEmpty(1).Min(); }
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
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++) { int xx = x + dx, yy = y + dy, i = y * N + x; if (xx < 0 || yy < 0 || xx >= N || yy >= N) { p.V[i] = true; continue; } int j = yy * N + xx; p.V[i] = q.V[j]; p.F[i] = q.F[j]; p.M[i] = q.M[j]; for (int k = 0; k < 3; k++) p.C[i * 3 + k] = q.C[j * 3 + k]; }
        return p;
    }
}

class UnitTracker
{
    public const float Accept = 0.47f, Margin = 0.09f;
    readonly UnitLibrary lib; readonly ModelLibrary models;
    public UnitTracker(UnitLibrary l, ModelLibrary m) { lib = l; models = m; }
    // Kim bu? Her şampiyonun uzaklığı: 3B model ile oyundan öğrenilmiş örneklerin iyisi. Yakın adaylar da saklanır:
    // sayfa onları trait paneli, seviye ve alımlarla birlikte çözer (resim tek başına emin olmasa da)
    public const float LibBias = 0.04f, AcceptS = 0.60f, AcceptMargin = 0.05f;
    // Benzerlik zayıfsa (ışık huzmesi, efekt, yarım görünen birim) ikinci adaydan daha açık ayrılmalı: ölçümdeki yanlışların hepsi 0,53-0,58 / 0,05-0,06 idi
    public static bool Clear(float s, float margin) => s < AcceptS && margin >= (s > 0.50f ? 0.08f : AcceptMargin);
    public List<(string id, float s)> Rank(UnitPic q)
    {
        var c = models.All(q); foreach (var (id, v) in lib.All(q)) c[id] = Math.Min(c.GetValueOrDefault(id, 1f), v + LibBias);
        return c.Select(x => (x.Key, x.Value)).OrderBy(x => x.Value).ToList();
    }
    // Öğrenilecek resim gerçekten o şampiyon mu? Yanlış adla ya da zeminiyle birlikte öğrenilen tek bir resim bütün
    // birimleri o şampiyon sandırıyordu (Jax üç kez "Shyvana" diye kaydolmuştu)
    public static bool Genuine(ModelLibrary models, UnitPic p, string id)
    {
        if (p.Count is < 60 or > 850) return false;
        var c = models.All(p); if (!c.TryGetValue(id, out var own)) return false;
        return own < 0.66f && c.Values.Count(v => v < own) <= 2;
    }
    static long nextUid = 1; public class Seen { public int Tries; public (int, int) At; public readonly long Uid = Interlocked.Increment(ref nextUid); public UnitBar Bar; public string Id; public string Cand; public int Votes, Misses; public long Checked; public List<(string id, float s)> Top = new(); public UnitPic Pic; public bool Named, Hidden, Empty; public long LostAt, HiddenAt; }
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
            using var r = new BinaryReader(new GZipStream(File.OpenRead(file), CompressionMode.Decompress)); if (r.ReadInt32() != 0x32474254) return; // eski biçim: içine açıklama kutuları karışmış olabilir, baştan öğren
            for (int i = 0; i < known.Length; i++) known[i] = r.ReadBoolean();
            for (int i = 0; i < known.Length; i++) if (known[i]) for (int y = 0; y < T; y++) r.BaseStream.ReadExactly(bg.P, ((Y0 + i / TX * T + y) * Frame.W + X0 + i % TX * T) * 4, T * 4);
            for (int i = 0; i < known.Length; i++) if (known[i]) vers[i].Add(new Ver { Px = TileOf(bg, i % TX, i / TX), W = 4 });
            groundCount = known.Count(k => k); groundTrusted = false;
        }
        catch (Exception e) { Array.Clear(known); foreach (var l in vers) l.Clear(); Log.Write("zemin okunamadı: " + e.Message); }
    }
    void SaveGround(long now)
    {
        // Sadece uzun süre görülmüş (kesin) kareler yazılır
        if (groundFile == null || now - groundSaved < 60000) return; var sure = vers.Select(l => l.Count > 0 && l.Max(o => o.W) >= 8).ToArray();
        int n = sure.Count(k => k); if (n < 200 || n <= groundCount && now - groundSaved < 300000) return;
        groundSaved = now; groundCount = n;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(groundFile));
            using (var w = new BinaryWriter(new GZipStream(File.Create(groundFile + ".yeni"), CompressionLevel.Fastest)))
            {
                w.Write(0x32474254); foreach (var k in sure) w.Write(k);
                for (int i = 0; i < known.Length; i++) if (sure[i]) for (int y = 0; y < T; y++) w.Write(bg.P, ((Y0 + i / TX * T + y) * Frame.W + X0 + i % TX * T) * 4, T * 4);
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
    // Her kare için görülen en fazla 3 farklı görüntü ve kaç kez görüldükleri: zemin EN ÇOK görülendir. Önceden son sabit
    // görüntü zemin sayılıyordu; üstünde duran açıklama kutusu ya da oyuncunun karakteri de zemine karışıyor, o yerdeki
    // birimler zeminden ayrılamadığı için tanınmıyor (ya da başka şampiyon sanılıyor) idi.
    class Ver { public byte[] Px; public float W; }
    readonly List<Ver>[] vers = Enumerable.Range(0, TX * TY).Select(_ => new List<Ver>(3)).ToArray();
    static byte[] TileOf(Frame f, int tx, int ty) { var p = new byte[T * T * 4]; for (int y = 0; y < T; y++) Buffer.BlockCopy(f.P, ((Y0 + ty * T + y) * Frame.W + X0 + tx * T) * 4, p, y * T * 4, T * 4); return p; }
    void PutGround(int tx, int ty, byte[] p) { for (int y = 0; y < T; y++) Buffer.BlockCopy(p, y * T * 4, bg.P, ((Y0 + ty * T + y) * Frame.W + X0 + tx * T) * 4, T * 4); }
    // Oyunun açıklama kutuları neredeyse siyah: böyle kareler çok daha uzun süre görülmeden zemin sayılmaz
    static bool Boxy(byte[] p) { int d = 0, n = 0; for (int y = 2; y < T; y += 4) for (int x = 2; x < T; x += 4) { int i = (y * T + x) * 4; n++; if (Math.Max(p[i], Math.Max(p[i + 1], p[i + 2])) < 52) d++; } return d * 10 > n * 4; }
    static int TileDiff(byte[] a, byte[] b) { int s = 0; for (int y = 2; y < T; y += 4) for (int x = 2; x < T; x += 4) { int i = (y * T + x) * 4; s += Math.Abs(a[i] - b[i]) + Math.Abs(a[i + 1] - b[i + 1]) + Math.Abs(a[i + 2] - b[i + 2]); } return s; }
    // Açıklama kutusu bir birimin tam üstünü örtüyor mu (barı görünmez ama birim duruyor)? Eskiden bütün ekrana bakılıyordu:
    // koyu arenalarda zemin kutu sanılıp hep "örtülü" deniyor, satılan birimler listeden hiç çıkmıyordu
    bool HiddenAt(Frame f, UnitBar b)
    {
        int n = 0, dark = 0, kn = 0, kd = 0; static bool D((int r, int g, int b) c) => Math.Max(c.r, Math.Max(c.g, c.b)) < 52;
        for (int y = Math.Max(0, b.Y - 30); y < Math.Min(1080, b.Y + 70); y += 5) for (int x = Math.Max(0, b.X - 40); x < Math.Min(Frame.W, b.X + 110); x += 5)
        {
            var c = f.At(x, y); n++; if (D((c.r, c.g, c.b))) dark++;
            int tx = (x - X0) / T, ty = (y - Y0) / T; if (x < X0 || y < Y0 || tx >= TX || ty >= TY || !known[ty * TX + tx]) continue; var g = bg.At(x, y); kn++; if (D((g.r, g.g, g.b))) kd++;
        }
        return n > 0 && dark * 100 >= n * (kn * 2 > n ? 50 : 60) && (kn == 0 || kd * 4 < kn);
    }
    public bool Covering => Units.Any(u => u.Hidden);
    void LearnGround(Frame f, List<UnitBar> bars)
    {
        for (int ty = 0; ty < TY; ty++) for (int tx = 0; tx < TX; tx++)
        {
            int i = ty * TX + tx, s = TileSum(f, tx, ty, null); bool still = Math.Abs(s - prevSum[i]) < 36 * 22; prevSum[i] = s;
            if (!still || Covered(bars, tx, ty)) continue;
            var p = TileOf(f, tx, ty); float w = Boxy(p) ? 0.05f : 1; var l = vers[i]; Ver v = null; int near = 36 * 26;
            foreach (var o in l) { int d = TileDiff(o.Px, p); if (d < near) { near = d; v = o; } }
            if (v != null) { v.W = Math.Min(120, v.W + w); v.Px = p; }
            else if (l.Count < 3) l.Add(v = new Ver { Px = p, W = w });
            else { var weak = l.MinBy(o => o.W); weak.W -= w; if (weak.W <= 0) { weak.Px = p; weak.W = w; } }
            var top = l.MaxBy(o => o.W); known[i] = top.W >= 1; if (known[i]) PutGround(tx, ty, top.Px);
        }
    }
    // Hiç yerinden oynamayan birimin altındaki zemin görülmemiştir: soldaki ve sağdaki bilinen karelerin satır ortalamasından
    // tahmin et (yedek yuvaları ve board yatayda hep aynı renk). Tahmin edilen kareden örnek öğrenilmez.
    readonly Frame full = new(); readonly bool[] guessed = new bool[TX * TY]; int fullFor = -1; long fullAt;
    void FillGround(long now)
    {
        int n = known.Count(k => k); if (n == fullFor && now - fullAt < 5000) return; fullFor = n; fullAt = now;
        Buffer.BlockCopy(bg.P, 0, full.P, 0, bg.P.Length); Array.Clear(guessed);
        (int r, int g, int b) Mean(int tx, int ty, int y) { int r = 0, g = 0, b = 0; for (int x = 0; x < T; x += 2) { var c = bg.At(X0 + tx * T + x, Y0 + ty * T + y); r += c.r; g += c.g; b += c.b; } return (r / 12, g / 12, b / 12); }
        for (int ty = 0; ty < TY; ty++) for (int tx = 0; tx < TX; tx++)
        {
            if (known[ty * TX + tx]) continue;
            int l = 0, r = 0; for (int d = 1; d <= 8 && (l == 0 || r == 0); d++) { if (l == 0 && tx - d >= 0 && known[ty * TX + tx - d]) l = d; if (r == 0 && tx + d < TX && known[ty * TX + tx + d]) r = d; }
            if (l == 0 && r == 0) continue;
            guessed[ty * TX + tx] = true;
            for (int y = 0; y < T; y++)
            {
                var A = l > 0 ? Mean(tx - l, ty, y) : Mean(tx + r, ty, y); var B = r > 0 ? Mean(tx + r, ty, y) : A; float w = l > 0 && r > 0 ? l / (float)(l + r) : 0;
                for (int x = 0; x < T; x++) full.Set(X0 + tx * T + x, Y0 + ty * T + y, (int)(A.r + (B.r - A.r) * w), (int)(A.g + (B.g - A.g) * w), (int)(A.b + (B.b - A.b) * w));
            }
        }
    }
    // Birimin zeminden ayrılmış resmi; zemininin çoğu bilinmiyorsa (ve tahmin istenmiyorsa) null
    UnitPic Cut(Frame f, UnitBar b, bool guess = false) => CutRaw(f, b, guess)?.Lit(Light);
    UnitPic CutRaw(Frame f, UnitBar b, bool guess = false)
    {
        var p = UnitPic.Of(f, b.X, b.Y); var e = UnitPic.Of(guess ? full : bg, b.X, b.Y, false); int bad = 0;
        for (int cy = 0; cy < UnitPic.N; cy++) for (int cx = 0; cx < UnitPic.N; cx++)
        {
            int tx = (b.X + UnitPic.OffX + cx * 3 - X0) / T, ty = (b.Y + UnitPic.OffY + cy * 3 - Y0) / T;
            if (tx >= 0 && ty >= 0 && tx < TX && ty < TY && (known[ty * TX + tx] || guess && guessed[ty * TX + tx])) continue;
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
        foreach (var p in ready) { var why = Genuine(models, p, p.Id) ? lib.Add(p) : "resim bu şampiyona benzemiyor"; if (why == null) any = true; Info($"öğrenme {p.Id}: {why ?? "eklendi"} ({p.Count} hücre, toplam {lib.Known} şampiyon)"); }
        if (any) { lib.Save(); foreach (var u in Units) if (u.Id == null) u.Checked = 0; Changed = true; }
    }
    // Dövüşte board birimlerinin barı yerinden oynar, açıklama kutusu da yedeği örter: birim ekrandan kaybolup geri gelir.
    // Kimliği unutulup baştan aranınca her tur başında 10-20 sn "tanınmadı" görünüyordu. Kaybolan birim bir süre hatırlanır;
    // geri gelen birim (aynı yerde ya da az önce taşınmış) resmi hâlâ ona benziyorsa odur. Satılıp yerine başkası gelmişse benzemez.
    readonly List<Seen> gone = new();
    Seen Recall(UnitPic q, UnitBar b, long now)
    {
        if (q == null) return null; Seen best = null; float bs = 9; // zemini bilinmiyor: doğrulanamaz
        foreach (var g in gone.Where(g => g.Bar.Star == b.Star && g.Top.Count > 0 && (Same(g.Bar, b) || now - g.LostAt < 8000)).OrderByDescending(g => Same(g.Bar, b)))
        {
            string id = g.Id ?? g.Top[0].id; float was = g.Top.Find(t => t.id == id).s; if (was == 0) was = g.Top[0].s;
            float s = Math.Min(models.ScoreAs(id, q), lib.ScoreAs(id, q) + LibBias); if (s > Math.Min(0.55f, was + 0.05f)) continue;
            if (Same(g.Bar, b)) return g; if (g.Id != null && s < bs) { bs = s; best = g; }
        }
        return best;
    }
    static bool Near(UnitBar a, UnitBar b) => Math.Abs(a.X - b.X) <= 40 && Math.Abs(a.Y - b.Y) <= 30;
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

    // --- oyunun kendisinden ad: birim tutulunca/sağ tıklanınca açılan bilgi kutusunda adı yazar ---
    long lastPrep = -100000;
    // Basılan yerdeki kendi birimimin numarası (hazırlıkta); yoksa 0
    public long Pressed(float x, float y, long at)
    {
        lock (gate)
        {
            if (Math.Abs(at - lastPrep) > 1500) return 0;
            var u = Units.Select(u => (u, d: Math.Sqrt(Math.Pow(u.Bar.X + 32 - x, 2) + Math.Pow((u.Bar.Y + 62 - y) * 0.8, 2)))).OrderBy(t => t.d).ToList();
            if (u.Count == 0 || u[0].d > 58 || u.Count > 1 && u[1].d - u[0].d < 18) return 0; // iki birimin arasına basılmış
            return u[0].u.Uid;
        }
    }
    // Kutudaki ad şampiyonla eşleşti: birim odur. Resmi gerçekten benziyorsa örnek olarak da saklanır
    public void NamedIs(long uid, string id)
    {
        var u = Units.FirstOrDefault(x => x.Uid == uid); if (u == null || !models.Ids.Contains(id) && !lib.Ids.Contains(id)) return; var p = u.Pic;
        u.Id = id; u.Named = true; u.Misses = 0; u.Votes = 0; Changed = true;
        if (p != null) { var q = new UnitPic { Id = id, C = p.C, V = p.V, F = p.F, Count = p.Count }; if (Genuine(models, q, id)) { var why = lib.Add(q); if (why == null) { lib.Save(); Info($"öğrenme {id}: oyundaki addan eklendi (toplam {lib.Known} şampiyon)"); } } }
    }

    // Deneme: sadece zemini öğren
    public UnitPic CutFor(Frame f, UnitBar b) { frameBars = UnitFinder.Find(f); return Cut(f, b) ?? Cut(f, b, true); }
    public bool NoLearn; public void GroundOnly(Frame f, long now) => LearnGround(f, UnitFinder.Find(f));
    // --- arenanın ışığı ---
    // Bazı arenalar karanlık: aynı şampiyon orada %30 daha koyu görünüyor ve hiçbir örneğe benzemiyor. Doğru parlaklıkta
    // birinci aday ikinciden en açık farkla ayrılır; birkaç birimin ortalamasıyla arenanın ışığı bulunur (yüzde olarak)
    static readonly int[] Lights = { 88, 100, 115, 130, 150 };
    public int Light { get; private set; } = 100;
    readonly double[] litSum = new double[Lights.Length]; readonly HashSet<long> litSeen = new(); UnitPic litPic; int litNext;
    // Bir turda bir birimin en çok iki parlaklığı ölçülür (işlemciyi yormasın); 4 birimden sonra karar verilir, 12 birimde ölçüm biter
    void MeasureLight(Frame f)
    {
        if (litPic == null)
        {
            if (litSeen.Count >= 12) return;
            foreach (var u in Units) if (!u.Hidden && !litSeen.Contains(u.Uid) && CutRaw(f, u.Bar) is { Count: >= 80 and <= 850 } q) { litPic = q; litNext = 0; litSeen.Add(u.Uid); break; }
            if (litPic == null) return;
        }
        for (int k = 0; k < 2 && litNext < Lights.Length; k++, litNext++) { var s = models.All(litPic.Lit(Lights[litNext])).Values.OrderBy(v => v).Take(2).ToArray(); if (s.Length == 2) litSum[litNext] += s[1] - s[0]; }
        if (litNext < Lights.Length) return;
        litPic = null; if (litSeen.Count < 4) return;
        int best = Array.IndexOf(litSum, litSum.Max()), cur = Array.IndexOf(Lights, Light); double n = litSeen.Count;
        if (best == cur || litSum[best] / n < litSum[cur] / n + 0.012) return;
        Info($"arena ışığı: %{Light} -> %{Lights[best]} ({litSeen.Count} birim)"); Light = Lights[best];
        // Eski ışıkla kesilmiş resimler ve onlardan çıkan adaylar geçersiz; adı oyundan okunanlar kalır
        lock (gate) samples.Clear(); gone.Clear();
        foreach (var u in Units) { u.Pic = null; u.Checked = 0; u.Tries = 0; if (u.Named) continue; u.Id = null; u.Cand = null; u.Votes = u.Misses = 0; u.Top = new(); }
        Changed = true;
    }
    long firstStep;
    public void Reset() { Light = 100; Array.Clear(litSum); litSeen.Clear(); litPic = null; Array.Clear(known); foreach (var l in vers) l.Clear(); groundCount = 0; groundTrusted = true; past.Clear(); Units = new(); gone.Clear(); foreignSince = 0; lock (gate) { buys.Clear(); samples.Clear(); names.Clear(); } Changed = true; }

    // Bir kareyi işle (yarım saniyede bir). Dönen: hazırlık anı mı (birimler güncellendi mi)
    public bool Step(Frame f, long now)
    {
        var bars = frameBars = UnitFinder.Find(f); var mine = bars.Where(b => b.Mine).ToList();
        // Yedekteki birimlerin barı sadece hazırlıkta görünür; canı eksik birim varsa dövüş sürüyor
        if (!mine.Any(b => b.Bench) || mine.Any(b => b.Hp < 0.97f)) return false;
        if (Foreign(f, bars)) { if (foreignSince == 0) foreignSince = now; if (now - foreignSince > (groundTrusted ? 60000 : 8000)) Reset(); return false; } // diskteki zemin başka bir arenaya aitse çabuk vazgeç
        foreignSince = 0; if (!groundTrusted && now - (firstStep == 0 ? firstStep = now : firstStep) > 8000) groundTrusted = true;
        LearnGround(f, bars); FillGround(now); SaveGround(now); LearnBuys(f, mine, now);
        past.Add(new(now, mine)); if (past.Count > 20) past.RemoveAt(0);

        // Tek bir birim yer değiştirdiyse aynı birimdir; aynı yerde yıldızı artan da öyle: kimliği baştan aranmasın
        // Üstünü açıklama kutusu örten birim duruyordur (en çok 20 sn). Az önce kaybolmuş ama yeri boş görülmemiş olan da öyle
        foreach (var g in gone.Where(g => !g.Empty).ToList()) if (mine.Any(b => Near(g.Bar, b))) continue; else if (HiddenAt(f, g.Bar)) { gone.Remove(g); g.HiddenAt = 0; Units.Add(g); } else g.Empty = true;
        foreach (var u in Units)
        {
            bool h = !mine.Any(b => Near(u.Bar, b)) && HiddenAt(f, u.Bar); if (!h) u.HiddenAt = 0; else if (u.HiddenAt == 0) u.HiddenAt = now;
            h = h && now - u.HiddenAt < 20000; if (h != u.Hidden) Changed = true; u.Hidden = h;
        }
        var lost = Units.Where(u => !u.Hidden && !mine.Any(b => Same(u.Bar, b) && u.Bar.Star == b.Star)).ToList(); var born = mine.Where(b => !Units.Any(u => Same(u.Bar, b) && u.Bar.Star == b.Star)).ToList();
        foreach (var b in born) { var o = lost.FirstOrDefault(u => Same(u.Bar, b) && b.Star == u.Bar.Star + 1) ?? (lost.Count == 1 && born.Count == 1 && lost[0].Bar.Star == b.Star ? lost[0] : null); if (o != null) { o.Bar = b; o.Checked = 0; o.Tries = 0; o.Pic = null; lost.Remove(o); Changed = true; } }

        var next = new List<Seen>(); var pend = new List<UnitBar>(); lastPrep = now;
        foreach (var b in mine) { var o = Units.FirstOrDefault(u => Same(u.Bar, b) && u.Bar.Star == b.Star && !next.Contains(u)); if (o != null) { o.Bar = b; next.Add(o); } else pend.Add(b); }
        foreach (var u in Units) if (!next.Contains(u)) if (u.Hidden) next.Add(u); else if (!gone.Contains(u)) { u.LostAt = now; u.Empty = true; gone.Add(u); }
        gone.RemoveAll(g => now - g.LostAt > 120000 || next.Contains(g));
        foreach (var b in pend) { var o = gone.Count == 0 ? null : Recall(Cut(f, b), b, now); if (o != null) { gone.Remove(o); o.Bar = b; o.Checked = 0; o.Tries = 0; o.Votes = 0; o.Pic = null; } next.Add(o ?? new Seen { Bar = b }); Changed = true; }
        if (next.Count != Units.Count) Changed = true;
        Units = next; MeasureLight(f);
        int nfull = 0; // birkaç aramada tanınmayan birim daha seyrek aranır (yeri değişince baştan)
        foreach (var u in next.OrderBy(u => u.Checked))
        {
            if (u.Hidden) continue;
            if (now - u.Checked < (u.Tries >= 4 ? 7000 : u.Id != null ? 2500 : u.Votes > 0 ? 300 : 2000)) continue;
            if (nfull >= 2) break; // işlemciyi yormasın: bir turda en çok iki arama
            var q = Cut(f, u.Bar); bool raw = q == null; if (raw) q = Cut(f, u.Bar, true); // zemini görülmemiş: tahminle
            u.Checked = now; if (q == null) continue;
            if (!raw && q.Count <= 850) u.Pic = q;
            if (u.Named) { if (models.ScoreAs(u.Id, q) < 0.80f || lib.ScoreAs(u.Id, q) < 0.55f || ++u.Misses < 3) continue; u.Named = false; u.Misses = 0; } // adı oyunun kendisinden okundu
            // Hâlâ o mu (iki birim yer değiştirmiş olabilir)? Örneğine çok benziyorsa aramaya gerek yok
            // (kendi modeline uzaklığı ilk tanındığı andaki gibiyse de: 94 şampiyonu baştan aramak pahalı)
            if (u.Id != null && u.Top.Count > 0 && (lib.ScoreAs(u.Id, q) < 0.34f || models.ScoreAs(u.Id, q) < Math.Min(0.55f, u.Top[0].s + 0.05f))) { u.Misses = 0; continue; }
            // Geri geldiği an önünde bir yazı ya da efekt varmış: hatırlananlarla yeniden karşılaştır (baştan aramadan çok daha ucuz)
            if (u.Id == null && gone.Count > 0 && Recall(q, u.Bar, now) is { Id: not null } back) { gone.Remove(back); u.Id = back.Id; u.Named = back.Named; u.Top = back.Top; u.Tries = u.Misses = 0; Changed = true; continue; }
            nfull++; u.Tries = u.At == (u.Bar.X, u.Bar.Y) ? u.Tries + 1 : 1; u.At = (u.Bar.X, u.Bar.Y);
            var rank = Rank(q); var top = rank.Take(12).ToList();
            // Aynı yerde duran birimin birkaç okumasının en iyisini tut (animasyon ve ışık tek okumayı bozabiliyor)
            if (u.Top.Count == 0) { u.Top = top; Changed = true; }
            else
            {
                var mix = u.Top.ToDictionary(x => x.id, x => x.s + 0.01f); foreach (var (i2, s2) in rank) if (mix.TryGetValue(i2, out var old)) mix[i2] = Math.Min(old, s2); else if (s2 < top[^1].s + 0.001f) mix[i2] = s2;
                var nt = mix.Select(x => (x.Key, x.Value)).OrderBy(x => x.Value).Take(12).ToList(); if (nt[0].Key != u.Top[0].id || Math.Abs(nt[0].Value - u.Top[0].s) > 0.03f) Changed = true; u.Top = nt;
            }
            float margin = rank[1].s - rank[0].s; string id = Clear(rank[0].s, margin) ? rank[0].id : null;
            bool learn = id != null && !raw && rank[0].s < 0.50f && margin > 0.12f && q.Count <= 850;
            if (u.Id != null)
            {
                if (id == u.Id || id == null && rank.First(x => x.id == u.Id).s < rank[0].s + 0.04f) { u.Misses = 0; continue; }
                if (++u.Misses < 2) continue; // üst üste iki kez tutmadı: baştan tanı
                u.Id = null; u.Votes = 0; u.Misses = 0; u.Top = top; Changed = true;
            }
            if (id == null) { u.Votes = 0; continue; }
            u.Votes = u.Cand == id ? u.Votes + 1 : 1; u.Cand = id;
            // Çok açık benzerlikte ikinci bakışı bekleme (ölçümdeki yanlışların hepsi 0,53 üstü ve farkı 0,06 altıydı)
            if (u.Votes < 2 && !(rank[0].s < 0.48f && margin > 0.12f)) { u.Tries = 0; continue; }
            u.Id = id; u.Tries = 0; Changed = true;
            if (learn && !NoLearn) { q.Id = id; if (lib.Add(q) == null) lib.Save(); }
        }
        return true;
    }
}
