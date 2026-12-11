# NATIVE squad writer (no Cheat Engine): reads/writes the FL27 player table through ReadProcessMemory / WriteProcessMemory.
# Same layout and field logic as two_clubs.lua (verified there); THIS SCRIPT IS NOT TESTED AGAINST A RUNNING GAME YET (written 2026-11-24,
# the game was not running).  First use: run with -ReadOnly and compare with two_clubs.lua / the in-game names.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File native_squad.ps1 -SquadJson squad.json [-ReadOnly] [-Log native_squad.log]
#   (needs an ELEVATED process: the game runs as administrator)
#
# squad.json format: see APP_INTEGRATION_CONTRACT.md.  Home -> player ids 186535..186564, away -> 186565..186594 (App Test Clubs 01/02).
# Exit codes: 0 ok | 1 game not running | 2 not elevated | 3 player table not found | 4 write/verify failed | 5 bad json
param([string]$SquadJson = '', [switch]$ReadOnly, [switch]$Names, [string]$ExtraNames = '', [switch]$AndNames, [string]$Log = 'C:\Games\spfl26\FL26CE\native_squad.log', [int]$HomeBaseId = 186775, [int]$AwayBaseId = 186805)     # the first two clubs of "App Test League" (before 2026-12-02: 186535 / 186565)
$ErrorActionPreference = 'Stop'
function L($m) { $line = "$(Get-Date -f HH:mm:ss) $m"; Add-Content -Path $Log -Value $line -Encoding UTF8; Write-Output $line }
# where the player table and the two club records were found last time (native_cache.json beside the log); every use is checked by reading
$cacheFile = Join-Path (Split-Path $Log -Parent) 'native_cache.json'
$cache = $null; if (Test-Path $cacheFile) { try { $cache = Get-Content $cacheFile -Raw | ConvertFrom-Json } catch { $cache = $null } }
function Save-Cache([hashtable]$more) {
  $o = [ordered]@{}; if ($script:cache) { foreach ($p in $script:cache.PSObject.Properties) { $o[$p.Name] = $p.Value } }
  foreach ($k in $more.Keys) { $o[$k] = $more[$k] }
  $script:cache = [pscustomobject]$o
  try { $script:cache | ConvertTo-Json -Depth 4 | Set-Content $cacheFile -Encoding UTF8 } catch { $null = $_ }
}

$isAdmin = (New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { L 'not elevated'; exit 2 }

$nsCode = @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Text;
public class NativeSquad {
  [DllImport("kernel32.dll", SetLastError = true)] static extern IntPtr OpenProcess(uint acc, bool inh, int pid);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool CloseHandle(IntPtr h);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte[] buf, int n, out IntPtr rd);
  [DllImport("kernel32.dll", SetLastError = true)] static extern bool WriteProcessMemory(IntPtr h, IntPtr a, byte[] buf, int n, out IntPtr wr);
  [StructLayout(LayoutKind.Sequential)] struct MBI { public IntPtr Base, AllocBase; public uint AllocProt; public IntPtr Size; public uint State, Prot, Type; }
  [DllImport("kernel32.dll")] static extern IntPtr VirtualQueryEx(IntPtr h, IntPtr a, out MBI m, IntPtr len);

  const int STRIDE = 380;
  static readonly int[][] ABIL = new int[][]{ new[]{3,0},new[]{4,0},new[]{4,7},new[]{4,14},new[]{4,21},new[]{8,0},new[]{8,7},new[]{8,14},new[]{8,21},new[]{12,0},new[]{12,7},new[]{12,14},new[]{12,21},new[]{16,0},new[]{16,7},new[]{16,14},new[]{16,21},new[]{20,0},new[]{20,7},new[]{20,14},new[]{20,21},new[]{24,0},new[]{24,7},new[]{24,14},new[]{24,21} };
  IntPtr h; public long TableLo, TableHi; public string Info = "";

  public bool Open(int pid) { h = OpenProcess(0x0010 | 0x0020 | 0x0008 | 0x0400, false, pid); return h != IntPtr.Zero; }  // VM_READ|VM_WRITE|VM_OPERATION|QUERY_INFORMATION
  public void Close() { if (h != IntPtr.Zero) CloseHandle(h); h = IntPtr.Zero; }
  public byte[] Read(long addr, int n) { byte[] b = new byte[n]; IntPtr rd; if (!ReadProcessMemory(h, (IntPtr)addr, b, n, out rd) || (int)rd != n) return null; return b; }
  public bool Write(long addr, byte[] b) { IntPtr wr; return WriteProcessMemory(h, (IntPtr)addr, b, b.Length, out wr) && (int)wr == b.Length; }
  uint U32(long a) { var b = Read(a, 4); return b == null ? 0xFFFFFFFF : BitConverter.ToUInt32(b, 0); }

  static bool Printable(byte[] b) { int n = 0; foreach (var c in b) { if (c == 0) break; if (c < 32) return false; n++; } return n >= 2; }
  public uint RecId(long rec) { uint a = U32(rec + 0x10), b = U32(rec + 0x14); return (a == b && a > 0 && a < 0x1000000) ? a : 0; }
  public string Str(long addr, int max) { var b = Read(addr, max); if (b == null) return null; int n = 0; while (n < max && b[n] != 0) n++; return Encoding.UTF8.GetString(b, 0, n); }
  bool RecOk(long rec) { if (RecId(rec) == 0) return false; var nm = Read(rec + 0x18, 0x3D); return nm != null && Printable(nm); }

  // scan writable committed regions for the pair (id,id); validate as a player record
  public long FindSeed(uint id) { return FindSeed(id, 0, long.MaxValue); }
  public long FindSeed(uint id, long lo, long hi) {
    long addr = 0; MBI m; int chunk = 4 << 20; byte[] buf = new byte[chunk + 8];
    while (VirtualQueryEx(h, (IntPtr)addr, out m, (IntPtr)Marshal.SizeOf(typeof(MBI))) != IntPtr.Zero) {
      long b0 = (long)m.Base, sz = (long)m.Size; addr = b0 + sz; if (sz <= 0) break;
      if (addr <= lo) continue; if (b0 >= hi) break;
      bool writable = (m.Prot & 0x04) != 0 || (m.Prot & 0x08) != 0 || (m.Prot & 0x40) != 0 || (m.Prot & 0x80) != 0;
      if (m.State != 0x1000 || !writable || (m.Prot & 0x100) != 0) continue;
      for (long off = 0; off < sz; off += chunk) {
        if (b0 + off + chunk <= lo || b0 + off >= hi) continue;
        int n = (int)Math.Min(chunk + 8, sz - off); IntPtr rd;
        if (!ReadProcessMemory(h, (IntPtr)(b0 + off), buf, n, out rd) || (int)rd < 8) continue;
        int lim = (int)rd - 8;
        unsafe { fixed (byte* p = buf) { for (int i = 0; i <= lim; i += 4) { if (*(uint*)(p + i) == id && *(uint*)(p + i + 4) == id) { long rec = b0 + off + i - 0x10; if (RecOk(rec)) return rec; } } } }
      }
    }
    return 0;
  }

  // bounds of the id-sorted run of records around seed
  public bool Bounds(long seed) {
    long lo = seed, hi = seed; uint prev = RecId(seed);
    while (true) { long r = lo - STRIDE; if (!RecOk(r)) break; uint id = RecId(r); if (id >= prev) break; lo = r; prev = id; }
    prev = RecId(seed);
    while (true) { long r = hi + STRIDE; if (!RecOk(r)) break; uint id = RecId(r); if (id <= prev) break; hi = r; prev = id; }
    TableLo = lo; TableHi = hi; return true;
  }
  public long FindRec(uint id) {
    long a = 0, b = (TableHi - TableLo) / STRIDE;
    while (a <= b) { long mid = (a + b) / 2; long rec = TableLo + mid * STRIDE; uint v = RecId(rec); if (v == id) return rec; if (v == 0) return 0; if (v < id) a = mid + 1; else b = mid - 1; }
    return 0;
  }
  // The table moves by a few MB from one start of the game to the next: a window round the last run's address takes a second or
  // two, the whole memory 40 s. Then the high addresses (where it has always been), and only then everything.
  // Anywhere but the last resort, a find counts only if the run of records round it is a whole table.
  public string Where = "";
  bool TryRange(uint id, long lo, long hi) { long s = FindSeed(id, lo, hi); if (s == 0) return false; Bounds(s); return (TableHi - TableLo) / STRIDE >= 1000; }
  public bool Locate(uint knownId) { return Locate(knownId, 0, 0); }
  public bool Locate(uint knownId, long hintLo, long hintHi) {
    if (hintLo > 0x10000000 && hintHi > hintLo && TryRange(knownId, hintLo - 0x10000000, hintHi + 0x10000000)) { Where = "near the last run's"; return true; }
    if (TryRange(knownId, 0x7FF000000000L, long.MaxValue)) { Where = "in high memory"; return true; }
    long s = FindSeed(knownId); if (s == 0) return false; Bounds(s); Where = "in a full scan"; return true;
  }
  // a table found by an earlier run: trusted only if both ends and the record of knownId still read as player records (id,id)
  public bool UseTable(long lo, long hi, uint knownId) {
    if (lo <= 0 || hi <= lo || (hi - lo) % STRIDE != 0) return false;
    if (!RecOk(lo) || !RecOk(hi)) return false;
    TableLo = lo; TableHi = hi; long r = FindRec(knownId); return r != 0 && RecOk(r);
  }

  public string Describe(long rec) { return RecId(rec) + " '" + Str(rec + 0x18, 0x3D) + "' / '" + Str(rec + 0x55, 0x3D) + "' pos " + Pos(rec); }
  public int Pos(long rec) { return (int)((U32(rec - 0x20 + 4) >> 28) & 0xF); }

  static byte[] Padded(string s, int n) { byte[] r = new byte[n]; var b = Encoding.UTF8.GetBytes(s); int k = Math.Min(b.Length, n - 1); Array.Copy(b, r, k); return r; }
  // write one player: name/short (UTF-8), position nibble, 25 abilities (7 bits each). The record's part holding them (from
  // rec-0x20 to the end of the third name, rec+0xCF) is read once, changed here and written once: a call into the game for
  // every field (about 60 a player) took about 6 s a side.
  const int SPAN = 0x20 + 0x92 + 0x3D;
  public bool WritePlayer(long rec, string name, string shortName, int pos, int[] abil) {
    long D = rec - 0x20;
    byte[] r = Read(D, SPAN); if (r == null) return false;
    Padded(name, 0x3D).CopyTo(r, 0x20 + 0x18);
    Padded(shortName, 0x3D).CopyTo(r, 0x20 + 0x55);
    Padded(shortName, 0x3D).CopyTo(r, 0x20 + 0x92);
    if (abil != null && abil.Length == 25) {
      for (int i = 0; i < 25; i++) {
        uint val = (uint)Math.Max(0, Math.Min(127, abil[i]));
        if (i == 0) r[3] = (byte)((r[3] & 0x80) | (int)val);
        else { uint old = BitConverter.ToUInt32(r, ABIL[i][0]); uint mask = 0x7Fu << ABIL[i][1]; BitConverter.GetBytes((old & ~mask) | (val << ABIL[i][1])).CopyTo(r, ABIL[i][0]); }
      }
    }
    uint w = BitConverter.ToUInt32(r, 4); BitConverter.GetBytes((w & 0x0FFFFFFF) | ((uint)(pos & 0xF) << 28)).CopyTo(r, 4);
    return Write(D, r);
  }
  // a whole side in compiled code (PowerShell calling in for every player took about 7 s a side): each player is written and
  // read back; returns null, or what went wrong.  abil holds 25 values a player, one player after another.
  public string WriteSide(uint[] ids, string[] names, string[] shorts, int[] pos, int[] abil) {
    for (int p = 0; p < ids.Length; p++) {
      long rec = FindRec(ids[p]); if (rec == 0) return "placeholder id " + ids[p] + " not in the table";
      int[] a = new int[25]; Array.Copy(abil, p * 25, a, 0, 25);
      if (!WritePlayer(rec, names[p], shorts[p], pos[p], a)) return "write failed for id " + ids[p];
      byte[] r = Read(rec - 0x20, SPAN); if (r == null) return "verify failed for id " + ids[p] + ": not readable";
      int n = 0; while (n < 0x3D && r[0x20 + 0x18 + n] != 0) n++;
      string back = Encoding.UTF8.GetString(r, 0x20 + 0x18, n);
      int[] got = new int[25]; got[0] = r[3] & 0x7F;
      for (int i = 1; i < 25; i++) got[i] = (int)((BitConverter.ToUInt32(r, ABIL[i][0]) >> ABIL[i][1]) & 0x7F);
      if (back != Encoding.UTF8.GetString(Padded(names[p], 0x3D)).TrimEnd('\0')) return "verify failed for id " + ids[p] + ": '" + back + "'";
      for (int i = 0; i < 25; i++) if (got[i] != Math.Max(0, Math.Min(127, a[i]))) return "verify failed for id " + ids[p] + ": ability " + i;
    }
    return null;
  }
  // ---- club records (FL27 layout, 2026-11-13: squad list of 30 x {marker, player id} 0x548 bytes BEFORE the name, 3-letter code at name+0x46)
  // ONE pass over the game's writable memory for several zero-terminated strings (a pass costs about 40 s, mostly reading the memory)
  public Dictionary<string, List<long>> FindStrings(string[] strs) { return FindStrings(strs, 0, long.MaxValue); }
  // the same, only in the part of memory between lo and hi (the club records moved by a few MB between two runs: a window round
  // the last run's addresses takes a second or two, the whole memory 40 s)
  public Dictionary<string, List<long>> FindStrings(string[] strs, long lo, long hi) {
    var pats = new List<byte[]>(); var res = new Dictionary<string, List<long>>(); bool[] first = new bool[256]; int maxLen = 1;
    foreach (var s in strs) { var b = Encoding.UTF8.GetBytes(s + "\0"); pats.Add(b); res[s] = new List<long>(); first[b[0]] = true; if (b.Length > maxLen) maxLen = b.Length; }
    long addr = 0; MBI m; int chunk = 4 << 20; byte[] buf = new byte[chunk + maxLen];
    while (VirtualQueryEx(h, (IntPtr)addr, out m, (IntPtr)Marshal.SizeOf(typeof(MBI))) != IntPtr.Zero) {
      long b0 = (long)m.Base, sz = (long)m.Size; addr = b0 + sz; if (sz <= 0) break;
      if (addr <= lo) continue; if (b0 >= hi) break;
      bool writable = (m.Prot & 0x04) != 0 || (m.Prot & 0x08) != 0 || (m.Prot & 0x40) != 0 || (m.Prot & 0x80) != 0;
      if (m.State != 0x1000 || !writable || (m.Prot & 0x100) != 0) continue;
      for (long off = 0; off < sz; off += chunk) {
        if (b0 + off + chunk <= lo || b0 + off >= hi) continue;
        int n = (int)Math.Min(chunk + maxLen, sz - off); IntPtr rd;
        if (!ReadProcessMemory(h, (IntPtr)(b0 + off), buf, n, out rd) || (int)rd < maxLen) continue;
        int lim = (int)rd - maxLen;
        unsafe { fixed (byte* p = buf) { for (int i = 0; i <= lim; i++) {
          if (!first[p[i]]) continue;
          for (int j = 0; j < pats.Count; j++) { var pat = pats[j]; if (p[i] != pat[0]) continue; int k = 1; while (k < pat.Length && p[i + k] == pat[k]) k++; if (k == pat.Length) res[strs[j]].Add(b0 + off + i); }
        } } }
      }
    }
    return res;
  }
  // how many of the 30 squad entries 0x548 bytes before a club name are {one marker (non-zero, low 16 bits zero), a player id}: the
  // rule two_clubs.lua used on FL27 (the ids are the club's own, whatever they are); a real club record has 10 or more
  public int ClubEntries(long nameAddr) {
    long list = nameAddr - 0x548; uint m0 = U32(list); if (m0 == 0 || m0 == 0xFFFFFFFF || (m0 & 0xFFFF) != 0) return 0;
    int valid = 0;
    for (int i = 0; i < 30; i++) { uint d0 = U32(list + i * 8), d1 = U32(list + i * 8 + 4); if (d0 == m0 && d1 > 0 && d1 < 0x1000000) valid++; }
    return valid;
  }
  public string FirstIds(long nameAddr) { var s = new StringBuilder(); for (int i = 0; i < 3; i++) s.Append(U32(nameAddr - 0x548 + i * 8).ToString("X")).Append('/').Append(U32(nameAddr - 0x548 + i * 8 + 4)).Append(' '); return s.ToString(); }
  public string Code(long nameAddr) { var b = Read(nameAddr + 0x46, 3); return b == null ? null : Encoding.ASCII.GetString(b); }
  public bool WriteClub(long nameAddr, string name, string code, out string note) {
    note = ""; byte[] nb = Encoding.UTF8.GetBytes(name); int k = Math.Min(nb.Length, 30); byte[] w = new byte[k + 1]; Array.Copy(nb, w, k);
    bool ok = Write(nameAddr, w);
    var cur = Read(nameAddr + 0x46, 3);
    bool codeOk = cur != null; if (codeOk) foreach (var c in cur) if (!((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))) codeOk = false;
    if (codeOk && !string.IsNullOrEmpty(code)) ok &= Write(nameAddr + 0x46, Encoding.ASCII.GetBytes(code.PadRight(3, 'X').Substring(0, 3)));
    else note = "code field not written (it did not look like a 3-letter code)";
    return ok;
  }
  public int[] ReadAbil(long rec) {
    long D = rec - 0x20; int[] v = new int[25];
    for (int i = 0; i < 25; i++) { if (i == 0) { var b = Read(D + 3, 1); v[i] = b == null ? -1 : (b[0] & 0x7F); } else { uint w = U32(D + ABIL[i][0]); v[i] = (int)((w >> ABIL[i][1]) & 0x7F); } }
    return v;
  }
}
'@
$cp = New-Object System.CodeDom.Compiler.CompilerParameters; $cp.CompilerOptions = '/unsafe'; Add-Type -TypeDefinition $nsCode -CompilerParameters $cp

$g = Get-Process -Name 'FL_2027' -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $g) { L 'game not running'; exit 1 }
$ns = New-Object NativeSquad
if (-not $ns.Open($g.Id)) { L "OpenProcess failed (pid $($g.Id))"; exit 1 }
try {
  if ($Names) {
    # -Names: only the two clubs' names and 3-letter codes (run AFTER the clubs are selected: the lists are sorted by name).
    # Each club record is found by its current name (the placeholder, or the name written last time) and checked by its squad list.
    if (-not $SquadJson) { L 'club names need -SquadJson'; exit 5 }
    $sq = Get-Content $SquadJson -Raw -Encoding UTF8 | ConvertFrom-Json
    $t0 = Get-Date
    # -ExtraNames "home|away": the two names as the runner read them off the club list (OCR; the placeholder names of a new league)
    $extra = @($ExtraNames -split '\|' | ForEach-Object { $_.Trim() }); while ($extra.Count -lt 2) { $extra += '' }
    $want = @('App Test League 01', 'App Test League 02', 'App Test Clubs 01', 'App Test Clubs 02', $extra[0], $extra[1], [string]$sq.home.name, [string]$sq.away.name) | Where-Object { $_ } | Select-Object -Unique
    # the clubs' records sat at the same addresses in earlier runs: a cached address counts if it still holds one of the names and a squad list
    $hits = @{}; foreach ($w in $want) { $hits[$w] = New-Object System.Collections.Generic.List[long] }
    $fromCache = 0
    foreach ($a in @($cache.homeClub) + @($cache.awayClub)) {
      if (-not $a) { continue }
      $cur = $ns.Str([int64]$a, 0x3D)
      if ($cur -and $hits.ContainsKey($cur) -and $ns.ClubEntries([int64]$a) -ge 10) { $hits[$cur].Add([int64]$a); $fromCache++ }
    }
    if ($fromCache -lt 2) {
      # moved since the last run (a few MB): look in a window round where they were before the whole memory
      $old = @(@($cache.homeClub) + @($cache.awayClub) | Where-Object { $_ })
      $hits = $null
      if ($old.Count -gt 0) {
        $lo = [int64]($old | Measure-Object -Minimum).Minimum - 0x10000000; $hi = [int64]($old | Measure-Object -Maximum).Maximum + 0x10000000
        $hits = $ns.FindStrings([string[]]$want, $lo, $hi)
        $good = 0; foreach ($k in @($hits.Keys)) { foreach ($a in $hits[$k]) { if ($ns.ClubEntries($a) -ge 10) { $good++ } } }
        if ($good -lt 2) { $hits = $null }
      }
      if (-not $hits) { $hits = $ns.FindStrings([string[]]$want) }
      $fromCache = 0
    }
    L ("club records " + $(if ($fromCache -ge 2) { 'from the last run' } else { 'scanned in one memory pass' }) + (" in {0:N1} s" -f ((Get-Date) - $t0).TotalSeconds))
    foreach ($side in @(@($sq.home, $HomeBaseId, 'App Test League 01', 'home', 'App Test Clubs 01', $extra[0]), @($sq.away, $AwayBaseId, 'App Test League 02', 'away', 'App Test Clubs 02', $extra[1]))) {
      $name = [string]$side[0].name; $code = [string]$side[0].code
      if (-not $name) { L "$($side[3]): no club name in the squad json; skipped"; continue }
      $copies = @(); $t0 = Get-Date
      foreach ($old in @($side[5], $side[2], $side[4], $name)) {
        if (-not $old -or -not $hits.ContainsKey($old)) { continue }
        foreach ($a in $hits[$old]) {
          $n = $ns.ClubEntries($a)
          L ("$($side[3]): '$old' at 0x{0:X}: {1} squad entries, list starts {2}" -f $a, $n, $ns.FirstIds($a))
          if ($n -ge 10) { $copies += $a }
        }
        if ($copies.Count -gt 0) { break }
      }
      if ($copies.Count -eq 0) { L "$($side[3]): no club record found for '$($side[2])' or '$name'"; exit 4 }
      foreach ($a in $copies) {
        $before = $ns.Str($a, 0x3D) + ' / ' + $ns.Code($a)
        $note = ''
        $hex = '0x{0:X}' -f $a
        if (-not $ns.WriteClub($a, $name, $code, [ref]$note)) { L "$($side[3]): write failed at $hex"; exit 4 }
        $after = $ns.Str($a, 0x3D) + ' / ' + $ns.Code($a)
        $extra = ''; if ($note) { $extra = " ($note)" }
        L "$($side[3]): club record $hex '$before' -> '$after'$extra"
      }
      $secs = '{0:N1}' -f ((Get-Date) - $t0).TotalSeconds
      L "$($side[3]): $($copies.Count) club record(s) renamed in $secs s"
      Save-Cache @{ ($side[3] + 'Club') = [long[]]@($copies) }
    }
    exit 0
  }
  # the player ids are the ones in the squad file (the app takes them from the world as it was built), not the parameters' defaults
  if ($SquadJson -and (Test-Path $SquadJson)) {
    try {
      $sqIds = Get-Content $SquadJson -Raw -Encoding UTF8 | ConvertFrom-Json
      if ($sqIds.home.players[0].id) { $HomeBaseId = [int]$sqIds.home.players[0].id }
      if ($sqIds.away.players[0].id) { $AwayBaseId = [int]$sqIds.away.players[0].id }
    } catch { $null = $_ }
  }
  $t0 = Get-Date
  # the table sat at the same addresses in every run so far: try the last run's before the 40 s scan
  $cached = $false
  if ($cache -and $cache.tableLo -and $cache.tableHi) { $cached = $ns.UseTable([int64]$cache.tableLo, [int64]$cache.tableHi, [uint32]$HomeBaseId) }
  if (-not $cached) {
    $hintLo = 0L; $hintHi = 0L; if ($cache -and $cache.tableLo -and $cache.tableHi) { $hintLo = [int64]$cache.tableLo; $hintHi = [int64]$cache.tableHi }
    if (-not $ns.Locate([uint32]$HomeBaseId, $hintLo, $hintHi)) { L "player table not found through id $HomeBaseId"; exit 3 }
    Save-Cache @{ tableLo = $ns.TableLo; tableHi = $ns.TableHi }
  }
  $n = ($ns.TableHi - $ns.TableLo) / 380 + 1
  $how = if ($cached) { 'from the last run' } else { 'found ' + $ns.Where }
  L ("player table 0x{0:X}..0x{1:X} ({2} records) {3} in {4:N1} s" -f $ns.TableLo, $ns.TableHi, $n, $how, ((Get-Date) - $t0).TotalSeconds)
  $rec = $ns.FindRec([uint32]$HomeBaseId); L ("placeholder 1 before: " + $ns.Describe($rec))
  # what each placeholder of the first club was before it is written over (its registered position): the game's own lineup follows its slots
  try { L ('original positions by offset (home club): ' + ((0..29 | ForEach-Object { $r0 = $ns.FindRec([uint32]($HomeBaseId + $_)); if ($r0) { '' + $_ + '=' + $ns.Pos($r0) } else { '' + $_ + '=?' } }) -join ' ')) } catch { $null = $_ }
  if ($ReadOnly -and $SquadJson -and (Test-Path $SquadJson)) {
    # read-only check against the squad file: do the players in the game's memory still have the abilities the app sent?
    try {
      $cmp = Get-Content $SquadJson -Raw -Encoding UTF8 | ConvertFrom-Json
      foreach ($side in @(@($cmp.home, $HomeBaseId, 'home'), @($cmp.away, $AwayBaseId, 'away'))) {
        $pl = @($side[0].players | Select-Object -First 30); $same = 0; $diff = 0; $first = ''
        for ($i = 0; $i -lt $pl.Count; $i++) {
          $id = if ($pl[$i].id) { [uint32]$pl[$i].id } else { [uint32]($side[1] + $i) }
          $r = $ns.FindRec($id); if (-not $r) { $diff++; continue }
          $got = $ns.ReadAbil($r); $want = [int[]]@($pl[$i].abil); $ok = $true
          for ($k = 0; $k -lt 25; $k++) { if ($got[$k] -ne [math]::Max(0, [math]::Min(127, $want[$k]))) { $ok = $false; break } }
          if ($ok) { $same++ } else { $diff++; if (-not $first) { $first = "$($pl[$i].name): memory has " + ($got -join ',') } }
        }
        L "$($side[2]): $same of $($pl.Count) players still have the squad file's abilities, $diff differ. $first"
      }
    } catch { L "ability check failed: $($_.Exception.Message)" }
    exit 0
  }
  if ($ReadOnly -or -not $SquadJson) { L 'read-only: nothing written'; exit 0 }

  $sq = Get-Content $SquadJson -Raw -Encoding UTF8 | ConvertFrom-Json
  if (-not $sq.home -or -not $sq.away) { L 'squad json needs home and away'; exit 5 }
  foreach ($side in @(@($sq.home, $HomeBaseId, 'home'), @($sq.away, $AwayBaseId, 'away'))) {
    $players = @($side[0].players | Select-Object -First 30); $base = $side[1]; $wrote = $players.Count
    $ids = New-Object uint32[] $wrote; $fullNames = New-Object string[] $wrote; $shorts = New-Object string[] $wrote; $positions = New-Object int[] $wrote; $flat = New-Object int[] ($wrote * 25)
    for ($i = 0; $i -lt $wrote; $i++) {
      $p = $players[$i]; $abil = [int[]]@($p.abil)
      if ($abil.Count -ne 25) { L "player $($p.name): abil must have 25 values"; exit 5 }
      $ids[$i] = if ($p.id) { [uint32]$p.id } else { [uint32]($base + $i) }
      $fullNames[$i] = [string]$p.name; $shorts[$i] = if ($p.short) { [string]$p.short } else { ([string]$p.name).ToUpperInvariant() }
      $positions[$i] = [int]$p.pos; [Array]::Copy($abil, 0, $flat, $i * 25, 25)
    }
    $bad = $ns.WriteSide($ids, $fullNames, $shorts, $positions, $flat)
    if ($bad) { L $bad; exit 4 }
    L "$($side[2]): wrote and verified $wrote players"
  }
  # -AndNames: the club names in this same process (a second one would compile and open everything again)
  if ($AndNames) {
    try { & $PSCommandPath -SquadJson $SquadJson -Names -Log $Log; if ($LASTEXITCODE -ne 0) { L "club names not written (exit $LASTEXITCODE)" } }
    catch { L "club names not written: $($_.Exception.Message)" }          # the squads are in: the match goes on
  }
  exit 0
} finally { $ns.Close() }
