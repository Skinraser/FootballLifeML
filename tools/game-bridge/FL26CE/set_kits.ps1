# Gives the two placeholder clubs (team ids 71581 / 71582) real kits from the kit-server library by editing the Kit Server map.
#   powershell -NoProfile -ExecutionPolicy Bypass -File set_kits.ps1 [-HomeKit "Ukrainian Premier League\Chornomorets Odesa"] [-AwayKit "Ukrainian Premier League\Polissia Zhytomyr"] [-Restore <backup>]
# The kit folders live in SiderAddons\content\kits\_FL26Megapack\<league>\<club> (config.txt + .ftex for g1/p1/p2/p3).
# Mod Studio REWRITES map.txt whenever a world is switched/built: run this afterwards.  The game needs a restart (or the Kit Server reload key
# "0" in game, see modules\common\kits.lua RELOAD_MAP_VKEY) to read the changed map.  UNTESTED in game (written 2026-11-24, game not running).
# Not elevated: the files are in the user's game folder.  Backup of the map goes to FL26CE\backups.
param([string]$HomeKit = 'Ukrainian Premier League\Chornomorets Odesa', [string]$AwayKit = 'Ukrainian Premier League\Polissia Zhytomyr',
      [int]$HomeId = 71583, [int]$AwayId = 71584, [string]$Restore = '')
$ErrorActionPreference = 'Stop'
$kits = 'C:\Games\SP Football Life 2027\SiderAddons\content\kits'
$map = "$kits\map.txt"
$u8 = New-Object Text.UTF8Encoding($false)
if ($Restore) { Copy-Item $Restore $map -Force; "restored $map from $Restore"; exit 0 }
# an empty kit takes the slot's line out (the world's own kit), so a slot never keeps the last match's club
foreach ($k in @($HomeKit, $AwayKit)) { if ($k -and -not (Test-Path "$kits\_FL26Megapack\$k\p1\config.txt")) { "kit folder not found or incomplete: $k"; exit 1 } }
$bk = "C:\Games\spfl26\FL26CE\backups\kits_map_$(Get-Date -f yyyyMMdd_HHmmss).txt"
New-Item -ItemType Directory -Force (Split-Path $bk) | Out-Null
Copy-Item $map $bk -Force; "backup: $bk"
$lines = [IO.File]::ReadAllLines($map, $u8)
$keep = @($lines | Where-Object { $_ -notmatch "^\s*($HomeId|$AwayId)\s*," })
$new = @()
if ($HomeKit) { $new += "$HomeId, `"_FL26Megapack\$HomeKit`"   # run_match: placeholder home kit" }
if ($AwayKit) { $new += "$AwayId, `"_FL26Megapack\$AwayKit`"   # run_match: placeholder away kit" }
# insert before the closing "# end of map" line when present, else append
$idx = [Array]::FindLastIndex($keep, [Predicate[string]] { param($l) $l -match '^\s*#\s*end of map' })
if ($idx -ge 0) { $out = @($keep[0..($idx - 1)]) + $new + @($keep[$idx..($keep.Count - 1)]) } else { $out = $keep + $new }
[IO.File]::WriteAllLines($map, $out, $u8)
"map.txt: $($lines.Count) -> $($out.Count) lines; $HomeId -> $HomeKit ; $AwayId -> $AwayKit"
