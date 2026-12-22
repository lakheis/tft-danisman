// Deneme: --birim klasör çıktı → klasördeki kareleri okuyup bulunan birimleri yazar ve kesitlerini tek resimde toplar
using System.Diagnostics;
using System.Text;

static class UnitTest
{
    // --dukkan klasör çıktı → her karedeki beş kartın adını okur; dolu olduğu hâlde okunamayan kartları işaretler
    // --altin klasör çıktı → altın yazısını farklı ayarlarla okur
    public static void Gold(string dir, string outFile)
    {
        var o = new StringBuilder(); var cf = new[] { (3, 165), (3, 140), (4, 165), (4, 140), (4, 190), (5, 165), (3, 190), (2, 165) };
        foreach (var p in Directory.GetFiles(dir, "*.png").OrderBy(p => p)) { using var b = new Bitmap(p); if (b.Width < 1000) continue; o.AppendLine(Path.GetFileNameWithoutExtension(p) + "\t" + "[" + Reader.Gold(b) + "]\t" + string.Join("\t", cf.Select(c => new string(Reader.Ocr(b, Zones.Gold, c.Item1, "Para", c.Item2).Where(char.IsDigit).ToArray())))); }
        File.WriteAllText(outFile, "\t" + string.Join("\t", cf) + "\n" + o);
    }
    // --sira klasör zemin çıktı → gerçek maçtan sırayla kaydedilmiş kareler (t.txt: "dosya ms"); her adımda kim tanınmış
    public static void Seq(string dir, string ground, string outFile)
    {
        var o = new StringBuilder(); var m = new ModelLibrary(); using (var s = typeof(UnitTest).Assembly.GetManifestResourceStream("modeller.bin")) m.Load(s);
        var lib = new UnitLibrary(outFile + ".kut"); File.Delete(outFile + ".kut"); using (var s = typeof(UnitTest).Assembly.GetManifestResourceStream("birimler-temel.bin")) lib.Load(s);
        var t = new UnitTracker(lib, m) { Info = x => o.AppendLine("   " + x) }; if (File.Exists(ground)) { File.Copy(ground, outFile + ".zemin", true); t.LoadGround(outFile + ".zemin"); }
        var L = File.ReadAllLines(Path.Combine(dir, "t.txt")).Select(l => l.Split(' ')).Select(a => (n: a[0], at: long.Parse(a[1]))).ToList(); long now = L[0].at; int seen = 0, known = 0, k = 0; double max = 0, tot = 0; int st = 0;
        foreach (var (n, at) in L)
        {
            using var b = new Bitmap(Path.Combine(dir, n + ".png")); var f = Frame.Of(b); long end = k + 1 < L.Count ? Math.Min(L[k + 1].at, now + 4000) : now + 1000; bool prep = false; k++; now = Math.Max(now, at);
            do { var sw = Stopwatch.StartNew(); prep = Reader.ViewedRow(b) == 0 && t.Step(f, now); var ms = sw.Elapsed.TotalMilliseconds; max = Math.Max(max, ms); tot += ms; st++; now += 1000; } while (now < end);
            if (!prep) { o.AppendLine($"{n}: -"); continue; }
            seen += t.Units.Count; known += t.Units.Count(u => u.Id != null); o.AppendLine($"{n}: {t.Units.Count(u => u.Id != null)}/{t.Units.Count}  " + string.Join(" ", t.Units.Select(u => $"{u.Bar.X},{u.Bar.Y}={(u.Id ?? "?" + (u.Top.Count > 1 ? $"{u.Top[0].id}:{u.Top[0].s:F2}/{u.Top[1].s - u.Top[0].s:F2}" : "")).Replace("DA_", "").Replace("19", "")}*{u.Bar.Star}")));
        }
        o.AppendLine($"tanınmış birim-kare {known}/{seen} · en uzun adım {max:F0} ms · ortalama {tot / st:F0} ms"); File.WriteAllText(outFile, o.ToString());
    }
    // --dukkanolc etiketler çıktı → "dosya yuva Ad" satırları; kartın yanıp sönmesini taklit eder (griye/beyaza karışma, kararma)
    public static void ShopEval(string labels, string outFile)
    {
        var o = new StringBuilder(); var sum = new Dictionary<string, int[]>(); static string N(string s) => new string(s.ToLowerInvariant().Replace('ı', 'i').Replace("i̇", "i").Where(char.IsLetter).ToArray());
        (string n, float a, int c)[] fx = { ("aynen", 0, 0), ("gri %25", .25f, 110), ("gri %45", .45f, 110), ("gri %60", .60f, 110), ("beyaz %25", .25f, 235), ("beyaz %45", .45f, 235), ("koyu %35", .35f, 10), ("koyu %55", .55f, 10) };
        foreach (var l in File.ReadAllLines(labels).Where(l => l.Trim() != "").Select(l => l.Split('\t')))
        {
            using var src = new Bitmap(l[0]); int i = int.Parse(l[1]); var z = Zones.ShopNames[i]; var res = new List<string>();
            foreach (var (n, a, c) in fx)
            {
                using var b = new Bitmap(src); using (var g = Graphics.FromImage(b)) using (var br = new SolidBrush(Color.FromArgb((int)(a * 255), c, c, c))) { float k = b.Width / 1920f; if (a > 0) g.FillRectangle(br, (z.X - 4) * k, (z.Y - 4) * k, (z.Width + 8) * k, (z.Height + 8) * k); }
                bool e = N(Reader.Ocr(b, z)) == N(l[2]), y = N(Reader.ShopName(b, z)) == N(l[2]); if (!sum.TryGetValue(n, out var s)) sum[n] = s = new int[3]; s[0]++; if (e) s[1]++; if (y) s[2]++;
                if (!y) res.Add($"{n}: '{Reader.ShopName(b, z).Replace("\n", "/")}'");
            }
            if (res.Count > 0) o.AppendLine($"{l[2]} ({Path.GetFileName(l[0])}/{i}) " + string.Join(", ", res));
        }
        foreach (var (n, s) in sum) o.AppendLine($"{n}: {s[0]} kart · önce {s[1]} · şimdi {s[2]}"); File.WriteAllText(outFile, o.ToString());
    }
    public static void Shop(string dir, string outFile)
    {
        var o = new StringBuilder(); var crops = new List<(string, Bitmap)>(); double ms = 0; int n = 0;
        foreach (var p in Directory.GetFiles(dir, "*.png").OrderBy(p => p))
        {
            using var bmp = new Bitmap(p); if (bmp.Width < 1000) continue; var row = new List<string>();
            for (int i = 0; i < 5; i++)
            {
                var sw = Stopwatch.StartNew(); var t = Reader.ShopName(bmp, Zones.ShopNames[i]).Replace("\n", " "); ms += sw.Elapsed.TotalMilliseconds; n++; bool empty = Helper.SlotEmpty(bmp, i);
                row.Add(t != "" ? t : empty ? "-" : "??"); if (t.Count(char.IsLetter) > 4 || empty && t == "") continue;
                var z = Zones.ShopNames[i]; float k = bmp.Width / 1920f; var c = new Bitmap(145, 28); using (var g = Graphics.FromImage(c)) g.DrawImage(bmp, new Rectangle(0, 0, 145, 28), new RectangleF(z.X * k, z.Y * k, z.Width * k, z.Height * k), GraphicsUnit.Pixel); crops.Add(($"{Path.GetFileNameWithoutExtension(p)}/{i}: {(t == "" ? "??" : t)}", c));
            }
            o.AppendLine($"{Path.GetFileNameWithoutExtension(p)}: {string.Join(" | ", row)}");
        }
        o.AppendLine($"ortalama {ms / Math.Max(1, n):F1} ms/kart"); File.WriteAllText(outFile, o.ToString()); if (crops.Count == 0) return;
        int cols = 8, rows = (crops.Count + cols - 1) / cols; using var sheet = new Bitmap(cols * 200, rows * 50); using var gs = Graphics.FromImage(sheet); gs.Clear(Color.Black); using var font = new Font("Segoe UI", 8);
        for (int i = 0; i < crops.Count; i++) { int x = i % cols * 200, y = i / cols * 50; gs.DrawImage(crops[i].Item2, x, y); gs.DrawString(crops[i].Item1, font, Brushes.Yellow, x, y + 30); } sheet.Save(outFile + ".png");
    }
    public static void Dump(string dir, string outBase)
    {
        var sb = new StringBuilder(); var crops = new List<(string, Bitmap)>();
        foreach (var p in Directory.GetFiles(dir, "*.png").OrderBy(p => p))
        {
            using var bmp = new Bitmap(p); if (bmp.Width < 1000) continue;
            var sw = Stopwatch.StartNew(); var f = Frame.Of(bmp); var t1 = sw.Elapsed.TotalMilliseconds; sw.Restart(); var l = UnitFinder.Find(f);
            sb.AppendLine($"{Path.GetFileNameWithoutExtension(p)}: {l.Count} birim · kopya {t1:F1} ms, arama {sw.Elapsed.TotalMilliseconds:F1} ms");
            foreach (var u in l.OrderBy(u => u.Y))
            {
                sb.AppendLine($"   {u.X},{u.Y} {u.Star}★ [{UnitFinder.StarAt(f, u)}] can %{u.Hp * 100:F0} {(u.Mine ? "benim" : "rakip")} {(u.Bench ? "yedek" : "board")}");
                if (!u.Mine) continue;
                var c = new Bitmap(130, 130); using (var g = Graphics.FromImage(c)) g.DrawImage(bmp, new Rectangle(0, 0, 130, 130), new Rectangle(u.X - 45, u.Y - 6, 130, 130), GraphicsUnit.Pixel);
                crops.Add(($"{Path.GetFileNameWithoutExtension(p)} {u.X},{u.Y} {u.Star}★", c));
            }
        }
        File.WriteAllText(outBase + ".txt", sb.ToString());
        int cols = 9, rows = (crops.Count + cols - 1) / cols; if (rows == 0) return;
        using var sheet = new Bitmap(cols * 170, rows * 190); using var gs = Graphics.FromImage(sheet); gs.Clear(Color.Black); using var font = new Font("Segoe UI", 8);
        for (int i = 0; i < crops.Count; i++) { int x = i % cols * 170, y = i / cols * 190; gs.DrawImage(crops[i].Item2, x, y, 166, 166); gs.DrawString(crops[i].Item1, font, Brushes.White, x, y + 168); }
        sheet.Save(outBase + ".png");
    }

    // --esles klasör etiketler çıktı: her etiketli birimi, FARKLI yerdeki/karedeki örneklerden tanıyabiliyor mu
    public static void Eval(string dir, string labels, string outFile)
    {
        var sb = new StringBuilder(); var (L, frames, tpl) = Templates(dir, labels, sb);
        Sheet(tpl.Select(t => ($"{L[t.k].f} {L[t.k].id} {t.p.Count}", t.p)).ToList(), outFile + ".png");
        int ok = 0, wrong = 0, alone = 0; var good = new List<float>(); var other = new List<float>(); var sw = new Stopwatch(); int cnt = 0;
        for (int k = 0; k < L.Count; k++)
        {
            var q = tpl.FirstOrDefault(t => t.k == k).p; if (q == null) continue;
            sw.Start(); var r = tpl.Where(t => !(L[t.k].f == L[k].f && L[t.k].x == L[k].x)).Select(t => (t.p.Id, s: UnitMatch.Score(t.p, q))).OrderBy(t => t.s).ToList(); sw.Stop(); cnt += tpl.Count;
            var self = r.Where(t => t.Id == L[k].id).ToList(); var oth = r.First(t => t.Id != L[k].id); other.Add(oth.s);
            if (self.Count == 0) { alone++; sb.AppendLine($"  -   {L[k].f} {L[k].x},{L[k].y} {L[k].id}: tek örnek, en yakın yabancı {oth.Id} {oth.s:F3}"); continue; }
            bool y = self[0].s < oth.s; if (y) ok++; else wrong++; good.Add(self[0].s);
            sb.AppendLine($" {(y ? "OK " : "YANLIŞ")} {L[k].f} {L[k].x},{L[k].y} {L[k].id}: kendi {self[0].s:F3} · yabancı {oth.Id} {oth.s:F3}");
        }
        sb.Insert(0, $"doğru {ok} · yanlış {wrong} · tek {alone} · kendi en kötü {good.Max():F3} · yabancı en iyi {other.Min():F3} · eşleştirme {sw.Elapsed.TotalMilliseconds / cnt:F3} ms\n");
        // Zeminsiz: ham kareden, sadece şablon → kare yönü
        sb.AppendLine("--- zeminsiz"); int rk = 0, ry = 0, rs = 0;
        for (int k = 0; k < L.Count; k++)
        {
            var q = UnitPic.Of(frames[L[k].f], L[k].x, L[k].y);
            var r = tpl.Where(t => !(L[t.k].f == L[k].f && L[t.k].x == L[k].x)).GroupBy(t => t.p.Id).Select(g => (id: g.Key, s: g.Min(t => UnitMatch.ScoreRaw(t.p, q)))).OrderBy(t => t.s).ToList();
            bool has = r.Any(t => t.id == L[k].id), acc = r[0].s < 0.36f && r[1].s - r[0].s > 0.09f, right = r[0].id == L[k].id;
            if (acc && right) rk++; else if (acc) ry++; else rs++;
            sb.AppendLine($" {(acc ? right ? "KABUL doğru " : "KABUL YANLIŞ" : right ? "sustu (doğruydu)" : has ? "sustu (yanlıştı)" : "sustu (bilinmiyor)")} {L[k].f} {L[k].id}: {r[0].id} {r[0].s:F3} · {r[1].id} {r[1].s:F3}");
        }
        sb.AppendLine($"zeminsiz: doğru {rk} yanlış {ry} sustu {rs}");
        // Zeminli, aynı kabul kuralıyla
        int ak = 0, ay = 0, asu = 0;
        foreach (var (k, q) in tpl)
        {
            var r = tpl.Where(t => !(L[t.k].f == L[k].f && L[t.k].x == L[k].x)).GroupBy(t => t.p.Id).Select(g => (id: g.Key, s: g.Min(t => UnitMatch.Score(t.p, q)))).OrderBy(t => t.s).ToList();
            bool acc = r[0].s < UnitTracker.Accept && r[1].s - r[0].s > UnitTracker.Margin; if (acc && r[0].id == L[k].id) ak++; else if (acc) ay++; else asu++;
        }
        sb.AppendLine($"zeminli kabul kuralıyla: doğru {ak} yanlış {ay} sustu {asu}");
        File.WriteAllText(outFile, sb.ToString());
    }

    public static void Sheet(List<(string t, UnitPic p)> l, string file)
    {
        int cols = 11, n = UnitPic.N; using var sh = new Bitmap(cols * 140, (l.Count + cols - 1) / cols * 156); using var g = Graphics.FromImage(sh); g.Clear(Color.Black); using var font = new Font("Segoe UI", 8);
        g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
        for (int i = 0; i < l.Count; i++)
        {
            using var b = new Bitmap(n, n); var p = l[i].p;
            for (int k = 0; k < n * n; k++) b.SetPixel(k % n, k / n, p.F[k] ? Color.FromArgb(p.C[k * 3], p.C[k * 3 + 1], p.C[k * 3 + 2]) : p.V[k] ? Color.FromArgb(255, 0, 255) : Color.Black);
            g.DrawImage(b, i % cols * 140, i / cols * 156, 132, 132); g.DrawString(l[i].t, font, Brushes.White, i % cols * 140, i / cols * 156 + 134);
        }
        sh.Save(file);
    }

    // --oynat klasör çıktı: iki kayıtlı kareden sahte bir maç kurar. Boş kütüphaneyle başlar; Swain ve Illaoi "alınır",
    // sonra aynı birimler başka yerde/karede tanınıyor mu, tanınmaması gerekenler boş kalıyor mu
    public static void Play(string dir, string outFile)
    {
        var sb = new StringBuilder(); var lf = Path.Combine(Path.GetDirectoryName(outFile), "deneme-birim.bin"); File.Delete(lf);
        var lib = new UnitLibrary(lf); var mo = new ModelLibrary(); using (var ms = typeof(UnitTest).Assembly.GetManifestResourceStream("modeller.bin")) mo.Load(ms); var t = new UnitTracker(lib, mo) { Info = m => sb.AppendLine("   " + m) }; long now = 100000;
        Frame F(string n) { using var b = new Bitmap(Path.Combine(dir, n + ".png")); return Frame.Of(b); }
        Frame a = F("now"), b2 = F("now2"), bos = F("tur");
        // Bir kareden alan kopyala
        Frame Copy(Frame dst, Frame src, int x, int y, int w, int h) { var r = new Frame(); Buffer.BlockCopy(dst.P, 0, r.P, 0, r.P.Length); for (int yy = y; yy < y + h; yy++) Buffer.BlockCopy(src.P, (yy * 1920 + x) * 4, r.P, (yy * 1920 + x) * 4, w * 4); return r; }
        void Run(string title, Frame f, int n) { bool ok = false; double max = 0; for (int i = 0; i < n; i++) { var sw = Stopwatch.StartNew(); ok = t.Step(f, now); max = Math.Max(max, sw.Elapsed.TotalMilliseconds); now += 500; } sb.AppendLine($"{title}: hazırlık={ok} en uzun adım {max:F0} ms · " + string.Join("  ", t.Units.Select(u => $"{u.Bar.X},{u.Bar.Y}={u.Id ?? "?"}"))); }
        // Yedek: now'da 863 Swain, 496 Illaoi. Önce ikisinin yeri boş (now2'nin yedeğinde 863 boş)
        var s0 = Copy(b2, F("live2"), 455, 640, 150, 215); // 499'daki Taric'i de kaldır (live2'de orası boş)
        Run("1 boş yerler", s0, 6);
        t.Bought(1, now - 100); var s1 = Copy(s0, a, 820, 640, 150, 215); Run("2 Swain geldi", s1, 3); t.Confirm(1, "DA_Swain19"); Run("  doğrulandı", s1, 6);
        t.Bought(2, now - 100); var s2 = Copy(s1, a, 455, 640, 150, 215); Run("3 Illaoi geldi", s2, 3); t.Confirm(2, "DA_Illaoi19"); Run("  doğrulandı", s2, 6);
        t.Bought(3, now - 100); Run("4 kararan kart (birim gelmedi)", s2, 3); t.Confirm(3, "DA_Mordekaiser19"); Run("  sonra", s2, 8);
        Run("5 dövüş karesi (başka arena)", F("now3"), 4);
        Run("6 gerçek now karesi", a, 12);
        Run("7 gerçek now2 karesi (Swain boardda)", b2, 12);
        // Maç ortasında yeniden açılış: örnek kütüphanesi boş, zemin diskten; ilk karede birimler zaten yerinde
        var gf = lf + ".zemin"; File.Delete(gf); var t1 = new UnitTracker(new UnitLibrary(lf + ".yok"), mo); t1.LoadGround(gf);
        foreach (var fr in new[] { a, s0 }) { for (int i = 0; i < 4; i++) { t1.Step(fr, now); now += 30000; } }
        t = new UnitTracker(new UnitLibrary(lf + ".yok"), mo); t.LoadGround(gf); Run($"8 yeniden açılış (zemin {new FileInfo(gf).Length / 1024} KB)", a, 14); foreach (var u in t.Units.Where(u => u.Bar.Bench)) sb.AppendLine("   " + t.Explain(a, u.Bar));
        var again = new UnitLibrary(lf); again.LoadFile(); sb.AppendLine($"diskten: {again.Known} şampiyon, {(File.Exists(lf) ? new FileInfo(lf).Length / 1024 : 0)} KB");
        File.WriteAllText(outFile, sb.ToString());
    }

    static (List<(string f, int x, int y, string id)>, Dictionary<string, Frame>, List<(int k, UnitPic p)>) Templates(string dir, string labels, StringBuilder sb)
    {
        var frames = new Dictionary<string, Frame>(); var bars = new Dictionary<string, List<UnitBar>>();
        var L = File.ReadAllLines(labels).Select(l => l.Split(' ')).Select(a => (f: a[0], x: int.Parse(a[1].Split(',')[0]), y: int.Parse(a[1].Split(',')[1]), id: a[2])).ToList();
        foreach (var p in Directory.GetFiles(dir, "*.png")) { using var b = new Bitmap(p); var n = Path.GetFileNameWithoutExtension(p); frames[n] = Frame.Of(b); bars[n] = UnitFinder.Find(frames[n]); }
        var sakura = new[] { "now", "now2", "lvl", "rank", "live2", "live3", "screen", "tft2", "oyun-ss" }.Where(frames.ContainsKey).Concat(frames.Keys.Where(k => k.StartsWith("f"))).ToArray();
        var tpl = new List<(int k, UnitPic p)>();
        for (int k = 0; k < L.Count; k++)
        {
            UnitPic best = null;
            // boş yer: aynı arenada o noktada birim olmayan, en az farklı kare
            foreach (var o in sakura)
            {
                if (o == L[k].f || bars[o].Any(b => Math.Abs(b.X - L[k].x) < 90 && Math.Abs(b.Y - L[k].y) < 110)) continue;
                var t = UnitPic.Of(frames[L[k].f], L[k].x, L[k].y); t.Subtract(UnitPic.Of(frames[o], L[k].x, L[k].y, false)); if (best == null || t.Count < best.Count) best = t;
            }
            if (best == null || best.Count < 60) { sb.AppendLine($"şablon yok {L[k]} {best?.Count}"); continue; }
            best.Id = L[k].id; tpl.Add((k, best));
        }
        return (L, frames, tpl);
    }

    // --tohum klasör etiketler çıktı.bin: adı kesin bilinen (DA_...) örneklerden uygulamayla gelen temel kütüphane
    public static void Seed(string dir, string labels, string outFile)
    {
        var sb = new StringBuilder(); var (_, _, tpl) = Templates(dir, labels, sb); File.Delete(outFile); var lib = new UnitLibrary(outFile);
        foreach (var (_, p) in tpl) if (p.Id.StartsWith("DA_")) sb.AppendLine($"{p.Id} {p.Count}: {lib.Add(p) ?? "eklendi"}");
        lib.Save(); File.WriteAllText(outFile + ".txt", sb.ToString());
    }

    // --web kareler etiketler webklasör çıktı: internetteki modeller maçtaki birimleri tanıyor mu
    public static void Web(string dir, string labels, string web, string outFile)
    {
        var sb = new StringBuilder(); var (L, _, tpl) = Templates(dir, labels, sb); var W = new Dictionary<string, List<(float sc, UnitPic p)>>();
        foreach (var f in Directory.GetFiles(web, "*.png")) { using var b = new Bitmap(f); var l = new List<(float, UnitPic)>(); for (float s = 0.34f; s < 0.95f; s *= 1.12f) l.Add((s, ModelLibrary.FromWeb(b, s))); W[Path.GetFileNameWithoutExtension(f)] = l; }
        int first = 0, tot = 0; var sheet = new List<(string, UnitPic)>();
        foreach (var (k, q0) in tpl)
        {
            var q = ModelLibrary.Center(q0);
            var r = W.AsParallel().Select(kv => { var b = kv.Value.Where(t => t.p.Count >= 40).Select(t => (s: UnitMatch.Score(t.p, q), t.sc, t.p)).OrderBy(t => t.s).First(); return (id: kv.Key, b.s, b.sc, b.p); }).OrderBy(t => t.s).ToList();
            bool has = W.ContainsKey(L[k].id); if (has) { tot++; if (r[0].id == L[k].id) first++; }
            sb.AppendLine($"{(has ? r[0].id == L[k].id ? "OK" : "XX" : "? ")} {L[k].f} {L[k].id}: " + string.Join(" · ", r.Take(3).Select(t => $"{t.id} {t.s:F3} (x{t.sc:F2})")) + (has && r[0].id != L[k].id ? $" | kendi {r.First(t => t.id == L[k].id).s:F3} x{r.First(t => t.id == L[k].id).sc:F2}" : ""));
            sheet.Add((L[k].id, q)); sheet.Add((r[0].id, r[0].p));
        }
        sb.AppendLine($"ilk sırada doğru: {first}/{tot}"); File.WriteAllText(outFile, sb.ToString()); Sheet(sheet, outFile + ".png");
    }

    // --modelyap webklasör çıktı.bin: model resimlerinden, her ölçekte küçültülmüş kütüphane
    public static void MakeModels(string web, string outFile)
    {
        var m = new ModelLibrary();
        foreach (var f in Directory.GetFiles(web, "*.png").OrderBy(x => x)) { using var b = new Bitmap(f); m.Add(Path.GetFileNameWithoutExtension(f).Split('~')[0], b); /* ad~2.png: aynı şampiyonun ikinci görünüşü */ }
        using var s = File.Create(outFile); m.Save(s);
    }
    // --kutuphane birimler.bin çıktı: öğrenilmiş her örnek modele göre hangi şampiyona benziyor (yanlış adla öğrenilmiş var mı)
    public static void LibCheck(string bin, string outBase)
    {
        var sb = new StringBuilder(); var m = new ModelLibrary(); using (var s = typeof(UnitTest).Assembly.GetManifestResourceStream("modeller.bin")) m.Load(s);
        var lib = new UnitLibrary(outBase + ".yok"); using (var s = File.OpenRead(bin)) lib.Load(s); var l = new List<(string, UnitPic)>();
        foreach (var p in lib.Pics()) { var a = m.All(p).OrderBy(x => x.Value).ToList(); int r = a.FindIndex(x => x.Key == p.Id) + 1; sb.AppendLine($"{(r == 1 ? "ok   " : r is > 0 and <= 3 ? "yakin" : "SUPHE")} {p.Id} {p.Count} hücre · sıra {r} kendi {(r > 0 ? a[r - 1].Value : 9):F2} · en iyi {a[0].Key} {a[0].Value:F2}"); l.Add(($"{p.Id[3..]} s{r}", p)); }
        File.WriteAllText(outBase + ".txt", sb.ToString()); Sheet(l, outBase + ".png");
    }
    // --canli kareler etiketler kütüphane zemin çıktı: gerçek maç karelerini sırayla uygulamanın takipçisine ver, etiketlerle karşılaştır
    public static void Live(string dir, string labels, string libBin, string ground, string outFile)
    {
        var sb = new StringBuilder(); var m = new ModelLibrary(); using (var s = typeof(UnitTest).Assembly.GetManifestResourceStream("modeller.bin")) m.Load(s);
        var lib = new UnitLibrary(outFile + ".kut"); using (var s = typeof(UnitTest).Assembly.GetManifestResourceStream("birimler-temel.bin")) lib.Load(s); if (File.Exists(libBin)) using (var s = File.OpenRead(libBin)) lib.Load(s, p => UnitTracker.Genuine(m, p, p.Id));
        var t = new UnitTracker(lib, m) { Info = x => sb.AppendLine("   " + x) }; if (File.Exists(ground)) { var g = outFile + ".zemin"; File.Copy(ground, g, true); t.LoadGround(g); }
        var L = File.ReadAllLines(labels).Select(l => l.Split(' ')).ToLookup(a => a[0], a => (x: int.Parse(a[1].Split(',')[0]), y: int.Parse(a[1].Split(',')[1]), id: a[2]));
        long now = 100000; int ok = 0, bad = 0, un = 0; double max = 0; var js = new List<object>();
        foreach (var p in Directory.GetFiles(dir, "f*.png").OrderBy(x => x).Where((x, i) => i % 3 == 0 || L[Path.GetFileNameWithoutExtension(x)].Any()))
        {
            using var b = new Bitmap(p); var f = Frame.Of(b); var n = Path.GetFileNameWithoutExtension(p); bool prep = false;
            for (int i = 0; i < 10; i++) { var sw = Stopwatch.StartNew(); prep = t.Step(f, now); max = Math.Max(max, sw.Elapsed.TotalMilliseconds); now += 500; }
            if (!L[n].Any()) continue; sb.Append($"{n} hazırlık={prep}: ");
            foreach (var (x, y, id) in L[n]) { var u = t.Units.FirstOrDefault(u => Math.Abs(u.Bar.X - x) < 9 && Math.Abs(u.Bar.Y - y) < 9); var g = u?.Id; if (g == id) ok++; else if (g == null) un++; else bad++; sb.Append($"{(g == id ? "" : g == null ? "?" : "YANLIŞ:" + g[3..] + "≠")}{id[3..].Replace("19", "")} "); }
            sb.AppendLine();
            foreach (var (x, y, id) in L[n]) { var u = t.Units.FirstOrDefault(u => Math.Abs(u.Bar.X - x) < 9 && Math.Abs(u.Bar.Y - y) < 9); int r = u == null ? 0 : u.Top.FindIndex(q => q.id == id) + 1; if (r != 1 || u.Id != id) sb.AppendLine($"      {id} {x},{y}: sıra {r} " + (u == null ? "yok" : string.Join(" ", u.Top.Take(4).Select(q => $"{q.id[3..]}={q.s:F2}")))); }
            js.Add(new Dictionary<string, object> { ["f"] = n, ["units"] = t.Units.Select(u => new Dictionary<string, object> { ["id"] = u.Id, ["star"] = u.Bar.Star, ["bench"] = u.Bar.Bench, ["c"] = u.Top.Select(q => new object[] { q.id, Math.Round(q.s, 3) }).ToArray(), ["true"] = L[n].FirstOrDefault(q => Math.Abs(u.Bar.X - q.x) < 9 && Math.Abs(u.Bar.Y - q.y) < 9).id }).ToArray() });
        }
        File.WriteAllText(outFile + ".json", System.Text.Json.JsonSerializer.Serialize(js));
        sb.AppendLine($"doğru {ok} · yanlış {bad} · bilmiyor {un} · en uzun adım {max:F0} ms"); File.WriteAllText(outFile, sb.ToString());
    }
    // --temizle eski.bin yeni.bin: örnekleri denetleyip temiz (denetlenmiş biçimde) yaz
    public static void Clean(string from, string to)
    {
        var m = new ModelLibrary(); using (var s = typeof(UnitTest).Assembly.GetManifestResourceStream("modeller.bin")) m.Load(s); File.Delete(to);
        var lib = new UnitLibrary(to); int n = 0; using (var s = File.OpenRead(from)) lib.Load(s, p => { var ok = UnitTracker.Genuine(m, p, p.Id); if (!ok) n++; return ok; }); lib.Save(); Console.WriteLine($"{lib.Known} şampiyon, {lib.Pics().Length} örnek, atılan {n}");
    }
    // --ad kareler: bilgi kutusundaki şampiyon adı
    public static void Names(string dir) { foreach (var p in Directory.GetFiles(dir, "*.png").OrderBy(x => x)) { using var b = new Bitmap(p); if (Reader.InfoPanel(b)) Console.WriteLine($"{Path.GetFileNameWithoutExtension(p)}: {Reader.PanelName(b)}"); } }
    public static void ModelSheet(string file) { var m = new ModelLibrary(); using (var s = typeof(UnitTest).Assembly.GetManifestResourceStream("modeller.bin")) m.Load(s); Sheet(m.Pics.Select(p => (p.Id[3..].Replace("19", ""), p)).ToList(), file); }
    // --video klasör çıktı: her maçın kareleri (ad_saniye.png) kendi takipçisinden geçer; her birimin kırpılmışı ve ilk adayları
    public static void Video(string dir, string outBase)
    {
        var m = new ModelLibrary(); using (var s = typeof(UnitTest).Assembly.GetManifestResourceStream("modeller.bin")) m.Load(s);
        var L = File.Exists(outBase + "-etiket.txt") ? File.ReadAllLines(outBase + "-etiket.txt").Select(l => l.Split(' ')).Where(a => a.Length > 2).ToDictionary(a => a[0] + " " + a[1], a => a[2]) : new();
        var lights = new System.Collections.Concurrent.ConcurrentDictionary<string, int>(); var pics = new System.Collections.Concurrent.ConcurrentBag<(string t, UnitPic p)>(); var res = new System.Collections.Concurrent.ConcurrentBag<(string key, Bitmap crop, List<(string id, float s)> top, string id, bool raw, int bx, int by)>();
        Parallel.ForEach(Directory.GetFiles(dir, "*.png").GroupBy(p => Path.GetFileName(p).Split('_')[0]), new ParallelOptions { MaxDegreeOfParallelism = 3 }, g =>
        {
            var lib = new UnitLibrary(outBase + "." + g.Key + ".yok"); using (var s = typeof(UnitTest).Assembly.GetManifestResourceStream("birimler-temel.bin")) lib.Load(s);
            var t = new UnitTracker(lib, m) { NoLearn = true }; long now = 100000; var fr = g.OrderBy(x => x).Select(p => { using var b = new Bitmap(p); return (n: Path.GetFileNameWithoutExtension(p), f: Frame.Of(b), b: new Bitmap(b)); }).ToList();
            foreach (var x in fr) for (int i = 0; i < (x.n.Contains("zemin") ? 60 : fr.Any(q => q.n.Contains("zemin")) ? 0 : 3); i++) { t.GroundOnly(x.f, now); now += 500; }
            foreach (var x in fr.Where(x => !x.n.Contains("zemin"))) for (int i = 0; i < 20; i++) { t.Step(x.f, now); now += 1000; }
            Console.WriteLine($"{g.Key} ışık %{t.Light}"); lights[g.Key] = t.Light;
            foreach (var x in fr.Where(x => !x.n.Contains("zemin")))
            {
                t.Units = new(); for (int i = 0; i < 14; i++) { t.Step(x.f, now); now += 1000; }
                foreach (var u in t.Units) { var pc = t.CutFor(x.f, u.Bar); if (pc != null) pics.Add(($"{x.n} {u.Bar.X},{u.Bar.Y}", pc)); } foreach (var u in t.Units) res.Add(($"{x.n} {u.Bar.X},{u.Bar.Y}", x.b.Clone(new Rectangle(Math.Max(0, u.Bar.X - 34), u.Bar.Y - 4, 132, 140), x.b.PixelFormat), u.Top, u.Id, u.Pic == null, u.Bar.X, u.Bar.Y));
            }
        });
        var all = res.OrderBy(r => r.key).ToList(); const int W = 190, H = 205, C = 9; int rows = (all.Count + C - 1) / C;
        using var sh = new Bitmap(C * W, rows * H); using var gr = Graphics.FromImage(sh); gr.Clear(Color.Black); using var fo = new Font("Segoe UI", 9); var sb = new StringBuilder(); int ok = 0, bad = 0, un = 0, first = 0, lab = 0;
        for (int i = 0; i < all.Count; i++)
        {
            var r = all[i]; int x = i % C * W, y = i / C * H; gr.DrawImage(r.crop, x, y); L.TryGetValue(r.key, out var tr); int rk = tr == null ? 0 : r.top.FindIndex(q => q.id == tr) + 1;
            string S(string q) => q?.Replace("DA_", "").Replace("19", ""); if (tr != null && tr != "-") { lab++; if (rk == 1) first++; if (r.id == tr) ok++; else if (r.id == null) un++; else bad++; }
            gr.DrawString($"{i} {(tr != null ? S(tr) + " s" + rk : "")}{(r.raw ? " (tahmin)" : "")}\n" + string.Join("\n", r.top.Take(3).Select(q => $"{S(q.id)} {q.s:F2}")), fo, tr == null ? Brushes.White : r.id == tr ? Brushes.LightGreen : r.id == null ? Brushes.Orange : Brushes.Red, x, y + 140);
            sb.AppendLine($"{i} {r.key} {(tr == null ? "" : "gercek=" + S(tr) + " sira" + rk + " ")}{(r.raw ? "tahmin " : "")}kabul={S(r.id) ?? "?"} | " + string.Join(" ", r.top.Take(5).Select(q => $"{S(q.id)}={q.s:F2}")));
        }
        sb.AppendLine(string.Join(" ", lights.Select(k => $"isik-{k.Key}={k.Value}"))); sb.AppendLine($"etiketli {lab}: ilk sirada {first} · kabul dogru {ok} yanlis {bad} bos {un}"); sh.Save(outBase + ".png"); File.WriteAllText(outBase + ".txt", sb.ToString()); Sheet(pics.OrderBy(p => p.t).ToList(), outBase + "-kesik.png");
    }
    // --adaylar kareler etiketler çıktı: her etiketli birim için bütün şampiyonların uzaklığı (kendi örnekleri hariç kütüphane + model)
    public static void Cands(string dir, string labels, string outFile)
    {
        var sb = new StringBuilder(); var (L, fr, tpl) = Templates(dir, labels, sb); Console.WriteLine(sb); var m = new ModelLibrary(); using (var s = typeof(UnitTest).Assembly.GetManifestResourceStream("modeller.bin")) m.Load(s);
        var lib = new UnitLibrary(outFile + ".yok"); using (var s = typeof(UnitTest).Assembly.GetManifestResourceStream("birimler-temel.bin")) lib.Load(s);
        var o = new List<object>(); double ms = 0;
        foreach (var (k, q) in tpl)
        {
            var sw = Stopwatch.StartNew(); var a = m.All(q); ms += sw.Elapsed.TotalMilliseconds; var l = lib.All(q);
            o.Add(new Dictionary<string, object> { ["f"] = L[k].f, ["x"] = L[k].x, ["y"] = L[k].y, ["id"] = L[k].id, ["n"] = q.Count, ["m"] = a, ["l"] = l });
        }
        Console.WriteLine($"{tpl.Count}/{L.Count} birim, ortalama {ms / Math.Max(1, tpl.Count):F0} ms");
        File.WriteAllText(outFile, System.Text.Json.JsonSerializer.Serialize(o));
    }
    // --modelolc kareler etiketler model.bin çıktı: uygulamadaki aramanın aynısı, kabul kuralıyla
    public static void EvalModels(string dir, string labels, string bin, string outFile)
    {
        var sb = new StringBuilder(); var (L, fr, tpl) = Templates(dir, labels, sb); var m = new ModelLibrary(); using (var s = File.OpenRead(bin)) m.Load(s);
        int ok = 0, bad = 0, hush = 0; double worst = 0, sum = 0;
        foreach (var (k, q) in tpl)
        {
            var sw = Stopwatch.StartNew(); var r = m.Best(q); var ms = sw.Elapsed.TotalMilliseconds; worst = Math.Max(worst, ms); sum += ms;
            bool known = L[k].id.StartsWith("DA_"), acc = ModelLibrary.Sure(r.s, r.margin);
            if (acc && known) { if (r.id == L[k].id) ok++; else bad++; } else if (known) hush++;
            sb.AppendLine($"{(acc ? known ? r.id == L[k].id ? "doğru " : "YANLIŞ" : "tahmin" : "sustu ")} {L[k].f} {L[k].id}: {r.id} {r.s:F3} fark {r.margin:F3} {ms:F0} ms");
        }
        sb.AppendLine($"{m.Known} şampiyon · doğru {ok} · yanlış {bad} · sustu {hush} · ortalama {sum / tpl.Count:F0} ms, en uzun {worst:F0} ms"); File.WriteAllText(outFile, sb.ToString());
    }
}
