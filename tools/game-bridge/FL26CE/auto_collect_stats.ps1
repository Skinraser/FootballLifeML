# v3: faster, self-correcting collector for the post-match "Личные игровые записи" page. No controller input needed.
# MUST run ELEVATED (the game is admin). Works from: (a) the stats page already open, or (b) the half-time / full-time menu
# (it navigates to the second tile "Личные игровые записи" and confirms with Enter).
# While it runs it blocks the physical keyboard/mouse (BlockInput, auto-released), shows a small banner, and checks every step:
# each frame is labelled with the row the screen actually shows, so stray controller presses cannot mislabel data; a wrong jump
# triggers a recovery (back to the top and down again), two recoveries abort with exit code 7.
# Exit codes: 0 ok | 1 game not running / not in front | 2 not elevated | 3 neither stats page nor menu found | 4 could not reach
#             first row | 5 page switch failed or reader produced too few players | 7 too much interference
# Keyboard recipe (found by testing): SendInput wVk+wScan+EXTENDEDKEY for arrows (Down 0x28/0x50, Up 0x26/0x48), E 0x45/0x12 =
# other team, Esc 0x1B/0x01 = back, Enter 0x0D/0x1C = confirm. NEVER send B (toggles the "change view" overlay).
param([string]$OutJson = 'C:\Games\spfl26\FL26CE\player_stats_last.json', [switch]$NoBlock, [switch]$NoBanner, [bool]$TeamPage = $false)
$ErrorActionPreference = 'Stop'
$t0 = Get-Date
$work = 'C:\Games\spfl26\FL26CE\shots\auto_' + (Get-Date -Format 'yyyyMMdd_HHmmss')
New-Item -ItemType Directory -Force $work | Out-Null
$log = Join-Path $work 'log.txt'
function Log($m) { $line = "{0} {1}" -f (Get-Date -Format 'HH:mm:ss.fff'), $m; Add-Content $log $line; Write-Host $line }
function Elapsed { ((Get-Date) - $t0).TotalSeconds }
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public class AC {
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool BringWindowToTop(IntPtr h);
  [DllImport("user32.dll")] public static extern bool AttachThreadInput(uint a, uint b, bool attach);
  [DllImport("user32.dll")] public static extern bool BlockInput(bool b);
  [DllImport("kernel32.dll")] public static extern uint GetCurrentThreadId();
  [DllImport("xinput1_4.dll")] public static extern uint XInputGetState(uint i, out XST s);
  [StructLayout(LayoutKind.Sequential)] public struct GP { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
  [StructLayout(LayoutKind.Sequential)] public struct XST { public uint Packet; public GP Pad; }
  [StructLayout(LayoutKind.Sequential)] public struct KI { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Sequential)] public struct MI { public int dx, dy; public uint mouseData, dwFlags, time; public IntPtr extra; }
  [StructLayout(LayoutKind.Explicit, Size = 32)] public struct U { [FieldOffset(0)] public MI mi; [FieldOffset(0)] public KI ki; }
  [StructLayout(LayoutKind.Sequential)] public struct INPUT { public uint type; public U u; }
  [DllImport("user32.dll", SetLastError = true)] public static extern uint SendInput(uint n, INPUT[] i, int size);
  public static uint Key(ushort vk, ushort sc, uint f) { INPUT[] a = new INPUT[1]; a[0].type = 1; a[0].u.ki.wVk = vk; a[0].u.ki.wScan = sc; a[0].u.ki.dwFlags = f; return SendInput(1, a, Marshal.SizeOf(typeof(INPUT))); }
  // one tap = down, precise hold, up, all inside compiled code so a PowerShell stall can never make the game see a held key
  public static void Tap(ushort vk, ushort sc, uint f, int holdMs) {
    Key(vk, sc, f); var sw = System.Diagnostics.Stopwatch.StartNew(); while (sw.ElapsedMilliseconds < holdMs) { System.Threading.Thread.SpinWait(200); }
    Key(vk, sc, f | 2);
  }
  public static void Focus(IntPtr h) { uint pid; uint fg = GetWindowThreadProcessId(GetForegroundWindow(), out pid); uint me = GetCurrentThreadId(); if (fg != 0) AttachThreadInput(me, fg, true); ShowWindow(h, 9); BringWindowToTop(h); SetForegroundWindow(h); if (fg != 0) AttachThreadInput(me, fg, false); }
  public static uint Pad() { XST s; if (XInputGetState(0, out s) != 0) return 0; return (uint)(s.Pad.Buttons & 0x33FF); }

  // ---- fast image analysis on 1280x720 reference coordinates (scaled if the screen differs) ----
  static byte[] Px(Bitmap b, out int stride) { var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); stride = d.Stride; byte[] buf = new byte[d.Stride * d.Height]; Marshal.Copy(d.Scan0, buf, 0, buf.Length); b.UnlockBits(d); return buf; }
  // centroid y (reference px) of the red selected-player name in the list, or -1
  public static int RedY(Bitmap b) {
    // robust against red crowd/banners seen through the transparent list: count red pixels per 27.7 px row band, take the
    // dominant band (selected name = hundreds of red pixels, strays = a few dozen at most), return the band's nominal y
    int st; byte[] p = Px(b, out st); double sx = b.Width / 1280.0, sy = b.Height / 720.0; int[] cnt = new int[18];
    for (int y = (int)(115 * sy); y < (int)(580 * sy); y++) { int band = (int)Math.Floor((y / sy - 118) / 27.7); if (band < 0 || band > 17) continue;
      for (int x = (int)(140 * sx); x < (int)(300 * sx); x++) { int i = y * st + x * 4; int B = p[i], G = p[i + 1], R = p[i + 2]; if (R > 140 && G < 70 && B < 80) cnt[band]++; } }
    int best = 0, bi = -1, second = 0; for (int k = 0; k < 18; k++) { if (cnt[k] > best) { second = best; best = cnt[k]; bi = k; } else if (cnt[k] > second) second = cnt[k]; }
    if (bi < 0 || best < 60 || best < 2.5 * second) return -1;
    return (int)Math.Round(132 + 27.7 * bi);
  }
  // mean luminance of the first list row background (white on the stats page, dark on the menu)
  public static double ListLum(Bitmap b) {
    int st; byte[] p = Px(b, out st); double sx = b.Width / 1280.0, sy = b.Height / 720.0; double s = 0; int n = 0;
    for (int y = (int)(120 * sy); y < (int)(160 * sy); y += 2) for (int x = (int)(80 * sx); x < (int)(300 * sx); x += 2) { int i = y * st + x * 4; s += p[i + 2] * 0.3 + p[i + 1] * 0.59 + p[i] * 0.11; n++; }
    return s / n;
  }
  // hash of the BRIGHT pixels (text) of a region: stable while the numbers do not change, immune to the moving 3D background
  public static long TextHash(Bitmap b, int rx, int ry, int rw, int rh, int thr) {
    int st; byte[] p = Px(b, out st); double sx = b.Width / 1280.0, sy = b.Height / 720.0; long h = 1469598103934665603L;
    for (int y = (int)(ry * sy); y < (int)((ry + rh) * sy); y++) for (int x = (int)(rx * sx); x < (int)((rx + rw) * sx); x++) { int i = y * st + x * 4; int l = (p[i + 2] * 77 + p[i + 1] * 150 + p[i] * 29) >> 8; if (l >= thr) { h ^= (y * 1280L + x); h *= 1099511628211L; } }
    return h;
  }
  // x range (reference px) of the highlighted (dark gray) tile in the bottom menu bar, or {-1,-1}
  public static int[] TileRange(Bitmap b) {
    int st; byte[] p = Px(b, out st); double sx = b.Width / 1280.0, sy = b.Height / 720.0; int y = (int)(612 * sy); int best = 0, bs = -1, cur = 0, cs = -1;
    for (int x = 0; x < b.Width; x++) { int i = y * st + x * 4; int B = p[i], G = p[i + 1], R = p[i + 2];
      bool gray = R > 55 && R < 115 && Math.Abs(R - G) < 14 && Math.Abs(G - B) < 14;
      if (gray) { if (cur == 0) cs = x; cur++; if (cur > best) { best = cur; bs = cs; } } else cur = 0; }
    if (best >= 150 * sx) return new int[] { (int)(bs / sx), (int)((bs + best) / sx) };
    // FL27 layout: the highlighted tile has a red label under its icon; use the x extent of the red label pixels
    int y0 = (int)(b.Height * 0.855), y1 = (int)(b.Height * 0.885), mn = int.MaxValue, mx = -1;
    for (int yy = y0; yy < y1; yy++) for (int x = 0; x < b.Width; x++) { int i = yy * st + x * 4; int B = p[i], G = p[i + 1], R = p[i + 2];
      if (R > 140 && G < 70 && B < 70) { if (x < mn) mn = x; if (x > mx) mx = x; } }
    if (mx - mn < 60 * sx) return new int[] { -1, -1 };
    return new int[] { (int)(mn / sx), (int)(mx / sx) };
  }
}
'@
[void][AC]::SetProcessDPIAware()
$adm = (New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $adm) { Log 'NOT elevated: input would be blocked. Abort.'; exit 2 }
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
function Front { $h = [AC]::GetForegroundWindow(); $p = 0; [void][AC]::GetWindowThreadProcessId($h, [ref]$p); try { (Get-Process -Id $p).ProcessName -like 'FL_20*' } catch { $false } }
function Grab { $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height; $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size); $g.Dispose(); $bmp }
function Press($vk, $sc, $ext) { $f = 0; if ($ext) { $f = 1 }; [AC]::Tap($vk, $sc, $f, 50) }
function Down { Press 0x28 0x50 $true }
function Up { Press 0x26 0x48 $true }
function KeyE { Press 0x45 0x12 $false }
function Esc { Press 0x1B 0x01 $false }
function Enter { Press 0x0D 0x1C $false }
function Left { Press 0x25 0x4B $true }
function Right { Press 0x27 0x4D $true }
function IsPage($bmp) { [AC]::ListLum($bmp) -gt 150 }
$script:padSeen = 0; $script:padPrev = [AC]::Pad()
function WatchPad { $p = [AC]::Pad(); if ($p -ne 0 -and $p -ne $script:padPrev) { $script:padSeen++ }; $script:padPrev = $p }

# state of the screen, polled until it stops changing: returns @{ y; lum; vhash; bmp }
$script:timeouts = 0
function StableState([int]$timeoutMs = 1000, [int]$settleMs = 120) {
  # wait until the selected row stops moving (2 identical polls), let the panel settle, then take the final frame
  $prevY = -99; $same = 0; $t = Get-Date
  while (((Get-Date) - $t).TotalMilliseconds -lt $timeoutMs) {
    WatchPad
    $bmp = Grab; $y = [AC]::RedY($bmp)
    if ($y -eq $prevY) { $same++ } else { $same = 0 }
    $prevY = $y
    if ($same -ge 2) {
      $bmp.Dispose(); Start-Sleep -Milliseconds $settleMs
      $bmp = Grab; $y2 = [AC]::RedY($bmp)
      if ($y2 -eq $y) { return @{ y = $y2; lum = [AC]::ListLum($bmp); hh = [AC]::TextHash($bmp, 85, 40, 220, 40, 238); bmp = $bmp } }
      $same = 0; $prevY = $y2
    }
    $bmp.Dispose(); Start-Sleep -Milliseconds 25
  }
  $script:timeouts++
  $bmp = Grab
  return @{ y = [AC]::RedY($bmp); lum = [AC]::ListLum($bmp); hh = [AC]::TextHash($bmp, 85, 40, 220, 40, 238); bmp = $bmp }
}
function RowOf($y) { [int][math]::Round(($y - 132) / 27.7) }

# ---------------- start ----------------
$game = Get-Process -Name 'FL_20*' -ErrorAction SilentlyContinue | Select-Object -First 1
if (-not $game) { Log 'game not running'; exit 1 }
$tries = 0; while (-not (Front) -and $tries -lt 30) { [AC]::Focus($game.MainWindowHandle); Start-Sleep -Milliseconds 400; $tries++ }
if (-not (Front)) { Log 'could not bring the game to the front'; exit 1 }
$banner = $null
if (-not $NoBanner) { try { $banner = Start-Process powershell -WindowStyle Hidden -PassThru -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', 'C:\Games\spfl26\FL26CE\banner.ps1', '-Seconds', '150' } catch { Log "banner failed: $($_.Exception.Message)" } }
$blocked = $false
$startedFromMenu = $false
$warnings = New-Object System.Collections.ArrayList
$exit = 0
try {
  if (-not $NoBlock) { $blocked = [AC]::BlockInput($true); Log "BlockInput: $blocked" }
  Start-Sleep -Milliseconds 400
  $s = StableState
  if (-not (IsPage $s.bmp)) {
    # not the stats page: is it the half/full-time menu with a highlighted tile?
    $tr = [AC]::TileRange($s.bmp); $s.bmp.Dispose()
    if ($tr[0] -lt 0) { Log 'neither the stats page nor the menu found'; $exit = 3; throw 'stop' }
    Log "menu detected, highlighted tile x=$($tr -join '-')"
    $startedFromMenu = $true
    # go to the first tile, then one step right = second tile "Личные игровые записи"
    for ($i = 0; $i -lt 7; $i++) {
      $bm = Grab; $tr = [AC]::TileRange($bm); $bm.Dispose()
      if ($tr[0] -lt 0) { Start-Sleep -Milliseconds 200; continue }
      if ($tr[0] -ge 0 -and $tr[0] -lt 150) { break }          # first tile highlighted (its left edge near the screen's left)
      Left; Start-Sleep -Milliseconds 350
    }
    $bm = Grab; $first = [AC]::TileRange($bm); $bm.Dispose()
    if ($first[0] -lt 0 -or $first[0] -ge 150) { Log 'could not confirm the first tile; not pressing Enter'; $exit = 3; throw 'stop' }
    # the first tile's page (the two teams' numbers) is photographed on the way: Enter, a frame, Esc back to the menu. If the menu
    # does not come back, nothing more is pressed here and the run goes on as before only when the first tile shows again.
    if ($TeamPage) {
      Enter; Start-Sleep -Milliseconds 2200
      $tp = Grab; $tp.Save((Join-Path $work 'team_page.png'), [System.Drawing.Imaging.ImageFormat]::Png); $tp.Dispose()
      Log 'team page photographed'
      Esc
      $back = @(-1, -1)
      for ($w = 0; $w -lt 12; $w++) {              # up to ~4 s for the menu to come back; no second Esc (it could leave the menu)
        Start-Sleep -Milliseconds 350
        $bm = Grab; $back = [AC]::TileRange($bm); $bm.Dispose()
        if ($back[0] -ge 0 -and $back[0] -lt 150) { break }
      }
      if ($back[0] -lt 0 -or $back[0] -ge 150) { Log 'menu did not come back after the team page'; $exit = 3; throw 'stop' }
    }
    Right; Start-Sleep -Milliseconds 450
    $bm = Grab; $second = [AC]::TileRange($bm); $bm.Dispose(); $dx = $second[0] - $first[0]
    # guard: the highlighted tile must be exactly the next one (one tile pitch to the right of the first tile); never confirm anything else
    if ($second[0] -lt 0 -or $dx -lt 150 -or $dx -gt 400) { Log "second tile not confirmed (dx=$dx); not pressing Enter"; $exit = 3; throw 'stop' }
    Log "highlight on the second tile (dx=$dx); confirming"
    Enter; Start-Sleep -Milliseconds 2200
    $s = StableState
    if (-not (IsPage $s.bmp)) { $s.bmp.Dispose(); Log 'could not open the stats page from the menu'; $exit = 3; throw 'stop' }
    Log 'stats page opened from the menu'
  }
  $s.bmp.Dispose()
  Log "stats page ready (selected y=$($s.y)) at $([math]::Round((Elapsed),1)) s"

  $frames = New-Object System.Collections.ArrayList     # @{ page; row; file }
  $pageHeaders = @()
  $recoveries = 0; $misses = 0
  foreach ($page in 1..2) {
    if ((Elapsed) -gt 110) { Log 'time limit reached'; $exit = 7; throw 'stop' }
    # to the first row (list wraps around)
    $s = StableState; $g = 0
    while ($s.y -gt 150 -and $g -lt 16) { $s.bmp.Dispose(); Up; $s = StableState; $g++ }
    if ($s.y -lt 0 -or $s.y -gt 150) { $s.bmp.Dispose(); Log 'could not reach the first row'; $exit = 4; throw 'stop' }
    $pageHeaders += $s.hh
    $rowImg = @{}
    $row = 0; $file = Join-Path $work ('page{0}_row{1:00}.png' -f $page, 0); $s.bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png); $s.bmp.Dispose(); [void]$frames.Add(@{ page = $page; row = 0; file = $file })
    $lastY = $s.y
    while ($row -lt 20) {
      if ((Elapsed) -gt 110) { Log 'time limit reached'; $exit = 7; throw 'stop' }
      $tr0 = Get-Date; Down
      $s = StableState
      $ny = $s.y; Log ("  row step {0} ms (timeouts so far {1})" -f [int]((Get-Date) - $tr0).TotalMilliseconds, $script:timeouts)
      if ($ny -lt 0) {
        # the red name is not found for a moment (a banner or an animation over the list): look again for a few seconds
        # before giving up, so one bad frame does not throw away the whole page and start the run over
        $s.bmp.Save((Join-Path $work ("lost_p{0}_r{1:00}.png" -f $page, $row)), [System.Drawing.Imaging.ImageFormat]::Png)
        for ($k = 0; $k -lt 6 -and $ny -lt 0; $k++) { $s.bmp.Dispose(); Start-Sleep -Milliseconds 500; $s = StableState; $ny = $s.y }
        if ($ny -ge 0) { [void]$warnings.Add("page $page : selection not found after row $row, found again"); Log "selection found again at y=$ny" }
      }
      if ($ny -lt 0) { $s.bmp.Dispose(); Log "lost the selection (y=-1) at row $row"; $exit = 7; throw 'stop' }
      if ($ny -le $lastY - 20) { $s.bmp.Dispose(); Log "page $page : end of list after $row rows (wrapped to y=$ny)"; break }
      $nrow = RowOf $ny
      if ($nrow -eq $row + 1) {
        $row = $nrow; $lastY = $ny
        $file = Join-Path $work ('page{0}_row{1:00}.png' -f $page, $row); $s.bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png); $s.bmp.Dispose(); [void]$frames.Add(@{ page = $page; row = $row; file = $file })
      } elseif ($nrow -eq $row) {
        # the key did not register: just press again (give up after 4 misses in a row)
        if ($lastY -ge 455) {
          # selection did not move although we are on the last visible row: the list probably scrolls (more players than rows shown).
          # Not supported yet: save diagnostic frames of what the game does, then stop WITHOUT returning data.
          $diag = Join-Path $work 'scroll_diag'; New-Item -ItemType Directory -Force $diag | Out-Null
          $s.bmp.Save((Join-Path $diag 'd0.png'), [System.Drawing.Imaging.ImageFormat]::Png); $s.bmp.Dispose()
          for ($k = 1; $k -le 4; $k++) { Down; Start-Sleep -Milliseconds 700; $bd = Grab; $bd.Save((Join-Path $diag ("d$k.png")), [System.Drawing.Imaging.ImageFormat]::Png); $bd.Dispose() }
          Log "list did not move on the last visible row (row $row): it probably scrolls; diagnostic frames in $diag; stopping without data"
          $exit = 8; throw 'stop'
        }
        $s.bmp.Dispose(); $misses++
        [void]$warnings.Add("page $page : Down not registered at row $row")
        Log "MISSED key at row $row ($misses)"
        if ($misses -gt 4) { Log 'keys are not registering'; $exit = 7; throw 'stop' }
      } elseif ($nrow -gt $row + 1 -and $nrow - ($row + 1) -le 3) {
        # the list moved too far (double step): step back up and capture the row we skipped
        $s.bmp.Dispose(); $back = $nrow - ($row + 1)
        [void]$warnings.Add("page $page : jumped to row $nrow instead of $($row + 1); stepped back $back")
        Log "JUMPED to row $nrow (expected $($row + 1)); stepping back $back"
        for ($k = 0; $k -lt $back; $k++) { Up; $s = StableState; if ($k -lt $back - 1) { $s.bmp.Dispose() } }
        if ((RowOf $s.y) -eq $row + 1) {
          $row = $row + 1; $lastY = $s.y
          $file = Join-Path $work ('page{0}_row{1:00}.png' -f $page, $row); $s.bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png); $s.bmp.Dispose(); [void]$frames.Add(@{ page = $page; row = $row; file = $file })
        } else { $s.bmp.Dispose(); Log "step-back failed (row $(RowOf $s.y))"; $recoveries = 3 }
        if ($recoveries -gt 2) { Log 'too much interference'; $exit = 7; throw 'stop' }
      } else {
        $s.bmp.Dispose()
        [void]$warnings.Add("page $page : expected row $($row + 1), screen shows row $nrow (y=$ny): interference or missed key")
        Log "UNEXPECTED row $nrow (expected $($row + 1)); recovering"
        $recoveries++; if ($recoveries -gt 2) { Log 'too much interference'; $exit = 7; throw 'stop' }
        # recover: top, then down to the row we were on
        $s = StableState; $g = 0
        while ($s.y -gt 150 -and $g -lt 16) { $s.bmp.Dispose(); Up; $s = StableState; $g++ }
        $s.bmp.Dispose()
        for ($k = 0; $k -lt $row; $k++) { Down; $s = StableState; $s.bmp.Dispose() }
        $s = StableState; $lastY = $s.y; $s.bmp.Dispose()
        if ((RowOf $lastY) -ne $row) { Log "recovery failed (row $(RowOf $lastY) != $row)"; $exit = 7; throw 'stop' }
      }
    }
    Log "page $page : $($row + 1) frames at $([math]::Round((Elapsed),1)) s"
    if ($page -eq 1) {
      KeyE; $sw = $false; $t = Get-Date
      while (((Get-Date) - $t).TotalMilliseconds -lt 4000) { Start-Sleep -Milliseconds 120; $bm = Grab; $hh = [AC]::TextHash($bm, 85, 40, 220, 40, 238); $bm.Dispose(); if ($hh -ne $pageHeaders[0]) { $sw = $true; break } }
      if (-not $sw) { Log 'E did not switch the team page'; $exit = 5; throw 'stop' }
      Start-Sleep -Milliseconds 700
    }
  }
  if ($startedFromMenu) { Esc; Start-Sleep -Milliseconds 600; Log 'returned to the menu' }
  if ($script:padSeen -gt 0) { [void]$warnings.Add("controller activity seen $($script:padSeen) time(s) during the run") }
}
catch { if ($_.Exception.Message -ne 'stop') { Log "unexpected error: $($_.Exception.Message)"; $exit = 6 } }
finally {
  if ($blocked) { [void][AC]::BlockInput($false); Log 'BlockInput released' }
  if ($banner -and -not $banner.HasExited) { Stop-Process -Id $banner.Id -Force -ErrorAction SilentlyContinue }
}
if ($exit -ne 0) { exit $exit }

# ---------------- read the frames ----------------
Log "captured $($frames.Count) frames in $([math]::Round((Elapsed),1)) s; reading..."
# the screen is free from here on (only the saved pictures are read): run_match.ps1 waits for this to read the menu's panels
try { Set-Content -Path (Join-Path $PSScriptRoot 'capture_done.flag') -Value (Get-Date).ToString('o') } catch { Log "flag not written: $($_.Exception.Message)" }
. 'C:\Games\spfl26\FL26Reader\fl26_reader.ps1'
Import-GlyphTemplates
# the game's own rating of each player is the number at the right of the list's row (5.5, 6.0 ...), read by Windows OCR from the
# enlarged cell; a few crop sizes are tried because the cell's background changes from row to row. A cell that can't be read is null.
$ratingsOk = $false
try { . 'C:\Games\spfl26\FL26Reader\ocr_lib.ps1'; $ratingsOk = $true } catch { Log "ratings not read: $($_.Exception.Message)" }
function Read-Rating([System.Drawing.Bitmap]$src, [int]$rowIndex) {
  $yc = 167 + 35 * $rowIndex
  foreach ($cfg in @(@(456, 60, 34, 4, 30), @(440, 90, 34, 3, 30), @(430, 120, 40, 4, 40))) {
    $x, $w, $h, $sc, $pad = $cfg
    $b = New-Object System.Drawing.Bitmap(($w * $sc + 2 * $pad), ($h * $sc + 2 * $pad))
    $g = [System.Drawing.Graphics]::FromImage($b); $g.Clear([System.Drawing.Color]::White)
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawImage($src, [System.Drawing.Rectangle]::new($pad, $pad, $w * $sc, $h * $sc), [System.Drawing.Rectangle]::new($x, [int]($yc - $h / 2), $w, $h), [System.Drawing.GraphicsUnit]::Pixel)
    $g.Dispose()
    $t = ''; try { $t = ((Invoke-OcrResult $b 'en-US').Text -replace '\s', '') } catch { $null = $_ }
    $b.Dispose()
    if ($t -match '^(\d{1,2})\.(\d)$') { $v = [double]::Parse($t, [Globalization.CultureInfo]::InvariantCulture); if ($v -ge 1 -and $v -le 10) { return $v } }
    # the dot lost in the OCR ("44", "60"): the game's ratings run 1.0-9.9 with one decimal
    if ($t -match '^([1-9])(\d)$') { return [double]::Parse("$($Matches[1]).$($Matches[2])", [Globalization.CultureInfo]::InvariantCulture) }
  }
  $null
}
# the list does not move between frames, only the highlighted row does, so a cell that one frame does not give is read from the others
function Read-RatingFrames($frameFiles, [int]$rowIndex) {
  $order = @(0, 1, 2, 3) + @($rowIndex) | Select-Object -Unique
  foreach ($k in $order) {
    if ($k -ge $frameFiles.Count) { continue }
    $bm = [System.Drawing.Bitmap]::FromFile($frameFiles[$k])
    try { $v = Read-Rating $bm $rowIndex } finally { $bm.Dispose() }
    if ($null -ne $v) { return $v }
  }
  $null
}
$teams = @()
foreach ($page in 1..2) {
  $pf = @($frames | Where-Object { $_.page -eq $page } | Sort-Object { $_.row })
  if ($pf.Count -eq 0) { continue }
  $first = [System.Drawing.Bitmap]::FromFile($pf[0].file)
  $teamName = Read-Team $first; $names = @(Read-Names $first)
  $ratings = @(); if ($ratingsOk) { for ($ri = 0; $ri -lt $pf.Count; $ri++) { $ratings += , (Read-RatingFrames @($pf | ForEach-Object { $_.file }) $ri) } }
  $first.Dispose()
  $players = @()
  foreach ($f in $pf) {
    $bmp = [System.Drawing.Bitmap]::FromFile($f.file)
    $peak = Get-PeakBrightness $bmp; $script:DigitThr = [int][math]::Max(90, [math]::Min(190, 0.74 * $peak))
    $stats = [ordered]@{}; $conf = [ordered]@{}
    for ($i = 0; $i -lt 17; $i++) {
      $cell = Read-Cell $bmp 672 (146 + 28 * $i) 154 $i
      $stats[$script:Rows[$i]] = ConvertTo-StatValue $cell.Text
      if ($cell.Text -eq '' -or $cell.Worst -gt 60) { $conf[$script:Rows[$i]] = "low confidence ('$($cell.Text)', mismatch $([math]::Round($cell.Worst, 1)))" }
    }
    $gk = [ordered]@{}; $ca = Read-Cell $bmp 1090 146 108 -1; $cb = Read-Cell $bmp 1090 174 108 -1
    $gk['shots_on_target_against'] = ConvertTo-StatValue $ca.Text; $gk['saves'] = ConvertTo-StatValue $cb.Text
    $bmp.Dispose()
    $nm = ''; if ($f.row -lt $names.Count) { $nm = $names[$f.row] }
    $rt = $null; if ($f.row -lt $ratings.Count) { $rt = $ratings[$f.row] }
    $players += [pscustomobject][ordered]@{ row = [int]$f.row; name = $nm; rating = $rt; stats = $stats; goalkeeper = $gk; low_confidence = $conf }
  }
  $teams += [pscustomobject][ordered]@{ team = $teamName; players = $players }
}
$res = [ordered]@{ captured_at = (Get-Date).ToString('o'); note = 'v3 collector; stats keys as in the personal records page'; warnings = @($warnings); teams = $teams }
($res | ConvertTo-Json -Depth 8) | Set-Content -Path $OutJson -Encoding UTF8
Log ("wrote {0}: {1} players, total {2:N1} s" -f $OutJson, (($teams | ForEach-Object { @($_.players).Count } | Measure-Object -Sum).Sum), (Elapsed))
exit 0
