# One career match: plays the app's export in the game (run_match.ps1) and delivers the result back to the app.
#   powershell -NoProfile -ExecutionPolicy Bypass -File play_career_match.ps1 -Squad <FL folder>\SiderAddons\career\squad.json [-GameDir <FL folder>]
# With -GameDir naming a folder that has the game's starter, everything is done from there: crests and kits, starting the game,
# the menus (launch_game.ps1), then the match. One administrator prompt. Without it the game must be at its main menu already
# (run_match.ps1's preconditions, README_run_match.md). The run's own result is kept next to the squad file.
# Exit codes: 0 delivered | 1 played but not delivered | 2 not elevated | otherwise launch_game.ps1's or run_match.ps1's
param([Parameter(Mandatory)][string]$Squad, [string]$RunnerDir = 'C:\Games\spfl26\FL26CE', [int]$MatchTimeoutMin = 0, [switch]$NativeWrite,
      [string]$GameDir = '', [string]$Log = '', [switch]$KeepGame)
$ErrorActionPreference = 'Stop'

$Squad = (Resolve-Path $Squad).Path
$out = Join-Path (Split-Path $Squad) 'run_result.json'
$status = Join-Path (Split-Path $Squad) 'run_status.json'    # the app reads this while the match is on
# an elevated run's output can't be read by whoever started it, so it is kept in -Log and shown at the end
function Say { process { $_; if ($Log) { Add-Content -Path $Log -Value $_ -Encoding UTF8 } } }
$wholeRun = $GameDir -and (Test-Path (Join-Path $GameDir 'FL 2027 start.exe'))
$launcher = Join-Path $PSScriptRoot 'launch_game.ps1'

if ($wholeRun -and -not $Log) {
  # what can be checked without the administrator prompt is checked before asking for it
  foreach ($f in $out, $status) { if (Test-Path $f) { Remove-Item $f } }
  & powershell -NoProfile -ExecutionPolicy Bypass -File $launcher -GameDir $GameDir -Status $status -CheckOnly
  if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
  $isAdmin = (New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
  if (-not $isAdmin) {
    $Log = Join-Path (Split-Path $Squad) 'run_output.log'
    if (Test-Path $Log) { Remove-Item $Log }
    $a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-Squad', "`"$Squad`"", '-RunnerDir', "`"$RunnerDir`"",
           '-MatchTimeoutMin', $MatchTimeoutMin, '-GameDir', "`"$GameDir`"", '-Log', "`"$Log`"")
    if ($NativeWrite) { $a += '-NativeWrite' }
    if ($KeepGame) { $a += '-KeepGame' }
    # not -Wait: that waits for everything the elevated run started too (the pad daemon outlives it), and the app's "a match is being played" lock stayed on
    try { $p = Start-Process powershell -Verb RunAs -PassThru -WindowStyle Hidden -ArgumentList $a }
    catch { "the administrator prompt was declined; nothing delivered"; exit 2 }
    $p.WaitForExit()
    if (Test-Path $Log) { Get-Content $Log -Encoding UTF8 }
    exit $p.ExitCode
  }
} else {
  foreach ($f in $out, $status) { if (Test-Path $f) { Remove-Item $f } }
}

$a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $RunnerDir 'run_match.ps1'), '-SquadJson', $Squad, '-Out', $out, '-Status', $status,
       '-MatchTimeoutMin', $MatchTimeoutMin)
# the game is dressed for the match's competition (its name and logo, scoreboard, ball, referee kit, stadium) before it starts,
# because it reads those at its start: world_link\apply_match_link.ps1 takes the squad file's "competition". Never stops the match.
$link = Join-Path $RunnerDir 'world_link\apply_match_link.ps1'
if ($wholeRun -and (Test-Path $link)) {
  try {
    $comp = (Get-Content $Squad -Raw -Encoding UTF8 | ConvertFrom-Json).competition
    if ($comp) {
      "league data: $($comp.kind) $($comp.name)" | Say
      & powershell -NoProfile -ExecutionPolicy Bypass -File $link -SquadJson $Squad | Say
      if ($LASTEXITCODE -ne 0) { "league data: the switch returned $LASTEXITCODE; the match goes on with the game's data as it is" | Say }
    } else { 'league data: the squad file names no competition; left as it is' | Say }
  } catch { "league data: not switched ($($_.Exception.Message)); the match goes on" | Say }
}
if ($wholeRun) {
  & powershell -NoProfile -ExecutionPolicy Bypass -File $launcher -GameDir $GameDir -Squad $Squad -RunnerDir $RunnerDir -Status $status | Say
  if ($LASTEXITCODE -ne 0) { $code = $LASTEXITCODE; "the game could not be got ready (exit $code); nothing delivered" | Say; exit $code }
  $a += '-AtLeagueScreen'
  # the squads are written through Cheat Engine when its bridge is running, otherwise directly
  $alive = Get-Item (Join-Path $RunnerDir 'alive.txt') -ErrorAction SilentlyContinue
  if (-not $alive -or ((Get-Date) - $alive.LastWriteTime).TotalSeconds -gt 15) { $NativeWrite = $true }
}
if ($NativeWrite) { $a += '-NativeWrite' }
& powershell $a
$code = $LASTEXITCODE

# The game this run started is closed when the run ends: an open game cannot start the next match (the next run launches it again
# from the start), and it only holds the club data of a match that is over. -KeepGame leaves it open; a game that was already open
# when the run began (no -GameDir) is never closed.
function Close-Game {
  if (-not $wholeRun -or $KeepGame) { return }
  $g = Get-Process -Name 'FL_2027' -ErrorAction SilentlyContinue
  if (-not $g) { return }
  [void]($g | ForEach-Object { $_.CloseMainWindow() })
  [void]($g | Wait-Process -Timeout 15 -ErrorAction SilentlyContinue)
  Get-Process -Name 'FL_2027' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
  'the game was closed' | Say
}

# 7 = full time reached but the stats were not read: the score is still delivered
if (($code -ne 0 -and $code -ne 7) -or -not (Test-Path $out)) {
  $why = 'it wrote no result (was the administrator prompt declined?)'
  if (Test-Path $out) { $why = (Get-Content $out -Raw -Encoding UTF8 | ConvertFrom-Json).error }
  "the match run failed (exit $code): $why; nothing delivered" | Say
  Close-Game
  if ($code) { exit $code }; exit 1
}
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'deliver_result.ps1') -Result $out -Squad $Squad | Say
$deliverCode = $LASTEXITCODE
# the run's own reading (timeline and all) and the squads it was played with, kept for looking into afterwards
try {
  $keep = Join-Path (Split-Path $Squad) ('runs\' + (Get-Date).ToString('yyyyMMdd-HHmmss'))
  New-Item -ItemType Directory -Force $keep | Out-Null
  Copy-Item $out, $Squad $keep
} catch { $null = $_ }
Close-Game
exit $deliverCode
