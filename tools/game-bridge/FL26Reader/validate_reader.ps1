# Reads every labelled screenshot with the finished reader and compares stats, selected row and keeper panel to the ground truth.
. 'C:\Games\spfl26\FL26Reader\fl26_reader.ps1'
Import-GlyphTemplates
$cap = 'C:\Users\pasha\Videos\Captures\'
$rows = 'goals','penalty_goals','setpiece_goals','assists','shots','passes','crosses','fouls','free_kicks','corners','interceptions','minutes','touches','dribble_m','speed_kmh','tackles','clearances'
# file -> expected selected row, then the 17 cells ("4(1)" = 4, 1 on target)
$GT = [ordered]@{
 '20_00_26'=@(0,'0','0','0','0','0(0)','4(1)','0','0(0)','0','0','0','90','9','0.0','7.2','0(0)','0')
 '20_00_31'=@(1,'0','0','0','0','0(0)','7(4)','0','0(0)','0','0','4','90','7','0.0','12.8','3(0)','0')
 '20_00_36'=@(2,'0','0','0','0','0(0)','6(6)','0','0(0)','0','0','3','90','9','0.0','12.6','1(1)','0')
 '20_00_39'=@(3,'0','0','0','0','0(0)','5(5)','0','0(0)','0','0','3','90','7','8.3','15.7','1(0)','0')
 '20_00_40'=@(4,'0','0','0','0','0(0)','9(6)','0','1(0)','0','0','4','90','10','0.0','15.6','1(0)','0')
 '20_00_42'=@(5,'0','0','0','0','1(0)','8(5)','0','1(0)','0','0','1','90','10','0.3','13.7','3(2)','0')
 '20_00_43'=@(6,'0','0','0','0','0(0)','7(6)','0','0(0)','0','0','1','90','11','15.8','14.5','5(1)','0')
 '20_00_57'=@(7,'0','0','0','0','0(0)','9(5)','0','0(0)','0','4','0','90','11','46.7','16.9','1(1)','0')
 '20_00_59'=@(8,'0','0','0','0','0(0)','7(6)','0','0(0)','0','0','0','65','11','14.5','18.9','1(0)','0')
 '20_01_00'=@(9,'1','0','0','0','4(1)','7(5)','0','0(0)','0','0','2','88','11','25.4','13.7','2(1)','0')
 '20_01_01'=@(10,'0','0','0','1','4(2)','5(3)','1','0(0)','0','0','1','69','11','21.4','14.5','2(0)','0')
 '20_01_03'=@(11,'0','0','0','0','1(0)','3(1)','0','0(0)','0','0','0','25','6','29.4','17.6','0(0)','0')
 '20_01_05'=@(12,'0','0','0','0','1(0)','0(0)','0','0(0)','0','0','0','21','1','3.5','13.9','0(0)','0')
 '20_01_06'=@(13,'0','0','0','0','0(0)','1(1)','0','0(0)','0','0','0','2','1','0.0','13.8','0(0)','0')
}
function Canon($v) { if ($null -eq $v) { '' } elseif ($v -is [pscustomobject]) { "$($v.value)($($v.ok))" } elseif ($v -is [double]) { $v.ToString('0.0', [Globalization.CultureInfo]::InvariantCulture) } else { [string]$v } }
$tot = 0; $bad = 0; $selBad = 0
foreach ($k in $GT.Keys) {
  $f = $cap + "SP Football Life 2026 23.10.2026 $k.png"; $bmp = [System.Drawing.Bitmap]::FromFile($f); $p = Read-Page $bmp; $bmp.Dispose()
  if ($p.selected_row -ne $GT[$k][0]) { $selBad++; "  selected row: $k expected $($GT[$k][0]) got $($p.selected_row)" }
  for ($i = 0; $i -lt 17; $i++) { $tot++; $got = Canon $p.stats[$rows[$i]]; $exp = $GT[$k][$i + 1]; if ($got -ne $exp) { $bad++; "  $k $($rows[$i]): expected '$exp' got '$got'" } }
  if ($k -eq '20_00_26') { "  keeper panel (page $k): " + ($p.goalkeeper | ConvertTo-Json -Compress) + "   (screen shows 11 (6) and 2)" }
}
"stats: $($tot - $bad)/$tot cells correct; selected row: $($GT.Count - $selBad)/$($GT.Count) pages correct"
"NOTE: these pages were also the training pages; the held-out result from train_glyphs.ps1 was 237/238, independent test pages 51/51."
