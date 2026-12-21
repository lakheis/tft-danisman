// Deneme: --birim klasör çıktı → klasördeki kareleri okuyup bulunan birimleri yazar ve kesitlerini tek resimde toplar
using System.Diagnostics;
using System.Text;

static class UnitTest
{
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
        string[] sakura = { "now", "now2", "lvl", "rank", "live2", "live3", "screen", "tft2", "oyun-ss" };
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
        foreach (var f in Directory.GetFiles(web, "*.png").OrderBy(x => x)) { using var b = new Bitmap(f); m.Add(Path.GetFileNameWithoutExtension(f), b); }
        using var s = File.Create(outFile); m.Save(s);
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
