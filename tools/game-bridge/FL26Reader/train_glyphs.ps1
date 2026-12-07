# Learns the digit templates from labelled screenshots and measures accuracy on pages it was not trained on.
param([int]$Thr = 190, [string]$Out = 'C:\Games\spfl26\FL26Reader\glyph_templates.json')
. 'C:\Games\spfl26\FL26Reader\glyphs.ps1'
$cap = 'C:\Users\pasha\Videos\Captures\'
# ground truth: file -> the 17 value cells in screen order (units dropped; "4(1)" = 4 shots, 1 on target)
$T = [ordered]@{}
$T['SP Football Life 2026 23.10.2026 20_00_26.png'] = '0','0','0','0','0(0)','4(1)','0','0(0)','0','0','0','90','9','0.0','7.2','0(0)','0'            # Gulacsi
$T['SP Football Life 2026 23.10.2026 20_00_31.png'] = '0','0','0','0','0(0)','7(4)','0','0(0)','0','0','4','90','7','0.0','12.8','3(0)','0'           # Costa
$T['SP Football Life 2026 23.10.2026 20_00_36.png'] = '0','0','0','0','0(0)','6(6)','0','0(0)','0','0','3','90','9','0.0','12.6','1(1)','0'           # Mourino
$T['SP Football Life 2026 23.10.2026 20_00_39.png'] = '0','0','0','0','0(0)','5(5)','0','0(0)','0','0','3','90','7','8.3','15.7','1(0)','0'           # Cardona
$T['SP Football Life 2026 23.10.2026 20_00_40.png'] = '0','0','0','0','0(0)','9(6)','0','1(0)','0','0','4','90','10','0.0','15.6','1(0)','0'          # Foyth
$T['SP Football Life 2026 23.10.2026 20_00_42.png'] = '0','0','0','0','1(0)','8(5)','0','1(0)','0','0','1','90','10','0.3','13.7','3(2)','0'          # Gueye
$T['SP Football Life 2026 23.10.2026 20_00_43.png'] = '0','0','0','0','0(0)','7(6)','0','0(0)','0','0','1','90','11','15.8','14.5','5(1)','0'        # Comesana
$T['SP Football Life 2026 23.10.2026 20_00_57.png'] = '0','0','0','0','0(0)','9(5)','0','0(0)','0','4','0','90','11','46.7','16.9','1(1)','0'        # Pepe
$T['SP Football Life 2026 23.10.2026 20_00_59.png'] = '0','0','0','0','0(0)','7(6)','0','0(0)','0','0','0','65','11','14.5','18.9','1(0)','0'        # Buchanan
$T['SP Football Life 2026 23.10.2026 20_01_00.png'] = '1','0','0','0','4(1)','7(5)','0','0(0)','0','0','2','88','11','25.4','13.7','2(1)','0'        # Ayoze
$T['SP Football Life 2026 23.10.2026 20_01_01.png'] = '0','0','0','1','4(2)','5(3)','1','0(0)','0','0','1','69','11','21.4','14.5','2(0)','0'        # Mikautadze
$T['SP Football Life 2026 23.10.2026 20_01_03.png'] = '0','0','0','0','1(0)','3(1)','0','0(0)','0','0','0','25','6','29.4','17.6','0(0)','0'         # Moleiro
$T['SP Football Life 2026 23.10.2026 20_01_05.png'] = '0','0','0','0','1(0)','0(0)','0','0(0)','0','0','0','21','1','3.5','13.9','0(0)','0'          # Moreno
$T['SP Football Life 2026 23.10.2026 20_01_06.png'] = '0','0','0','0','0(0)','1(1)','0','0(0)','0','0','0','2','1','0.0','13.8','0(0)','0'           # Oluwaseyi
# independent test pages (different backgrounds): Moleiro, Ayoze, Moreno
$TEST = [ordered]@{}
$TEST['SP Football Life 2026 23.10.2026 18_46_35.png'] = $T['SP Football Life 2026 23.10.2026 20_01_03.png']
$TEST['SP Football Life 2026 23.10.2026 18_46_39.png'] = $T['SP Football Life 2026 23.10.2026 20_01_00.png']
$TEST['SP Football Life 2026 23.10.2026 18_46_41.png'] = $T['SP Football Life 2026 23.10.2026 20_01_05.png']

function Cell-Glyphs($bmp, [int]$row) {
  $y = $script:RowY0 + $script:RowStep * $row - 12
  [GlyphReader]::Segment($bmp, $script:CellX, $y, $script:CellW, $script:CellH, $Thr) | Where-Object { $_.W -le 26 -and $_.H -le 30 }
}
# rows 13 (dribbling m) and 14 (speed km/h) always have exactly one decimal: the dot is not detected, it is
# re-inserted before the last digit, so it is dropped from the training labels
function Expected-Labels([string]$cell) { $cell.Replace('.', '').ToCharArray() | ForEach-Object { [string]$_ } }

$store = @{}   # file -> list of (label, features)
$problems = 0
foreach ($f in $T.Keys) {
  $bmp = [System.Drawing.Bitmap]::FromFile($cap + $f); $items = @()
  for ($r = 0; $r -lt 17; $r++) {
    $g = @(Cell-Glyphs $bmp $r); $exp = @(Expected-Labels $T[$f][$r])
    if ($g.Count -lt $exp.Count) { "segmentation: $f row $r ($($script:RowNames[$r])) expected $($exp.Count) glyphs for '$($T[$f][$r])', got $($g.Count)"; $problems++; continue }
    for ($i = 0; $i -lt $g.Count; $i++) { $lab = if ($i -lt $exp.Count) { $exp[$i] } else { 'U' }; $items += ,@($lab, $g[$i].F) }
    if ($g.Count -gt $exp.Count -and $r -notin 13,14) { "extra glyphs: $f row $r '$($T[$f][$r])': $($g.Count) found" ; $problems++ }
  }
  $store[$f] = $items; $bmp.Dispose()
}
"training pages: $($store.Count); segmentation problems: $problems"

function Read-Cell($bmp, [int]$row) {
  $g = @(Cell-Glyphs $bmp $row); $s = ''
  foreach ($gl in $g) { $d = 0.0; $c = [GlyphReader]::Classify($gl.F, [ref]$d); if ($c -eq 'U') { break }; $s += $c }
  if ($row -eq 13 -or $row -eq 14) { if ($s.Length -ge 2) { $s = $s.Substring(0, $s.Length - 1) + '.' + $s.Substring($s.Length - 1) } }
  $s
}
function Load-Templates($exceptFile) {
  [GlyphReader]::Clear()
  foreach ($k in $store.Keys) { if ($k -eq $exceptFile) { continue }; foreach ($it in $store[$k]) { [GlyphReader]::Add($it[0], [float[]]$it[1]) } }
}

# leave-one-page-out on the training pages
$tot = 0; $bad = 0
foreach ($f in $T.Keys) {
  Load-Templates $f; $bmp = [System.Drawing.Bitmap]::FromFile($cap + $f)
  for ($r = 0; $r -lt 17; $r++) { $got = Read-Cell $bmp $r; $tot++; if ($got -ne $T[$f][$r]) { $bad++; "  LOPO error: $f row $r $($script:RowNames[$r]): expected '$($T[$f][$r])' got '$got'" } }
  $bmp.Dispose()
}
"leave-one-page-out: $($tot - $bad)/$tot cells correct"

# independent test pages with all templates
Load-Templates $null; $tot = 0; $bad = 0
foreach ($f in $TEST.Keys) {
  $bmp = [System.Drawing.Bitmap]::FromFile($cap + $f)
  for ($r = 0; $r -lt 17; $r++) { $got = Read-Cell $bmp $r; $tot++; if ($got -ne $TEST[$f][$r]) { $bad++; "  TEST error: $f row $r $($script:RowNames[$r]): expected '$($TEST[$f][$r])' got '$got'" } }
  $bmp.Dispose()
}
"independent test pages: $($tot - $bad)/$tot cells correct"

# save the templates (all training data)
$all = @(); foreach ($k in $store.Keys) { foreach ($it in $store[$k]) { $all += [pscustomobject]@{ l = $it[0]; f = ([float[]]$it[1] | ForEach-Object { [math]::Round($_, 3) }) } } }
$all | ConvertTo-Json -Compress -Depth 4 | Set-Content $Out -Encoding utf8
"saved $($all.Count) templates to $Out"
