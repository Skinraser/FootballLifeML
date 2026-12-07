<#
  read_player_stats.ps1 -- reads the post-match "personal game records" screen of FL26 into JSON.

  Offline test:   read_player_stats.ps1 -Png a.png,b.png            (any number of 1280x720 screenshots)
  Live, manual:   read_player_stats.ps1 -Live                       (you press Down/Up in the game; every new player page is captured)
  Live, automatic read_player_stats.ps1 -Live -Navigate             (the script presses Down for you; needs the same privileges as the game)

  Output: bridge\player_stats.json (path can be changed with -Out).  Players are keyed by their row in the on-screen list;
  names come from OCR and can have small errors (match them to your squad by fuzzy comparison).  A cell the reader is not
  sure about is reported in "low_confidence" instead of being trusted silently.
#>
param(
  [string[]]$Png,
  [switch]$Live,
  [switch]$Navigate,
  [int]$Players = 14,
  [int]$TimeoutSec = 90,
  [string]$Out = 'C:\Games\spfl26\SiderAddons\bridge\player_stats.json',
  [string]$DownKey = '{DOWN}',
  [int]$SettleMs = 700,
  [string]$SaveFrames = '',     # folder: every accepted capture is also saved as a PNG (for diagnosis)
  [switch]$IncludeHeatmap       # the heat map is not part of the number stats; only included on request
)
$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $MyInvocation.MyCommand.Path) 'fl26_reader.ps1')
Import-GlyphTemplates
Add-Type -AssemblyName System.Windows.Forms

if (-not ('Win32Cap' -as [type])) {
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public static class Win32Cap {
  [StructLayout(LayoutKind.Sequential)] public struct RECT { public int Left, Top, Right, Bottom; }
  [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; }
  [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
  [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr h);
  [DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int cmd);
  [DllImport("user32.dll")] public static extern bool GetClientRect(IntPtr h, out RECT r);
  [DllImport("user32.dll")] public static extern bool ClientToScreen(IntPtr h, ref POINT p);
  [DllImport("user32.dll")] public static extern bool IsIconic(IntPtr h);
  [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
  [DllImport("user32.dll")] static extern bool AttachThreadInput(uint a, uint b, bool attach);
  [DllImport("user32.dll")] static extern bool BringWindowToTop(IntPtr h);
  [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
  public static bool IsForeground(IntPtr h) { return GetForegroundWindow() == h; }
  public static uint ForegroundPid() { uint pid; GetWindowThreadProcessId(GetForegroundWindow(), out pid); return pid; }
  // give the window real keyboard/controller focus even from a background process
  public static void ForceForeground(IntPtr h) {
    IntPtr fg = GetForegroundWindow(); uint pid; uint fgThread = GetWindowThreadProcessId(fg, out pid); uint me = GetCurrentThreadId();
    if (fgThread != me) AttachThreadInput(me, fgThread, true);
    BringWindowToTop(h); SetForegroundWindow(h);
    if (fgThread != me) AttachThreadInput(me, fgThread, false);
  }

  // hardware-style key press (scan code), which DirectInput games accept; SendKeys' virtual keys are often ignored
  [StructLayout(LayoutKind.Sequential)] struct KEYBDINPUT { public ushort wVk, wScan; public uint dwFlags, time; public IntPtr dwExtraInfo; }
  [StructLayout(LayoutKind.Explicit)] struct INPUTU { [FieldOffset(0)] public KEYBDINPUT ki; [FieldOffset(0)] public long pad1; [FieldOffset(8)] public long pad2; [FieldOffset(16)] public long pad3; }
  [StructLayout(LayoutKind.Sequential)] struct INPUT { public uint type; public INPUTU u; }
  [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, INPUT[] inputs, int size);
  public static void PressScan(ushort scan, bool extended, int holdMs) {
    uint flags = 0x0008u | (extended ? 0x0001u : 0u);
    var down = new INPUT[] { new INPUT { type = 1, u = new INPUTU { ki = new KEYBDINPUT { wScan = scan, dwFlags = flags } } } };
    var up = new INPUT[] { new INPUT { type = 1, u = new INPUTU { ki = new KEYBDINPUT { wScan = scan, dwFlags = flags | 0x0002u } } } };
    SendInput(1, down, Marshal.SizeOf(typeof(INPUT))); System.Threading.Thread.Sleep(holdMs); SendInput(1, up, Marshal.SizeOf(typeof(INPUT)));
  }
}
'@
}
[void][Win32Cap]::SetProcessDPIAware()

$script:RestoredOnce = $false
# returns a 1280x720 bitmap of the game window, or $null when the game window cannot be captured right now
# (minimised, not running...). The window is brought to the front only once, at the start, so that the user can
# switch away and back without the tool stealing the focus.
function Get-GameScreen {
  $p = Get-Process FL_2026 -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 } | Select-Object -First 1
  if (-not $p) { return $null }
  if (-not $script:RestoredOnce) {
    $script:RestoredOnce = $true
    if ([Win32Cap]::IsIconic($p.MainWindowHandle)) { [void][Win32Cap]::ShowWindow($p.MainWindowHandle, 9) }
    [Win32Cap]::ForceForeground($p.MainWindowHandle)
    for ($i = 0; $i -lt 40 -and [Win32Cap]::IsIconic($p.MainWindowHandle); $i++) { Start-Sleep -Milliseconds 100 }
    Start-Sleep -Milliseconds 250
  }
  $script:GameHwnd = $p.MainWindowHandle
  if ([Win32Cap]::IsIconic($p.MainWindowHandle)) { return $null }
  $r = New-Object Win32Cap+RECT; [void][Win32Cap]::GetClientRect($p.MainWindowHandle, [ref]$r)
  if (($r.Right - $r.Left) -le 0 -or ($r.Bottom - $r.Top) -le 0) { return $null }
  $pt = New-Object Win32Cap+POINT; [void][Win32Cap]::ClientToScreen($p.MainWindowHandle, [ref]$pt)
  $w = $r.Right - $r.Left; $h = $r.Bottom - $r.Top
  $raw = New-Object System.Drawing.Bitmap($w, $h)
  $g = [System.Drawing.Graphics]::FromImage($raw); $g.CopyFromScreen($pt.X, $pt.Y, 0, 0, $raw.Size); $g.Dispose()
  if ($w -eq 1280 -and $h -eq 720) { return $raw }
  # the reader is calibrated for 1280x720: rescale other sizes (keeps the glyph sizes the templates expect)
  $bmp = New-Object System.Drawing.Bitmap(1280, 720); $g = [System.Drawing.Graphics]::FromImage($bmp)
  $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic; $g.DrawImage($raw, 0, 0, 1280, 720); $g.Dispose(); $raw.Dispose(); $bmp
}

function Test-StatsScreen($page) { $page.team -ne '' -and $page.selected_row -ge 0 -and $page.stats['minutes'] -ne $null }

function New-PlayerRecord($page) {
  $rec = [ordered]@{ row = $page.selected_row; name = $page.names[$page.selected_row]; stats = $page.stats; goalkeeper = $page.goalkeeper
                     low_confidence = $page.low_confidence }
  if ($IncludeHeatmap) { $rec['heatmap_rows_top_to_bottom'] = $page.heatmap_rows_top_to_bottom }
  $rec
}

$teams = @{}   # team name -> (row -> record)
# OCR can spell the same team name slightly differently on different frames: reuse an existing team whose
# name starts with the same 5 letters
function Resolve-Team([string]$name) {
  $norm = ($name -replace '[^\p{L}]', '').ToLower(); if ($norm.Length -gt 5) { $norm = $norm.Substring(0, 5) }
  foreach ($k in $teams.Keys) { $kn = ($k -replace '[^\p{L}]', '').ToLower(); if ($kn.Length -gt 5) { $kn = $kn.Substring(0, 5) }; if ($kn -eq $norm) { return $k } }
  $name
}
function Add-Page($page) {
  if (-not (Test-StatsScreen $page)) { return $false }
  $t = Resolve-Team $page.team
  if (-not $teams.ContainsKey($t)) { $teams[$t] = @{} }
  $teams[$t][[int]$page.selected_row] = New-PlayerRecord $page
  $true
}

if ($Png) {
  foreach ($f in $Png) { $b = [System.Drawing.Bitmap]::FromFile($f); $ok = Add-Page (Read-Page $b); $b.Dispose(); if (-not $ok) { Write-Warning "$f is not a recognised stats page" } }
}
elseif ($Live) {
  if ($Navigate) {
    # jump to the top of the list first (Up arrow, scan code 0x48, extended) so the run always starts at row 0
    $b0 = Get-GameScreen; if ($b0) { $b0.Dispose() }
    for ($i = 0; $i -lt 15; $i++) { [Win32Cap]::PressScan(0x48, $true, 80); Start-Sleep -Milliseconds 220 }
    Start-Sleep -Milliseconds 600
  }
  $deadline = (Get-Date).AddSeconds($TimeoutSec); $lastKey = ''; $warnedFocus = $false
  while ((Get-Date) -lt $deadline) {
    $bmp = Get-GameScreen
    if ($bmp -and $script:GameHwnd -and -not [Win32Cap]::IsForeground($script:GameHwnd)) {
      # the game ignores the controller/keyboard while it is not the active window (and may dim its screen)
      if (-not $warnedFocus) { Write-Host ("WARNING: the game is not the active window (foreground process id {0}); giving it focus" -f [Win32Cap]::ForegroundPid()); $warnedFocus = $true }
      [Win32Cap]::ForceForeground($script:GameHwnd); Start-Sleep -Milliseconds 300
    }
    if (-not $bmp) { Start-Sleep -Milliseconds 700; continue }      # game window not capturable right now (minimised?) -> keep waiting
    $page = Read-Page $bmp; $bmp.Dispose()
    if (Test-StatsScreen $page) {
      # (the OCR'd team name jitters from frame to frame, so it is not part of the page identity)
      $key = "$($page.selected_row)/$($page.stats['minutes'])/$($page.stats['touches'])/$($page.stats['passes'].value)/$($page.stats['speed_kmh'])"
      if ($key -ne $lastKey) {
        # read twice to make sure the page has finished animating before it is trusted
        Start-Sleep -Milliseconds $SettleMs; $b2 = Get-GameScreen; if (-not $b2) { continue }; $p2 = Read-Page $b2
        if ((Test-StatsScreen $p2) -and ($p2.selected_row -eq $page.selected_row) -and ($p2.stats | ConvertTo-Json -Compress) -eq ($page.stats | ConvertTo-Json -Compress)) {
          [void](Add-Page $p2); $lastKey = $key
          if ($SaveFrames) { if (-not (Test-Path $SaveFrames)) { New-Item -ItemType Directory -Force $SaveFrames | Out-Null }; $b2.Save((Join-Path $SaveFrames ("frame_row{0}_{1:HHmmss}.png" -f $p2.selected_row, (Get-Date)))) }
          $tn = Resolve-Team $p2.team
          Write-Host ("captured {0} row {1} ({2}) -- {3} players so far" -f $tn, $p2.selected_row, $p2.names[$p2.selected_row], $teams[$tn].Count)
          if ($teams[$tn].Count -ge $Players) { break }
          if ($Navigate) { [Win32Cap]::PressScan(0x50, $true, 80); Start-Sleep -Milliseconds $SettleMs }   # Down arrow, scan code 0x50 (extended)
        }
        $b2.Dispose()
      }
    }
    Start-Sleep -Milliseconds 300
  }
}
else { Write-Host 'Nothing to do: use -Png <files> or -Live (see the comment at the top).'; return }

$result = [ordered]@{
  captured_at = (Get-Date).ToString('o')
  note = 'stats keys: goals, penalty_goals, setpiece_goals, assists, shots{value,ok=on target}, passes{value,ok=successful}, crosses, fouls{value,ok=offsides}, free_kicks, corners, interceptions, minutes, touches, dribble_m, speed_kmh, tackles{value,ok=successful}, clearances. heatmap: 15 rows x 10 columns of 0-9.'
  teams = @()
}
$result.teams = @(foreach ($t in $teams.Keys) { [ordered]@{ team = $t; players = @(foreach ($r in ($teams[$t].Keys | Sort-Object)) { $teams[$t][$r] }) } })
$dir = Split-Path -Parent $Out; if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Force $dir | Out-Null }
$result | ConvertTo-Json -Depth 8 | Set-Content $Out -Encoding utf8
"wrote $Out : $((($result.teams | ForEach-Object { $_.players.Count }) -join ', ')) player(s)"
