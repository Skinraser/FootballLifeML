# Writes both sides' formations into the app world's TacticsFormation.bin, before the game starts (it reads the file once).
#   set_formations.ps1 -Tables <...\common\etc\pesdb> -Squad squad.json
# The squad file's home/away "formation.places" are 11 [position, depth, width] in place order (0 the keeper); the app has put
# each man in the squad slot that takes his place. Both of a slot club's tactics get them, all three versions.
# The file as it was is kept as TacticsFormation.bin.original. Exit codes: 0 written | 1 not written
param([Parameter(Mandatory)][string]$Tables, [Parameter(Mandatory)][string]$Squad)
$ErrorActionPreference = 'Stop'

. "$PSScriptRoot\wesys.ps1"

try {
  $sq = Get-Content $Squad -Raw -Encoding UTF8 | ConvertFrom-Json
  $path = Join-Path $Tables 'TacticsFormation.bin'
  # Tactics.bin: 12 bytes a tactic (tactic id, team id, settings)
  $tactics = (Read-Wesys (Join-Path $Tables 'Tactics.bin')).Plain
  $placesOf = @{}      # tactic id -> its side's places
  foreach ($side in @(@($sq.home, $sq.home_team, 'home'), @($sq.away, $sq.away_team, 'away'))) {
    $places = @($side[0].formation.places)
    if ($places.Count -ne 11) { throw "the squad file gives no formation for the $($side[2]) side" }
    $ids = @(for ($o = 0; $o -lt $tactics.Length; $o += 12) { if ([BitConverter]::ToUInt32($tactics, $o + 4) -eq [uint32]$side[1]) { [BitConverter]::ToUInt32($tactics, $o) } })
    if ($ids.Count -eq 0) { throw "team $($side[1]) has no tactics in this world" }
    foreach ($id in $ids) { $placesOf[$id] = $places }
  }
  # TacticsFormation.bin: 12 bytes a place: tactic id, position, 3 zero, depth, width, version (high half) and place (low), 0
  $table = Read-Wesys $path
  $f = $table.Plain
  $written = 0
  for ($o = 0; $o -lt $f.Length; $o += 12) {
    $places = $placesOf[[BitConverter]::ToUInt32($f, $o)]
    if (-not $places) { continue }
    $k = $f[$o + 10] -band 15
    if ($k -gt 10) { throw "unexpected place number $k" }
    $f[$o + 4] = [byte]$places[$k][0]; $f[$o + 8] = [byte]$places[$k][1]; $f[$o + 9] = [byte]$places[$k][2]
    $written++
  }
  if ($written -ne 33 * $placesOf.Count) { throw "$written places found for $($placesOf.Count) tactics (33 each expected)" }
  if (-not (Test-Path "$path.original")) { Copy-Item $path "$path.original" }
  Write-Wesys "$path.new" $table
  if ([Convert]::ToBase64String((Read-Wesys "$path.new").Plain) -ne [Convert]::ToBase64String($f)) { throw 'the new file does not read back' }
  Move-Item "$path.new" $path -Force
  "formations written: $($sq.home.name) $($sq.home.formation.name), $($sq.away.name) $($sq.away.formation.name)"
  exit 0
} catch {
  "formations not written: $($_.Exception.Message)"
  exit 1
}
