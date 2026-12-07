# Reads discover\mem_m1/m1b/m2/m3.bin (from discover_memdiff.ps1) and lists the bytes that look like a formation setting:
# the same in m1 and m1b (stable), different in m2, different again in m3 (and m3 != m1), all values small. Not elevated.
param([string]$RunnerDir = 'C:\Games\spfl26\FL26CE', [int]$MaxValue = 40, [int]$Show = 400)
Add-Type -CompilerParameters (New-Object System.CodeDom.Compiler.CompilerParameters -Property @{ CompilerOptions = '/unsafe' }) -TypeDefinition @'
using System; using System.Collections.Generic; using System.IO;
public class Rep {
  class Rd { public BinaryReader r; public long b, n; public byte[] d; public bool Next() { if (r.BaseStream.Position >= r.BaseStream.Length) return false; b = r.ReadInt64(); n = r.ReadInt64(); d = r.ReadBytes((int)n); return true; } }
  static bool Iso(byte[] a, byte[] b, byte[] c, byte[] d, int k) { for (int j = -4; j <= 4; j++) { if (j == 0) continue; if (a[k+j] != b[k+j] || a[k+j] != c[k+j] || a[k+j] != d[k+j]) return false; } return true; }
  public static List<string> Run(string[] paths, int maxv, int show) {
    var rs = new Rd[paths.Length]; var res = new List<string>(); long total = 0;
    for (int i = 0; i < rs.Length; i++) { rs[i] = new Rd(); rs[i].r = new BinaryReader(new BufferedStream(File.OpenRead(paths[i]), 1 << 22)); }
    bool[] ok = new bool[rs.Length]; for (int i = 0; i < rs.Length; i++) ok[i] = rs[i].Next();
    while (ok[0]) {
      // advance the others to the same chunk address
      bool all = true; long a = rs[0].b;
      for (int i = 1; i < rs.Length; i++) { while (ok[i] && rs[i].b < a) ok[i] = rs[i].Next(); if (!ok[i] || rs[i].b != a || rs[i].n != rs[0].n) all = false; }
      if (all) {
        byte[] x1 = rs[0].d, x1b = rs[1].d, x2 = rs[2].d, x3 = rs[3].d;
        for (int k = 4; k < x1.Length - 4; k++) {
          if (x1[k] == x1b[k] && x2[k] != x1[k] && x3[k] != x2[k] && x3[k] != x1[k] && x1[k] <= maxv && x2[k] <= maxv && x3[k] <= maxv && Iso(x1,x1b,x2,x3,k)) { total++; if (res.Count < 200000) res.Add(string.Format("{0:X}\t{1}\t{2}\t{3}", a + k, x1[k], x2[k], x3[k])); }
        }
      }
      ok[0] = rs[0].Next();
    }
    res.Insert(0, "total candidates: " + total);
    return res;
  }
}
'@
$p = 'm1', 'm1b', 'm2', 'm3' | ForEach-Object { Join-Path $RunnerDir "discover\mem_$_.bin" }
$res = [Rep]::Run([string[]]$p, $MaxValue, $Show)
$res[0]
$res | Select-Object -Skip 1 | Set-Content (Join-Path $RunnerDir 'discover\mem_candidates.txt')
"written discover\mem_candidates.txt ($($res.Count - 1) lines)"

