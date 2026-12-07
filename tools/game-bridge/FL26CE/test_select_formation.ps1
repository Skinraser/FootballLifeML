# Harness for select_formation.ps1: with the game at the match menu, picks a formation and reports. Elevated only.
#   test_select_formation.ps1 -Side away -Index 1 -Name 4-2-3-1
param([string]$Side = 'away', [int]$Index = 1, [string]$Name = '4-2-3-1')
Add-Type -AssemblyName System.Drawing, System.Windows.Forms
$here = 'C:\Games\spfl26\FL26CE'
. "$here\..\FL26Reader\ocr_lib.ps1"
$shotDir = "$here\shots\run_match"; New-Item -ItemType Directory -Force $shotDir | Out-Null
$script:n = 500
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
. "$here\select_formation.ps1"
if (-not (Get-Command Select-GameFormation -ErrorAction SilentlyContinue)) { "FAILED: select_formation.ps1 did not load" | Set-Content "$here\discover\test_select_formation.txt"; exit 1 }
$r = Select-GameFormation -Side $Side -Index $Index -Name $Name
$out = if ($r) { "FAILED: $r" } else { "OK: $Name set on the $Side side" }
$out | Set-Content "$here\discover\test_select_formation.txt"
$out
