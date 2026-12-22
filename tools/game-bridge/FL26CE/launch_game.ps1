# Brings FL27 from closed (or its title screen, or its main menu) to Kick Off's team selection, for run_match.ps1 -AtLeagueScreen.
#   powershell -NoProfile -ExecutionPolicy Bypass -File launch_game.ps1 -GameDir <FL27 folder> [-Squad squad.json] [-Status status.json]
# Needs an elevated process (the game runs as administrator), except with -CheckOnly. With the game closed, the two slot clubs
# are first given the crests and kits of the squad file's clubs. UI: 1600x900, Russian.
# Exit codes: 0 at team selection | 1 the game didn't start | 2 not elevated | 3 team selection not reached | 4 the app's world is not active
param([Parameter(Mandatory)][string]$GameDir, [string]$Squad = '', [string]$RunnerDir = 'C:\Games\spfl26\FL26CE', [string]$Status = '',
      [string]$OcrLib = '', [int]$LoadTimeoutSec = 300, [int]$PauseMs = 1200,
      [switch]$CheckOnly,
      [switch]$NavigateOnly)    # only the screens, for a game already in front of you (and for tests)
$ErrorActionPreference = 'Stop'
$world = '_FL26AppWorld'
$process = 'FL_2027'
if (-not $OcrLib) { $OcrLib = "$RunnerDir\..\FL26Reader\ocr_lib.ps1" }

function Set-State($s, $m) {
  if ($Status) { ([ordered]@{ state = $s; message = $m; updated_at = (Get-Date).ToString('o') } | ConvertTo-Json) | Set-Content $Status -Encoding UTF8 }
}
# the controllers are muted inside the game (pad_mute.ps1) from its start until run_match.ps1 has kicked off
function Set-PadMute($state) { if (-not $NavigateOnly -and -not $CheckOnly -and (Test-Path "$RunnerDir\pad_mute.ps1")) { & powershell -NoProfile -ExecutionPolicy Bypass -File "$RunnerDir\pad_mute.ps1" $state | Out-Null } }
function Fail($code, $why) { if (Test-Path "$RunnerDir\pad_mute.json") { Set-PadMute '-Off' }; Set-State 'failed' $why; $why; exit $code }

if (-not $NavigateOnly) {
  $ini = Join-Path $GameDir 'SiderAddons\sider.ini'
  if (-not (Test-Path $ini)) { Fail 1 "$ini is missing" }
  if (-not (Select-String -Path $ini -Pattern ('^\s*cpk\.root\s*=\s*"[^"]*\\' + $world + '"') -Quiet)) {
    Fail 4 "the game world $world is not active: close the game and activate it in FL26 Mod Studio"
  }
  if ($CheckOnly) { exit 0 }
  $isAdmin = (New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
  if (-not $isAdmin) { Fail 2 'not elevated: the game runs as administrator, input would be blocked' }
}

# ---- the slot clubs' crests and kits, read by the game as it starts. A problem here never stops the match.
function Set-Looks($sq) {
  $flags = Join-Path $GameDir "SiderAddons\livecpk\$world\common\render\symbol\flag"
  Add-Type -AssemblyName System.Drawing
  foreach ($i in 0, 1) {
    $side = @($sq.home, $sq.away)[$i]; $team = @($sq.home_team, $sq.away_team)[$i]
    if (-not $side.crest -or -not (Test-Path $side.crest)) {
      # the slot must not keep the crest the previous match put there: back to the game's own (or none)
      $back = 0
      foreach ($suffix in '_r', '_r_l', '_r_ll') {
        $file = Join-Path $flags ('e_{0:000000}{1}.png' -f [int]$team, $suffix)
        if (-not (Test-Path "$file.ours")) { continue }
        if (Test-Path "$file.original") { Copy-Item "$file.original" $file -Force } else { Remove-Item $file -Force -ErrorAction SilentlyContinue }
        Remove-Item "$file.ours" -Force; $back++
      }
      "no crest for $($side.name): " + $(if ($back) { "the slot's own crest is back" } else { "the slot keeps its own" }); continue
    }
    try {
      $source = [System.Drawing.Image]::FromFile($side.crest)
      try {
        New-Item -ItemType Directory -Force $flags | Out-Null
        foreach ($size in @(@('_r', 128), @('_r_l', 256), @('_r_ll', 512))) {
          $file = Join-Path $flags ('e_{0:000000}{1}.png' -f [int]$team, $size[0])
          if ((Test-Path $file) -and -not (Test-Path "$file.original")) { Copy-Item $file "$file.original" }
          # centred, in its own proportions
          $px = $size[1]; $k = [math]::Min($px / $source.Width, $px / $source.Height); $w = [int]($source.Width * $k); $h = [int]($source.Height * $k)
          $bmp = New-Object System.Drawing.Bitmap $px, $px
          $g = [System.Drawing.Graphics]::FromImage($bmp)
          $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
          $g.DrawImage($source, [int](($px - $w) / 2), [int](($px - $h) / 2), $w, $h); $g.Dispose()
          $bmp.Save($file, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
          Set-Content "$file.ours" 'written by launch_game.ps1' -Encoding ASCII    # so a later match with no crest knows to put the slot's own back
        }
      } finally { $source.Dispose() }
      "crest set for $($side.name)"
    } catch { "crest for $($side.name) not set: $($_.Exception.Message)" }
  }
  # kits: the kit library's folders are named after their clubs
  $library = Join-Path $GameDir 'SiderAddons\content\kits\_FL26Megapack'
  $folders = @(Get-ChildItem $library -Directory -ErrorAction SilentlyContinue | ForEach-Object { Get-ChildItem $_.FullName -Directory } |
               Where-Object { Test-Path (Join-Path $_.FullName 'p1\config.txt') })
  # your own choices first: kit_overrides.txt in the runner folder, one "Club name = League\Kit folder" a line (the folder is one in the library)
  $overrides = @{}
  $ovFile = Join-Path $RunnerDir 'kit_overrides.txt'
  if (Test-Path $ovFile) {
    foreach ($line in [IO.File]::ReadAllLines($ovFile, [Text.Encoding]::UTF8)) {
      if ($line -match '^\s*([^#=][^=]*?)\s*=\s*(.+?)\s*$') { $overrides[$Matches[1].Trim().ToLowerInvariant()] = $Matches[2].Trim() }
    }
  }
  $kits = @(foreach ($side in $sq.home, $sq.away) {
    # the world's own choice first: the club's kit_folder in the database, sent in the squad file
    if ($side.kit) {
      if (Test-Path (Join-Path $library "$($side.kit)\p1\config.txt")) { $side.kit; continue }
      "the world's kit '$($side.kit)' for $($side.name) is not a complete folder in the kit library" | Out-Host
    }
    $chosen = $overrides[([string]$side.name).ToLowerInvariant()]
    if ($chosen) { if (Test-Path (Join-Path $library "$chosen\p1\config.txt")) { $chosen; continue } else { "kit_overrides.txt: no complete kit folder '$chosen' in the library" | Out-Host } }
    # no world choice: a folder named exactly like the club, when only one is. Anything looser ("Arsenal Kyiv" took the English
    # Arsenal) is the app's job, which knows the league and the country: Clubs > Assign kits, or kit_overrides.txt
    $same = @($folders | Where-Object { $_.Name -eq $side.name })
    $hit = if ($same.Count -eq 1) { $same[0] } else { $null }
    if ($same.Count -gt 1) { "more than one kit folder is named $($side.name): give it one with Assign kits or kit_overrides.txt" | Out-Host }    if ($hit) { "$($hit.Parent.Name)\$($hit.Name)" } else { '' }
  })
  # called even with a club missing: its slot loses the previous match's line, so it never wears another club's kit
  $a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$RunnerDir\set_kits.ps1`"", '-HomeId', $sq.home_team, '-AwayId', $sq.away_team,
         '-HomeKit', "`"$($kits[0])`"", '-AwayKit', "`"$($kits[1])`"")
  $p = Start-Process powershell -NoNewWindow -Wait -PassThru -ArgumentList $a
  if ($p.ExitCode -ne 0) { 'kits not set' }
  foreach ($i in 0, 1) {
    $name = @($sq.home, $sq.away)[$i].name
    if ($kits[$i]) { "kit for ${name}: $($kits[$i])" } else { "no kit for $name in the kit library: it wears the world's placeholder kit" }
  }
}

# ---- the screen
try { . $OcrLib } catch { Fail 3 ('cannot load the screen reader: ' + $_.Exception.Message) }
$shotDir = Join-Path $env:TEMP 'fl26-launch'; New-Item -ItemType Directory -Force $shotDir | Out-Null
$script:n = 0
# brings the game to the front, sends the keys (none when empty) and returns the screenshot taken afterwards, or $null
function Send-Keys([string]$keys) {
  $script:n++; $shot = ("$shotDir\screen_{0:000}.png" -f $script:n)
  if (Test-Path $shot) { Remove-Item $shot }
  if ($keys -eq '') { $keys = '""' }
  try { & "$RunnerDir\probe_keys.ps1" -Keys $keys -DelayMs $PauseMs -Shot $shot | Out-Null } catch { $null = $_ }     # in this process: no PowerShell to start
  if (Test-Path $shot) { $shot }
}
# OCR a region given in 1600x900 screenshot coordinates
function Read-Region([string]$shot, [int]$x, [int]$y, [int]$w, [int]$h, [string]$lang = 'en-US') {
  $bmp = New-Object System.Drawing.Bitmap($shot)
  try {
    $s = 1280.0 / $bmp.Width
    (@(Get-Words $bmp ([int]($x * $s)) ([int]($y * $s)) ([int]($w * $s)) ([int]($h * $s)) $lang 3 150 $true) | ForEach-Object { $_.Text }) -join ' '
  } finally { $bmp.Dispose() }
}
function Screen-Of([string]$shot) {
  if (-not $shot) { return 'none' }
  # the title screen names the versions at the bottom left
  if ((Read-Region $shot 60 815 340 55) -match '(?i)edit\s*file|exe\s*2\d') { return 'title' }
  # team selection is headed "Doma" and "V gostyakh" (home, away), and so is the controller selection before it, which has the
  # user's name ("Polzovatel 1") under the home header: that one needs its own Enter
  if ((Read-Region $shot 150 45 580 60 'ru') -match '\u0414\u043e\u043c\u0430' -and (Read-Region $shot 870 45 580 60 'ru') -match '\u0433\u043e\u0441\u0442') {
    if (((Read-Region $shot 300 105 330 50 'ru') -match '\u041f\u043e\u043b\u044c\u0437\u043e\u0432') -or ((Read-Region $shot 1000 105 400 50 'ru') -match '\u041f\u043e\u043b\u044c\u0437\u043e\u0432')) { return 'controllers' }     # his pad under Home, or moved to Away
    return 'teams'
  }
  'other'
}

$started = $false
if (-not $NavigateOnly -and -not (Get-Process -Name $process -ErrorAction SilentlyContinue)) {
  if ($Squad) {
    Set-State 'launching' 'setting the crests and kits'
    try { Set-Looks (Get-Content $Squad -Raw -Encoding UTF8 | ConvertFrom-Json) } catch { "crests and kits not set: $($_.Exception.Message)" }
    # both sides' formations and game plans, into the world's tables, which the game reads as it starts. A problem here never stops the match.
    Set-State 'launching' 'setting the formations'
    & powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\set_formations.ps1" -Tables (Join-Path $GameDir "SiderAddons\livecpk\$world\common\etc\pesdb") -Squad $Squad
    Set-State 'launching' 'setting the tactics'
    & powershell -NoProfile -ExecutionPolicy Bypass -File "$PSScriptRoot\set_tactics.ps1" -Tables (Join-Path $GameDir "SiderAddons\livecpk\$world\common\etc\pesdb") -Squad $Squad
  }
  Set-State 'launching' 'starting the game'
  $sider = Join-Path $GameDir 'SiderAddons\sider.exe'
  if (-not (Get-Process -Name 'sider' -ErrorAction SilentlyContinue)) { Start-Process $sider -WorkingDirectory (Split-Path $sider); Start-Sleep 2 }
  Start-Process (Join-Path $GameDir 'FL 2027 start.exe') -WorkingDirectory $GameDir
  $started = $true
}

# ---- wait for a screen to read, then press Enter until team selection shows
$deadline = (Get-Date).AddSeconds($LoadTimeoutSec)
if ($started) {
  while (-not (Get-Process -Name $process -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 })) {
    if ((Get-Date) -gt $deadline) { Fail 1 'the game did not start' }
    Start-Sleep 2
  }
}
Set-State 'opening_menu' 'waiting for the game'
Set-PadMute '-On'
$screen = Screen-Of (Send-Keys '')
# a game being started is not ready until its title screen shows
while (($started -and $screen -ne 'title') -or $screen -eq 'none') {
  if ((Get-Date) -gt $deadline) { Fail 3 "the title screen did not show in $LoadTimeoutSec s" }
  Start-Sleep -Milliseconds $PauseMs
  $screen = Screen-Of (Send-Keys '')
}
# from the title screen there are menus and notices to pass; from the main menu three presses lead to team selection
$presses = 4; if ($screen -eq 'title') { $presses = 12 }
Set-PadMute '-On'          # again: some input libraries are loaded only by now
# the squad writer has to find the player table in a freshly started game (about 30 s): done now, read-only, while the menus are
# passed, so the write at team selection finds it at once (a failure here only means the write searches for it itself)
$scan = $null
if (-not $NavigateOnly -and $Squad -and (Test-Path "$RunnerDir\native_squad.ps1")) {
  $scan = Start-Process powershell -WindowStyle Hidden -PassThru -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$RunnerDir\native_squad.ps1`"", '-SquadJson', "`"$Squad`"", '-ReadOnly'
}
Set-State 'opening_menu' 'opening Kick Off'
# away fixtures: the pad is given to the user's own side on the controller screen (it starts under "Home"; Right moves it across)
$userAway = $false
if ($Squad -and (Test-Path $Squad)) { try { $userAway = ((Get-Content $Squad -Raw -Encoding UTF8 | ConvertFrom-Json).user_side -eq 'away') } catch { $null = $_ } }
$gaveAway = $false
$padRx = '\u041f\u043e\u043b\u044c\u0437\u043e\u0432'     # "Polzov(atel 1)": the user's name above his pad
for ($i = 0; $i -lt $presses -and $screen -ne 'teams'; $i++) {
  if ($screen -eq 'controllers' -and $userAway -and -not $gaveAway) {
    $gaveAway = $true; $onAway = $false
    for ($m = 0; $m -lt 3 -and -not $onAway; $m++) {
      $shot = Send-Keys 'Right'
      if ($shot -and (Read-Region $shot 1000 105 400 50 'ru') -match $padRx) { $onAway = $true }
    }
    if ($onAway) { 'the pad is on the away side' }
    else {
      for ($m = 0; $m -lt 3; $m++) { $shot = Send-Keys 'Left'; if ($shot -and (Read-Region $shot 300 105 330 50 'ru') -match $padRx) { break } }
      'the pad could not be moved to the away side: it stays under Home'
    }
  }
  $screen = Screen-Of (Send-Keys 'Enter')
  # a screen still loading is looked at again before another press, which would land on whatever it becomes
  for ($look = 0; $look -lt 2 -and $screen -ne 'teams'; $look++) { Start-Sleep -Milliseconds $PauseMs; $screen = Screen-Of (Send-Keys '') }
}
if ($screen -ne 'teams') { Fail 3 "team selection was not reached (last screen: $screen; screenshots in $shotDir)" }
if ($scan) { $null = $scan.WaitForExit(60000) }          # two searches at once would only slow each other
'at team selection'
exit 0
