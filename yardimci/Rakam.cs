// Altın sayısını rakamların şeklinden okur. Windows OCR bu yazı tipinde 3, 5 ve 6'yı karıştırıyor (61 → 31, 31 → 51);
// yanlış altın, satışı ve alımı yanlış anlamaya yol açıyordu. Emin olunamazsa null döner, OCR kullanılır.
static class Digits
{
    const int W = 8, H = 12; public static readonly RectangleF Zone = new(945, 884, 50, 26);
    // Her rakam 8x12 kutu, 0-15 parlaklık (gerçek oyun görüntülerinin ortalaması; --rakamyap ile üretilir)
    static readonly string[] Shapes =
    {
        "026ee51019f8df813e802fe39f4009f6ef4004fbfe3004feff4004fdff4004f9df4004f54fd11cd32bfaae70028fd410",
        "0026ffb006afffb0beffffb0b558ffb00028ffb00028ffb00028ffb00028ffb00028ffb00028ffb0003cffc2025fffec",
        "038de7204db8cfb2dd402ff4fe400bf5cf600df435101fb20001ce500007f600002e800002cd20132bfd889dcffffffc",
        "4ffffffe59889ef711004f910001e8100008c200006eeb710003bdfb000006ef000002afbc6007deafd88df816bfd741",
        "0005ff80000cff80004edf8001cabf8006e3bf802bb0bf805e30bf80dd88dfb8ffffffff0000bf800000bf800000bf80",
        "1afffffe2ce988863eb200004f9100004fd874104ffffec300004dff000006df110002afcc6007eeafd88de726bed731",
        "0006ea40006f930006ec10002cd132005fa9eb51afe57fe3ff4005fbff4003eeef4003ec8f9106f52cf98eb2028de720",
        "efffffffd8888cf930000cf400002f9100009e600001cc100004f8000009f100000fd000007f600000bf400005ef4000",
        "027de8202be88fb25f600bf47f5006f43eb33cb216eddc2017cbbfb29f6009f9fe3004ffff6006fb9fe88ec214afd720",
        "028fc6202cd8bfb29f602df4fb2004f9fc2004fcff4007fa6ff46ef618ce9cf400231ea10001ce40004af60015be5000",
    };
    static readonly float[] Aspect = { 0.69f, 0.38f, 0.69f, 0.62f, 0.69f, 0.62f, 0.69f, 0.69f, 0.69f, 0.69f }; // en / boy
    // Alandaki rakamların kutuları ve şekilleri, soldan sağa; sayıya benzemiyorsa null
    public static List<(float[] v, float a)> Cut(Bitmap bmp, RectangleF r)
    {
        float k = bmp.Width / 1920f; int w = (int)(r.Width * k), h = (int)(r.Height * k), x0 = (int)(r.X * k), y0 = (int)(r.Y * k); if (w < 20 || h < 12 || x0 + w > bmp.Width || y0 + h > bmp.Height) return null;
        // Yazı krem rengi (üç kanal da parlak); altın simgesinin mavisi az, zemin koyu
        var p = new float[w, h]; int lit = 0; for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { var c = bmp.GetPixel(x0 + x, y0 + y); int m = Math.Min(c.R, Math.Min(c.G, c.B)); p[x, y] = Math.Clamp((m - 110) / 90f, 0, 1); if (p[x, y] > 0.5f) lit++; }
        if (lit < 12 * k * k || lit > w * h * 0.4f) return null;
        // Satır aralığı: en uzun kesintisiz parlak satır grubu
        int top = -1, bot = -1; for (int y = 0, st = -1; y <= h; y++) { bool on = false; if (y < h) for (int x = 0; x < w; x++) if (p[x, y] > 0.5f) { on = true; break; } if (on && st < 0) st = y; if (!on && st >= 0) { if (y - st > bot - top) { top = st; bot = y; } st = -1; } }
        int th = bot - top; if (th < 9 * k || th > 20 * k) return null;
        var col = new float[w]; for (int x = 0; x < w; x++) for (int y = top; y < bot; y++) col[x] += p[x, y];
        var seg = new List<(int a, int b)>(); for (int x = 0, st = -1; x <= w; x++) { bool on = x < w && col[x] > 0.6f; if (on && st < 0) st = x; if (!on && st >= 0) { if (x - st >= 3 * k) seg.Add((st, x)); st = -1; } }
        // Bitişik iki rakam: ortadaki en zayıf sütundan ayır
        for (int i = 0; i < seg.Count; i++) { var (a, b) = seg[i]; if (b - a <= th * 1.0f) continue; int cut = Enumerable.Range(a + (b - a) / 3, Math.Max(1, (b - a) / 3)).OrderBy(x => col[x]).First(); seg[i] = (a, cut); seg.Insert(i + 1, (cut, b)); i++; }
        if (seg.Count is 0 or > 3) return null;
        var res = new List<(float[], float)>();
        foreach (var (a, b) in seg)
        {
            // Rakam tam boy olmalı (süs ya da leke değil)
            int ga = bot, gb = top; for (int y = top; y < bot; y++) for (int x = a; x < b; x++) if (p[x, y] > 0.5f) { ga = Math.Min(ga, y); gb = Math.Max(gb, y + 1); }
            if (gb - ga < th * 0.8f) return null;
            var v = new float[W * H]; const int S = 4;
            for (int cy = 0; cy < H; cy++) for (int cx = 0; cx < W; cx++) { float s = 0; for (int j = 0; j < S; j++) for (int i = 0; i < S; i++) { int x = a + (int)((cx + (i + .5f) / S) / W * (b - a)), y = ga + (int)((cy + (j + .5f) / S) / H * (gb - ga)); s += p[Math.Min(x, b - 1), Math.Min(y, gb - 1)]; } v[cy * W + cx] = s / (S * S); }
            res.Add((v, (b - a) / (float)(gb - ga)));
        }
        return res;
    }
    static readonly float[][] shapes = Shapes.Select(s => s.Select(c => Convert.ToInt32(c.ToString(), 16) / 15f).ToArray()).ToArray();
    public static (int d, float s, float margin) Match((float[] v, float a) g, float[][] sh = null, float[] asp = null)
    {
        sh ??= shapes; asp ??= Aspect;
        var o = Enumerable.Range(0, 10).Where(d => sh[d].Length == W * H).Select(d => (d, s: g.v.Zip(sh[d], (x, y) => Math.Abs(x - y)).Average() + Math.Abs(g.a - asp[d]) * 0.3f)).OrderBy(t => t.s).Take(2).ToArray();
        return o.Length < 2 ? (-1, 9, 0) : (o[0].d, o[0].s, o[1].s - o[0].s);
    }
    public static string Read(Bitmap bmp)
    {
        var l = Cut(bmp, Zone); if (l == null) return null; var t = "";
        foreach (var g in l) { var (d, s, m) = Match(g); if (s > 0.12f || m < 0.06f) return null; t += d; }
        return t.Length > 1 && t[0] == '0' ? null : t;
    }
    // Deneme: etiketli karelerden ("dosya sayı") ortalama şekilleri üretir; her kareyi kendisi hariç tutulan örneklerle dener
    public static string Make(string[] lines)
    {
        var o = new System.Text.StringBuilder(); var all = new List<(int f, int d, (float[] v, float a) g)>(); int n = 0;
        foreach (var l in lines.Select(l => l.Split('\t')).Where(a => a.Length == 2)) { using var b = new Bitmap(l[0]); var g = Cut(b, Zone); if (g == null || g.Count != l[1].Length) { o.AppendLine($"kesilemedi {l[1]}: {g?.Count}"); continue; } for (int i = 0; i < g.Count; i++) all.Add((n, l[1][i] - '0', g[i])); n++; }
        (float[][], float[]) Avg(IEnumerable<(int f, int d, (float[] v, float a) g)> s) { var L = s.ToLookup(x => x.d); return (Enumerable.Range(0, 10).Select(d => L[d].Any() ? Enumerable.Range(0, W * H).Select(i => L[d].Average(x => x.g.v[i])).ToArray() : []).ToArray(), Enumerable.Range(0, 10).Select(d => L[d].Any() ? L[d].Average(x => x.g.a) : 0).ToArray()); }
        int ok = 0, bad = 0; float ws = 0, wm = 9; foreach (var x in all) { var (sh, asp) = Avg(all.Where(y => y.f != x.f)); var m = Match(x.g, sh, asp); if (m.d == x.d) { ok++; ws = Math.Max(ws, m.s); wm = Math.Min(wm, m.margin); } else { bad++; o.AppendLine($"yanlış {x.d} → {m.d} ({m.s:F2}/{m.margin:F2}) örnek {all.Count(y => y.d == x.d)}"); } }
        var (S, A) = Avg(all); o.AppendLine($"doğru {ok} yanlış {bad} · en kötü uzaklık {ws:F3} · en az fark {wm:F3}");
        foreach (var s in S) o.AppendLine("        \"" + string.Concat(s.Select(v => ((int)Math.Round(v * 15)).ToString("x"))) + "\",");
        o.AppendLine(string.Join(", ", A.Select(a => a.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + "f"))); return o.ToString();
    }
}
