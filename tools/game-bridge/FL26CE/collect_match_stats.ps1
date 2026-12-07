# SINGLE ENTRY POINT: collects the per-player stats of the finished FL26 match that is shown on the post-match
# "Личные игровые записи" screen and writes ONE json file (success or failure) with a stable format.
# See README_collect_match_stats.md for the format and for how to call it from the C# app.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File collect_match_stats.ps1 [-OutJson <path>] [-NoElevate]
#
# Exit codes: 0 ok | 1 game not running / not in front | 2 not elevated (and elevation refused) | 3 stats page not open
#             4 could not reach the first row | 5 reader failed or too few players | 6 unexpected error
param([string]$OutJson = 'C:\Games\spfl26\FL26CE\match_stats.json', [switch]$NoElevate)
$ErrorActionPreference = 'Stop'
$here = 'C:\Games\spfl26\FL26CE'
$started = Get-Date
$script:warn = @()

function Write-Result($ok, $code, $err, $teams, $frames) {
  $o = [ordered]@{
    schema_version = 1
    ok             = [bool]$ok
    exit_code      = [int]$code
    error          = $err
    started_at     = $started.ToString('o')
    finished_at    = (Get-Date).ToString('o')
    source         = 'post-match personal records screen (reader)'
    duration_s     = [math]::Round(((Get-Date) - $started).TotalSeconds, 1)
    warnings       = @($script:warn)
    frames_dir     = $frames
    teams          = $teams
  }
  $tmp = $OutJson + '.tmp'
  ($o | ConvertTo-Json -Depth 8) | Set-Content -Path $tmp -Encoding UTF8
  Move-Item -Force $tmp $OutJson
}

$isAdmin = (New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
  if ($NoElevate) { Write-Result $false 2 'not elevated: the game runs as administrator, input would be blocked' @() ''; exit 2 }
  # relaunch elevated (shows one UAC prompt); the elevated copy writes $OutJson itself
  try {
    $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-OutJson', "`"$OutJson`"")
    exit $p.ExitCode
  } catch { Write-Result $false 2 ('elevation refused or failed: ' + $_.Exception.Message) @() ''; exit 2 }
}

try {
  $raw = Join-Path $here 'player_stats_last.json'
  if (Test-Path $raw) { Remove-Item $raw -Force }
  $console = Join-Path $here 'auto_collect_console.txt'
  & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here 'auto_collect_stats.ps1') -OutJson $raw *> $console
  $code = $LASTEXITCODE
  # a keystroke lost or doubled on the page (7) is tried once more: the game is still on the stats page, and the reader finds it there
  if ($code -eq 7) {
    Copy-Item $console (Join-Path $here 'auto_collect_console_try1.txt') -Force
    & powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $here 'auto_collect_stats.ps1') -OutJson $raw *> $console
    $code = $LASTEXITCODE
  }
  $frames = (Get-ChildItem (Join-Path $here 'shots') -Directory -Filter 'auto_*' | Sort-Object Name | Select-Object -Last 1).FullName
  if ($code -ne 0) {
    $msg = switch ($code) { 1 { 'game not running or could not be brought to the front' } 3 { 'neither the stats page nor the post-match menu was found, or the menu tile could not be confirmed (nothing was pressed)' } 4 { 'could not reach the first row of the list' } 5 { 'switching to the other team page failed' } 7 { 'too much interference (keys not registering or the list kept moving); no data returned' } 8 { 'the player list scrolls (more players than visible rows): not supported yet; diagnostic frames were saved, no data returned' } default { "collector failed with exit code $code" } }
    Write-Result $false $code $msg @() $frames; exit $code
  }
  if (-not (Test-Path $raw)) { Write-Result $false 5 'reader produced no output' @() $frames; exit 5 }
  $j = Get-Content $raw -Raw | ConvertFrom-Json
  $script:warn = @($j.warnings | Where-Object { $_ })
  $teams = @()
  foreach ($t in $j.teams) {
    $players = @()
    foreach ($p in $t.players) {
      $s = $p.stats
      $gk = $null
      if ($p.goalkeeper -and ([int]$p.row -eq 0 -or [int]$p.goalkeeper.saves -gt 0 -or [int]$p.goalkeeper.shots_on_target_against.value -gt 0)) {
        $gk = [ordered]@{ shots_on_target_against = [int]$p.goalkeeper.shots_on_target_against.value; shots_on_target_against_saved = [int]$p.goalkeeper.shots_on_target_against.ok; saves = [int]$p.goalkeeper.saves }
      }
      $lc = @(); if ($p.low_confidence) { $lc = @($p.low_confidence.PSObject.Properties.Name | Where-Object { $_ }) }
      $players += [ordered]@{
        row = [int]$p.row; name = $p.name; is_substitute = ([int]$p.row -ge 11); rating = $p.rating
        minutes = [int]$s.minutes; goals = [int]$s.goals; penalty_goals = [int]$s.penalty_goals; setpiece_goals = [int]$s.setpiece_goals; assists = [int]$s.assists
        shots = [int]$s.shots.value; shots_on_target = [int]$s.shots.ok
        passes = [int]$s.passes.value; passes_completed = [int]$s.passes.ok
        crosses = [int]$s.crosses; fouls = [int]$s.fouls.value; offsides = [int]$s.fouls.ok
        free_kicks = [int]$s.free_kicks; corners = [int]$s.corners; interceptions = [int]$s.interceptions; touches = [int]$s.touches
        dribble_distance_m = [double]$s.dribble_m; avg_speed_kmh = [double]$s.speed_kmh
        tackles = [int]$s.tackles.value; tackles_won = [int]$s.tackles.ok; clearances = [int]$s.clearances
        goalkeeper = $gk; low_confidence_fields = $lc
      }
    }
    $teams += [ordered]@{ name = $t.team; players = $players }
  }
  $enough = ($teams.Count -ge 2) -and (@($teams | Where-Object { $_.players.Count -ge 11 }).Count -ge 2)
  if (-not $enough) { Write-Result $false 5 'reader returned fewer than 2 teams with 11+ players' $teams $frames; exit 5 }
  Write-Result $true 0 $null $teams $frames
  exit 0
} catch {
  Write-Result $false 6 ('unexpected error: ' + $_.Exception.Message) @() ''
  exit 6
}
