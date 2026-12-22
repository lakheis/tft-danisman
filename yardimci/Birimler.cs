// Boarddaki ve yedekteki birimleri görüntüden bulur: her birimin üstündeki can barı hep aynı renk ve boyda çizilir.
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

// Bir birimin yeri (1920x1080 ölçüsünde): X,Y can barının yeşil kısmının sol üstü
record UnitBar(int X, int Y, int Star, float Hp, bool Mine, bool Bench);

// Karenin 1920x1080'e getirilmiş, hızlı okunabilen kopyası (BGRA)
class Frame
{
    public const int W = 1920, H = 1080;
    public readonly byte[] P = new byte[W * H * 4];
    public void Set(int x, int y, int r, int g, int b) { int i = (y * W + x) * 4; P[i] = (byte)b; P[i + 1] = (byte)g; P[i + 2] = (byte)r; }
    public static Frame Of(Bitmap b)
    {
        var f = new Frame();
        using var tmp = b.Width == W && b.Height == H ? null : Resize(b);
        var src = tmp ?? b;
        var d = src.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.ReadOnly, PixelFormat.Format32bppRgb);
        try { Marshal.Copy(d.Scan0, f.P, 0, f.P.Length); } finally { src.UnlockBits(d); }
        return f;
    }
    static Bitmap Resize(Bitmap b)
    {
        var t = new Bitmap(W, H, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(t); g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
        g.DrawImage(b, new Rectangle(0, 0, W, H)); return t;
    }
    public (int r, int g, int b) At(int x, int y) { int i = (y * W + x) * 4; return (P[i + 2], P[i + 1], P[i]); }
}

static class UnitFinder
{
    // Can barı: koyu lacivert çerçeve (3,19,35), içinde 64 px'lik can şeridi (kendi birimin yeşil, rakip kırmızı),
    // solunda yıldız işareti (bronz ok 1★, gümüş 2★, altın 3★)
    const int Len = 64;
    static bool Dark((int r, int g, int b) c, int tol = 14) => Math.Abs(c.r - 3) <= tol && Math.Abs(c.g - 19) <= tol && Math.Abs(c.b - 35) <= tol;
    static bool Green((int r, int g, int b) c) => c.g > 120 && c.r < 70 && c.b < 70;
    static bool Red((int r, int g, int b) c) => c.r > 90 && c.g < 60 && c.b < 60;
    // Sadece ölçüm için: video karesinde sıkıştırma 1 px'lik çerçeveyi bulandırır, renk ve uzunluk yeter
    public static bool Soft;
    static List<UnitBar> FindSoft(Frame f)
    {
        static bool G((int r, int g, int b) c) => c.g > 110 && c.g - c.r > 50 && c.g - c.b > 50;
        static bool Low((int r, int g, int b) c) => c.r + c.g + c.b < 210;
        var list = new List<UnitBar>();
        for (int y = 330; y < 800; y++) for (int x = 380; x < 1500; x += 12)
        {
            if (!G(f.At(x, y))) continue;
            int l = x, r = x, gap = 0; for (int k = x; k > 340 && gap < 3; k--) if (G(f.At(k, y))) { l = k; gap = 0; } else gap++;
            gap = 0; for (int k = x; k < 1590 && gap < 3; k++) if (G(f.At(k, y))) { r = k; gap = 0; } else gap++;
            if (r - l + 1 is < 58 or > 70) continue;
            int up = 0, dn = 0; for (int k = 4; k < 60; k += 4) { if (Low(f.At(l + k, y - 1)) || Low(f.At(l + k, y - 2))) up++; if (Low(f.At(l + k, y + 5)) || Low(f.At(l + k, y + 6)) || Low(f.At(l + k, y + 4))) dn++; }
            if (up < 11 || dn < 9 || list.Any(u => Math.Abs(u.X - l) < 40 && Math.Abs(u.Y - y) < 9)) continue;
            list.Add(new UnitBar(l, y, Star(f, l, y), 1, true, y >= 660)); x = r;
        }
        return list;
    }
    public static List<UnitBar> Find(Frame f)
    {
        if (Soft) return FindSoft(f);
        var list = new List<UnitBar>();
        for (int y = 170; y < 800; y++)
            for (int x = 380; x < 1500; x += 16)
            {
                // Can şeridinin ilk satırı: üstü çerçeve, altı renkli. 16 px'te bir bak, bulunca sola ve sağa genişlet
                var c = f.At(x, y);
                bool gr = Green(c), rd = Red(c);
                if (!gr && !rd) continue;
                if (!Dark(f.At(x, y - 1))) continue;
                int l = x, r = x;
                while (l > 340 && Dark(f.At(l - 1, y - 1)) && !Dark(f.At(l - 1, y))) l--;
                while (r < 1580 && Dark(f.At(r + 1, y - 1)) && r - l < 80) r++;
                int len = r - l + 1;
                if (len < Len - 6 || len > Len + 8) continue;
                // Altı da çerçeve olmalı (şerit 5 px)
                int under = 0; for (int k = 4; k < Len - 4; k += 4) if (Dark(f.At(l + k, y + 5))) under++;
                if (under < 10) continue;
                int hp = 0, n = 0; for (int k = 1; k < Len - 1; k++, n++) { var p = f.At(l + k, y + 1); if (Green(p) || Red(p)) hp++; }
                if (list.Any(u => Math.Abs(u.X - l) < 30 && Math.Abs(u.Y - y) < 8)) continue;
                list.Add(new UnitBar(l, y, Star(f, l, y), Math.Min(1f, hp / (n * 0.95f)), gr, y >= 660));
                x = r;
            }
        return list;
    }
    static int Star(Frame f, int x, int y)
    {
        int r = 0, g = 0, b = 0, n = 0;
        // Sadece şeridin hemen solundaki dikey çizgi: arka plan karışmaz
        for (int yy = y; yy <= y + 7; yy++) for (int xx = x - 5; xx <= x - 2; xx++)
        {
            var c = f.At(xx, yy); if (Math.Max(c.r, Math.Max(c.g, c.b)) < 75) continue;
            r += c.r; g += c.g; b += c.b; n++;
        }
        LastStar = ""; if (n < 5) return 1;
        r /= n; g /= n; b /= n;
        LastStar = $"{r},{g},{b} n{n}";
        if (b >= r - 25) return 2;              // gümüş: gri-mavi
        return g * 100 >= r * 74 ? 3 : 1;       // altın sarı, bronz turuncu-kahve
    }
    public static string LastStar;
    public static string StarAt(Frame f, UnitBar u) { Star(f, u.X, u.Y); return LastStar; }
}

// Bir birimin küçültülmüş resmi: can barının altındaki 132x132 px, 3'er piksellik 44x44 hücre (RGB).
// V: hücre görünüyor mu (eşya simgesi ve ekran dışı değil). F: hücre birime mi ait (arka plan çıkarılınca kalan)
class UnitPic
{
    public const int N = 44, Step = 3, OffX = -34, OffY = 9;
    public byte[] C = new byte[N * N * 3];
    // M: birim olabilir de olmayabilir de (zeminden az farklı ya da gölge gibi duran hücre): koyu ve gri giysiler buraya düşüyor
    public bool[] V = new bool[N * N], F = new bool[N * N], M = new bool[N * N];
    public string Id;
    public int Count;
    public static UnitPic Of(Frame f, int bx, int by, bool maskItems = true)
    {
        var p = new UnitPic();
        for (int cy = 0; cy < N; cy++) for (int cx = 0; cx < N; cx++)
        {
            int r = 0, g = 0, b = 0, n = 0;
            for (int dy = 0; dy < Step; dy++) for (int dx = 0; dx < Step; dx++)
            {
                int x = bx + OffX + cx * Step + dx, y = by + OffY + cy * Step + dy;
                if (x < 0 || y < 0 || x >= Frame.W || y >= Frame.H) continue;
                var c = f.At(x, y); r += c.r; g += c.g; b += c.b; n++;
            }
            if (n == 0) continue;
            int i = cy * N + cx; p.C[i * 3] = (byte)(r / n); p.C[i * 3 + 1] = (byte)(g / n); p.C[i * 3 + 2] = (byte)(b / n); p.V[i] = p.F[i] = true;
        }
        if (maskItems) { int items = Items(f, bx, by); for (int k = 0; k < items; k++) p.Hide(-10 + k * 26, 8, 28, 40); } // simge + altındaki yük sayısı
        return p;
    }
    // Barın altında yan yana duran eşya simgesi sayısı (26 px, siyah çerçeveli)
    static int Items(Frame f, int bx, int by)
    {
        int k = 0;
        for (; k < 3; k++)
        {
            int x0 = bx - 10 + k * 26, dark = 0, n = 0;
            for (int y = by + 13; y < by + 34; y += 2) { int best = 765; for (int x = x0 - 1; x <= x0 + 1; x++) { var c = f.At(Math.Max(0, x), y); best = Math.Min(best, c.r + c.g + c.b); } if (best < 60) dark++; n++; }
            if (dark * 10 < n * 8) break;
        }
        return k;
    }
    // Aynı resim, başka parlaklıkta (yüzde)
    public UnitPic Lit(int percent)
    {
        if (percent == 100) return this; var p = new UnitPic { Id = Id, Count = Count, V = V, F = F, M = M };
        for (int i = 0; i < C.Length; i++) p.C[i] = (byte)Math.Min(255, C[i] * percent / 100);
        return p;
    }
    // Bara göre verilen alanı (px) yok say
    public void Hide(int x, int y, int w, int h)
    {
        for (int cy = 0; cy < N; cy++) for (int cx = 0; cx < N; cx++)
        {
            int px = OffX + cx * Step + 1, py = OffY + cy * Step + 1;
            if (px >= x && px < x + w && py >= y && py < y + h) V[cy * N + cx] = F[cy * N + cx] = false;
        }
    }
    // Aynı yerin boş hâliyle farkı al: sadece değişen hücreler birimdir. Birimin hücre sayısını döndürür
    public int Subtract(UnitPic empty, int min = 60)
    {
        var d = new bool[N * N]; Array.Clear(M);
        for (int i = 0; i < N * N; i++)
        {
            if (!V[i]) continue;
            if (!empty.V[i]) { d[i] = true; continue; }
            int r = C[i * 3], g = C[i * 3 + 1], b = C[i * 3 + 2], er = empty.C[i * 3], eg = empty.C[i * 3 + 1], eb = empty.C[i * 3 + 2];
            int df = Math.Abs(r - er) + Math.Abs(g - eg) + Math.Abs(b - eb); M[i] = df >= UnitMatch.Soft;
            if (df < min) continue;
            // Gölge ya da ışık huzmesi: zeminin aynı rengi, sadece daha koyu/açık
            float k = (r * er + g * eg + b * eb) / (float)Math.Max(1, er * er + eg * eg + eb * eb);
            if (k is > 0.45f and < 1.5f && Math.Abs(r - k * er) + Math.Abs(g - k * eg) + Math.Abs(b - k * eb) < 26) continue;
            d[i] = true;
        }
        // Tek tük hücreler (ışık, yaprak) birim değildir: komşusu az olanı at
        var m = new bool[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            int k = 0; if (d[y * N + x]) for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int yy = y + dy, xx = x + dx; if (yy >= 0 && xx >= 0 && yy < N && xx < N && d[yy * N + xx]) k++; }
            m[y * N + x] = k >= 4;
        }
        // Birbirine yakın (2 hücre) parçaları grupla; barın altındaki orta sütuna değen gruplar birimdir, kenardakiler komşu/yaprak
        var grp = new int[N * N]; int id = 0; var st = new Stack<int>(); Count = 0; Array.Clear(F);
        for (int i0 = 0; i0 < N * N; i0++)
        {
            if (!m[i0] || grp[i0] != 0) continue;
            id++; var cells = new List<int>(); int mid = 0; st.Push(i0); grp[i0] = id;
            while (st.Count > 0)
            {
                int i = st.Pop(), x = i % N, y = i / N; cells.Add(i); if (x is >= 14 and <= 30 && y < 34) mid++;
                for (int dy = -2; dy <= 2; dy++) for (int dx = -2; dx <= 2; dx++) { int xx = x + dx, yy = y + dy; if (xx < 0 || yy < 0 || xx >= N || yy >= N) continue; int j = yy * N + xx; if (m[j] && grp[j] == 0) { grp[j] = id; st.Push(j); } }
            }
            if (cells.Count < 12 || mid * 4 < cells.Count) continue;
            foreach (var i in cells) F[i] = true; Count += cells.Count;
        }
        return Count;
    }
}

static class UnitMatch
{
    public static int Cap = 150, R = 5, Pen = 3, B = 4, Soft = 24, SoftPen = 20;
    // İki birim ne kadar farklı: 0 aynı, 1 hiç benzemiyor. İki yönde de bakılır (biri diğerinin parçası olmasın)
    public static float Score(UnitPic a, UnitPic b) => (Way(a, b) + Way(b, a)) / 2;
    // Zemini bilinmeyen birim: sadece şablonun parçaları karede var mı diye bakılır (daha sıkı eşikle kullanılmalı)
    public static float ScoreRaw(UnitPic tpl, UnitPic raw) => Way(tpl, raw);
    // a'nın 4x4 hücrelik parçalarının her biri b'de yakınında (±5 hücre = 15 px) en benzeyen yeri bulur:
    // duruş/animasyon değişse de parçalar bulunur; uzağa gitmenin küçük bir cezası var
    static float Way(UnitPic a, UnitPic b)
    {
        const int N = UnitPic.N; long sum = 0; int cells = 0;
        var ix = new int[B * B];
        for (int by = 0; by + B <= N; by += B) for (int bx = 0; bx + B <= N; bx += B)
        {
            int n = 0;
            for (int y = by; y < by + B; y++) for (int x = bx; x < bx + B; x++) if (a.F[y * N + x]) ix[n++] = y * N + x;
            if (n < B * B / 3) continue;
            int best = int.MaxValue, seen = 0;
            for (int dy = -R; dy <= R; dy++) for (int dx = -R; dx <= R; dx++)
            {
                int s = 0, m = 0;
                for (int k = 0; k < n; k++)
                {
                    int i = ix[k], x = i % N + dx, y = i / N + dy;
                    if (x < 0 || y < 0 || x >= N || y >= N) continue;
                    int j = y * N + x; if (!b.V[j]) continue; // orası eşya simgesinin altında: bilinmiyor
                    m++;
                    int soft = 0; if (!b.F[j]) { if (!b.M[j]) { s += Cap; continue; } soft = SoftPen; }
                    s += Math.Min(Cap, soft + Math.Abs(a.C[i * 3] - b.C[j * 3]) + Math.Abs(a.C[i * 3 + 1] - b.C[j * 3 + 1]) + Math.Abs(a.C[i * 3 + 2] - b.C[j * 3 + 2]));
                }
                if (m * 3 < n * 2) continue;
                s = s / m + Pen * (Math.Abs(dx) + Math.Abs(dy)); seen++;
                if (s < best) best = s;
            }
            if (seen == 0) continue;
            sum += (long)Math.Min(best, Cap) * n; cells += n;
        }
        return cells < 40 ? 1 : sum / (float)((long)cells * Cap);
    }
}
