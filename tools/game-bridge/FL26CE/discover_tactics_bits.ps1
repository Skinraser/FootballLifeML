# Finds which bits of Tactics.bin are which setting (HANDOFF_GAME_PLAN.md, section 6). Unattended, elevated, about 15 minutes:
# for each of 4 launches it changes a different set of candidate bits in the two slot clubs' first tactic (app world), gives both
# clubs a 5-3-2 in TacticsFormation.bin, starts the game up to the match menu, photographs the Game plan screens and closes the
# game it started. Nothing is played and nothing is delivered to the career. The two files are put back at the end.
#   discover_tactics_bits.ps1 [-GameDir <FL27>] [-Prepare]      -Prepare: only write the 4 variants and check them, no game
param([string]$GameDir = 'C:\Games\SP Football Life 2027', [string]$RunnerDir = 'C:\Games\spfl26\FL26CE', [switch]$Prepare)
$ErrorActionPreference = 'Stop'
$tables = Join-Path $GameDir 'SiderAddons\livecpk\_FL26AppWorld\common\etc\pesdb'
$work = "$RunnerDir\discover\tactics_bits"; New-Item -ItemType Directory -Force $work | Out-Null
$log = "$work\progress.txt"
function Say($m) { "$((Get-Date).ToString('HH:mm:ss')) $m" | Tee-Object -FilePath $log -Append }

# ---- WESYS: 3 flag bytes, "WESYS", packed and plain length, zlib stream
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

# ---- the variants
$candidates = 12, 13, 14, 15, 16, 18, 23, 25, 26, 27, 28, 29, 30      # the bits that differ between clubs and are not bars
$tacticsPath = "$tables\Tactics.bin"; $formationPath = "$tables\TacticsFormation.bin"
$squadSource = Join-Path $GameDir 'SiderAddons\career\squad.json'
$slotClubs = 71583, 71584

function Get-SlotRows([byte[]]$tactics) {
  # each slot club's tactic records (12 bytes: tactic id, team id, 4 bytes of settings), the first one first
  foreach ($club in $slotClubs) {
    $rows = @(); for ($o = 0; $o -lt $tactics.Length; $o += 12) { if ([BitConverter]::ToUInt32($tactics, $o + 4) -eq $club) { $rows += $o } }
    if ($rows.Count -lt 1) { throw "slot club $club has no tactics record" }
    @{ Club = $club; Rows = $rows; Ids = @($rows | ForEach-Object { [BitConverter]::ToUInt32($tactics, $_) }) }
  }
}
function New-Variant([int]$k, $original) {
  $t = [byte[]]$original.Plain.Clone()
  foreach ($club in (Get-SlotRows $t)) {
    $o = $club.Rows[0]
    [uint32]$v = [BitConverter]::ToUInt32($t, $o + 8)
    # the three bars, told apart by value: stored 1, 2, 3 (the screen should show 2, 3 and 4)
    $v = [uint32](($v -band 4294963200) -bor 0x321)
    for ($i = 0; $i -lt $candidates.Count; $i++) {
      if ((($i + 1) -shr ($k - 1)) -band 1) { $v = [uint32]($v -bxor ([uint32]1 -shl $candidates[$i])) }
    }
    [Array]::Copy([BitConverter]::GetBytes($v), 0, $t, $o + 8, 4)
  }
  return @{ Flags = $original.Flags; Plain = $t }
}
# a 5-3-2 from the table itself, put on both slot clubs' tactics (rows of 12: tactic id, role, 3 zero, depth, width, slot, 0)
function New-Formation($original, [uint32[]]$targets) {
  $f = [byte[]]$original.Plain.Clone()
  $byId = @{}; for ($o = 0; $o -lt $f.Length; $o += 12) { $id = [BitConverter]::ToUInt32($f, $o); if (-not $byId.ContainsKey($id)) { $byId[$id] = New-Object Collections.Generic.List[int] }; $byId[$id].Add($o) }
  $template = $null
  foreach ($id in ($byId.Keys | Sort-Object)) {
    $rows = $byId[$id]; if ($rows.Count -ne 33) { continue }
    $roles = @($rows | Select-Object -First 11 | ForEach-Object { [int]$f[$_ + 4] } | Sort-Object)
    if (($roles -join ',') -eq '0,1,1,1,2,3,4,5,5,12,12') { $template = $id; break }
  }
  if ($null -eq $template) { throw 'no 5-3-2 found to copy' }
  $source = @($byId[$template] | ForEach-Object { ,([byte[]]$f[($_ + 4)..($_ + 11)]) })
  foreach ($target in $targets) {
    $rows = $byId[$target]; if ($rows.Count -ne 33) { throw "tactic $target does not have 33 formation rows" }
    for ($i = 0; $i -lt 33; $i++) { [Array]::Copy($source[$i], 0, $f, $rows[$i] + 4, 8) }
  }
  return @{ Flags = $original.Flags; Plain = $f; Template = $template }
}

Set-Content $log '' -Encoding UTF8
$originalT = Read-Wesys $tacticsPath; $originalF = Read-Wesys $formationPath
$targets = [uint32[]]@(Get-SlotRows $originalT.Plain | ForEach-Object { $_.Ids })
$formation = New-Formation $originalF $targets
$variants = @(1..4 | ForEach-Object { New-Variant $_ $originalT })
foreach ($k in 1..4) {
  Write-Wesys "$work\Tactics.$k.bin" $variants[$k - 1]
  $back = Read-Wesys "$work\Tactics.$k.bin"
  if ([Convert]::ToBase64String($back.Plain) -ne [Convert]::ToBase64String($variants[$k - 1].Plain)) { throw "variant $k does not read back" }
  Say ("variant $k : " + ((Get-SlotRows $back.Plain | ForEach-Object { "$($_.Club)=0x{0:x8}" -f [BitConverter]::ToUInt32($back.Plain, $_.Rows[0] + 8) }) -join ' '))
}
Write-Wesys "$work\TacticsFormation.bin" $formation
Say "5-3-2 copied from tactic $($formation.Template) onto tactics $($targets -join ' ')"
Say ('original: ' + ((Get-SlotRows $originalT.Plain | ForEach-Object { "$($_.Club)=0x{0:x8}" -f [BitConverter]::ToUInt32($originalT.Plain, $_.Rows[0] + 8) }) -join ' '))
if ($Prepare) { Say 'prepared only'; exit 0 }

# ---- the launches
$isAdmin = (New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) { Say 'FAILED: not elevated'; exit 2 }
if (Get-Process -Name 'FL_2027' -ErrorAction SilentlyContinue) { Say 'FAILED: the game is already running; close it first'; exit 1 }
if (-not (Test-Path $squadSource)) { Say "FAILED: no $squadSource"; exit 1 }
$stamp = (Get-Date).ToString('yyyyMMdd_HHmmss')
$backup = "$RunnerDir\backups\tactics_$stamp"; New-Item -ItemType Directory -Force $backup | Out-Null
Copy-Item $tacticsPath, $formationPath $backup
Say "originals backed up to $backup"
# its own copy of the squad file: the run's status and result are written beside it, not where the app looks
Copy-Item $squadSource "$work\squad.json" -Force
$flag = "$RunnerDir\pause_at_menu.flag"; $noPlan = "$RunnerDir\no_game_plan.flag"
$keyFile = "$RunnerDir\pause_keys.txt"; $shotFile = "$RunnerDir\pause_shot.txt"

function Send-Menu([string]$keys, [string]$name) {
  if (Test-Path $shotFile) { Remove-Item $shotFile }
  Set-Content $keyFile $keys -Encoding ASCII
  for ($i = 0; $i -lt 120 -and -not (Test-Path $shotFile); $i++) { Start-Sleep 1 }
  if (-not (Test-Path $shotFile)) { throw "no answer to keys '$keys'" }
  Start-Sleep -Milliseconds 400
  $shot = (Get-Content $shotFile -Raw).Trim()
  if (-not (Test-Path $shot)) { throw "keys '$keys': $shot" }
  if ($name) { Copy-Item $shot "$work\$name.png" -Force }
  return $shot
}
# the screens are read to know where the walk is: the tiles wrap round and their first focus differs from launch to launch
. "$RunnerDir\..\FL26Reader\ocr_lib.ps1"
function Read-Region([string]$shot, [int]$x, [int]$y, [int]$w, [int]$h, [bool]$lightText, [string]$lang = 'en-US') {
  $bmp = New-Object System.Drawing.Bitmap($shot)
  try { $s = 1280.0 / $bmp.Width; $words = Get-Words $bmp ([int]($x * $s)) ([int]($y * $s)) ([int]($w * $s)) ([int]($h * $s)) $lang 3 150 $lightText; (($words | ForEach-Object { $_.Text }) -join ' ') } finally { $bmp.Dispose() }
}
. "$PSScriptRoot\select_formation.ps1"
function Open-Page([string]$keys, [string]$heading) {
  $null = Send-Menu $keys ''; Start-Sleep 4
  $shot = Send-Menu 'Shot' ''
  if ((Read-Heading $shot) -notmatch "(?i)$heading") { throw "'$heading' did not open: the heading reads '$(Read-Heading $shot)'" }
}
function Read-Walk([int]$k) {
  Start-Sleep 3
  Open-Page 'Right,Enter' 'план|игры'
  Start-Sleep 3
  $dx = if ((Get-Content "$work\squad.json" -Raw -Encoding UTF8 | ConvertFrom-Json).user_side -eq 'home') { -720 } else { 0 }
  $found = $false
  for ($i = 0; $i -lt 7 -and -not $found; $i++) {
    $shot = Send-Menu 'Shot' ''
    if ((Read-Region $shot (830 + $dx) 770 660 46 $true 'ru') -match '(?i)готов') { $found = $true } else { $null = Send-Menu 'Right' ''; Start-Sleep 1 }
  }
  if (-not $found) { throw 'the "ready tactics" tile was not found' }
  $null = Send-Menu 'Shot' "${k}_summary"
  Open-Page 'Enter' 'готов|тактик'
  Open-Page 'Down,Enter' 'атак'
  $null = Send-Menu 'Down,Down,Down,Down' "${k}_attack"
  Open-Page 'Esc' 'готов|тактик'
  Open-Page 'Down,Enter' 'защит'
  $null = Send-Menu 'Down,Down,Down,Down' "${k}_defence"
}

try {
  Set-Content $noPlan 'discovery run' -Encoding ASCII
  Copy-Item "$work\TacticsFormation.bin" $formationPath -Force
  foreach ($k in 1..4) {
    Say "launch $k of 4"
    Copy-Item "$work\Tactics.$k.bin" $tacticsPath -Force
    Set-Content $flag 'discovery run' -Encoding ASCII
    if (Test-Path "$work\run_status.json") { Remove-Item "$work\run_status.json" }
    $run = Start-Process powershell -PassThru -WindowStyle Hidden -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSScriptRoot\play_career_match.ps1`"",
      '-Squad', "`"$work\squad.json`"", '-RunnerDir', "`"$RunnerDir`"", '-GameDir', "`"$GameDir`"", '-Log', "`"$work\run_$k.log`""
    try {
      $state = ''
      for ($i = 0; $i -lt 600 -and $state -ne 'paused'; $i++) {
        Start-Sleep 1
        try { $state = (Get-Content "$work\run_status.json" -Raw -ErrorAction Stop | ConvertFrom-Json).state } catch { $null = $_ }
        if ($state -eq 'failed' -or $run.HasExited) { break }
      }
      if ($state -ne 'paused') { Say "launch $k did not reach the match menu (state '$state')"; continue }
      Read-Walk $k
      Say "launch $k photographed"
    } catch { Say "launch $k failed: $($_.Exception.Message)" }
    finally {
      # the run and the game this script started: nothing is kicked off
      if (-not $run.HasExited) { & taskkill /PID $run.Id /T /F | Out-Null }
      Get-Process -Name 'FL_2027' -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
      & powershell -NoProfile -ExecutionPolicy Bypass -File "$RunnerDir\pad_mute.ps1" -Off | Out-Null
      foreach ($f in $flag, $keyFile, $shotFile) { if (Test-Path $f) { Remove-Item $f } }
      Start-Sleep 10
    }
  }
} finally {
  Copy-Item "$backup\Tactics.bin" $tacticsPath -Force
  Copy-Item "$backup\TacticsFormation.bin" $formationPath -Force
  foreach ($f in $noPlan, $flag) { if (Test-Path $f) { Remove-Item $f } }
  $same = (Get-FileHash $tacticsPath).Hash -eq (Get-FileHash "$backup\Tactics.bin").Hash -and (Get-FileHash $formationPath).Hash -eq (Get-FileHash "$backup\TacticsFormation.bin").Hash
  Say "originals put back: $same"
  Say 'finished'
}
