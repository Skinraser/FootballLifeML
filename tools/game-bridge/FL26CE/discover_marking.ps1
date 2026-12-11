# Finds where the running game keeps an advanced instruction (tight marking and its target), by comparing its memory while the
# instruction is switched on and off in the menus. Diagnostics only, run elevated. It starts the game up to the match menu
# (nothing is kicked off or delivered), then takes commands from <work>\cmd.txt and answers in <work>\answer.txt:
#   base            keep a copy of the game's writable memory (state A: off)
#   changed         the bytes that differ from the copy become the candidates (state B: on)
#   keep a|b|other  keep the candidates that read as in state A, as in state B, or as neither (another target)
#   show [n]        the candidates, in clusters      count      find <hex>      dump <hex address> <length>
#   write <hex address> <hex bytes>      quit  (closes the game it started)
# The menu keys go through the paused runner (pause_keys.txt / pause_shot.txt), not through this script.
#   discover_marking.ps1 [-TargetPid <id>]     -TargetPid: search that process instead (no game; for checking the tool)
param([string]$GameDir = 'C:\Games\SP Football Life 2027', [string]$RunnerDir = 'C:\Games\spfl26\FL26CE', [int]$TargetPid = 0, [string]$Work = '')
$ErrorActionPreference = 'Stop'
if (-not $Work) { $Work = "$RunnerDir\discover\marking" }
New-Item -ItemType Directory -Force $Work | Out-Null
$answer = "$Work\answer.txt"; $command = "$Work\cmd.txt"
function Say([string]$text) { Set-Content "$answer.tmp" "$((Get-Date).ToString('HH:mm:ss')) $text" -Encoding UTF8; Move-Item "$answer.tmp" $answer -Force; "$((Get-Date).ToString('HH:mm:ss')) $text" | Add-Content "$Work\log.txt" -Encoding UTF8 }

Add-Type -TypeDefinition @'
using System; using System.Collections.Generic; using System.IO; using System.Runtime.InteropServices; using System.Text;
public class MemSearch {
  [StructLayout(LayoutKind.Sequential)] public struct MBI { public IntPtr Base, AllocBase; public uint AllocProtect; public ushort Partition; public IntPtr Size; public uint State, Protect, Type; }
  [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
  [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte[] b, IntPtr n, out IntPtr read);
  [DllImport("kernel32.dll")] static extern bool WriteProcessMemory(IntPtr h, IntPtr a, byte[] b, IntPtr n, out IntPtr written);
  [DllImport("kernel32.dll")] static extern IntPtr VirtualQueryEx(IntPtr h, IntPtr a, out MBI m, IntPtr n);
  IntPtr h; string work; const int Chunk = 1 << 20;
  public MemSearch(int pid, string dir) { h = OpenProcess(0x0438, false, pid); if (h == IntPtr.Zero) throw new Exception("cannot open process " + pid); work = dir; }
  string Base { get { return Path.Combine(work, "base.bin"); } }
  string Cands { get { return Path.Combine(work, "cands.bin"); } }

  // committed, writable, readable regions, a megabyte at a time
  IEnumerable<KeyValuePair<long, int>> Pieces() {
    long a = 0; MBI m;
    while (VirtualQueryEx(h, (IntPtr)a, out m, (IntPtr)Marshal.SizeOf(typeof(MBI))) != IntPtr.Zero) {
      long start = (long)m.Base, size = (long)m.Size; if (size <= 0) break;
      bool writable = (m.Protect & 0xCC) != 0 && (m.Protect & 0x100) == 0;
      if (m.State == 0x1000 && writable)
        for (long o = 0; o < size; o += Chunk) yield return new KeyValuePair<long, int>(start + o, (int)Math.Min(Chunk, size - o));
      a = start + size; if (a >= 0x7FFFFFFF0000L) break;
    }
  }
  bool Read(long a, byte[] b, int n) { IntPtr got; return ReadProcessMemory(h, (IntPtr)a, b, (IntPtr)n, out got) && (long)got == n; }

  public string Snapshot(long minFree) {
    long total = 0; var buf = new byte[Chunk];
    using (var w = new BinaryWriter(new FileStream(Base, FileMode.Create))) {
      foreach (var p in Pieces()) {
        if (!Read(p.Key, buf, p.Value)) continue;
        w.Write(p.Key); w.Write(p.Value); w.Write(buf, 0, p.Value); total += p.Value;
        if ((total & 0xFFFFFFF) < Chunk && new DriveInfo(Path.GetPathRoot(work)).AvailableFreeSpace < minFree) throw new Exception("the disk is nearly full");
      }
    }
    return "kept " + (total >> 20) + " MB";
  }
  // 10 bytes a candidate: address, value in A, value in B
  public string Changed(long limit) {
    long n = 0; var now = new byte[Chunk];
    using (var r = new BinaryReader(new FileStream(Base, FileMode.Open)))
    using (var w = new BinaryWriter(new BufferedStream(new FileStream(Cands, FileMode.Create), 1 << 20))) {
      while (r.BaseStream.Position < r.BaseStream.Length) {
        long a = r.ReadInt64(); int len = r.ReadInt32(); var was = r.ReadBytes(len);
        if (!Read(a, now, len)) continue;
        for (int i = 0; i < len; i++) if (was[i] != now[i]) { w.Write(a + i); w.Write(was[i]); w.Write(now[i]); if (++n >= limit) return "more than " + limit + " changed bytes; stopped there"; }
      }
    }
    return n + " candidates";
  }
  public string Keep(string which) {
    long n = 0, had = 0; var page = new byte[4096]; long at = -1; bool ok = false; string tmp = Cands + ".new";
    using (var r = new BinaryReader(new BufferedStream(new FileStream(Cands, FileMode.Open), 1 << 20)))
    using (var w = new BinaryWriter(new BufferedStream(new FileStream(tmp, FileMode.Create), 1 << 20))) {
      long count = r.BaseStream.Length / 10;
      for (long k = 0; k < count; k++) {
        long a = r.ReadInt64(); byte va = r.ReadByte(), vb = r.ReadByte(); had++;
        long pa = a & ~4095L; if (pa != at) { at = pa; ok = Read(pa, page, 4096); }
        if (!ok) continue;
        byte now = page[(int)(a - pa)];
        bool keep = which == "a" ? now == va : which == "b" ? now == vb : now != va && now != vb;
        if (keep) { w.Write(a); w.Write(va); w.Write(vb); n++; }
      }
    }
    File.Delete(Cands); File.Move(tmp, Cands);
    return n + " of " + had + " candidates kept";
  }
  public string Count() { return File.Exists(Cands) ? (new FileInfo(Cands).Length / 10) + " candidates" : "no candidates"; }
  public string Show(int max) {
    var s = new StringBuilder(Count()); long first = -1, last = -1; var items = new StringBuilder(); int clusters = 0, inCluster = 0; var one = new byte[1];
    using (var r = new BinaryReader(new BufferedStream(new FileStream(Cands, FileMode.Open)))) {
      long count = r.BaseStream.Length / 10;
      for (long k = 0; k <= count; k++) {
        long a = long.MaxValue; byte va = 0, vb = 0; if (k < count) { a = r.ReadInt64(); va = r.ReadByte(); vb = r.ReadByte(); }
        if (first >= 0 && (k == count || a - last > 64)) { s.Append("\n" + first.ToString("X") + " (" + inCluster + ")" + items); items.Length = 0; first = -1; inCluster = 0; if (++clusters >= max) { s.Append("\n..."); break; } }
        if (k == count) break;
        if (first < 0) first = a; last = a; inCluster++;
        if (inCluster <= 12) items.Append(" +" + (a - first) + ":" + va.ToString("X2") + ">" + vb.ToString("X2") + (Read(a, one, 1) ? "=" + one[0].ToString("X2") : "=??"));
      }
    }
    return s.ToString();
  }
  public string Find(byte[] what, int max) {
    var s = new StringBuilder(); int hits = 0; var buf = new byte[Chunk + 256];
    foreach (var p in Pieces()) {
      int len = p.Value + what.Length - 1;
      if (!Read(p.Key, buf, len)) { len = p.Value; if (!Read(p.Key, buf, len)) continue; }
      for (int i = 0; i + what.Length <= len && i < p.Value; i++) {
        int j = 0; while (j < what.Length && buf[i + j] == what[j]) j++;
        if (j == what.Length) { if (hits < max) s.Append(" " + (p.Key + i).ToString("X")); hits++; }
      }
    }
    return hits + " hits" + s;
  }
  public string Dump(long a, int n) { var b = new byte[n]; return Read(a, b, n) ? a.ToString("X") + ": " + BitConverter.ToString(b).Replace('-', ' ') : "cannot read " + a.ToString("X"); }
  public string Write(long a, byte[] b) { IntPtr done; return WriteProcessMemory(h, (IntPtr)a, b, (IntPtr)b.Length, out done) ? "written " + b.Length + " bytes at " + a.ToString("X") : "not written"; }
}
'@

function ConvertFrom-Hex([string]$text) { [byte[]]@(for ($i = 0; $i -lt $text.Length; $i += 2) { [Convert]::ToByte($text.Substring($i, 2), 16) }) }
function Invoke-Command1($search, [string[]]$w) {
  switch ($w[0]) {
    'base' { $search.Snapshot(3GB) }
    'changed' { $search.Changed(60000000) }
    'keep' { if ($w[1] -notin 'a', 'b', 'other') { 'keep a|b|other' } else { $search.Keep($w[1]) } }
    'count' { $search.Count() }
    'show' { $search.Show($(if ($w.Count -gt 1) { [int]$w[1] } else { 40 })) }
    'find' { $search.Find((ConvertFrom-Hex $w[1]), 40) }
    'dump' { $search.Dump([Convert]::ToInt64($w[1], 16), [int]$w[2]) }
    'write' { $search.Write([Convert]::ToInt64($w[1], 16), (ConvertFrom-Hex $w[2])) }
    default { "unknown command '$($w[0])'" }
  }
}

$run = $null; $flag = "$RunnerDir\pause_at_menu.flag"
try {
  foreach ($f in $command, $answer) { if (Test-Path $f) { Remove-Item $f } }
  if (-not $TargetPid) {
    $isAdmin = (New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
    if (-not $isAdmin) { Say 'FAILED: not elevated'; exit 2 }
    if (Get-Process -Name 'FL_2027' -ErrorAction SilentlyContinue) { Say 'FAILED: the game is already running; close it first'; exit 1 }
    # its own copy of the squad file: the run's status and result are written beside it, not where the app looks
    Copy-Item (Join-Path $GameDir 'SiderAddons\career\squad.json') "$Work\squad.json" -Force
    Set-Content $flag 'marking survey' -Encoding ASCII
    if (Test-Path "$Work\run_status.json") { Remove-Item "$Work\run_status.json" }
    $run = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSScriptRoot\play_career_match.ps1`"",
      '-Squad', "`"$Work\squad.json`"", '-RunnerDir', "`"$RunnerDir`"", '-GameDir', "`"$GameDir`"", '-Log', "`"$Work\run.log`""
    Say 'starting the game'
    $state = ''
    for ($i = 0; $i -lt 600 -and $state -ne 'paused'; $i++) {
      Start-Sleep 1
      try { $state = (Get-Content "$Work\run_status.json" -Raw -ErrorAction Stop | ConvertFrom-Json).state } catch { $null = $_ }
      if ($state -eq 'failed' -or $run.HasExited) { break }
    }
    if ($state -ne 'paused') { Say "FAILED: the match menu was not reached (state '$state')"; exit 1 }
    $TargetPid = (Get-Process -Name 'FL_2027' | Select-Object -First 1).Id
  }
  $search = New-Object MemSearch($TargetPid, $Work)
  Say "ready: process $TargetPid"
  $until = (Get-Date).AddMinutes(25)
  while ((Get-Date) -lt $until) {
    if (Test-Path $command) {
      $words = @((Get-Content $command -Raw) -split '\s+' | Where-Object { $_ }); Remove-Item $command
      if ($words.Count) {
        if ($words[0] -eq 'quit') { break }
        try { Say (Invoke-Command1 $search $words) } catch { Say "failed: $($_.Exception.Message)" }
        $until = (Get-Date).AddMinutes(25)
      }
    }
    Start-Sleep -Milliseconds 300
  }
} catch { Say "FAILED: $($_.Exception.Message)" }
finally {
  if ($run) {
    # the run and the game this script started: nothing is kicked off (the run goes first, or it would take the flag's removal as "go on")
    if (-not $run.HasExited) { & taskkill /PID $run.Id /T /F | Out-Null }
    Get-Process -Name 'FL_2027' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
    & powershell -NoProfile -ExecutionPolicy Bypass -File "$RunnerDir\pad_mute.ps1" -Off | Out-Null
    foreach ($f in $flag, "$RunnerDir\pause_keys.txt", "$RunnerDir\pause_shot.txt") { if (Test-Path $f) { Remove-Item $f } }
  }
  foreach ($f in "$Work\base.bin", "$Work\cands.bin") { if (Test-Path $f) { Remove-Item $f } }
  Say 'finished'
}
