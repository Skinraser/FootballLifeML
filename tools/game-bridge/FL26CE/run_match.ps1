# ONE-CLICK MATCH FOR THE EXTERNAL APP (FL27).  See README_run_match.md.
#   powershell -NoProfile -ExecutionPolicy Bypass -File run_match.ps1 [-Status <status.json>] [-Out <match.json>]
#        [-SquadSpec <lua file>] [-SkipSquads] [-NoCollect] [-MatchTimeoutMin 60] [-NoElevate]
# Precondition: FL27 running (elevated, via Mod Studio), at the MAIN MENU (after the title screen), Cheat Engine running with
# fl26_ce_bridge.lua loaded (needed only for the squad write).  Steps (state names in status.json):
#   starting -> to_team_selection -> writing_squads -> selecting_teams -> kickoff -> waiting_match -> collecting -> done | failed
# The squads are written BEFORE the teams are selected (the game copies player data at selection).  The match itself is played by
# the user (or skipped/simulated in game); the script waits for the Sider result file, then runs collect_match_stats.ps1.
# Exit codes: 0 ok | 1 game not running | 2 not elevated | 3 not at main menu / menu navigation failed | 4 squad write failed
#             5 team selection failed | 6 timeout waiting for the match | 7 result ok but stats collection failed | 9 unexpected
param([string]$Status = 'C:\Games\spfl26\FL26CE\run_match_status.json', [string]$Out = 'C:\Games\spfl26\FL26CE\run_match_result.json',
      [string]$SquadSpec = 'C:\Games\spfl26\FL26CE\two_clubs_spec_app.lua', [switch]$SkipSquads, [switch]$NoCollect,
      [int]$MatchTimeoutMin = 0, [switch]$NoElevate, [switch]$AttachToFinished, [switch]$AtMatchMenu, [switch]$AtLeagueScreen,
      [int]$ExpectHomeId = 71583, [int]$ExpectAwayId = 71584,     # team ids of the selected clubs (the first two of "App Test League"); 0 = do not check
      # which clubs to pick: regexes matched (case-insensitive) against the OCR text of the highlighted league / club.
      # Defaults = the first two clubs of the league "App Test League" (8 clubs, country Andorra) of the _FL26AppWorld world,
      # built 2026-12-02 (before: "App Test Clubs 01/02", ids 71581/71582, in "Other leagues (Europe)").  League: ru+en OCR; club: en OCR.
      [string]$HomeLeague = 'App Test League', [string]$HomeClub = 'App Test League 01',
      [string]$AwayLeague = 'App Test League', [string]$AwayClub = 'App Test League 02',
      [string]$HomeName = 'App Test League 01', [string]$AwayName = 'App Test League 02',
      # squad file from the app (see README_run_match.md): replaces -SquadSpec; names in the result are cleaned against it
      [string]$SquadJson = '', [switch]$NoReturnToMenu,
      [switch]$MatchRunning,    # the match was started by hand: only wait for full time and collect (with -SquadJson -SkipSquads names are cleaned)
      [switch]$NativeWrite)     # write the squads with native_squad.ps1 (no Cheat Engine); needs -SquadJson; UNTESTED against a running game
$ErrorActionPreference = 'Stop'
$here = 'C:\Games\spfl26\FL26CE'
$bridge = 'C:\Games\SP Football Life 2027\SiderAddons\bridge'
$started = Get-Date

function Write-Json($path, $obj) { $tmp = $path + '.tmp'; ($obj | ConvertTo-Json -Depth 12) | Set-Content -Path $tmp -Encoding UTF8
  # the app reads the status file while this writes it: a move onto a file open elsewhere fails ("already exists"), so it is tried again
  for ($i = 0; ; $i++) { try { Move-Item -Force $tmp $path -ErrorAction Stop; return } catch { if ($i -ge 30) { throw }; Start-Sleep -Milliseconds 100 } } }
function Set-State($s, $m) {
  Write-Json $Status ([ordered]@{ state = $s; message = $m; updated_at = (Get-Date).ToString('o'); started_at = $started.ToString('o') })
}
function Finish($code, $err, $extra) {
  $o = [ordered]@{ schema_version = 1; ok = ($code -eq 0); exit_code = $code; error = $err; started_at = $started.ToString('o'); finished_at = (Get-Date).ToString('o')
                   home_club = $HomeName; away_club = $AwayName; result = $null; stats = $null; collector = $null }
  if ($extra) { foreach ($k in $extra.Keys) { $o[$k] = $extra[$k] } }
  Write-Json $Out $o
  if ($script:muteDaemon -and -not $script:muteDaemon.HasExited) { Stop-Process -Id $script:muteDaemon.Id -Force -ErrorAction SilentlyContinue }     # a helper still waiting must not mute later
  if (Test-Path "$here\pad_mute.json") { & powershell -NoProfile -ExecutionPolicy Bypass -File "$here\pad_mute.ps1" -Off | Out-Null }   # never leave the pad muted
  if ($code -eq 0) { Set-State 'done' 'match finished, data collected' } else { Set-State 'failed' $err }
  exit $code
}

$isAdmin = (New-Object Security.Principal.WindowsPrincipal ([Security.Principal.WindowsIdentity]::GetCurrent())).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
  if ($NoElevate) { Finish 2 'not elevated: the game runs as administrator, input would be blocked' $null }
  $a = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$PSCommandPath`"", '-Status', "`"$Status`"", '-Out', "`"$Out`"", '-SquadSpec', "`"$SquadSpec`"", '-MatchTimeoutMin', $MatchTimeoutMin)
  if ($SkipSquads) { $a += '-SkipSquads' }
  if ($NoCollect) { $a += '-NoCollect' }
  if ($AttachToFinished) { $a += '-AttachToFinished' }
  if ($AtMatchMenu) { $a += '-AtMatchMenu' }
  if ($AtLeagueScreen) { $a += '-AtLeagueScreen' }
  if ($PSBoundParameters.ContainsKey('ExpectHomeId')) { $a += @('-ExpectHomeId', $ExpectHomeId, '-ExpectAwayId', $ExpectAwayId) }     # otherwise the squad file's team ids are used
  if ($SquadJson) { $a += @('-SquadJson', "`"$SquadJson`"") }
  if ($NoReturnToMenu) { $a += '-NoReturnToMenu' }
  if ($NativeWrite) { $a += '-NativeWrite' }
  if ($MatchRunning) { $a += '-MatchRunning' }
  if ($SkipSquads -and $SquadJson) { }
  $a += @('-HomeLeague', "`"$HomeLeague`"", '-HomeClub', "`"$HomeClub`"", '-AwayLeague', "`"$AwayLeague`"", '-AwayClub', "`"$AwayClub`"", '-HomeName', "`"$HomeName`"", '-AwayName', "`"$AwayName`"")
  $p = Start-Process powershell -Verb RunAs -Wait -PassThru -ArgumentList $a
  exit $p.ExitCode
}

try { . "$here\..\FL26Reader\ocr_lib.ps1" } catch { Finish 9 ('cannot load OCR helpers: ' + $_.Exception.Message) $null }
try { . "$here\names_lib.ps1" } catch { Finish 9 ('cannot load names_lib.ps1: ' + $_.Exception.Message) $null }

# ---- squad json from the app -> Lua spec for two_clubs.lua (placeholder ids: home 186535..186564, away 186565..186594)
$expectedHome = $null; $expectedAway = $null
function Lua-Str([string]$s) { '"' + ($s -replace '\\', '\\' -replace '"', '\"' -replace "[\r\n]", ' ') + '"' }
function Lua-Players($side) {
  $rows = @()
  foreach ($p in @($side.players | Select-Object -First 30)) {
    $abil = @($p.abil); if ($abil.Count -ne 25) { throw "player '$($p.name)': abil must have 25 values (has $($abil.Count))" }
    $short = $p.short; if (-not $short) { $short = ([string]$p.name).ToUpperInvariant() }
    $rows += ('    {{ name = {0}, short = {1}, pos = {2}, abil = {{ {3} }} }}' -f (Lua-Str $p.name), (Lua-Str $short), [int]$p.pos, (($abil | ForEach-Object { [int]$_ }) -join ','))
  }
  $rows -join ",`n"
}
if ($SquadJson) {
  try {
    $sq = Get-Content $SquadJson -Raw -Encoding UTF8 | ConvertFrom-Json
    if (-not $sq.home -or -not $sq.away) { throw 'squad json needs "home" and "away"' }
    $idsA = (0..29 | ForEach-Object { 186775 + $_ }) -join ','; $idsB = (0..29 | ForEach-Object { 186805 + $_ }) -join ','
    $lua = "return {`n  A = { ids = { $idsA },`n  players = {`n$(Lua-Players $sq.home)`n  } },`n  B = { ids = { $idsB },`n  players = {`n$(Lua-Players $sq.away)`n  } },`n}`n"
    $SquadSpec = "$here\squad_from_json.lua"
    [IO.File]::WriteAllText($SquadSpec, $lua, (New-Object Text.UTF8Encoding($false)))
    $expectedHome = Expected-From-Squad $sq.home; $expectedAway = Expected-From-Squad $sq.away
    if ($sq.home_team -and -not $PSBoundParameters.ContainsKey('ExpectHomeId')) { $ExpectHomeId = [int]$sq.home_team; $ExpectAwayId = [int]$sq.away_team }     # the team ids the app built the squad file for
    if ($sq.home.name) { $HomeName = [string]$sq.home.name }; if ($sq.away.name) { $AwayName = [string]$sq.away.name }
  } catch { Finish 4 ('squad json invalid: ' + $_.Exception.Message) $null }
}

$shotDir = "$here\shots\run_match"; New-Item -ItemType Directory -Force $shotDir | Out-Null
$script:n = 0
# send keys (comma separated, e.g. "Enter,Down") to the game and return the path of the screenshot taken afterwards
function Send-Keys([string]$keys, [int]$delay = 1500) {
  $script:n++; $shot = ("$shotDir\step_{0:000}.png" -f $script:n)
  $t = Get-Date
  if ($keys -eq '') { $keys = '""' }
  for ($try = 0; $try -lt 12; $try++) {           # the game can lose the foreground for a moment (notifications, a window in front): retry for about a minute
    try { & "$here\probe_keys.ps1" -Keys $keys -DelayMs $delay -Shot $shot | Out-Null } catch { $null = $_ }     # in this process: no PowerShell to start
    if ((Test-Path $shot) -and (Get-Item $shot).LastWriteTime -ge $t) { return $shot }
    # another window took the foreground (the user's chat, a notification): bring the game back before the next try
    try { $gp = Get-Process -Name 'FL_20*' -ErrorAction SilentlyContinue | Select-Object -First 1; if ($gp) { [void](New-Object -ComObject WScript.Shell).AppActivate($gp.Id) } } catch { $null = $_ }
    Start-Sleep 3
  }
  throw "keys '$keys' not sent (game not in front?)"
}
# OCR a region given in 1600x900 screenshot coordinates; returns the text
function Read-Region([string]$shot, [int]$x, [int]$y, [int]$w, [int]$h, [bool]$lightText, [string]$lang = 'en-US') {
  $bmp = New-Object System.Drawing.Bitmap($shot)
  try {
    $s = 1280.0 / $bmp.Width
    $words = Get-Words $bmp ([int]($x * $s)) ([int]($y * $s)) ([int]($w * $s)) ([int]($h * $s)) $lang 3 150 $lightText
    (($words | ForEach-Object { $_.Text }) -join ' ')
  } finally { $bmp.Dispose() }
}
# true when the text names the club "App Test Clubs <nn>" or "App Test League <nn>" (OCR may read 0 as O and 1 as l/I)
function Is-Club([string]$text, [string]$nn) {
  if ($text -match '(?i)app\s*test\s*\w+\s*([0-9OoIl|]{1,2})\s*$') {
    $tail = ($Matches[1] -replace '[Oo]', '0' -replace '[lI|]', '1')
    return $tail -eq $nn
  }
  return $false
}

# How many Down presses reached each list entry last time (from the first entry), so the next run presses them in ONE call and
# checks once, instead of one key and one screenshot per row (about 4 s each). Verified by OCR every time; a miss falls back to scanning.
$cacheFile = "$here\selection_cache.json"
$script:steps = @{ homeLeagueKeys = 'Down,Down,Down,Down,Enter,Wait,Enter,Wait'; homeClub = 0; awayLeagueKeys = 'Down,Down,Down,Down,Enter,Wait,Enter,Wait'; awayClub = 1 }
# Select Team groups the leagues (UEFA, CONMEBOL, CONCACAF, AFC, CAF) and opening one REPLACES the list with its contents (the cursor on its first entry): four Down to CAF, Enter; Enter again on its one country, Algeria, and the cursor is on our one league. Checked by OCR; if it isn't there the run looks for it. The clubs sort by name (the squad's two and six App Test League fillers).
# the league is the 5th and last group on the list (confgroups: Select Team slot 75 -> group 4, after UEFA, CONMEBOL, CONCACAF, AFC): four Down, then Enter opens it with the cursor on its one league. Checked by OCR; if it isn't there the run looks for it and keeps what it finds. Its clubs sort first (App Test League 01, 02).
if (Test-Path $cacheFile) {
  try { $j = Get-Content $cacheFile -Raw | ConvertFrom-Json; foreach ($k in @($script:steps.Keys)) { if ($null -ne $j.$k) { if ($script:steps[$k] -is [string]) { $script:steps[$k] = [string]$j.$k } else { $script:steps[$k] = [int]$j.$k } } } } catch { $null = $_ }
}
function Remember-Steps([string]$key, $n) {
  $script:steps[$key] = $n
  try { ([pscustomobject]$script:steps) | ConvertTo-Json | Set-Content $cacheFile -Encoding UTF8 } catch { $null = $_ }
}
function Press-Many([string]$key, [int]$n) { Send-Keys ((1..$n | ForEach-Object { $key }) -join ',') 120 }

function Is-League([string]$shot, [string]$x, [string]$rx) {
  $txt = (Read-Region $shot $x 318 580 56 $false 'ru') + ' | ' + (Read-Region $shot $x 318 580 56 $false 'en-US')
  return ($txt -match "(?i)$rx")                       # default: "Drugie ligi (Evropa)" = Other leagues (Europe)
}
$script:picked = @{}
function Is-Wanted([string]$shot, [string]$x, [string]$rx) {
  $txt = Read-Region $shot $x 318 580 56 $false
  $script:lastClubText = $txt
  if ($rx -match '^App Test \w+ (\d\d)$') { return (Is-Club $txt $Matches[1]) }
  return ($txt -match "(?i)$rx")
}

# $prefix: keys that lead INTO this list from the one before (Enter, Wait), sent in the same call as the moves: one call a list
function Press-Seq([string[]]$keys) { Send-Keys ($keys -join ',') 100 }
function Rep([string]$key, [int]$n) { if ($n -le 0) { @() } else { 1..$n | ForEach-Object { $key } } }

function League-Text([string]$shot, [string]$x) {
  (Read-Region $shot $x 318 580 56 $false 'ru') + ' | ' + (Read-Region $shot $x 318 580 56 $false 'en-US')
}

# Where a league sits in the list is not known in advance: the game groups them (confederation > country > league) and
# Mod Studio can put a league in place of one of the game's own entries. So the first run LOOKS for it with the highlighted
# card read by OCR: Down one row at a time, pressing Enter on a closed group ("+ ...") whose name could hold the league, and the
# keys that led there are kept (selection_cache.json, "<side>LeagueKeys") and sent in ONE call on the next runs.
$script:openRx = '(?<![a-z])caf(?![a-z])|afric|app\s*test|andorra|algeria'          # groups worth opening on the way
function Learn-League([string]$side, [string]$rx, [string[]]$prefix) {
  $x = if ($side -eq 'home') { 150 } else { 870 }
  $shot = Press-Seq @($prefix)
  $path = New-Object System.Collections.Generic.List[string]
  $last = ''; $same = 0
  for ($i = 0; $i -lt 100; $i++) {
    $t = League-Text $shot $x
    if ($t -match "(?i)$rx") { return @($path) }
    if ($t -match '\+' -and $t -match "(?i)$($script:openRx)") { $keys = @('Enter', 'Wait') } else { $keys = @('Down') }
    foreach ($k in $keys) { $path.Add($k) }
    if ($t -eq $last) { $same++ } else { $same = 0 }
    if ($same -ge 4) { return $null }                    # the list ends here
    $last = $t
    $shot = Send-Keys ($keys -join ',') 400
  }
  return $null
}

function Select-League([string]$side, [string]$rx, [string[]]$prefix = @()) {
  $x = if ($side -eq 'home') { 150 } else { 870 }; $key = $side + 'LeagueKeys'
  $known = [string]$script:steps[$key]
  if ($known) {
    $shot = Press-Seq (@($prefix) + @($known -split ','))        # the keys that worked last time: ONE call
    if (Is-League $shot $x $rx) { return $true }
    $shot = Send-Keys '' 700                                      # the list may still be scrolling
    if (Is-League $shot $x $rx) { return $true }
    # not there: back to the top of the list, and look again
    $shot = Press-Many 'Up' 60
    $path = Learn-League $side $rx @()
  } else {
    $path = Learn-League $side $rx $prefix
  }
  if ($null -eq $path) { return $false }
  if (-not $known) { Remember-Steps $key ($path -join ',') }     # only a path found from the top of the list is kept
  return $true
}

function Select-Club([string]$side, [string]$rx, [string[]]$prefix = @()) {
  $x = if ($side -eq 'home') { 150 } else { 870 }; $key = $side + 'Club'
  # the club list remembers the last cursor position and does not wrap at the top: up to the top, then down to the remembered row, in ONE call
  $shot = Press-Seq (@($prefix) + (Rep 'Up' 12) + (Rep 'Down' $script:steps[$key]))     # the league has 8 clubs; Up 12 reaches the top
  if (Is-Wanted $shot $x $rx) { return $true }
  if ($script:steps[$key] -gt 0) { $shot = Press-Many 'Up' 60 }
  for ($i = 0; $i -lt 120; $i++) {                       # not where it was: look down the list from the top
    if (Is-Wanted $shot $x $rx) { Remember-Steps $key $i; return $true }
    $shot = Send-Keys 'Down' 600
  }
  return $false
}

try {
  if (-not (Get-Process -Name 'FL_2027' -ErrorAction SilentlyContinue)) { Finish 1 'FL_2027 is not running' $null }

  $matchStart = Get-Date
  if ($AttachToFinished) { $matchStart = (Get-Date).AddHours(-12); Set-State 'waiting_match' 'attached to an already finished match' }
  elseif ($MatchRunning) { Set-State 'waiting_match' 'match already running: waiting for full time'; $matchStart = Get-Date }
  elseif ($AtMatchMenu) { Set-State 'kickoff' 'starting the match from the match menu'; $matchStart = Get-Date; $null = Send-Keys 'Enter' 1500; Set-State 'waiting_match' 'match running: play it (or skip) to full time' }
  else {
  # ---- 1. main menu -> Kick Off league selection
  Set-State 'to_team_selection' 'opening Kick Off'
  if (-not $AtLeagueScreen) {
    $shot = Send-Keys 'Enter,Enter,Enter' 2000
    $txt = Read-Region $shot 150 150 590 160 $false
    if ($txt.Length -lt 6) { Finish 3 "league selection screen not reached (game not at the main menu?); OCR: '$txt'" $null }
  }

  # ---- 2. write squads (before the teams are selected). With the native writer and a squad file this is done by the same call
  # that sends the selection keys (step 3), so the keyboard and mouse stay locked from here to kick-off.
  $writeWithKeys = $SquadJson -and $NativeWrite -and -not $SkipSquads
  if ($writeWithKeys) { }
  elseif (-not $SkipSquads -and $NativeWrite) {
    if (-not $SquadJson) { Finish 4 '-NativeWrite needs -SquadJson' $null }
    Set-State 'writing_squads' 'writing both squads with the native writer'
    $nout = & powershell -NoProfile -ExecutionPolicy Bypass -File "$here\native_squad.ps1" -SquadJson $SquadJson
    if ($LASTEXITCODE -ne 0) { Finish 4 ("native squad write failed (exit $LASTEXITCODE): " + ($nout -join ' | ')) $null }
  }
  elseif (-not $SkipSquads) {
    Set-State 'writing_squads' 'writing both squads through Cheat Engine'
    $alive = Get-Item "$here\alive.txt" -ErrorAction SilentlyContinue
    if (-not $alive -or ((Get-Date) - $alive.LastWriteTime).TotalSeconds -gt 15) { Finish 4 'Cheat Engine bridge is not running (alive.txt is stale): start Cheat Engine and load fl26_ce_bridge.lua' $null }
    $before = 0
    if (Test-Path "$here\out.txt") { $before = (Get-Item "$here\out.txt").Length }
    $id = [guid]::NewGuid().ToString('N').Substring(0, 8)
    $lua = "local gp = getProcessIDFromProcessName('FL_2027.exe')`nif gp and getOpenedProcessID() ~= gp then openProcess(gp) end`nlocal T = dofile([[$here\two_clubs.lua]])`nlocal spec = dofile([[$SquadSpec]])`nlocal ok = T.apply_ids(spec, 'WRITE')`nout('RUNMATCH_DONE $id ok=' .. tostring(ok))"
    [IO.File]::WriteAllText("$here\cmd.tmp", $lua); Move-Item -Force "$here\cmd.tmp" "$here\cmd.lua"
    $log = ''; $deadline = (Get-Date).AddSeconds(90)
    while ((Get-Date) -lt $deadline) {
      Start-Sleep 1
      if (Test-Path "$here\out.txt") {
        $fs = [IO.File]::Open("$here\out.txt", 'Open', 'Read', 'ReadWrite')
        try { [void]$fs.Seek($before, 'Begin'); $log = (New-Object IO.StreamReader($fs)).ReadToEnd() } finally { $fs.Dispose() }
      }
      if ($log -match "RUNMATCH_DONE $id") { break }
    }
    if ($log -notmatch "RUNMATCH_DONE $id ok=true") { Finish 4 "squad write failed or timed out: $log" $null }
    if (@([regex]::Matches($log, 'wrote \d+ players')).Count -lt 2) { Finish 4 "squad write incomplete: $log" $null }
  }

  # ---- 3. select the teams
  Set-State 'selecting_teams' "selecting $HomeName (home) and $AwayName (away)"
  # The clubs get their real names BEFORE they are picked, so the lists, the line-up screen and the scoreboard all show them. The league's
  # eight clubs are then sorted by name: six fillers ("App Test League 03" .. "08") and our two, so each one's place in the list is known.
  $script:namesDone = $false
  if (-not $writeWithKeys -and -not $SkipSquads -and $NativeWrite -and $SquadJson -and $HomeName -and $AwayName) {
    Set-State 'writing_squads' 'writing the club names'
    $cout = & powershell -NoProfile -ExecutionPolicy Bypass -File "$here\native_squad.ps1" -SquadJson $SquadJson -Names
    if ($LASTEXITCODE -eq 0) {
      $script:namesDone = $true
      $HomeClub = [regex]::Escape($HomeName); $AwayClub = [regex]::Escape($AwayName)
      # the league's clubs are listed in the order of their team ids, not by name: the home slot club first, the away slot club second
    } else { Set-State 'writing_squads' ('club names not written before selection (exit ' + $LASTEXITCODE + '): ' + ($cout -join ' | ')) }
  }
  if ($SquadJson) {
    # The app's matches: nothing here varies, so ALL the keys go in one call, with no screenshot or OCR between them. Home column
    # first: CAF (4th group down), Algeria, our league, row 1 (the home slot club: the lists are in team id order, and the home
    # slot always holds the fixture's home side, whoever the pad belongs to). Then the away column the same way, one row down.
    # Then the pause for the match menu, and kick-off.
    # lists open within half a second ("Pause"); the long waits left are for the match menu loading before kick-off
    $league = 'Down,Down,Down,Down,Enter,Pause,Enter,Pause'
    $seq = "$league,Enter,Pause,Up,Up,Enter,Wait,Pause,$league,Enter,Pause,Up,Up,Down,Enter,Wait,Wait,Wait,Wait,Wait,Wait,Enter"
    Set-State 'kickoff' "writing the squads, picking $HomeName and $AwayName and starting the match (keyboard and mouse locked)"
    # the career's formation: when the game's own 4-3-3 is not what the user's club plays, the burst stops at the match menu (without the kick-off key) and the formation is set in the game's menus first
    $fm = $null; $fmSide = ''
    $gp = $null
    $mark = $null
    try { $sqf = Get-Content $SquadJson -Raw -Encoding UTF8 | ConvertFrom-Json; $fmSide = [string]$sqf.user_side; $fm = $sqf.$fmSide.formation; $gp = $sqf.$fmSide.game_plan; $mark = $sqf.$fmSide.mark } catch { $null = $_ }
    $pickFormation = [bool]($fm -and [int]$fm.row -gt 0 -and $fmSide)
    $pickPlan = [bool]($gp -and $fmSide -and (Test-Path "$here\menu_game_plan.flag"))      # off unless asked for: setting the career's tactics in the menus takes about 3 minutes
    # diagnostics: while pause_at_menu.flag exists the run stops at the match menu (before the kick-off key) and goes on when it is deleted
    $pauseFlag = Test-Path "$here\pause_at_menu.flag"
    # tight marking is written into the running game at the match menu, so the kick-off key waits for it
    if ($pickFormation -or $pickPlan -or $pauseFlag -or $mark) { $seq = $seq -replace ',Enter$', '' }
    $matchStart = Get-Date
    # the controllers stay muted inside the game until the kick-off key has gone out
    & powershell -NoProfile -ExecutionPolicy Bypass -File "$here\pad_mute.ps1" -On | Out-Null
    $burst = @('-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "$here\probe_keys.ps1", '-Keys', $seq, '-DelayMs', 150, '-Shot', "$shotDir\kickoff.png")
    if ($writeWithKeys) { $burst += @('-WriteSquad', $SquadJson) }
    $bout = & powershell $burst
    $bcode = $LASTEXITCODE
    if (($pickFormation -or $pickPlan) -and $bcode -eq 0) {
      . "$here\select_formation.ps1"
      . "$here\select_game_plan.ps1"
      if ($pickFormation) {
        Set-State 'formation' ("setting the game's formation to $($fm.name) (the career plays $($fm.career))")
        $why = Select-GameFormation -Side $fmSide -Index ([int]$fm.row) -Name ([string]$fm.name)
        if ($why) { Set-State 'formation' ("formation not set, the game plays its own: $why") }
      }
      if ($pickPlan) {
        Set-State 'game_plan' 'setting the game plan: the career''s tactics for your side'
        $planStart = Get-Date
        $why = Set-GamePlan -Side $fmSide -Plan $gp
        $took = [int]((Get-Date) - $planStart).TotalSeconds
        if ($why) { Set-State 'game_plan' ("game plan not set, the game plays its own: $why (${took} s)") }
        else { Set-State 'game_plan' "game plan set in ${took} s" }
      }
      $matchStart = Get-Date
      if (-not $pauseFlag) {
        # the menus leave the focus on "Game plan": the kick-off tile first, checked, then the key the burst left out
        if (Set-KickOffFocus) { $null = Send-Keys 'Enter' 1500 }
        else { Set-State 'kickoff' 'the kick-off tile was not found on the match menu: press it yourself' }
      }
    }
    if ($mark -and $bcode -eq 0) {
      # a problem here never stops the match: without it you kick off unmarked
      Set-State 'marking' "tight marking on $($mark.name)"
      try { $mk = & powershell -NoProfile -ExecutionPolicy Bypass -File "$here\set_marking.ps1" -SquadJson $SquadJson; $mk | ForEach-Object { Write-Host $_ }; if ($LASTEXITCODE -ne 0) { Set-State 'marking' ("marking not set: " + ($mk -join ' ')) } }
      catch { Set-State 'marking' "marking not set: $($_.Exception.Message)" }
      # with menus walked or the diagnostic pause, their own code sends the kick-off key
      if (-not ($pickFormation -or $pickPlan -or $pauseFlag)) { $matchStart = Get-Date; $null = Send-Keys 'Enter' 1500 }
    }
    if ($pauseFlag -and $bcode -eq 0) {
      Set-State 'paused' 'stopped at the match menu for a look at the game (diagnostics); delete pause_at_menu.flag to go on'
      # while stopped, the menus can be walked from outside (surveying a screen): pause_keys.txt holds menu keys ("Right,Enter", or
      # "Shot" for a picture only), pause_shot.txt gets the screenshot taken after them. Only these key names are accepted.
      $keyFile = "$here\pause_keys.txt"; $shotFile = "$here\pause_shot.txt"
      foreach ($f in $keyFile, $shotFile) { if (Test-Path $f) { Remove-Item $f } }
      $until = (Get-Date).AddMinutes(30)
      while ((Test-Path "$here\pause_at_menu.flag") -and (Get-Date) -lt $until) {
        if (Test-Path $keyFile) {
          Start-Sleep -Milliseconds 300
          $keys = @((Get-Content $keyFile -Raw) -split '[,\s]+' | Where-Object { $_ }); Remove-Item $keyFile
          $bad = @($keys | Where-Object { $_ -notmatch '^(Up|Down|Left|Right|Enter|Esc|E|Q|Space|Shot)$' })
          if ($bad.Count -or $keys.Count -gt 40) { Set-Content $shotFile "refused: $($bad -join ' ')" -Encoding UTF8 }
          else {
            try { Set-Content $shotFile (Send-Keys (@($keys | Where-Object { $_ -ne 'Shot' }) -join ',') 900) -Encoding UTF8 }
            catch { Set-Content $shotFile "failed: $($_.Exception.Message)" -Encoding UTF8 }
            $until = (Get-Date).AddMinutes(30)
          }
        }
        Start-Sleep 1
      }
      $matchStart = Get-Date
      if (($pickFormation -or $pickPlan) -and -not (Set-KickOffFocus)) { Set-State 'kickoff' 'the kick-off tile was not found on the match menu' }
      $null = Send-Keys 'Enter' 1500
    }
    & powershell -NoProfile -ExecutionPolicy Bypass -File "$here\pad_mute.ps1" -Off | Out-Null
    # a helper, compiled and waiting, mutes the pad the moment the match ends (starting one then took 2 s)
    $script:muteDaemon = Start-Process powershell -WindowStyle Hidden -PassThru -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$here\pad_mute.ps1`"", '-Daemon', '-Since', "`"$($matchStart.ToString('o'))`""
    if ($bcode -eq 4) { Finish 4 ('native squad write failed: ' + ($bout -join ' | ')) $null }
    # never sent twice (half of it would land on other screens): if the game lost the foreground, the rest is the user's, and the
    # result is still waited for and collected
    $keysStopped = ($bcode -ne 0)
  } else {
  # one call a list: each list's keys are sent together with the Enter (and the pause) that leads into it from the list before,
  # which was checked by OCR before that Enter went out
  if (-not (Select-League 'home' $HomeLeague @())) { Finish 5 "league /$HomeLeague/ not found (home column)" $null }
  if (-not (Select-Club 'home' $HomeClub @('Enter', 'Wait'))) { Finish 5 "home club /$HomeClub/ not found in the list" $null }      # enter the home league
  $script:picked['home'] = [string]$script:lastClubText
  if (-not (Select-League 'away' $AwayLeague @('Enter', 'Wait', 'Wait'))) { Finish 5 "league /$AwayLeague/ not found (away column)" $null }   # lock home team -> away league list
  if (-not (Select-Club 'away' $AwayClub @('Enter', 'Wait'))) { Finish 5 "away club /$AwayClub/ not found in the list" $null }      # enter the away league
  $script:picked['away'] = [string]$script:lastClubText
  $null = Send-Keys 'Enter' 2500                       # lock away team -> match menu (loads for a few seconds)
  # match menu reached when the club names header (OCR) is readable; for the default clubs wait for "clubs"
  $hdrWords = @(($HomeName + ' ' + $AwayName) -split '\s+' | Where-Object { $_.Length -ge 4 } | ForEach-Object { [regex]::Escape($_) })     # any word of either name: the OCR drops letters ("horndmorets Odesa")
  $hdrRx = if ($HomeClub -match '^App Test' -or $hdrWords.Count -eq 0) { '(?i)app\s*test|clubs|league' } else { '(?i)(' + ($hdrWords -join '|') + ')' }
  $txt = ''
  for ($w = 0; $w -lt 10 -and $txt -notmatch $hdrRx; $w++) {
    $shot = Send-Keys '' 1000
    $txt = Read-Region $shot 400 300 800 60 $true
  }
  if ($txt -notmatch $hdrRx) { Finish 5 "match menu not reached after team selection; OCR: '$txt'" $null }
  # the match menu is where the game's match settings are: a picture of it is kept, and what the app says a level match does is noted
  try {
    if ($shot -and (Test-Path $shot)) { Copy-Item $shot "$shotDir\match_menu.png" -Force }
    $rules = (Get-Content $SquadJson -Raw -Encoding UTF8 | ConvertFrom-Json).rules
    if ($rules) { $script:tieRules = $rules; Set-State 'match_menu' ("match rules: extra time $($rules.extra_time), penalties $($rules.penalties), leg $($rules.leg), carry $($rules.aggregate_carry)") }
  } catch { $null = $_ }

  # ---- 3b. the clubs' real names and 3-letter codes, now that they are selected (the game's lists are sorted by name, so not before)
  if (-not $script:namesDone -and -not $SkipSquads -and $NativeWrite -and $SquadJson) {
    Set-State 'writing_squads' 'writing the club names'
    # the clubs' names as the game showed them in the list (read by OCR) are searched for too: the placeholder names of the new league aren't known
    $cout = & powershell -NoProfile -ExecutionPolicy Bypass -File "$here\native_squad.ps1" -SquadJson $SquadJson -Names -ExtraNames ($script:picked['home'] + '|' + $script:picked['away'])
    if ($LASTEXITCODE -ne 0) { Set-State 'writing_squads' ('club names not written (exit ' + $LASTEXITCODE + '): ' + ($cout -join ' | ')) }
  }

  # ---- 4. kick off
  Set-State 'kickoff' 'starting the match'
  $matchStart = Get-Date
  $null = Send-Keys 'Enter' 1500
  }
  Set-State 'waiting_match' $(if ($keysStopped) { 'the keys stopped (the game lost the foreground): pick the clubs and kick off by hand, the result is still collected' } else { 'match running: play it (or skip) to full time; waiting for the Sider result file' })

  }

  # ---- 5. wait for the result written at full time
  $deadline = (Get-Date).AddMinutes($MatchTimeoutMin); $res = $null
  $gone = 0
  while ($MatchTimeoutMin -le 0 -or (Get-Date) -lt $deadline) {   # 0 = listen until full time (it still ends when the game is closed)
    Start-Sleep -Milliseconds 500
    # the game was closed (or crashed) before full time: nothing more will come, so the run ends here and the app is free again
    if (Get-Process -Name 'FL_2027' -ErrorAction SilentlyContinue) { $gone = 0 } else { $gone++ }
    if ($gone -ge 20 -and -not (Get-Item "$bridge\result.json" -ErrorAction SilentlyContinue | Where-Object { $_.LastWriteTime -gt $matchStart })) {
      Finish 6 'the game was closed before full time; nothing delivered' $null
    }
    $f = Get-Item "$bridge\result.json" -ErrorAction SilentlyContinue
    if ($f -and $f.LastWriteTime -gt $matchStart) {
      # read again on the next poll if Sider is still writing the file
      try { $j = Get-Content "$bridge\result.json" -Raw | ConvertFrom-Json } catch { continue }
      if (-not $j) { continue }
      # ignore a different match played meanwhile: when the context ids are known they must be the clubs we selected
      $okCtx = $true
      if (-not $AttachToFinished -and $ExpectHomeId -gt 0 -and $j.context -and $j.context.home -and $j.context.away) {
        $okCtx = ($j.context.home -eq $ExpectHomeId -and $j.context.away -eq $ExpectAwayId)
      }
      if ($j.reason -eq 'MatchEnd' -and $okCtx) { $res = $j; break }
    }
  }
  if (-not $res) { Finish 6 "no full-time result within $MatchTimeoutMin min" $null }

  # does the game still hold the abilities the app sent? (read-only, its answer goes to native_squad.log: not waited for)
  if ($SquadJson) {
    try { $null = Start-Process powershell -WindowStyle Hidden -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$here\native_squad.ps1`"", '-SquadJson', "`"$SquadJson`"", '-ReadOnly' } catch { $null = $_ }
  }

  # ---- 6. per-player stats
  if ($NoCollect) { Finish 0 $null @{ result = $res } }
  # the controllers are muted inside the game from full time until the stats are read and the game is back at the menu, so the
  # screen with the player stats cannot be skipped (Finish takes the mute off)
  & powershell -NoProfile -ExecutionPolicy Bypass -File "$here\pad_mute.ps1" -On | Out-Null
  Set-State 'collecting' 'reading per-player stats from the post-match screen (controllers off in the game)'
  # no pause first: the collector exits 3 without pressing anything while the full-time menu is not up, and is retried
  $cj ="$here\run_match_collector.json"; $col = $null; $deadline = (Get-Date).AddSeconds(90); $unmuteAt = (Get-Date).AddSeconds(30)
  # The collector photographs the player pages, then spends about 20 s reading the pictures. It flags the moment it has them
  # (capture_done.flag), and the menu's side panels are read meanwhile.
  $summary = $null; $flag = "$here\capture_done.flag"
  while ((Get-Date) -lt $deadline) {
    if (Test-Path $cj) { Remove-Item $cj -Force }
    if (Test-Path $flag) { Remove-Item $flag -Force }
    $cp = Start-Process powershell -NoNewWindow -PassThru -ArgumentList '-NoProfile', '-ExecutionPolicy', 'Bypass', '-File', "`"$here\collect_match_stats.ps1`"", '-OutJson', "`"$cj`"", '-NoElevate'
    $null = $cp.Handle          # without this Windows PowerShell loses the exit code
    while (-not $cp.HasExited -and -not (Test-Path $flag)) { Start-Sleep -Milliseconds 100 }
    # the post-match menu's side panels: the team statistics and the timeline (cards, substitutions, goals); best effort
    if (Test-Path $flag) {
      try { . "$here\collect_summary.ps1"; $summary = Get-MatchSummary } catch { $summary = [ordered]@{ team_stats = $null; timeline = @(); warnings = @("summary failed: $($_.Exception.Message)") } }
    }
    $cp.WaitForExit()
    $code = $cp.ExitCode
    if (Test-Path $cj) { $col = Get-Content $cj -Raw | ConvertFrom-Json }
    if ($code -ne 3) { break }
    # still no full-time menu: a screen may be waiting for a button, so the controller is given back (the collector keeps trying)
    if ((Get-Date) -gt $unmuteAt -and (Test-Path "$here\pad_mute.json")) { & powershell -NoProfile -ExecutionPolicy Bypass -File "$here\pad_mute.ps1" -Off | Out-Null }
    Start-Sleep 3
  }
  if (-not $col -or -not $col.ok) {
    $why = 'no output'; if ($col) { $why = $col.error }
    Finish 7 ("stats collection failed: " + $why) @{ result = $res; collector = $col }
  }
  $teams = @($col.teams)
  if ($expectedHome -and $teams.Count -ge 2) {
    try {
      # the stats page opens on the user's own team, so its first page is the away side when the pad is on it: each page goes with
      # the squad it matches best (the more players it finds), home first
      $pageA = @($teams[0].players); $pageB = @($teams[1].players)
      $a0 = @(Fix-TeamNames $pageA $expectedHome); $a1 = @(Fix-TeamNames $pageB $expectedAway)
      $b0 = @(Fix-TeamNames $pageB $expectedHome); $b1 = @(Fix-TeamNames $pageA $expectedAway)
      $count = { param($x) @($x | Where-Object { $null -ne $_.player_id }).Count }
      if (((& $count $b0) + (& $count $b1)) -gt ((& $count $a0) + (& $count $a1))) {
        $first = $teams[0]; $teams[0] = $teams[1]; $teams[1] = $first
        $teams[0].players = $b0; $teams[1].players = $b1
      } else { $teams[0].players = $a0; $teams[1].players = $a1 }
    } catch { $null = $_ }     # name cleanup is best effort: keep the raw names
  }
  # leave the game on the main menu so the next run can start at once (post-match menu: last tile = main menu)
  if (-not $NoReturnToMenu) {
    # no wait for the menu to load afterwards: the result goes to the app at once, and the next run reads the screen anyway
    try { $null = Send-Keys 'Right,Right,Right,Enter' 700 } catch { $null = $_ }
  }
  Finish 0 $null @{ result = $res; stats = $teams; summary = $summary; collector = [ordered]@{ ok = $col.ok; exit_code = $col.exit_code; duration_s = $col.duration_s; warnings = $col.warnings } }
} catch {
  Finish 9 ('unexpected error: ' + $_.Exception.Message) $null
}
