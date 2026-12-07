# DISCOVERY (one-off): finds where the game keeps a club's formation, by comparing the club records' memory before and after the
# formation is changed by hand in the game's own menu.
#   1. starts the game at team selection (launch_game.ps1) and writes the two clubs' names into the slot clubs (native_squad.ps1 -Names),
#      so their records are located; snapshot A of both records' surroundings is saved (discover\A_home.bin, A_away.bin + a screenshot)
#   2. waits for the files discover\snap_B, snap_C, snap_D (made by whoever runs this, after the formation has been changed once, twice ...)
#      and takes the next snapshot each time; discover\done ends it.
# Needs an ELEVATED process (the game runs as administrator). Writes nothing into the game except the club names (as every match run does).
param([string]$GameDir = 'C:\Games\SP Football Life 2027', [string]$RunnerDir = 'C:\Games\spfl26\FL26CE', [string]$Squad = '')
$ErrorActionPreference = 'Stop'
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $RunnerDir 'discover'; New-Item -ItemType Directory -Force $out | Out-Null
$log = Join-Path $out 'log.txt'
function L($m) { Add-Content -Path $log -Value ("{0} {1}" -f (Get-Date -f HH:mm:ss), $m) -Encoding UTF8 }
if (-not $Squad) { $Squad = Join-Path $GameDir 'SiderAddons\career\squad.json' }
$isAdmin = (New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { L 'not elevated'; exit 2 }
Get-ChildItem $out -Include *.bin, *.png, snap_*, done -ErrorAction SilentlyContinue | Remove-Item -Force -ErrorAction SilentlyContinue

# 1. the game to team selection
L 'launching the game to team selection'
$status = Join-Path (Split-Path $Squad) 'run_status.json'
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here 'launch_game.ps1') -GameDir $GameDir -Squad $Squad -RunnerDir $RunnerDir -Status $status | ForEach-Object { L "launch: $_" }
if ($LASTEXITCODE -ne 0) { L "launch failed ($LASTEXITCODE)"; exit 3 }
L 'at team selection; locating the club records'
$native = Join-Path $RunnerDir 'native_squad.ps1'
& powershell -NoProfile -ExecutionPolicy Bypass -File $native -SquadJson $Squad -Names | ForEach-Object { L "native: $_" }
$cache = Get-Content (Join-Path $RunnerDir 'native_cache.json') -Raw | ConvertFrom-Json

Add-Type -AssemblyName System.Drawing, System.Windows.Forms
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class Rd {
  [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, int p);
  [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte[] b, int n, out IntPtr r);
  public static byte[] Read(int pid, long addr, int n) { IntPtr h = OpenProcess(0x10 | 0x400, false, pid); byte[] b = new byte[n]; IntPtr r;
    return ReadProcessMemory(h, (IntPtr)addr, b, n, out r) ? b : null; }
}
'@
$pid2 = (Get-Process -Name 'FL_2027').Id
$before = 0x3000; $after = 0x3000
# copies of a club's lineup elsewhere in memory: the first 4 squad-list entries (32 bytes) of each club, searched in all writable memory
Add-Type -CompilerParameters (New-Object System.CodeDom.Compiler.CompilerParameters -Property @{ CompilerOptions = '/unsafe' }) -TypeDefinition @'
using System; using System.Collections.Generic; using System.Runtime.InteropServices;
public class Sc {
  [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint a, bool i, int p);
  [DllImport("kernel32.dll")] static extern bool ReadProcessMemory(IntPtr h, IntPtr a, byte[] b, int n, out IntPtr r);
  [StructLayout(LayoutKind.Sequential)] struct MBI { public IntPtr Base, AllocBase; public uint AllocProt; public IntPtr Size; public uint State, Prot, Type; }
  [DllImport("kernel32.dll")] static extern IntPtr VirtualQueryEx(IntPtr h, IntPtr a, out MBI m, IntPtr len);
  public static List<long> Find(int pid, byte[] pat) {
    var res = new List<long>(); IntPtr h = OpenProcess(0x10 | 0x400, false, pid); long addr = 0; MBI m; int chunk = 4 << 20; byte[] buf = new byte[chunk + pat.Length];
    while (VirtualQueryEx(h, (IntPtr)addr, out m, (IntPtr)Marshal.SizeOf(typeof(MBI))) != IntPtr.Zero) {
      long b0 = (long)m.Base, sz = (long)m.Size; addr = b0 + sz; if (sz <= 0) break;
      bool w = (m.Prot & 0x04) != 0 || (m.Prot & 0x08) != 0 || (m.Prot & 0x40) != 0 || (m.Prot & 0x80) != 0;
      if (m.State != 0x1000 || !w || (m.Prot & 0x100) != 0) continue;
      for (long off = 0; off < sz; off += chunk) {
        int n = (int)Math.Min(chunk + pat.Length, sz - off); IntPtr rd;
        if (!ReadProcessMemory(h, (IntPtr)(b0 + off), buf, n, out rd) || (int)rd < pat.Length) continue;
        int lim = (int)rd - pat.Length;
        for (int i = 0; i <= lim; i += 4) { int k = 0; while (k < pat.Length && buf[i + k] == pat[k]) k++; if (k == pat.Length) res.Add(b0 + off + i); }
      }
    }
    return res;
  }
}
'@
$script:hits = @{}
function FindLineups {
  foreach ($side in 'home', 'away') {
    $addr = [long]@($cache."${side}Club")[0]
    $pat = [Rd]::Read($pid2, $addr - 0x548, 32)
    if (-not $pat) { L "lineup ${side}: unreadable"; continue }
    $list = [Sc]::Find($pid2, $pat)
    $script:hits[$side] = @($list | Where-Object { $_ -ne ($addr - 0x548) })
    L ("lineup ${side}: {0} copies besides the club record: {1}" -f $script:hits[$side].Count, (($script:hits[$side] | ForEach-Object { '0x{0:X}' -f $_ }) -join ' '))
  }
}
function SnapHits($tag) {
  foreach ($side in 'home', 'away') {
    $i = 0
    foreach ($a in @($script:hits[$side] | Select-Object -First 12)) {
      $b = [Rd]::Read($pid2, $a - 0x800, 0x1800)
      if ($b) { [IO.File]::WriteAllBytes((Join-Path $out "${tag}_hit_${side}_$i.bin"), $b) }
      $i++
    }
  }
}
function Snap($tag) {
  foreach ($side in 'home', 'away') {
    $addr = [long]@($cache."${side}Club")[0]
    $b = [Rd]::Read($pid2, $addr - $before, $before + $after)
    if ($b) { [IO.File]::WriteAllBytes((Join-Path $out "${tag}_$side.bin"), $b); L "snapshot ${tag} ${side} at 0x$('{0:X}' -f $addr): $($b.Length) bytes" } else { L "snapshot ${tag} ${side}: unreadable at 0x$('{0:X}' -f $addr)" }
  }
  SnapHits $tag
  $bmp = New-Object System.Drawing.Bitmap([Windows.Forms.SystemInformation]::PrimaryMonitorSize.Width, [Windows.Forms.SystemInformation]::PrimaryMonitorSize.Height)
  $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen(0, 0, 0, 0, $bmp.Size); $g.Dispose()
  $bmp.Save((Join-Path $out "$tag.png"), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}
FindLineups
Snap 'A'
# the launcher muted the controllers inside the game (as a match run does until it kicks off); here a person plays the menus
if (Test-Path (Join-Path $RunnerDir 'pad_mute.json')) { & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $RunnerDir 'pad_mute.ps1') -Off | ForEach-Object { L "pad: $_" } }
L 'snapshot A taken; waiting for snap_B / snap_C / snap_D / done'
$deadline = (Get-Date).AddMinutes(45)
while ((Get-Date) -lt $deadline) {
  if (Test-Path (Join-Path $out 'done')) { L 'done'; break }
  foreach ($t in 'B', 'C', 'D') {
    $f = Join-Path $out "snap_$t"
    if ((Test-Path $f) -and -not (Test-Path (Join-Path $out "$t.png"))) { Start-Sleep -Milliseconds 400; Snap $t }
  }
  if (-not (Get-Process -Name 'FL_2027' -ErrorAction SilentlyContinue)) { L 'the game was closed'; break }
  Start-Sleep -Milliseconds 700
}
L 'end'

