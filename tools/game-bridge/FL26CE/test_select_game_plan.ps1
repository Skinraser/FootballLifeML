# Harness for select_game_plan.ps1: with the game at the match menu, sets a side's game plan from a squad.json and reports, then puts the
# focus back on the kick-off tile (it does not kick off). Elevated only.
#   test_select_game_plan.ps1 -SquadJson "<game>\SiderAddons\career\squad.json" -Side away
param([string]$SquadJson = 'C:\Games\SP Football Life 2027\SiderAddons\career\squad.json', [string]$Side = '')
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
$here = 'C:\Games\spfl26\FL26CE'
. "$here\..\FL26Reader\ocr_lib.ps1"
$shotDir = "$here\shots\run_match"; New-Item -ItemType Directory -Force $shotDir | Out-Null
$script:n = 600
function Send-Keys([string]$keys, [int]$delay = 1500) {
  $script:n++; $shot = ("$shotDir\step_{0:000}.png" -f $script:n); $t = Get-Date
  if ($keys -eq '') { $keys = '""' }
  for ($try = 0; $try -lt 12; $try++) {
    & powershell -NoProfile -ExecutionPolicy Bypass -File "$here\probe_keys.ps1" -Keys $keys -DelayMs $delay -Shot $shot | Out-Null
    if ((Test-Path $shot) -and (Get-Item $shot).LastWriteTime -ge $t) { return $shot }
    Start-Sleep 3
  }
  throw "keys '$keys' not sent (game not in front?)"
}
function Read-Region([string]$shot, [int]$x, [int]$y, [int]$w, [int]$h, [bool]$lightText, [string]$lang = 'en-US') {
  $bmp = New-Object System.Drawing.Bitmap($shot)
  try { $s = 1280.0 / $bmp.Width; $words = Get-Words $bmp ([int]($x * $s)) ([int]($y * $s)) ([int]($w * $s)) ([int]($h * $s)) $lang 3 150 $lightText; (($words | ForEach-Object { $_.Text }) -join ' ') } finally { $bmp.Dispose() }
}
$report = "$here\discover\test_select_game_plan.txt"
. "$here\select_formation.ps1"
. "$here\select_game_plan.ps1"
if (-not (Get-Command Set-GamePlan -ErrorAction SilentlyContinue)) { 'FAILED: select_game_plan.ps1 did not load' | Set-Content $report -Encoding UTF8; exit 1 }
$squad = Get-Content $SquadJson -Raw -Encoding UTF8 | ConvertFrom-Json
if (-not $Side) { $Side = [string]$squad.user_side }
$plan = $squad.$Side.game_plan
if (-not $plan) { "FAILED: no game_plan for the $Side side in $SquadJson" | Set-Content $report -Encoding UTF8; exit 1 }
$start = Get-Date
$why = Set-GamePlan -Side $Side -Plan $plan
$seconds = [int]((Get-Date) - $start).TotalSeconds
$focus = Set-KickOffFocus
$out = @($(if ($why) { "FAILED: $why" } else { "OK: the $Side side's game plan is set" }), "seconds: $seconds", "kick-off tile in focus: $focus")
$out | Set-Content $report -Encoding UTF8
$out
