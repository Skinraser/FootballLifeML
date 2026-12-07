param([string]$Cpk, [string]$OutDir, [string]$DirLike = 'script/flow/Exhibition', [string]$NameLike = '')
# Minimal read-only CRI CPK reader: lists/extracts files whose directory contains $DirLike. Handles CRILAYLA compression.
Add-Type -TypeDefinition @'
using System; using System.IO; using System.Text; using System.Collections.Generic;
public static class CpkX {
  static uint BE32(byte[] b, int o) { return (uint)(b[o] << 24 | b[o+1] << 16 | b[o+2] << 8 | b[o+3]); }
  static ushort BE16(byte[] b, int o) { return (ushort)(b[o] << 8 | b[o+1]); }
  static ulong BE64(byte[] b, int o) { return ((ulong)BE32(b, o) << 32) | BE32(b, o + 4); }
  class Col { public string Name; public int Type; public int Storage; }
  static string Str(byte[] b, int pool, uint off) { int s = pool + (int)off; int e = s; while (b[e] != 0) e++; return Encoding.UTF8.GetString(b, s, e - s); }
  public static List<Dictionary<string, object>> ParseUtf(byte[] b, int start) {
    if (b[start] != '@' || b[start+1] != 'U' || b[start+2] != 'T' || b[start+3] != 'F') throw new Exception("not @UTF (encrypted?)");
    int bs = start + 8;
    uint rowsOff = BE32(b, start + 8), strOff = BE32(b, start + 12), dataOff = BE32(b, start + 16);
    int ncol = BE16(b, start + 0x18), rowLen = BE16(b, start + 0x1A); uint nrow = BE32(b, start + 0x1C);
    int pool = bs + (int)strOff; int p = start + 0x20; var cols = new List<Col>();
    var consts = new Dictionary<string, object>();
    for (int i = 0; i < ncol; i++) {
      byte fl = b[p++]; var c = new Col { Type = fl & 0xF, Storage = fl >> 4 }; uint no = BE32(b, p); p += 4; c.Name = Str(b, pool, no);
      if (c.Storage == 3) { object v; p += ReadVal(b, p, c.Type, pool, bs + (int)dataOff, out v); consts[c.Name] = v; }
      cols.Add(c);
    }
    var rows = new List<Dictionary<string, object>>();
    for (uint r = 0; r < nrow; r++) {
      int q = bs + (int)rowsOff + (int)r * rowLen; var row = new Dictionary<string, object>();
      foreach (var c in cols) {
        if (c.Storage == 3) row[c.Name] = consts[c.Name];
        else if (c.Storage == 5) { object v; q += ReadVal(b, q, c.Type, pool, bs + (int)dataOff, out v); row[c.Name] = v; }
      }
      rows.Add(row);
    }
    return rows;
  }
  static int ReadVal(byte[] b, int p, int t, int pool, int data, out object v) {
    switch (t) {
      case 0: v = (ulong)b[p]; return 1; case 1: v = (ulong)b[p]; return 1;
      case 2: case 3: v = (ulong)BE16(b, p); return 2;
      case 4: case 5: v = (ulong)BE32(b, p); return 4;
      case 6: case 7: v = BE64(b, p); return 8;
      case 8: v = (ulong)BE32(b, p); return 4;
      case 0xA: v = Str(b, pool, BE32(b, p)); return 4;
      case 0xB: v = new ulong[] { BE32(b, p), BE32(b, p + 4) }; return 8;
      default: throw new Exception("type " + t);
    }
  }
  public static byte[] Layla(byte[] src) {
    // CRILAYLA: "CRILAYLA", u32 uncompressed_size, u32 header_size ; compressed data runs backwards from end of block
    uint usz = BitConverter.ToUInt32(src, 8), hsz = BitConverter.ToUInt32(src, 12);
    var dst = new byte[usz + 0x100]; Array.Copy(src, src.Length - 0x100, dst, 0, 0x100);
    int inp = src.Length - 0x100 - 1, outp = (int)(usz + 0x100) - 1; int endout = 0x100; int bitpool = 0, bitsLeft = 0;
    Func<int, int> getBits = (n) => { int v = 0, outBits = 0; while (outBits < n) { if (bitsLeft == 0) { bitpool = src[inp--]; bitsLeft = 8; }
        int take = Math.Min(bitsLeft, n - outBits); v <<= take; v |= (bitpool >> (bitsLeft - take)) & ((1 << take) - 1); bitsLeft -= take; outBits += take; } return v; };
    int[] lens = { 2, 3, 5, 8 };
    while (outp >= endout) {
      if (getBits(1) != 0) {
        int off = getBits(13) + 3; int len = 3; int lv;
        for (int i = 0; i < 4; i++) { lv = getBits(lens[i]); len += lv; if (lv != (1 << lens[i]) - 1) break; if (i == 3) { do { lv = getBits(8); len += lv; } while (lv == 255); } }
        // note: the exact extension rule follows the reference decoder: after 2,3,5 bit vlevels, 8-bit levels repeat while 255
        for (int i = 0; i < len; i++) { dst[outp] = dst[outp + off]; outp--; }
      } else dst[outp--] = (byte)getBits(8);
    }
    return dst;
  }
  public static string Run(string cpk, string outDir, string dirLike, string nameLike) {
    var sb = new StringBuilder(); var fs = new FileStream(cpk, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
    var head = new byte[0x800]; fs.Read(head, 0, head.Length);
    var hrows = ParseUtf(head, 0x10); var h = hrows[0];
    ulong tocOff = (ulong)h["TocOffset"]; ulong contentOff = h.ContainsKey("ContentOffset") ? (ulong)h["ContentOffset"] : 0;
    var th = new byte[0x20]; fs.Position = (long)tocOff; fs.Read(th, 0, 0x20);
    uint tsz = BitConverter.ToUInt32(th, 8); var toc = new byte[tsz + 0x20]; fs.Position = (long)tocOff; fs.Read(toc, 0, toc.Length);
    var rows = ParseUtf(toc, 0x10);
    sb.AppendLine("files in TOC: " + rows.Count + " tocOffset=" + tocOff + " contentOffset=" + contentOff);
    ulong baseOff = tocOff < contentOff ? tocOff : contentOff; int n = 0;
    foreach (var r in rows) {
      string dir = r.ContainsKey("DirName") ? (string)r["DirName"] : "", name = (string)r["FileName"];
      if (dir.IndexOf(dirLike, StringComparison.OrdinalIgnoreCase) < 0) continue;
      if (nameLike != "" && name.IndexOf(nameLike, StringComparison.OrdinalIgnoreCase) < 0) continue;
      ulong fsz = (ulong)r["FileSize"], xsz = r.ContainsKey("ExtractSize") ? (ulong)r["ExtractSize"] : fsz, fo = (ulong)r["FileOffset"] + baseOff;
      var data = new byte[fsz]; fs.Position = (long)fo; fs.Read(data, 0, data.Length);
      if (fsz != xsz && data.Length > 8 && Encoding.ASCII.GetString(data, 0, 8) == "CRILAYLA") data = Layla(data);
      string path = Path.Combine(outDir, dir.Replace('/', '_'), name); Directory.CreateDirectory(Path.GetDirectoryName(path)); File.WriteAllBytes(path, data); n++;
      sb.AppendLine(dir + "/" + name + "  " + fsz + " -> " + data.Length);
    }
    sb.AppendLine("extracted " + n); return sb.ToString();
  }
}
'@
[CpkX]::Run($Cpk, $OutDir, $DirLike, $NameLike)
