# Fixed-font digit reader for the FL26 "personal game records" screen (1280x720 reference layout).
# Each value cell is cut into characters (connected components of bright pixels) and every character is
# classified by nearest template (learned from labelled screenshots, stored in glyph_templates.json).
Add-Type -AssemblyName System.Drawing
if (-not ('GlyphReader' -as [type])) {
Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices; using System.Linq;
public class Glyph { public int X, Y, W, H; public float[] F; }
public static class GlyphReader {
  public const int GW = 12, GH = 18;
  public static List<string> LabelsT = new List<string>(); public static List<float[]> FeatT = new List<float[]>();
  static byte[] Lum(Bitmap src, out int w, out int h) {
    var r = new Rectangle(0, 0, src.Width, src.Height);
    var d = src.LockBits(r, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
    byte[] buf = new byte[d.Stride * d.Height]; Marshal.Copy(d.Scan0, buf, 0, buf.Length); src.UnlockBits(d);
    w = src.Width; h = src.Height; byte[] l = new byte[w * h];
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int p = y * d.Stride + x * 4; l[y * w + x] = (byte)((buf[p] * 29 + buf[p + 1] * 150 + buf[p + 2] * 77) >> 8); }
    return l;
  }
  // cell given in 1280x720 reference coordinates
  public static List<Glyph> Segment(Bitmap src, int cx, int cy, int cw, int ch, int thr) {
    int W, H; byte[] l = Lum(src, out W, out H); double sx = W / 1280.0, sy = H / 720.0;
    int x0 = (int)(cx * sx), y0 = (int)(cy * sy), x1 = Math.Min(W, (int)((cx + cw) * sx)), y1 = Math.Min(H, (int)((cy + ch) * sy));
    int w = x1 - x0, h = y1 - y0; bool[] m = new bool[w * h];
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) m[y * w + x] = l[(y0 + y) * W + x0 + x] >= thr;
    int[] lab = new int[w * h]; int n = 0; var res = new List<Glyph>();
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) {
      if (!m[y * w + x] || lab[y * w + x] != 0) continue;
      n++; var st = new Stack<int>(); st.Push(y * w + x); lab[y * w + x] = n; int minx = x, maxx = x, miny = y, maxy = y, area = 0;
      while (st.Count > 0) { int p = st.Pop(); int py = p / w, px = p % w; area++; if (px < minx) minx = px; if (px > maxx) maxx = px; if (py < miny) miny = py; if (py > maxy) maxy = py;
        for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++) { int qx = px + dx, qy = py + dy; if (qx < 0 || qy < 0 || qx >= w || qy >= h) continue; int q = qy * w + qx; if (m[q] && lab[q] == 0) { lab[q] = n; st.Push(q); } } }
      int gw = maxx - minx + 1, gh = maxy - miny + 1; if (area < 4 || gh < 3) continue;
      // normalise the bounding box to GW x GH (area average of the mask)
      float[] f = new float[GW * GH + 2];
      for (int gy = 0; gy < GH; gy++) for (int gx = 0; gx < GW; gx++) {
        int ax = minx + gx * gw / GW, bx = Math.Max(ax + 1, minx + (gx + 1) * gw / GW), ay = miny + gy * gh / GH, by = Math.Max(ay + 1, miny + (gy + 1) * gh / GH);
        int c = 0, t = 0; for (int yy = ay; yy < by && yy <= maxy; yy++) for (int xx = ax; xx < bx && xx <= maxx; xx++) { t++; if (lab[yy * w + xx] == n) c++; }
        f[gy * GW + gx] = t == 0 ? 0 : (float)c / t; }
      f[GW * GH] = Math.Min(2f, (float)gw / gh); f[GW * GH + 1] = Math.Min(1.2f, (float)gh / (H * 0.05f));   // aspect and height relative to the screen
      res.Add(new Glyph { X = minx, Y = miny, W = gw, H = gh, F = f });
    }
    return res.OrderBy(g => g.X).ToList();
  }
  public static void Clear() { LabelsT.Clear(); FeatT.Clear(); }
  public static void Add(string label, float[] f) { LabelsT.Add(label); FeatT.Add(f); }
  public static string Classify(float[] f, out double dist) {
    double best = double.MaxValue; string bl = "?";
    for (int i = 0; i < FeatT.Count; i++) { double s = 0; var t = FeatT[i];
      for (int k = 0; k < f.Length - 2; k++) { double d = f[k] - t[k]; s += d * d; }
      double a = (f[f.Length - 2] - t[f.Length - 2]) * 4; double hh = (f[f.Length - 1] - t[f.Length - 1]) * 4; s += a * a + hh * hh;
      if (s < best) { best = s; bl = LabelsT[i]; } }
    dist = best; return bl;
  }
}
'@ -ReferencedAssemblies System.Drawing
}

# value cell geometry on the 1280x720 reference screen
$script:RowNames = 'goals','pens','setpiece_goals','assists','shots','passes','crosses','fouls','free_kicks','corners','interceptions','minutes','touches','dribble_m','speed_kmh','tackles','clearances'
$script:RowY0 = 146; $script:RowStep = 28
$script:CellX = 672; $script:CellW = 154; $script:CellH = 24      # stops before the panel's bright divider at x~830
