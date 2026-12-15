using System.Globalization;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// A manager of the world read the way you are (docs/manager-standing.md, step 3).
//
// His past is his spells (career_manager_spell) and what his sides did in them, from the world's
// own tables: each league season with where the squad was expected to finish (career_league_final),
// the cups and continental nights his clubs had, the campaigns of a country he managed. The same
// readings that are made of you — where he is known, what he is known for, his case for a job —
// come out of it, so a board weighs him and you on one scale and there is no number to compare.
//
// Before the career he has at most three seasons: the real 2025/26 his club had, and up to two
// more with no table kept, which read as neither credit nor blame. A former player who has never
// managed has no spells at all: he is known where he played, as much as his best was worth.
public sealed partial class CareerGame
{
    /// <summary>How far back before the career a manager's past reaches: three seasons at most.</summary>
    internal const int PastSeasons = 3;

    /// <summary>The first day of a manager's past that is read: three seasons before the career began.</summary>
    DateOnly PastFloor(Row c) => OnDay(c.StartedAt).AddYears(-PastSeasons);

    /// <summary>A season of a league as the world kept it: where a club finished, where it was expected to, and when it ended.</summary>
    sealed record WorldSeasonRow(long Season, long Club, long Competition, string League, long Position, long Expected,
                                 string Closed, long Clubs);

    Dictionary<long, List<WorldSeasonRow>>? _worldSeasons;
    string? _worldSeasonsDay;

    /// <summary>Every league season the world wrote down, by club: read once a day, for every manager's past at once.</summary>
    Dictionary<long, List<WorldSeasonRow>> WorldSeasons(DateOnly day)
    {
        if (_worldSeasons != null && _worldSeasonsDay == Iso(day)) return _worldSeasons;
        _worldSeasonsDay = Iso(day);
        return _worldSeasons = _conn.Rows<WorldSeasonRow>("""
                SELECT f.season AS Season, f.club_id AS Club, f.competition_id AS Competition, coalesce(co.name, '') AS League,
                       f.position AS Position, coalesce(f.expected, 0) AS Expected,
                       coalesce(cs.settled_on, cs.ends, '') AS Closed,
                       (SELECT count(*) FROM career_league_final g WHERE g.season = f.season AND g.competition_id = f.competition_id) AS Clubs
                FROM career_league_final f
                LEFT JOIN competition co ON co.id = f.competition_id
                LEFT JOIN career_competition_season cs ON cs.competition_id = f.competition_id AND cs.season = f.season
                """)
            .GroupBy(r => r.Club).ToDictionary(g => g.Key, g => g.ToList());
    }

    HashSet<(long Season, long Club)>? _worldUps;

    HashSet<(long Season, long Club)> WorldUps() => _worldUps ??=
        _conn.Rows<(long Season, long Club)>("SELECT season, club_id FROM career_division_move WHERE up = 1").ToHashSet();

    /// <summary>How a spell's end reads in a season he left early, as your own seasons word it.</summary>
    static string? SeasonWhy(string? how) => how switch
    {
        null => null,
        "left" => "left for a bigger job",
        var other => other,
    };

    /// <summary>
    /// A manager of the world's past up to <paramref name="day"/>: his spells, no further back than
    /// three seasons before the career, and each league season his clubs played while they were his,
    /// against where their squads were expected to finish.
    /// </summary>
    internal ManagerPast PastOf(long manager, DateOnly day)
    {
        var c = Require();
        var floor = Iso(PastFloor(c));
        var spells = _conn.Rows<(long Club, long Kind, string Started, string? Ended, string? How)>("""
                SELECT s.club_id, k.kind, s.started, s.ended, s.how FROM career_manager_spell s JOIN club k ON k.id = s.club_id
                WHERE s.manager_id = @manager AND s.started <= @day AND (s.ended IS NULL OR s.ended > @floor)
                ORDER BY s.started, s.id
                """, new { manager, day = Iso(day), floor })
            .Select(s => new PastSpell(s.Club, s.Kind == Domain.Schema.Schemas.ClubKindNation ? "nation" : "club",
                string.CompareOrdinal(s.Started, floor) < 0 ? floor : s.Started,
                s.Ended is { } e && string.CompareOrdinal(e, Iso(day)) <= 0 ? e : null, s.Ended is { } e2 && string.CompareOrdinal(e2, Iso(day)) <= 0 ? s.How : null))
            .ToList();
        var all = WorldSeasons(day);
        var seasons = new List<SeasonAsk>();
        foreach (var spell in spells.Where(s => s.Kind == "club"))
        {
            if (!all.TryGetValue(spell.Club, out var rows)) continue;
            var from = OnDay(spell.Started);
            foreach (var r in rows)
            {
                var closed = r.Closed.Length >= 10 ? OnDay(r.Closed) : SeasonOver((int)r.Season, null, null);
                // a season is his when he was there before it ended and had not gone before it began
                var began = closed.AddDays(-330);
                if (from >= closed) continue;
                if (spell.Ended is { } e && OnDay(e) <= began) continue;
                var left = spell.Ended is { } end && OnDay(end) < closed ? end : null;
                var drop = DropFrom(r.Competition) is var d and > 1 ? d : (int)r.Clubs - 1;
                long? target = r.Expected > 0 ? r.Expected : null;
                var stayUp = target is { } t && t >= drop - 1;
                seasons.Add(new SeasonAsk(r.Season, r.Club, r.Competition, r.League, r.Position,
                    r.Closed.Length >= 10 ? r.Closed : null, left, left == null ? null : SeasonWhy(spell.Why),
                    target, stayUp ? "Stay up" : null, stayUp ? (r.Position < drop ? 1 : 0) : null));
            }
        }
        var ups = WorldUps().Where(u => seasons.Any(s => s.Season == u.Season && s.Club == u.Club)).ToHashSet();
        return new ManagerPast(spells, seasons, ups);
    }

    /// <summary>
    /// What a former player brings who has never managed: known where he played, as much as his best
    /// was worth — a peak of 78 is a name people have started to know, one of 90 is known everywhere it
    /// played — and the size of club he played for, which is where a first job is read from.
    /// </summary>
    (long Nation, long Club, double Points, int Peak, string? Retired)? FormerPlayerName(long player)
    {
        var peak = _conn.ExecuteScalar<long?>("SELECT peak FROM player_peak WHERE player_id = @player", new { player });
        if (peak is not { } best) return null;
        var retired = _conn.Rows<(long? Club, string On)>("SELECT club_id, on_date FROM player_retired WHERE player_id = @player", new { player })
            .FirstOrDefault();
        var club = retired.Club ?? _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @player", new { player }) ?? 0;
        var nation = club == 0 ? 0 : NationOfClub(club).Nation;
        return (nation, club, Math.Max(0, (best - 74) * 0.4), (int)best, retired.On);
    }

    Dictionary<long, ManagerCase>? _worldCases;
    string? _worldCasesDay;
    Dictionary<long, int>? _runsBehind;

    /// <summary>
    /// A manager of the world's case for a job, read on <paramref name="day"/> exactly as yours is
    /// (<see cref="CaseFor"/>): how his side is doing against its squad, what he has won, his last
    /// season against what was expected, the biggest job he has held and the size a board reads him
    /// at, whether he is free, and where he is known and for what.
    /// </summary>
    internal ManagerCase ManagerCaseFor(WorldManager m, DateOnly day)
    {
        if (_worldCasesDay != Iso(day))
        {
            _worldCases = [];
            _runsBehind = null;
            _worldCasesDay = Iso(day);
        }
        if (_worldCases!.TryGetValue(m.Id, out var known)) return known;
        var past = PastOf(m.Id, day);
        var done = past.SeasonsTo(day).Where(s => s.Left == null).ToList();

        // his side this season against its squad
        var (form, formRead) = (0, "Out of work: no side of his to judge");
        if (m.Status == "work" && m.ClubId is { } club)
        {
            if (ClubKindOf(club) == "nation") (form, formRead) = (0, $"In charge of {ClubName(club)}");
            else
            {
                _runsBehind ??= ClubRuns(YourSeason(Require())).GroupBy(r => r.Club).ToDictionary(g => g.Key, g => g.First().Behind);
                var beat = _runsBehind.TryGetValue(club, out var behind) ? -behind : 0;
                form = Math.Clamp(beat, -5, 5);
                formRead = beat >= 2 ? "Getting more out of his squad than it promised"
                         : beat <= -2 ? "Below what his squad should do" : "About where his squad should be";
            }
        }

        // what he has won in three seasons, and his last season against what was expected
        var from = day.Year - 3;
        var titles = done.Where(s => s.Position == 1 && s.Season >= from).Select(s => ReputationOf(s.Club));
        var cups = past.Spells.Where(sp => sp.Kind == "club").SelectMany(sp => _conn.Rows<long>("""
                SELECT season FROM career_cup_won WHERE club_id = @club AND season BETWEEN @from AND @to
                """, new { club = sp.Club, from = Math.Max(from, OnDay(sp.Started).Year), to = (sp.Ended is { } e ? OnDay(e) : day).Year })
            .Where(season => new DateOnly((int)season + 1, 1, 1) <= day)
            .Select(_ => ReputationOf(sp.Club)));
        var trophies = titles.Concat(cups).ToList();
        var last = done.LastOrDefault(s => s.Target != null);
        string? lately0 = null;
        var against = last is { Target: { } t } ? Math.Clamp((int)(t - last.Position), -3, 3) : 0;
        var won = trophies.Count == 0 ? "No trophies in the last three seasons"
                : trophies.Count == 1 ? "A trophy in the last three seasons" : $"{trophies.Count} trophies in the last three seasons";
        // a country's manager is read on his last campaign judged, as an association read it
        var campaign = past.Spells.Where(sp => sp.Kind == "nation").SelectMany(sp => _conn.Rows<(double Points, string Closed)>("""
                SELECT points, closed_on FROM career_nation_ask
                WHERE team = @team AND outcome IN ('met', 'missed') AND points IS NOT NULL AND closed_on > @from AND closed_on <= @to
                """, new { team = sp.Club, from = sp.Started, to = sp.Ended ?? Iso(day) }))
            .OrderBy(x => x.Closed).LastOrDefault();
        if (last == null && campaign.Closed != null)
        {
            against = Math.Clamp((int)Math.Round(-campaign.Points * 2), -3, 3);
            var said = against >= 2 ? "and his last campaign went well beyond what was expected"
                     : against >= 0 ? "and his last campaign did what was expected" : "and his last campaign fell short of what was expected";
            lately0 = said;
        }
        var lately = lately0 ?? (last == null && done.Count > 0 ? "and nothing in his seasons read above or below what was expected"
                   : last == null ? "and no full season behind him yet"
                   : against >= 2 ? "and his last season went well beyond what was expected"
                   : against >= 0 ? "and his last season did what was expected" : "and his last season fell short of what was expected");

        var biggest = past.Spells.Select(s => StandingOf(s.Club, s.Kind)).DefaultIfEmpty(0).Max();
        var stature = StatureOf(past, day);
        var fame = FameOf(past, day, null);
        var labels = LabelsOf(past, day);
        // the years in a job before the world kept its tables: no credit and no blame on his record,
        // but a man who has been in a dugout that long is a name there, a season's worth a year
        var careerStart = OnDay(Require().StartedAt);
        foreach (var sp in past.Spells.Where(sp => sp.Kind == "club"))
        {
            var to = sp.Ended is { } e && OnDay(e) < careerStart ? OnDay(e) : careerStart;
            var years = (to.DayNumber - OnDay(sp.Started).DayNumber) / 365.25;
            if (years < 0.25 || to > day) continue;
            var nation = NationOfClub(sp.Club).Nation;
            if (nation == 0) continue;
            var big = ReputationOf(sp.Club) / 100.0;
            fame.Country[nation] = fame.Country.GetValueOrDefault(nation) + years * (0.6 + 3.5 * big * big) * FameFade(to, day);
            fame.Football[nation] = Math.Max(fame.Football.GetValueOrDefault(nation), NationStanding(nation));
        }
        if (m.PlayerId is { } pid && FormerPlayerName(pid) is { } player)
        {
            // what he was as a player: known where he played, and read for a first job from the
            // size of club he played for, a good way below it
            if (player.Nation != 0)
            {
                fame.Country[player.Nation] = fame.Country.GetValueOrDefault(player.Nation)
                    + player.Points * (player.Retired is { Length: >= 10 } r ? FameFade(OnDay(r), day) : 1);
                if (!fame.Football.ContainsKey(player.Nation)) fame.Football[player.Nation] = NationStanding(player.Nation);
            }
            var size = player.Club == 0 ? 0 : ReputationOf(player.Club);
            labels.Add(new ManagerLabel("player", player.Peak >= 84 ? "A great player" : "A former player",
                $"Played to a best of {player.Peak}" + (player.Club == 0 ? "." : $", last for {ClubName(player.Club)}."), "even", Size: size));
            if (past.Spells.Count == 0) stature = Math.Max(0, size - FirstJobBelow);
        }

        var availability = 0;
        var reads = new List<string>();
        if (m.Status == "free" && m.Since is { } since)
        {
            var weeks = Math.Max(0, (day.DayNumber - OnDay(since).DayNumber) / 7);
            var cost = Math.Clamp(weeks / 6, 0, 6);
            availability -= cost;
            reads.Add(cost == 0 ? "Out of work and can start tomorrow" : $"Out of work for {weeks} weeks");
        }
        var sacked = past.Spells.Count(s => s.Why == "sacked" && s.Ended is { } e && OnDay(e) >= day.AddDays(-730));
        if (sacked > 0)
        {
            availability -= Math.Min(6, sacked * 3);
            reads.Add(sacked == 1 ? "Sacked in the last two years" : $"Sacked {sacked} times in the last two years");
        }
        var result = new ManagerCase(form, formRead, trophies, against, $"{won}, {lately}", biggest, stature, availability,
            reads.Count == 0 ? "In work, with no sacking against his name" : string.Join("; ", reads),
            HistoryFor(past, day), fame, labels);
        _worldCases[m.Id] = result;
        return result;
    }

    /// <summary>How far below the size of club he played for a former player's first job is read: a name, but no record yet.</summary>
    internal const int FirstJobBelow = 20;

    /// <summary>The summary a club's need asks about (<see cref="ManagerHistory"/>), read off any manager's past.</summary>
    internal ManagerHistory HistoryFor(ManagerPast past, DateOnly day)
    {
        var done = past.SeasonsTo(day).Where(s => s.Left == null).ToList();
        var survivals = done.Count(s => s.Asked?.StartsWith("Stay up", StringComparison.Ordinal) == true && s.Met == true);
        var promotions = done.Count(s => past.Ups.Contains((s.Season, s.Club)));
        var clubSpells = past.Spells.Where(s => s.Kind == "club").ToList();
        var longest = clubSpells.Select(s => (s.Ended is { } e ? OnDay(e) : day).DayNumber - OnDay(s.Started).DayNumber).DefaultIfEmpty(0).Max();
        var continental = clubSpells.Sum(s => (int)_conn.ExecuteScalar<long>("""
            SELECT count(DISTINCT edition) FROM career_cont_entry WHERE club_id = @club AND edition BETWEEN @from AND @to
            """, new { club = s.Club, from = OnDay(s.Started).Year, to = (s.Ended is { } e ? OnDay(e) : day).Year }));
        var places = past.Spells.Select(s => s.Club).Distinct().Select(NationOfClub).ToList();
        return new ManagerHistory(survivals, promotions, continental, Math.Max(0, longest),
            past.Spells.Count(s => s.Kind == "nation"),
            places.Where(p => p.Nation != 0).Select(p => p.Nation).ToHashSet(),
            places.Where(p => p.Confederation > 0).Select(p => p.Confederation).ToHashSet());
    }
}
