# Writes both sides' game plans into the app world's Tactics.bin, before the game starts (it reads the file once).
#   set_tactics.ps1 -Tables <...\common\etc\pesdb> -Squad squad.json
# The squad file's home/away "game_plan" (GamePlan.cs) goes into both tactics of each slot club. A null setting, or a side with
# no plan, gets the world's own value back: the file as it was before the first write is kept as Tactics.bin.original.
# The advanced instructions are not written (where they are stored is not known). Exit codes: 0 written | 1 not written
param([Parameter(Mandatory)][string]$Tables, [Parameter(Mandatory)][string]$Squad)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\wesys.ps1"

# The 4 bytes of settings, found on the game's own screens (2026-12-11, HANDOFF_GAME_PLAN.md section 6).
# Switches: the bit, and the value that sets it (the other value clears it).
$switches = @(
  @('attacking_style', 25, 'possession', 'counter'),
  @('build_up', 30, 'short', 'long'),
  @('attacking_area', 28, 'centre', 'wide'),
  @('positioning', 23, 'flexible', 'maintain'),
  @('defensive_style', 29, 'all_out_defence', 'frontline_pressure'),
  @('containment_area', 27, 'wings', 'middle'),
  @('pressuring', 26, 'conservative', 'aggressive'))
# Bars of 1-10, four bits each, holding value - 1: the first of them.
$bars = @(@('compactness', 0), @('support_range', 4), @('defensive_line', 8))

function Get-Settings([uint32]$own, $plan) {
  [long]$v = $own
  if (-not $plan) { return [uint32]$v }
  foreach ($s in $switches) {
    $want = [string]$plan.($s[0])
    if (-not $want) { continue }
    $bit = 1L -shl $s[1]
    if ($want -eq $s[2]) { $v = $v -bor $bit }
    elseif ($want -eq $s[3]) { $v = $v -band (-bnot $bit) }
    else { throw "unknown $($s[0]) '$want'" }
  }
  foreach ($b in $bars) {
    if ($null -eq $plan.($b[0])) { continue }
    $n = [int]$plan.($b[0])
    if ($n -lt 1 -or $n -gt 10) { throw "$($b[0]) $n is not 1-10" }
    $v = ($v -band (-bnot (15L -shl $b[1]))) -bor ([long]($n - 1) -shl $b[1])
  }
  return [uint32]$v
}

try {
  $sq = Get-Content $Squad -Raw -Encoding UTF8 | ConvertFrom-Json
  $path = Join-Path $Tables 'Tactics.bin'
  if (-not (Test-Path "$path.original")) { Copy-Item $path "$path.original" }
  # 12 bytes a tactic: tactic id, team id, settings
  $table = Read-Wesys $path
  $t = $table.Plain
  $first = (Read-Wesys "$path.original").Plain
  $own = @{}; for ($o = 0; $o -lt $first.Length; $o += 12) { $own[[BitConverter]::ToUInt32($first, $o)] = [BitConverter]::ToUInt32($first, $o + 8) }
  foreach ($side in @(@($sq.home, $sq.home_team, 'home'), @($sq.away, $sq.away_team, 'away'))) {
    $written = 0
    for ($o = 0; $o -lt $t.Length; $o += 12) {
      if ([BitConverter]::ToUInt32($t, $o + 4) -ne [uint32]$side[1]) { continue }
      $id = [BitConverter]::ToUInt32($t, $o)
      if (-not $own.ContainsKey($id)) { throw "tactic $id is not in the original file" }
      [Array]::Copy([BitConverter]::GetBytes((Get-Settings $own[$id] $side[0].game_plan)), 0, $t, $o + 8, 4)
      $written++
    }
    if ($written -eq 0) { throw "team $($side[1]) ($($side[2])) has no tactics in this world" }
  }
  Write-Wesys "$path.new" $table
  if ([Convert]::ToBase64String((Read-Wesys "$path.new").Plain) -ne [Convert]::ToBase64String($t)) { throw 'the new file does not read back' }
  Move-Item "$path.new" $path -Force
  "tactics written: $(@(foreach ($s in $sq.home, $sq.away) { if ($s.game_plan) { "$($s.name) $($s.game_plan.attacking_style)/$($s.game_plan.build_up), line $($s.game_plan.defensive_line)" } else { "$($s.name) the game's own" } }) -join '; ')"
  exit 0
} catch {
  "tactics not written: $($_.Exception.Message)"
  exit 1
}
