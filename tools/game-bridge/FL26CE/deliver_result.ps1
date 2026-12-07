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
  $events = @($events | Sort-Object { $_.minute })

  $pkHome = $null; $pkAway = $null   # a plain $null: an empty $(if) is written as {}
  if (($s.pk_home_score + $s.pk_away_score) -gt 0) { $pkHome = $s.pk_home_score; $pkAway = $s.pk_away_score }
  $file = [ordered]@{ version = 1; fixture = [string]$sq.fixture; home_team = $sq.home_team; away_team = $sq.away_team
                      home_score = $s.home_score; away_score = $s.away_score; pk_home = $pkHome; pk_away = $pkAway
                      period_reached = $s.period; finished_at = $r.finished_at; players = @($players); events = @($events) }

  New-Item -ItemType Directory -Force $ResultsDir | Out-Null
  $path = Join-Path $ResultsDir "$($sq.fixture).json"
  # the app watches *.json, so it only ever sees the finished file
  [IO.File]::WriteAllText("$path.tmp", ($file | ConvertTo-Json -Depth 5), (New-Object Text.UTF8Encoding $false))
  Move-Item -Force "$path.tmp" $path
  "delivered $($s.home_score)-$($s.away_score) with $($players.Count) player lines to $path"
  "events: $($events.Count) ($(@($events | Where-Object { $_.type -eq 'goal' }).Count) goals)"
  if ($note) { "warning: $note" }
  if ($dropped) { "warning: $dropped player rows had no matching squad player and were left out" }
  if (-not $r.ok) { "warning: stats were not collected ($($r.error)); only the score was delivered" }
  exit 0
} catch {
  "not delivered: $($_.Exception.Message)"
  exit 1
}
