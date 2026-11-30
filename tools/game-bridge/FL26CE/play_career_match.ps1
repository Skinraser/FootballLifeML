# One career match: plays the app's export in the game (run_match.ps1) and delivers the result back to the app.
#   powershell -NoProfile -ExecutionPolicy Bypass -File play_career_match.ps1 -Squad <FL folder>\SiderAddons\career\squad.json
# The game's preconditions are run_match.ps1's (README_run_match.md). The run's own result is kept next to the squad file.
# Exit codes: 0 delivered | 1 played but not delivered | otherwise run_match.ps1's
param([Parameter(Mandatory)][string]$Squad, [string]$RunnerDir = 'C:\Games\spfl26\FL26CE', [int]$MatchTimeoutMin = 180, [switch]$NativeWrite)
$ErrorActionPreference = 'Stop'

$Squad = (Resolve-Path $Squad).Path
$out = Join-Path (Split-Path $Squad) 'run_result.json'
$status = Join-Path (Split-Path $Squad) 'run_status.json'    # the app reads this while the match is on
foreach ($f in $out, $status) { if (Test-Path $f) { Remove-Item $f } }

$a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', (Join-Path $RunnerDir 'run_match.ps1'), '-SquadJson', $Squad, '-Out', $out, '-Status', $status,
       '-MatchTimeoutMin', $MatchTimeoutMin)
if ($NativeWrite) { $a += '-NativeWrite' }
& powershell $a
$code = $LASTEXITCODE

# 7 = full time reached but the stats were not read: the score is still delivered
if (($code -ne 0 -and $code -ne 7) -or -not (Test-Path $out)) {
  $why = 'it wrote no result (was the administrator prompt declined?)'
  if (Test-Path $out) { $why = (Get-Content $out -Raw -Encoding UTF8 | ConvertFrom-Json).error }
  "the match run failed (exit $code): $why; nothing delivered"
  if ($code) { exit $code }; exit 1
}
& powershell -NoProfile -ExecutionPolicy Bypass -File (Join-Path $PSScriptRoot 'deliver_result.ps1') -Result $out -Squad $Squad
exit $LASTEXITCODE
