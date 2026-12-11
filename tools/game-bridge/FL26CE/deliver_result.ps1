# Turns a run_match.ps1 result into the career app's result file (GameLink\ResultFile.cs) and puts it where the app looks.
#   powershell -NoProfile -ExecutionPolicy Bypass -File deliver_result.ps1 -Result <run result.json> -Squad <squad.json> [-ResultsDir <dir>]
# -Squad is the file the app's export wrote (SiderAddons\career\squad.json) and the run was started with.
# A run whose stats collection failed still delivers the score. Exit codes: 0 delivered | 1 nothing delivered
param([Parameter(Mandatory)][string]$Result, [Parameter(Mandatory)][string]$Squad, [string]$ResultsDir = '')
$ErrorActionPreference = 'Stop'

try {
  $sq = Get-Content $Squad -Raw -Encoding UTF8 | ConvertFrom-Json
  $r = Get-Content $Result -Raw -Encoding UTF8 | ConvertFrom-Json
  if (-not $sq.fixture -or -not $sq.home_team -or -not $sq.away_team) { throw 'the squad file is not an app export (no fixture or team ids)' }
  if (-not $r.result -or -not $r.result.stats) { throw "the run has no full-time result (exit $($r.exit_code): $($r.error))" }
  # never deliver another match's result under this fixture
  if ($r.home_club -ne $sq.home.name -or $r.away_club -ne $sq.away.name) { throw "the result is for $($r.home_club) v $($r.away_club), the export for $($sq.home.name) v $($sq.away.name)" }
  if ([datetimeoffset]$r.finished_at -lt [datetimeoffset]$sq.written_at) { throw 'the result is older than the export' }
  if (-not $ResultsDir) { $ResultsDir = $sq.results_dir }

  $s = $r.result.stats
  $players = @(); $dropped = 0
  if ($r.ok -and @($r.stats).Count -eq 2) {
    foreach ($i in 0, 1) {
      $side = @($sq.home, $sq.away)[$i]; $team = @($sq.home_team, $sq.away_team)[$i]
      $ids = @($side.players | ForEach-Object { [long]$_.id })
      foreach ($p in $r.stats[$i].players) {
        if ($null -eq $p.player_id -or $ids -notcontains [long]$p.player_id) { $dropped++; continue }
        # substitution minutes are not collected: a substitute is taken to have played to the end
        $on = 0; if ($p.is_substitute) { $on = [math]::Max(0, $s.clock_minutes - $p.minutes) }
        # cards, injuries and ratings are not collected: the app rates the players itself
        $players += [ordered]@{ player = $p.player_id; team = $team; started = -not $p.is_substitute; minute_on = $on; minute_off = $on + $p.minutes
                                goals = $p.goals; assists = $p.assists; yellow = 0; red = 0; injured = $false; rating = $p.rating }
      }
    }
  }

  # the timeline: goal minutes come from the Sider script (the clock at each score change), the scorer is named only when it is
  # certain (the team's one scorer; with several scorers the order is not known), substitutions from the players' minutes
  $events = @(); $note = ''
  $logged = @($r.result.goals)
  $teams = @(@{ side = 'home'; team = $sq.home_team; score = [int]$s.home_score; idx = 0 }, @{ side = 'away'; team = $sq.away_team; score = [int]$s.away_score; idx = 1 })
  $goalCount = @($logged | Where-Object { $_ }).Count
  $okGoals = $goalCount -eq ($teams[0].score + $teams[1].score)
  foreach ($t in $teams) { if (@($logged | Where-Object { $_ -and $_.team -eq $t.side }).Count -ne $t.score) { $okGoals = $false } }
  if ($okGoals) {
    foreach ($t in $teams) {
      $mine = @($players | Where-Object { $_.team -eq $t.team -and $_.goals -gt 0 })
      $scorer = $null; if ($mine.Count -eq 1 -and $mine[0].goals -eq $t.score) { $scorer = $mine[0].player }
      foreach ($g in @($logged | Where-Object { $_.team -eq $t.side })) {
        $m = [int]$g.minute; if ([int]$g.second -gt 0) { $m++ }
        $events += [ordered]@{ minute = [math]::Max(1, $m); type = 'goal'; team = $t.team; player = $scorer; assist = $null; player_off = $null; player_on = $null }
      }
    }
  } elseif ($s.home_score + $s.away_score -gt 0) { $note = "the goal log did not match the score ($goalCount logged); no goal minutes delivered" }
  foreach ($p in ($players | Where-Object { -not $_.started -and $_.minute_on -gt 0 })) {
    $events += [ordered]@{ minute = $p.minute_on; type = 'sub'; team = $p.team; player = $null; assist = $null; player_off = $null; player_on = $p.player }
  }
  # the game's own timeline (the post-match "Хронология матча" panel, read by collect_summary.ps1): substitutions, cards and, when it
  # agrees with the score, goals with their scorers; the names on it are matched to the squad's
  $teamStats = $null; $tlNote = ''
  $sum = $r.summary
  if ($sum -and $sum.team_stats) { $teamStats = [ordered]@{ home = $sum.team_stats.home; away = $sum.team_stats.away } }
  if ($sum -and @($sum.timeline).Count -gt 0) {
    function Norm([string]$n) { ($n.ToLowerInvariant() -replace '[^\p{L}]', '') }
    function Edit-Distance([string]$a, [string]$b) {
      $prev = 0..$b.Length
      for ($i = 1; $i -le $a.Length; $i++) {
        $cur = New-Object int[] ($b.Length + 1); $cur[0] = $i
        for ($j = 1; $j -le $b.Length; $j++) { $cost = if ($a[$i - 1] -eq $b[$j - 1]) { 0 } else { 1 }; $cur[$j] = [math]::Min([math]::Min($cur[$j - 1] + 1, $prev[$j] + 1), $prev[$j - 1] + $cost) }
        $prev = $cur
      }
      $prev[$b.Length]
    }
    # a side's names, so a name on the home (left) side of the timeline can only be one of the home squad's
    $byName = @{ home = @{}; away = @{} }
    foreach ($i in 0, 1) { $sd = @('home', 'away')[$i]; $team = @($sq.home_team, $sq.away_team)[$i]; foreach ($pl in @($sq.home, $sq.away)[$i].players) { $byName[$sd][(Norm $pl.name)] = @{ id = [long]$pl.id; team = $team } } }
    function Find-Man([string]$n, [string]$side) {
      $k = Norm $n; $d = $byName[$side]; if ($d.ContainsKey($k)) { return $d[$k] }
      $hit = @($d.Keys | Where-Object { $k.Length -ge 4 -and ($_.Contains($k) -or $k.Contains($_)) }); if ($hit.Count -eq 1) { return $d[$hit[0]] }
      # the OCR drops or swaps a letter ("Itiantyn" for Kostiantyn, a small L for the capital I of Iarmolenko): the squad name a few edits away,
      # when one is clearly the nearest
      $scored = @($d.Keys | ForEach-Object { [pscustomobject]@{ key = $_; dist = (Edit-Distance $k $_) } } | Sort-Object dist)
      if ($scored.Count -gt 0 -and $k.Length -ge 6) {
        $limit = [math]::Max(2, [int]($k.Length * 0.25))
        if ($scored[0].dist -le $limit -and ($scored.Count -eq 1 -or $scored[1].dist -ge $scored[0].dist + 2)) { return $d[$scored[0].key] }
      }
      $null
    }
    function Line-Of($p, $id) { @($p | Where-Object { [long]$_.player -eq $id })[0] }
    $tlSubs = @(); $tlCards = @(); $tlGoals = @(); $unmatched = 0
    foreach ($ev in @($sum.timeline)) {
      $ls = @($ev.lines); $sd = [string]$ev.side
      if ($null -eq $ev.minute -and -not @($ls | Where-Object { $_.kind -eq 'ball' })) { $unmatched++; continue }
      $m = $ev.minute; if ($null -ne $m) { $m = [int]$m }
      $up = @($ls | Where-Object { $_.kind -eq 'up' })[0]; $down = @($ls | Where-Object { $_.kind -eq 'down' })[0]; $ball = @($ls | Where-Object { $_.kind -eq 'ball' })[0]
      if ($ball) {
        $man = Find-Man $ball.name $sd
        if (-not $man) { $unmatched++; continue }
        $assist = $null; if ($up) { $am = Find-Man $up.name $sd; if ($am) { $assist = $am.id } }
        $tlGoals += [ordered]@{ minute = $m; type = 'goal'; team = $man.team; player = $man.id; assist = $assist; player_off = $null; player_on = $null }
        continue
      }
      if ($up -and $down) {
        $a = Find-Man $up.name $sd; $b = Find-Man $down.name $sd
        if ($a -and $b) { $tlSubs += [ordered]@{ minute = $m; type = 'sub'; team = $a.team; player = $null; assist = $null; player_off = $b.id; player_on = $a.id } } else { $unmatched++ }
        continue
      }
      foreach ($l in $ls) {
        if ($l.kind -notin 'yellow', 'redcard') { continue }
        $man = Find-Man $l.name $sd
        if (-not $man) { $unmatched++; continue }
        $tlCards += [ordered]@{ minute = $m; type = $(if ($l.kind -eq 'yellow') { 'yellow' } else { 'red' }); team = $man.team; player = $man.id; assist = $null; player_off = $null; player_on = $null }
      }
    }    if ($tlSubs.Count -gt 0) {
      $events = @($events | Where-Object { $_.type -ne 'sub' }) + $tlSubs
      foreach ($e in $tlSubs) {
        $lo = Line-Of $players $e.player_on; if ($lo) { $len = $lo.minute_off - $lo.minute_on; $lo.minute_on = $e.minute; $lo.minute_off = [math]::Max($e.minute, $lo.minute_on + $len) }
        $lf = Line-Of $players $e.player_off; if ($lf) { $lf.minute_off = $e.minute }
      }
    }
    # one card is one line, however many times the panel was read
    $tlCards = @($tlCards | Group-Object { "$($_.minute)|$($_.player)|$($_.type)" } | ForEach-Object { $_.Group[0] })
    foreach ($e in $tlCards) { $events += $e; $lc = Line-Of $players $e.player; if ($lc) { if ($e.type -eq 'yellow') { $lc.yellow++ } else { $lc.red++ } } }
    if ($tlGoals.Count -gt 0) {
      $whole = $tlGoals.Count -eq ($s.home_score + $s.away_score) -and -not @($tlGoals | Where-Object { $null -eq $_.minute })
      foreach ($t in $teams) { if (@($tlGoals | Where-Object { $_.team -eq $t.team }).Count -ne $t.score) { $whole = $false } }
      if ($whole) {
        $events = @($events | Where-Object { $_.type -ne 'goal' }) + $tlGoals
      } else {
        $tlNote = "the timeline showed $($tlGoals.Count) goals for a score of $($s.home_score)-$($s.away_score); the goal log's minutes were kept"
        # what the timeline did show still names those goals: each onto the logged goal of its team nearest in time, once
        $taken = @{}
        $logGoals = @($events | Where-Object { $_.type -eq 'goal' } | Sort-Object { $_.minute })
        foreach ($tg in @($tlGoals | Sort-Object { $null -eq $_.minute })) {
          $best = -1; $gap = 3
          for ($i = 0; $i -lt $logGoals.Count; $i++) {
            if ($taken[$i] -or $logGoals[$i].team -ne $tg.team) { continue }
            if ($null -eq $tg.minute) { $best = $i; break }
            $d = [math]::Abs($logGoals[$i].minute - $tg.minute); if ($d -lt $gap) { $gap = $d; $best = $i }
          }
          if ($best -ge 0) { $taken[$best] = $true; $logGoals[$best].player = $tg.player; $logGoals[$best].assist = $tg.assist }
        }
      }
    }
    if ($unmatched) { $tlNote = (($tlNote, "$unmatched timeline lines could not be matched to a player") -join '; ').Trim('; ') }
  }
  # a goal still without a scorer would be shown as an own goal: the players' own tallies say who scored. With two or more such
  # scorers their order is not known; only goals beyond the tallies stay unnamed (those are the own goals)
  $guessed = 0
  foreach ($t in $teams) {
    $open = @($events | Where-Object { $_.type -eq 'goal' -and $_.team -eq $t.team -and $null -eq $_.player } | Sort-Object { $_.minute })
    if (-not $open) { continue }
    $left = @(foreach ($p in ($players | Where-Object { $_.team -eq $t.team -and $_.goals -gt 0 })) {
      $named = @($events | Where-Object { $_.type -eq 'goal' -and $_.team -eq $t.team -and $_.player -eq $p.player }).Count
      for ($i = $named; $i -lt $p.goals; $i++) { $p.player }
    })
    for ($i = 0; $i -lt [math]::Min($open.Count, $left.Count); $i++) { $open[$i].player = $left[$i] }
    if ($left.Count -gt 0 -and (@($left | Select-Object -Unique).Count -gt 1 -or $open.Count -gt $left.Count)) { $guessed += [math]::Min($open.Count, $left.Count) }
  }
  if ($guessed) { $tlNote = (($tlNote, "$guessed goals were given to their scorers in an assumed order") -join '; ').Trim('; ') }
  $events = @($events | Sort-Object { $_.minute })

  $pkHome = $null; $pkAway = $null   # a plain $null: an empty $(if) is written as {}
  if (($s.pk_home_score + $s.pk_away_score) -gt 0) { $pkHome = $s.pk_home_score; $pkAway = $s.pk_away_score }
  $file = [ordered]@{ version = 1; fixture = [string]$sq.fixture; home_team = $sq.home_team; away_team = $sq.away_team
                      home_score = $s.home_score; away_score = $s.away_score; pk_home = $pkHome; pk_away = $pkAway
                      period_reached = $s.period; finished_at = $r.finished_at; players = @($players); events = @($events); team_stats = $teamStats }

  New-Item -ItemType Directory -Force $ResultsDir | Out-Null
  $path = Join-Path $ResultsDir "$($sq.fixture).json"
  # the app watches *.json, so it only ever sees the finished file
  [IO.File]::WriteAllText("$path.tmp", ($file | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
  Move-Item -Force "$path.tmp" $path
  "delivered $($s.home_score)-$($s.away_score) with $($players.Count) player lines to $path"
  "events: $($events.Count) ($(@($events | Where-Object { $_.type -eq 'goal' }).Count) goals)"
  if ($note) { "warning: $note" }
  if ($tlNote) { "warning: $tlNote" }
  if ($teamStats) { 'team statistics delivered' }
  if ($dropped) { "warning: $dropped player rows had no matching squad player and were left out" }
  if (-not $r.ok) { "warning: stats were not collected ($($r.error)); only the score was delivered" }
  exit 0
} catch {
  "not delivered: $($_.Exception.Message)"
  exit 1
}
