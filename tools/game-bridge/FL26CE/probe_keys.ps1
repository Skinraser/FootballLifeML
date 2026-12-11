# Sends a short list of named keys to the running FL game (FL_2026 / FL_2027), then saves a screenshot. Elevated only.
# Safe by design: aborts without sending anything unless the game window is in front; Esc/Enter/arrows/E/Q only.
# While keys are sent the physical keyboard and mouse are locked (BlockInput: only this script's own keys get through; Ctrl+Alt+Del
# releases it, and so does the end of this process). The lock has to be held by the process that sends the keys.
# -WriteSquad <squad.json>: the squads and club names are written first, under the same lock, so nothing can move the cursor
# between reaching team selection and the keys. Exit 4 when the squads could not be written (nothing sent).
param([string]$Keys = '', [int]$DelayMs = 900, [string]$Shot = 'C:\Games\spfl26\FL26CE\shots\probe.png', [string]$WriteSquad = '')
# run_match.ps1 and launch_game.ps1 call this in their own process (a new PowerShell compiling the code below cost about 2 s
# a key press), so their 'Stop' must not reach in here: a failed log line never stops the keys
$ErrorActionPreference = 'Continue'
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class PK {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
  [DllImport("user32.dll")] public static extern bool BlockInput(bool b);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  [StructLayout(LayoutKind.Sequential)] public struct KI { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Sequential)] public struct MI { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Explicit, Size = 32)] public struct U { [FieldOffset(0)] public MI mi; [FieldOffset(0)] public KI ki; }
  [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public U u; }
  [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] i, int size);
  public static uint Key(ushort vk, ushort sc, uint f) { INPUT[] a = new INPUT[1]; a[0].type = 1; a[0].u.ki.wVk = vk; a[0].u.ki.wScan = sc; a[0].u.ki.dwFlags = f; return SendInput(1, a, Marshal.SizeOf(typeof(INPUT))); }
  public static void Tap(ushort vk, ushort sc, uint f, int holdMs) { Key(vk, sc, f); var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < holdMs) System.Threading.Thread.SpinWait(200); Key(vk, sc, f | 2); }
  public static void Focus(IntPtr h) { uint pid; uint fg = GetWindowThreadProcessId(GetForegroundWindow(), out pid); uint me = GetCurrentThreadId(); if (fg != 0) AttachThreadInput(me, fg, true); ShowWindow(h, 9); BringWindowToTop(h); SetForegroundWindow(h); if (fg != 0) AttachThreadInput(me, fg, false); }
}
'@
[void][PK]::SetProcessDPIAware()
$log = 'C:\Games\spfl26\FL26CE\probe_keys_log.txt'
function Log($m) { Add-Content $log ("{0} {1}" -f (Get-Date -Format 'HH:mm:ss.fff'), $m) }
function Front { $h = [PK]::GetForegroundWindow(); $p = 0; [void][PK]::GetWindowThreadProcessId($h, [ref]$p); try { (Get-Process -Id $p).ProcessName -like 'FL_20*' } catch { $false } }
function Front-Name { $h = [PK]::GetForegroundWindow(); $p = 0; [void][PK]::GetWindowThreadProcessId($h, [ref]$p); try { (Get-Process -Id $p).ProcessName } catch { 'unknown' } }
$map = @{ Esc = @(0x1B,0x01,$false); Enter = @(0x0D,0x1C,$false); Down = @(0x28,0x50,$true); Up = @(0x26,0x48,$true); Left = @(0x25,0x4B,$true); Right = @(0x27,0x4D,$true); E = @(0x45,0x12,$false); Q = @(0x51,0x10,$false); Space = @(0x20,0x39,$false) }
$g = Get-Process -Name 'FL_20*' -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $g) { Log 'no FL_20* process; nothing sent'; exit 1 }
$tries = 0; while (-not (Front) -and $tries -lt 30) { [PK]::Focus($g.MainWindowHandle); Start-Sleep -Milliseconds 300; $tries++ }
if (-not (Front)) { Log "$($g.ProcessName): could not bring to front; nothing sent"; exit 1 }
Log "game $($g.ProcessName) in front; keys: '$Keys'"
$list = @($Keys -split ',' | ForEach-Object { $_.Trim(' ', '"') } | Where-Object { $_ })
$locked = $false; $banner = $null
try {
  if ($list.Count -or $WriteSquad) { $locked = [PK]::BlockInput($true); Log "keyboard and mouse locked: $locked" }
  if ($WriteSquad) {
    try { $banner = Start-Process powershell -WindowStyle Hidden -PassThru -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSScriptRoot\banner.ps1`"", '-Seconds', '150', '-Text', '"Starting the match - controls are locked"' } catch { Log "banner failed: $($_.Exception.Message)" }
    $writer = "$PSScriptRoot\native_squad.ps1"
    $o = & powershell -NoProfile -ExecutionPolicy Bypass -File $writer -SquadJson $WriteSquad -AndNames
    if ($LASTEXITCODE -ne 0) { "squad write failed (exit $LASTEXITCODE): " + ($o -join ' | '); exit 4 }
    # the writing takes up to a minute and something else may have come to the front meanwhile: no key has gone out yet, so
    # the game is brought back before the first one
    if (-not (Front)) {
      Log "the game is not in front after writing (in front: $(Front-Name)); bringing it back"
      $tries = 0; while (-not (Front) -and $tries -lt 30) { [PK]::Focus($g.MainWindowHandle); Start-Sleep -Milliseconds 300; $tries++ }
      Start-Sleep -Milliseconds 700
    }
  }
  foreach ($name in $list) {
    if ($name -eq 'Wait') { Start-Sleep -Milliseconds 900; continue }          # a pause (a screen changing), no key
    if ($name -eq 'Pause') { Start-Sleep -Milliseconds 500; continue }         # a shorter one: a list opening
    if (-not $map.ContainsKey($name)) { Log "unknown key $name; skipped"; continue }
    if (-not (Front)) { Log "lost focus (in front: $(Front-Name)); stopping"; exit 1 }
    $m = $map[$name]; $f = 0; if ($m[2]) { $f = 1 }
    [PK]::Tap($m[0], $m[1], $f, 50); Log "sent $name"; Start-Sleep -Milliseconds $DelayMs
  }
} finally {
  if ($locked) { [void][PK]::BlockInput($false); Log 'keyboard and mouse released' }
  if ($banner -and -not $banner.HasExited) { Stop-Process -Id $banner.Id -Force -ErrorAction SilentlyContinue }
}
Start-Sleep -Milliseconds 700
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
$bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
$gr = [System.Drawing.Graphics]::FromImage($bmp); $gr.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size); $gr.Dispose()
$bmp.Save($Shot, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
Log "screenshot saved: $Shot"
