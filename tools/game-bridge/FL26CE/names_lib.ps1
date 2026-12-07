# Helpers to clean up OCR-read player names against the squad the app sent.  Dot-source:  . .\names_lib.ps1
# Fix-TeamNames $players $expected  -> adds player_id / name_raw / name_match_score; replaces name by the squad name when matched.
#   $players  : collector players (objects with .name)
#   $expected : array of @{ id=<int>; name=<string>; short=<string> }  (the squad written to the game for that club)
Add-Type -AssemblyName System.Text.Encoding -ErrorAction SilentlyContinue

function Norm-Name([string]$s) {
  if (-not $s) { return '' }
  $d = $s.Normalize([Text.NormalizationForm]::FormD)
  $sb = New-Object Text.StringBuilder
  foreach ($ch in $d.ToCharArray()) {
    $cat = [Globalization.CharUnicodeInfo]::GetUnicodeCategory($ch)
    if ($cat -ne 'NonSpacingMark' -and [char]::IsLetter($ch)) { [void]$sb.Append([char]::ToLowerInvariant($ch)) }
  }
  # common OCR confusions: capital I read as l (and the reverse) are folded together
  $sb.ToString().Replace('l', 'i').Replace('0', 'o')
}

function Lev([string]$a, [string]$b) {
  $n = $a.Length; $m = $b.Length
  if ($n -eq 0) { return $m }; if ($m -eq 0) { return $n }
  $prev = 0..$m
  for ($i = 1; $i -le $n; $i++) {
    $cur = New-Object int[] ($m + 1); $cur[0] = $i
    for ($j = 1; $j -le $m; $j++) {
      $cost = if ($a[$i - 1] -eq $b[$j - 1]) { 0 } else { 1 }
      $cur[$j] = [Math]::Min([Math]::Min($cur[$j - 1] + 1, $prev[$j] + 1), $prev[$j - 1] + $cost)
    }
    $prev = $cur
  }
  $prev[$m]
}

function Name-Score([string]$ocr, $e) {
  $o = Norm-Name $ocr
  if ($o.Length -eq 0) { return 0.0 }
  $best = 0.0
  foreach ($cand in @($e.name, $e.short)) {
    $c = Norm-Name $cand
    if ($c.Length -eq 0) { continue }
    $s = 1.0 - ((Lev $o $c) / [double][Math]::Max($o.Length, $c.Length))
    # the game list may show only the surname: score a suffix/contains match highly
    if ($o.Length -ge 4 -and ($c.EndsWith($o) -or $c.Contains($o))) { $s = [Math]::Max($s, 0.9) }
    if ($s -gt $best) { $best = $s }
  }
  $best
}

function Fix-TeamNames($players, $expected, [double]$threshold = 0.6) {
  $pl = @($players); $ex = @($expected)
  $pairs = New-Object System.Collections.ArrayList
  for ($i = 0; $i -lt $pl.Count; $i++) { for ($j = 0; $j -lt $ex.Count; $j++) {
    $s = Name-Score $pl[$i].name $ex[$j]
    if ($s -ge $threshold) { [void]$pairs.Add([pscustomobject]@{ i = $i; j = $j; s = $s }) } } }
  $usedP = @{}; $usedE = @{}; $match = @{}
  foreach ($p in ($pairs | Sort-Object s -Descending)) {
    if ($usedP.ContainsKey($p.i) -or $usedE.ContainsKey($p.j)) { continue }
    $usedP[$p.i] = 1; $usedE[$p.j] = 1; $match[$p.i] = $p
  }
  # a single unreadable row and a single unmatched squad player: pair them
  $freeP = @(0..($pl.Count - 1) | Where-Object { -not $usedP.ContainsKey($_) })
  $freeE = @(0..($ex.Count - 1) | Where-Object { -not $usedE.ContainsKey($_) })
  $blank = @($freeP | Where-Object { (Norm-Name $pl[$_].name).Length -lt 2 })
  if ($blank.Count -eq 1 -and $freeE.Count -ge 1 -and $freeP.Count -eq 1) {
    # only when the number of unmatched squad players equals 1 or the row has playing time (a bench player who did not play has no row)
    if ($freeE.Count -eq 1) { $match[$blank[0]] = [pscustomobject]@{ i = $blank[0]; j = $freeE[0]; s = 0.0 } }
  }
  $out = @()
  for ($i = 0; $i -lt $pl.Count; $i++) {
    $o = [ordered]@{}
    foreach ($prop in $pl[$i].PSObject.Properties) { $o[$prop.Name] = $prop.Value }
    $o['name_raw'] = $pl[$i].name
    if ($match.ContainsKey($i)) {
      $e = $ex[$match[$i].j]; $o['name'] = $e.name; $o['player_id'] = $e.id; $o['name_match_score'] = [Math]::Round($match[$i].s, 2)
    } else { $o['player_id'] = $null; $o['name_match_score'] = 0 }
    $out += [pscustomobject]$o
  }
  $out
}

# squad json -> expected list for one side:  { "players": [ { "id":1, "name":"..", "short":".." } ] }
function Expected-From-Squad($side) {
  @($side.players | ForEach-Object { @{ id = $_.id; name = $_.name; short = $_.short } })
}
