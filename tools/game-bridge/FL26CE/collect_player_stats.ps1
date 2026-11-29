# One command that collects the per-player stats of a finished FL26 match from the post-match "Личные игровые записи" screen.
# Usage: run this script, switch to the game (stats page open on the FIRST player, Sider overlay hidden), then press
#   Down through the list, press RB to switch to the other team, press Down through that list too.
# The script captures a frame after every D-pad / LB / RB press while the game is in front, stops itself 25 s after the last
# press (or at 90 shots / 15 min / stop.txt), runs the reader on all frames and writes the JSON.
# Read-only: it touches no game memory and sends no input to the game.
param([string]$OutJson = 'C:\Games\spfl26\FL26CE\player_stats_last.json')
$ErrorActionPreference = 'Stop'
$work = 'C:\Games\spfl26\FL26CE\shots\collect_' + (Get-Date -Format 'yyyyMMdd_HHmmss')
New-Item -ItemType Directory -Force $work | Out-Null
Add-Type -AssemblyName System.Windows.Forms, System.Drawing
Add-Type -TypeDefinition @'
using System; using System.Runtime.InteropServices;
public class XI4 {
  [StructLayout(LayoutKind.Sequential)] public struct GP { public ushort Buttons; public byte LT, RT; public short LX, LY, RX, RY; }
  [StructLayout(LayoutKind.Sequential)] public struct ST { public uint Packet; public GP Pad; }
  [DllImport("xinput1_4.dll")] public static extern uint XInputGetState(uint i, out ST s);
  [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
}
'@
$stop = Join-Path $work 'stop.txt'
function GameFront { $h = [XI4]::GetForegroundWindow(); $p = 0; [void][XI4]::GetWindowThreadProcessId($h, [ref]$p); try { (Get-Process -Id $p).ProcessName -eq 'FL_2026' } catch { $false } }
$b = [System.Windows.Forms.Screen]::PrimaryScreen.Bounds
function Shot($name) {
  $bmp = New-Object System.Drawing.Bitmap $b.Width, $b.Height
  $g = [System.Drawing.Graphics]::FromImage($bmp); $g.CopyFromScreen($b.Location, [System.Drawing.Point]::Empty, $b.Size); $g.Dispose()
  $bmp.Save((Join-Path $work $name), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
}
Write-Host "Waiting for the game window. Work folder: $work"
$n = 0; $prev = 0; $wasFront = $false; $t0 = Get-Date; $last = Get-Date; $started = $false
while ($true) {
  if (Test-Path $stop) { break }
  if (((Get-Date) - $t0).TotalMinutes -gt 15 -or $n -ge 90) { break }
  if ($started -and ((Get-Date) - $last).TotalSeconds -gt 25) { break }
  if (-not $started -and ((Get-Date) - $t0).TotalMinutes -gt 5) { Write-Host 'No input in 5 minutes, giving up.'; break }
  $front = GameFront
  if ($front -and -not $wasFront) { Start-Sleep -Milliseconds 700; $n++; Shot ('p_{0:000}_front.png' -f $n); $started = $true; $last = Get-Date; Write-Host "shot $n (game in front)" }
  $wasFront = $front
  $s = New-Object XI4+ST
  if ([XI4]::XInputGetState(0, [ref]$s) -eq 0) {
    $m = [int]$s.Pad.Buttons -band 0x30F            # D-pad (0xF) + LB 0x100 + RB 0x200
    $edge = $m -band (-bnot $prev); $prev = $m
    if ($edge -ne 0 -and $front) { $last = Get-Date; Start-Sleep -Milliseconds 450; $n++; Shot ('p_{0:000}_b{1:X}.png' -f $n, $edge); Write-Host "shot $n" }
  }
  Start-Sleep -Milliseconds 20
}
Write-Host "Captured $n frames. Reading..."
$pngs = @(Get-ChildItem (Join-Path $work 'p_*.png') | Sort-Object Name | ForEach-Object { $_.FullName })
if ($pngs.Count -eq 0) { Write-Host 'No frames captured.'; exit 1 }
Push-Location 'C:\Games\spfl26\FL26Reader'
try { & .\read_player_stats.ps1 -Png $pngs -Out $OutJson } finally { Pop-Location }
Write-Host "Done: $OutJson  (frames kept in $work)"
