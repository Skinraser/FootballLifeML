# FL26 post-match "personal game records" screen reader (1280x720 reference layout, Russian UI tested).
# Digits are read by template matching (fixed game font), names/team by Windows OCR, the selected player by the red
# text colour, the heat map by colour sampling. Everything is read from a System.Drawing.Bitmap of the game screen.
$here = Split-Path -Parent $MyInvocation.MyCommand.Path
. (Join-Path $here 'ocr_lib.ps1')
. (Join-Path $here 'glyphs.ps1')

function Import-GlyphTemplates([string]$path = (Join-Path $here 'glyph_templates.json')) {
  [GlyphReader]::Clear()
  foreach ($t in (Get-Content $path -Raw | ConvertFrom-Json)) { [GlyphReader]::Add([string]$t.l, [float[]]$t.f) }
}

$script:DigitThr = 190
function Read-Cell([System.Drawing.Bitmap]$bmp, [int]$cx, [int]$cy, [int]$cw, [int]$row = -1) {
  $g = @([GlyphReader]::Segment($bmp, $cx, $cy - 12, $cw, 24, $script:DigitThr) | Where-Object { $_.W -le 26 -and $_.H -le 30 })
  $s = ''; $worst = 0.0
  foreach ($gl in $g) {
    $d = 0.0; $c = [GlyphReader]::Classify($gl.F, [ref]$d)
    if ($c -eq 'U') { break }
    $s += $c; if ($d -gt $worst) { $worst = $d }
  }
  # dribbling distance (row 13) and speed (row 14) always carry exactly one decimal: dot goes before the last digit
  if (($row -eq 13 -or $row -eq 14) -and $s.Length -ge 2) { $s = $s.Substring(0, $s.Length - 1) + '.' + $s.Substring($s.Length - 1) }
  [pscustomobject]@{ Text = $s; Worst = $worst; Glyphs = $g.Count }
}

# "4(1)" -> value 4, inner 1 ; "25.4" -> 25.4 ; "" -> $null
function ConvertTo-StatValue([string]$t) {
  if ($t -match '^(\d+)\((\d+)\)$') { return [pscustomobject]@{ value = [int]$Matches[1]; ok = [int]$Matches[2] } }
  if ($t -match '^\d+\.\d$') { return [double]::Parse($t, [Globalization.CultureInfo]::InvariantCulture) }
  if ($t -match '^\d+$') { return [int]$t }
  $null
}

function Read-SelectedRow([System.Drawing.Bitmap]$bmp) {
  $sx = $bmp.Width / 1280.0; $sy = $bmp.Height / 720.0; $best = -1; $bestN = 25
  for ($i = 0; $i -lt 14; $i++) {
    $y0 = [int]((131 + 28 * $i - 10) * $sy); $n = 0
    for ($yy = $y0; $yy -lt $y0 + [int](20 * $sy); $yy++) { for ($xx = [int](146 * $sx); $xx -lt [int](340 * $sx); $xx += 1) {
      $c = $bmp.GetPixel($xx, $yy); if ($c.R -gt 120 -and $c.G -lt 70 -and $c.B -lt 70) { $n++ } } }
    if ($n -gt $bestN) { $bestN = $n; $best = $i }
  }
  $best
}

function Read-Names([System.Drawing.Bitmap]$bmp) {
  $rows = @{}
  foreach ($w in (Get-Words $bmp 140 118 245 480 'en-US' 3 120 $false)) {
    $i = [int][math]::Round(($w.Y - 131) / 28.0); if ($i -lt 0 -or $i -gt 16) { continue }
    if (-not $rows.ContainsKey($i)) { $rows[$i] = @() }; $rows[$i] += $w.Text
  }
  0..16 | ForEach-Object { ($rows[$_] -join ' ').Trim() }     # 11 starters and up to 6 substitutes (the sixth in extra time)
}

function Read-Team([System.Drawing.Bitmap]$bmp) { ((Get-Words $bmp 80 40 215 45 'en-US' 3 170 $true) | ForEach-Object { $_.Text }) -join ' ' }

# 15 rows x 10 columns of 0-9 (0 = no time spent there); row 0 is the top of the pitch image on the screen
function Read-Heatmap([System.Drawing.Bitmap]$bmp) {
  $sx = $bmp.Width / 1280.0; $sy = $bmp.Height / 720.0; $cols = 10; $rows = 15; $cw = 22.0; $ch = 336.0 / 15
  $out = @()
  for ($r = 0; $r -lt $rows; $r++) {
    $line = ''
    for ($c = 0; $c -lt $cols; $c++) {
      $cx = 912 + ($c + 0.5) * $cw; $cy = 257 + ($r + 0.5) * $ch; $sum = 0.0; $n = 0
      for ($dy = -4; $dy -le 4; $dy += 2) { for ($dx = -4; $dx -le 4; $dx += 2) {
        $p = $bmp.GetPixel([int](($cx + $dx) * $sx), [int](($cy + $dy) * $sy)); $sum += [math]::Max(0, [math]::Min($p.R, $p.G) - $p.B); $n++ } }
      $lvl = [int][math]::Round([math]::Max(0, [math]::Min(9, (($sum / $n) - 8) / 15.5)))
      $line += [string]$lvl
    }
    $out += $line
  }
  $out
}

$script:Rows = 'goals','penalty_goals','setpiece_goals','assists','shots','passes','crosses','fouls','free_kicks','corners','interceptions','minutes','touches','dribble_m','speed_kmh','tackles','clearances'

# The game dims the page when its window is not active, and the panel transparency varies with the stadium behind it.
# The templates were learned at full brightness (digits ~255, threshold 190 = 0.74 x peak), so scale the threshold to
# the brightest pixels of the value column.
function Get-PeakBrightness([System.Drawing.Bitmap]$bmp) {
  $sx = $bmp.Width / 1280.0; $sy = $bmp.Height / 720.0; $hist = New-Object 'int[]' 256; $n = 0
  for ($y = 134; $y -lt 606; $y += 2) { for ($x = 672; $x -lt 826; $x += 1) {
    $c = $bmp.GetPixel([int]($x * $sx), [int]($y * $sy)); $hist[(($c.R * 29 + $c.G * 150 + $c.B * 77) -shr 8)]++; $n++ } }
  $acc = 0; $cut = [int]($n * 0.003)                     # top 0.3% of the pixels = the digit cores
  for ($v = 255; $v -ge 0; $v--) { $acc += $hist[$v]; if ($acc -ge $cut) { return $v } }
  255
}

function Read-Page([System.Drawing.Bitmap]$bmp) {
  $peak = Get-PeakBrightness $bmp
  $script:DigitThr = [int][math]::Max(90, [math]::Min(190, 0.74 * $peak))
  $stats = [ordered]@{}; $conf = [ordered]@{}
  for ($i = 0; $i -lt 17; $i++) {
    $cell = Read-Cell $bmp 672 (146 + 28 * $i) 154 $i
    $stats[$script:Rows[$i]] = ConvertTo-StatValue $cell.Text
    if ($cell.Text -eq '' -or $cell.Worst -gt 60) { $conf[$script:Rows[$i]] = "low confidence ('$($cell.Text)', mismatch $([math]::Round($cell.Worst, 1)))" }
  }
  # goalkeeper panel (shots on target against, saves); '-' for outfield players
  $gk = [ordered]@{}
  $a = Read-Cell $bmp 1090 146 108 -1; $b = Read-Cell $bmp 1090 174 108 -1
  $gk['shots_on_target_against'] = ConvertTo-StatValue $a.Text; $gk['saves'] = ConvertTo-StatValue $b.Text
  [pscustomobject]@{
    team = Read-Team $bmp; selected_row = Read-SelectedRow $bmp; names = @(Read-Names $bmp)
    stats = $stats; goalkeeper = $gk; heatmap_rows_top_to_bottom = @(Read-Heatmap $bmp); low_confidence = $conf
    brightness_peak = $peak
  }
}
