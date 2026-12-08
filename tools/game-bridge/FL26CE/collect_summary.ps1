# Reads the post-match menu's side panels: "Статистика команды" (team statistics) and "Хронология матча" (the timeline).
# Dot-sourced by run_match.ps1 (which has Send-Keys; ocr_lib.ps1 loaded); the game has to be at the post-match MENU, and is still there
# afterwards. E steps through the panels (timeline, attack zones, tackle zones, team statistics, round again).
#   $s = Get-MatchSummary    # @{ team_stats = @{ home = @{...}; away = @{...} }; timeline = @(...); warnings = @(...) }
# Left side of the panel is the home side's column; icons in the timeline are told by colour (green up = on, red down = off,
# yellow/red square = card, anything else is kept as 'other' with its colour, so a new icon can be mapped from the saved frames).
# Frames are saved under shots\run_match by Send-Keys; the raw lines of the timeline go into the result for later mapping.

function Read-PanelHeading([string]$shot) { Read-Region $shot 320 252 300 34 $true 'ru' }

function Get-Numbers([string]$text) { @([regex]::Matches(($text -replace '[Oo]', '0'), '\d+') | ForEach-Object { [int]$_.Value }) }

# the panel in front, found by its heading; E until it shows. Returns the screenshot or $null.
function Open-Panel([string]$rx, [string]$shot) {
  for ($i = 0; $i -lt 6; $i++) {
    if ((Read-PanelHeading $shot) -match $rx) { return $shot }
    $shot = Send-Keys 'E' 1200
  }
  if ((Read-PanelHeading $shot) -match $rx) { return $shot }
  $null
}

# Windows OCR is unreliable on these small white digits (a lone "0" is never read, "54%" comes back as "540/0"), so the table is read
# with the game's own glyphs: each cell is cut into glyphs and matched against templates taught from a known screen
# (stats_glyphs.json next to this script; teach with learn_stats_glyphs.ps1 when a character is missing, e.g. 7).
Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @'
using System; using System.Collections.Generic; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices; using System.Text;
public class GlyphCut {
  public const int W = 12, H = 18;
  // glyph masks (W x H, '1' = ink) of a cell, left to right; px coordinates of the real screenshot
  public static List<string> Cut(Bitmap b, int x, int y, int w, int h, int thr) {
    var d = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
    byte[] p = new byte[d.Stride * d.Height]; Marshal.Copy(d.Scan0, p, 0, p.Length); int st = d.Stride; b.UnlockBits(d);
    bool[,] ink = new bool[w, h];
    for (int j = 0; j < h; j++) for (int i = 0; i < w; i++) { int xx = x + i, yy = y + j; if (xx < 0 || yy < 0 || xx >= b.Width || yy >= b.Height) continue; int k = yy * st + xx * 4; int l = (p[k + 2] * 77 + p[k + 1] * 150 + p[k] * 29) >> 8; ink[i, j] = l >= thr; }
    var res = new List<string>(); int c = 0;
    while (c < w) {
      bool any = false; for (int j = 0; j < h; j++) if (ink[c, j]) { any = true; break; }
      if (!any) { c++; continue; }
      int c0 = c; while (c < w) { bool a2 = false; for (int j = 0; j < h; j++) if (ink[c, j]) { a2 = true; break; } if (!a2) break; c++; }
      int c1 = c - 1; int r0 = h, r1 = -1;
      for (int i = c0; i <= c1; i++) for (int j = 0; j < h; j++) if (ink[i, j]) { if (j < r0) r0 = j; if (j > r1) r1 = j; }
      if (c1 - c0 < 1 && r1 - r0 < 3) continue;                 // specks
      var sb = new StringBuilder(); int gw = c1 - c0 + 1, gh = r1 - r0 + 1;
      for (int v = 0; v < H; v++) for (int u = 0; u < W; u++) {
        int sx = c0 + u * gw / W, sy = r0 + v * gh / H; sb.Append(ink[sx, sy] ? '1' : '0'); }
      // keep the box shape too (parentheses are tall and thin, a dot is small): "wxh|mask"
      res.Add(gw + "x" + gh + "|" + sb.ToString());
    }
    return res;
  }
}
'@

$script:glyphFile = Join-Path $PSScriptRoot 'stats_glyphs.json'
function Get-GlyphDistance([string]$a, [string]$b) {
  $pa = $a.Split('|'); $pb = $b.Split('|'); $d = 0
  for ($i = 0; $i -lt $pa[1].Length; $i++) { if ($pa[1][$i] -ne $pb[1][$i]) { $d++ } }
  $wa, $ha = $pa[0].Split('x'); $wb, $hb = $pb[0].Split('x')
  $d + 3 * ([math]::Abs([int]$wa - [int]$wb) + [math]::Abs([int]$ha - [int]$hb))
}
function Read-GlyphCell([System.Drawing.Bitmap]$bmp, [int]$x, [int]$y, [int]$w, [int]$h, $templates, [bool]$minutes = $false, [int]$thr = 170) {
  $out = ''; $bad = 0
  foreach ($g in [GlyphCut]::Cut($bmp, $x, $y, $w, $h, $thr)) {
    $best = $null; $bd = 1e9
    foreach ($tp in ($templates.PSObject.Properties | Where-Object { ($_.Name.StartsWith('m')) -eq $minutes })) { foreach ($m in @($tp.Value)) { $d = Get-GlyphDistance $g $m; if ($d -lt $bd) { $bd = $d; $best = $tp.Name } } }
    if ($bd -gt 40) { $bad++; $out += '?' } else { $out += $best.TrimStart('m') }
  }
  @{ text = $out; unknown = $bad }
}
# the 10 rows of the table: the cells' pixel boxes on the 1600x900 screen
function Read-StatsRows([System.Drawing.Bitmap]$bmp, $guessed) {
  $res = @{ home = @{}; away = @{} }
  if (-not (Test-Path $script:glyphFile)) { [void]$guessed.Add('no glyph templates (stats_glyphs.json)'); return $res }
  $tpl = Get-Content $script:glyphFile -Raw -Encoding UTF8 | ConvertFrom-Json
  $k = $bmp.Width / 1600.0
  for ($i = 0; $i -lt 10; $i++) {
    $y = [int]((322 + 32.4 * $i - 15) * $k)
    foreach ($side in @(@{ n = 'home'; x = 100 }, @{ n = 'away'; x = 715 })) {
      $c = Read-GlyphCell $bmp ([int]($side.x * $k)) $y ([int](180 * $k)) ([int](30 * $k)) $tpl
      if ($c.unknown -gt 0 -or $c.text -eq '') { [void]$guessed.Add("$($side.n) row ${i}: unreadable glyph ('$($c.text)')"); continue }
      $res[$side.n][$i] = @(Get-Numbers $c.text)
    }
  }
  $res
}
function Read-TeamStats([string]$shot) {
  $names = 'possession', 'shots', 'fouls', 'corners', 'free_kicks', 'passes', 'crosses', 'interceptions', 'tackles', 'saves'
  $bmp = New-Object System.Drawing.Bitmap($shot)
  $script:statsGuessed = New-Object System.Collections.ArrayList; try { $rows = Read-StatsRows $bmp $script:statsGuessed } finally { $bmp.Dispose() }
  $out = @{ home = [ordered]@{}; away = [ordered]@{} }
  foreach ($side in 'home', 'away') {
    for ($i = 0; $i -lt 10; $i++) {
      $n = @($rows[$side][$i]); $k = $names[$i]
      if ($n.Count -eq 0 -or $null -eq $n[0]) { if ($k -eq 'shots') { $out[$side]['shots'] = $null; $out[$side]['shots_on_target'] = $null } elseif ($k -eq 'fouls') { $out[$side]['fouls'] = $null; $out[$side]['offsides'] = $null } elseif ($k -eq 'passes') { $out[$side]['passes'] = $null; $out[$side]['passes_completed'] = $null } else { $out[$side][$k] = $null }; continue }
      switch ($k) {
        'shots'  { $out[$side]['shots'] = $n[0]; $out[$side]['shots_on_target'] = $(if ($n.Count -gt 1) { $n[1] } else { $null }) }
        'fouls'  { $out[$side]['fouls'] = $n[0]; $out[$side]['offsides'] = $(if ($n.Count -gt 1) { $n[1] } else { $null }) }
        'passes' { $out[$side]['passes'] = $n[0]; $out[$side]['passes_completed'] = $(if ($n.Count -gt 1) { $n[1] } else { $null }) }
        default  { $out[$side][$k] = $n[0] }
      }
    }
  }
  $out
}
# the icon beside a timeline line, by its shape (the colours follow the club colours of the screen's theme, so they can't be used):
# a white round icon is the ball (a goal), an upward triangle is a player on (or an assist), a downward one a player off, a yellow
# square a yellow card, any other square a red card. xPx/yPx: the icon's centre on the 1600x900 screen.
function Get-IconKind([System.Drawing.Bitmap]$bmp, [double]$xPx, [double]$yPx) {
  $k = $bmp.Width / 1600.0; $cx = [int]($xPx * $k); $cy = [int]($yPx * $k); $h = [int](13 * $k)
  $rows = @(); $r = 0; $g = 0; $b = 0; $n = 0
  for ($dy = -$h; $dy -le $h; $dy++) {
    $w = 0
    for ($dx = -$h; $dx -le $h; $dx++) {
      $x = $cx + $dx; $y = $cy + $dy; if ($x -lt 0 -or $y -lt 0 -or $x -ge $bmp.Width -or $y -ge $bmp.Height) { continue }
      $c = $bmp.GetPixel($x, $y); if ($c.R + $c.G + $c.B -lt 200) { continue }
      $w++; $r += $c.R; $g += $c.G; $b += $c.B; $n++
    }
    $rows += $w
  }
  if ($n -lt 20) { return @{ kind = 'none'; rgb = '' } }
  $R = $r / $n; $G = $g / $n; $B = $b / $n; $rgb = '{0},{1},{2}' -f [int]$R, [int]$G, [int]$B
  $ink = @($rows | ForEach-Object { $_ }); $first = 0; while ($first -lt $ink.Count -and $ink[$first] -eq 0) { $first++ }
  $last = $ink.Count - 1; while ($last -gt $first -and $ink[$last] -eq 0) { $last-- }
  $span = $last - $first + 1; if ($span -lt 6) { return @{ kind = 'other'; rgb = $rgb } }
  $third = [math]::Max(1, [int]($span / 3))
  $top = ($ink[$first..($first + $third - 1)] | Measure-Object -Average).Average
  $bottom = ($ink[($last - $third + 1)..$last] | Measure-Object -Average).Average
  $kind = 'other'
  if ($R -gt 150 -and [math]::Max([math]::Max($R, $G), $B) - [math]::Min([math]::Min($R, $G), $B) -lt 30) { $kind = 'ball' }
  elseif ($bottom -gt 1.6 * $top) { $kind = 'up' }
  elseif ($top -gt 1.6 * $bottom) { $kind = 'down' }
  elseif ($R -gt 190 -and $G -gt 150 -and $B -lt 120) { $kind = 'yellow' }
  elseif ($R -gt $G + 60 -and $R -gt $B + 60) { $kind = 'redcard' }
  @{ kind = $kind; rgb = $rgb }
}

# the events of the timeline panel now showing: @{ minute; side; lines }. Home events stand left of the minute circle, away events
# right of it; the lines of one event sit close together (about 30 px apart, 50 px between events) and the minute is in the circle
# at the middle of the event, read by glyph. The labels on the axis (kick-off, half time, full time) are skipped by position.
function Read-TimelineFrame([string]$shot) {
  $bmp = New-Object System.Drawing.Bitmap($shot)
  try {
    $k = $bmp.Width / 1600.0; $tpl = $null
    if (Test-Path $script:glyphFile) { $tpl = Get-Content $script:glyphFile -Raw -Encoding UTF8 | ConvertFrom-Json }
    $out = @()
    # the minute circles on the axis (x 473-527 px): rows of bright ink that are no wider than a minute ("100'" at most); the connector
    # dashes are too narrow and the "Тайм" label too wide. Each event of a side belongs to the circle nearest its lines, so two events
    # that stand close together (two goals) are not taken for one.
    $circles = @(); $y0 = [int](290 * $k); $y1 = [int](650 * $k); $inkRows = @{}
    for ($y = $y0; $y -lt $y1; $y++) {
      $first = -1; $last = -1
      for ($x = [int](478 * $k); $x -lt [int](522 * $k); $x++) { $c = $bmp.GetPixel($x, $y); if (($c.R * 77 + $c.G * 150 + $c.B * 29) -shr 8 -ge 150) { if ($first -lt 0) { $first = $x }; $last = $x } }
      if ($first -ge 0) { $inkRows[$y] = @($first, $last) }
    }
    $y = $y0
    while ($y -lt $y1) {
      if (-not $inkRows.ContainsKey($y)) { $y++; continue }
      $top = $y; $bot = $y; $mn = $inkRows[$y][0]; $mx = $inkRows[$y][1]
      while (($inkRows.ContainsKey($bot + 1)) -or ($inkRows.ContainsKey($bot + 2))) { $bot++; if ($inkRows.ContainsKey($bot)) { $mn = [math]::Min($mn, $inkRows[$bot][0]); $mx = [math]::Max($mx, $inkRows[$bot][1]) } }
      $wpx = ($mx - $mn + 1) / $k; $hpx = ($bot - $top + 1) / $k
      if ($hpx -ge 9 -and $wpx -ge 12 -and $wpx -le 40) {
        $m = $null
        if ($tpl) { $c = Read-GlyphCell $bmp ([int](483 * $k)) ($top - [int](3 * $k)) ([int](36 * $k)) ($bot - $top + [int](6 * $k)) $tpl $true 150; if ($c.unknown -eq 0 -and $c.text -match "^(\d{1,3})(?:\+(\d{1,2}))?'?$") { $m = [int]$Matches[1]; if ($Matches[2]) { $m += [int]$Matches[2] } } }   # "90+4'" is minute 94
        $circles += [pscustomobject]@{ y = ($top + $bot) / 2.0 / $k; minute = $m }
      }
      $y = $bot + 1
    }
    foreach ($side in @(@{ n = 'home'; x0 = 150; w = 190; ix = 415 }, @{ n = 'away'; x0 = 440; w = 330; ix = 587 })) {
      $words = @(Get-Words $bmp $side.x0 228 $side.w 300 'en-US' 3 150 $true)
      $lines = @()
      foreach ($w in ($words | Sort-Object Y)) {
        $l = $lines | Where-Object { [math]::Abs($_.y - $w.Y) -le 6 } | Select-Object -First 1
        if ($l) { $l.words += $w } else { $lines += [pscustomobject]@{ y = [double]$w.Y; words = @($w); text = '' } }
      }
      foreach ($l in $lines) { $l.text = (@($l.words | Sort-Object X | ForEach-Object { $_.Text }) -join ' ') }
      $lines = @($lines | Where-Object { $_.text -match '[A-Za-z]{2}' } | Sort-Object y)
      $byCircle = @{}
      foreach ($l in $lines) {
        $ly = $l.y * 1.25; $near = $null; $nd = 1e9
        foreach ($c in $circles) { $d = [math]::Abs($c.y - $ly); if ($d -lt $nd) { $nd = $d; $near = $c } }
        if ($near -and $nd -le 28) { $key = [int]$near.y; if (-not $byCircle.ContainsKey($key)) { $byCircle[$key] = @{ circle = $near; lines = @() } }; $byCircle[$key].lines += $l }
        elseif ($circles.Count -eq 0) { $key = [int]$ly; $byCircle[$key] = @{ circle = [pscustomobject]@{ y = $ly; minute = $null }; lines = @($l) } }
      }
      foreach ($key in $byCircle.Keys) {
        $e = $byCircle[$key]
        $out += [pscustomobject]@{ minute = $e.circle.minute; side = $side.n; y = [int]$e.circle.y
          lines = @($e.lines | Sort-Object y | ForEach-Object { $ic = Get-IconKind $bmp $side.ix ($_.y * 1.25); [pscustomobject]@{ name = (($_.text -replace "[^\p{L}\s\.\-']", '').Trim() -replace '\s+', ' '); kind = $ic.kind; rgb = $ic.rgb } }) }
      }
    }
    @($out | Sort-Object y)
  } finally { $bmp.Dispose() }
}
function Get-MatchSummary {
  $warn = @(); $stats = $null; $timeline = @(); $raw = @()
  try {
    $shot = Send-Keys '' 500
    # the collector leaves the "Личные игровые записи" page with Esc; when that did not take (an away match once stayed on it), Esc again
    for ($i = 0; $i -lt 3 -and ((Read-Region $shot 590 55 470 45 $true 'ru') -match 'записи|игровые'); $i++) { $shot = Send-Keys 'Esc' 2500 }
    $p = Open-Panel 'Статистика|команды' $shot
    if ($p) { $stats = Read-TeamStats $p } else { $warn += 'the team statistics panel was not found' }
    $shot = Send-Keys 'E' 1200
    $p = Open-Panel 'Хронология|матча' $shot
    if ($p) {
      $seen = @{}; $same = 0
      for ($page = 0; $page -lt 10; $page++) {
        $fr = @(Read-TimelineFrame $p); $new = 0
        foreach ($ev in $fr) {
          $key = "$($ev.minute)|$($ev.side)|" + (($ev.lines | ForEach-Object { $_.name }) -join '/')
          if (-not $seen.ContainsKey($key)) { $seen[$key] = $true; $timeline += $ev; $new++ }
        }
        $raw += , @($fr | ForEach-Object { "$($_.minute)' $($_.side) " + (($_.lines | ForEach-Object { "$($_.kind)($($_.rgb)) $($_.name)" }) -join ' + ') })
        if ($new -eq 0) { $same++ } else { $same = 0 }
        if ($same -ge 2) { break }
        $p = Send-Keys 'Down' 900
      }    } else { $warn += 'the timeline panel was not found' }
  } catch { $warn += "summary failed: $($_.Exception.Message)" }
  [ordered]@{ team_stats = $stats; timeline = @($timeline); frames_raw = $raw; warnings = $warn }
}
