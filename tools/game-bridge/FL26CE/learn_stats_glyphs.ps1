# Teaches stats_glyphs.json (the glyph templates collect_summary.ps1 reads the team statistics table with) from a screenshot of the
# table whose values are known. Run on the 1600x900 screenshot of the "Статистика команды" panel; add -Merge to keep earlier templates.
#   learn_stats_glyphs.ps1 -Shot e4.png -HomeVals "54%","2(1)",... -AwayVals "46%",...      (ten cells a side, spaces left out)
param([Parameter(Mandatory)][string]$Shot, [Parameter(Mandatory)][string[]]$HomeVals, [Parameter(Mandatory)][string[]]$AwayVals, [switch]$Merge)
Add-Type -AssemblyName System.Drawing
$ErrorActionPreference = 'Stop'; $HomeVals = @($HomeVals -split ','); $AwayVals = @($AwayVals -split ',')
$src = Join-Path $PSScriptRoot 'collect_summary.ps1'
. 'C:\Games\spfl26\FL26Reader\ocr_lib.ps1'
function Read-Region {}; function Send-Keys {}
. $src
$out = Join-Path $PSScriptRoot 'stats_glyphs.json'
$tpl = @{}; if ($Merge -and (Test-Path $out)) { (Get-Content $out -Raw | ConvertFrom-Json).PSObject.Properties | ForEach-Object { $tpl[$_.Name] = @($_.Value) } }
$bmp = New-Object System.Drawing.Bitmap((Resolve-Path $Shot).Path); $k = $bmp.Width / 1600.0; $problems = 0
for ($i = 0; $i -lt 10; $i++) {
  foreach ($side in @(@{ x = 100; t = $HomeVals[$i] }, @{ x = 715; t = $AwayVals[$i] })) {
    $truth = ($side.t -replace '\s', '').ToCharArray()
    $g = @([GlyphCut]::Cut($bmp, [int]($side.x * $k), [int]((322 + 32.4 * $i - 15) * $k), [int](180 * $k), [int](30 * $k), 170))
    $labels = @(); $n = 0; foreach ($c in $truth) { if ($c -eq '%') { $labels += (1..($g.Count - $truth.Count + 1) | ForEach-Object { '%' }) } else { $labels += [string]$c } }
    if ($g.Count -ne $labels.Count) { "row ${i} '$($side.t)': $($g.Count) glyphs for $($labels.Count) characters - skipped"; $problems++; continue }
    for ($j = 0; $j -lt $g.Count; $j++) { $l = $labels[$j]; if (-not $tpl.ContainsKey($l)) { $tpl[$l] = @() }; if ($tpl[$l] -notcontains $g[$j]) { $tpl[$l] += $g[$j] } }
  }
}
$bmp.Dispose()
($tpl | ConvertTo-Json -Depth 4) | Set-Content $out -Encoding UTF8
"templates for: " + (($tpl.Keys | Sort-Object) -join ' ') + "; problems: $problems"
