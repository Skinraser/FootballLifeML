# Writes both sides' formations into the app world's TacticsFormation.bin, before the game starts (it reads the file once).
#   set_formations.ps1 -Tables <...\common\etc\pesdb> -Squad squad.json
# The squad file's home/away "formation.places" are 11 [position, depth, width] in place order (0 the keeper); the app has put
# each man in the squad slot that takes his place. Both of a slot club's tactics get them, all three versions.
# The file as it was is kept as TacticsFormation.bin.original. Exit codes: 0 written | 1 not written
param([Parameter(Mandatory)][string]$Tables, [Parameter(Mandatory)][string]$Squad)
$ErrorActionPreference = 'Stop'

# WESYS: 3 flag bytes, "WESYS", packed and plain length, zlib stream
function Read-Wesys([string]$path) {
  $raw = [IO.File]::ReadAllBytes($path)
  $in = New-Object IO.MemoryStream($raw, 18, ($raw.Length - 18))
  $ds = New-Object IO.Compression.DeflateStream($in, [IO.Compression.CompressionMode]::Decompress)
  $out = New-Object IO.MemoryStream; $ds.CopyTo($out); $ds.Dispose()
  $plain = $out.ToArray()
  if ($plain.Length -ne [BitConverter]::ToUInt32($raw, 12)) { throw "$path did not unpack" }
  return @{ Flags = [byte[]]$raw[0..2]; Plain = $plain }
}
function Write-Wesys([string]$path, $table) {
  [byte[]]$plain = $table.Plain
  $packed = New-Object IO.MemoryStream
  $ds = New-Object IO.Compression.DeflateStream($packed, [IO.Compression.CompressionMode]::Compress, $true); $ds.Write($plain, 0, $plain.Length); $ds.Dispose()
  [uint32]$a = 1; [uint32]$b = 0
  foreach ($x in $plain) { $a = ($a + $x) % 65521; $b = ($b + $a) % 65521 }
  $adler = [BitConverter]::GetBytes([uint32]($b * 65536 + $a)); [Array]::Reverse($adler)
  $zlib = New-Object IO.MemoryStream
  $zlib.WriteByte(0x78); $zlib.WriteByte(0xDA); $body = $packed.ToArray(); $zlib.Write($body, 0, $body.Length); $zlib.Write($adler, 0, 4)
  $z = $zlib.ToArray()
  $file = New-Object IO.MemoryStream
  $file.Write($table.Flags, 0, 3); $magic = [Text.Encoding]::ASCII.GetBytes('WESYS'); $file.Write($magic, 0, 5)
  $file.Write([BitConverter]::GetBytes([uint32]$z.Length), 0, 4); $file.Write([BitConverter]::GetBytes([uint32]$plain.Length), 0, 4); $file.Write($z, 0, $z.Length)
  [IO.File]::WriteAllBytes($path, $file.ToArray())
}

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
