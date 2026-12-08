using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Managing a country (docs/manager-market.md). A national job is held beside a club one rather
// than instead of it: a country plays only in its windows, and your club's season goes on around
// them, which is how the few managers who have done both in life managed it.
//
// A country's matches are then yours. The world stops on one the way it stops on a club match of
// yours, you pick the squad for the window, and the result moves the ranking like any other.
public sealed partial class CareerGame
{
    /// <summary>The country you manage, if you manage one.</summary>
    internal long? MyNation(Row c) => c.NationClubId;

    Dictionary<long, int>? _nationReputations;

    /// <summary>
    /// Every country's standing, 0-100: where its ranking points place it among the countries of
    /// the world, so a national job can be weighed against a manager's reputation on the one scale
    /// the market uses for everything.
    /// </summary>
    internal Dictionary<long, int> NationReputations()
    {
        if (_nationReputations != null) return _nationReputations;
        var rows = _conn.Rows<(long Club, double Points)>(
            "SELECT club_id, points FROM career_nation_rating ORDER BY points").ToList();
        var result = new Dictionary<long, int>();
        for (var i = 0; i < rows.Count; i++)
            result[rows[i].Club] = rows.Count < 2 ? 50 : (int)Math.Round(i * 100.0 / (rows.Count - 1));
        return _nationReputations = result;
    }

    internal int NationReputationOf(long team) => NationReputations().GetValueOrDefault(team, 50);

    /// <summary>
    /// Every match a country has played or has to play, wherever it is kept. A friendly lives in
    /// career_international; a qualifier or a tournament match is a continental competition like
    /// any other and lives in career_cont_match. Both are the country's football, and a screen or
    /// a judgement that read only one of them would be reading half of it.
    /// </summary>
    const string CountryMatchesSql = """
        SELECT m.id AS Id, m.date AS Date, m.window AS Window, m.kind AS Kind, m.home_club_id AS HomeId, h.name AS Home,
               m.away_club_id AS AwayId, a.name AS Away, m.home_goals AS HomeGoals, m.away_goals AS AwayGoals
        FROM career_international m JOIN club h ON h.id = m.home_club_id JOIN club a ON a.id = m.away_club_id
        WHERE m.home_club_id = @team OR m.away_club_id = @team
        UNION ALL
        SELECT m.id, m.date, m.competition, m.stage, m.home_club_id, h.name, m.away_club_id, a.name, m.home_goals, m.away_goals
        FROM career_cont_match m JOIN club h ON h.id = m.home_club_id JOIN club a ON a.id = m.away_club_id
        WHERE m.home_club_id = @team OR m.away_club_id = @team
        """;

    /// <summary>A country's matches, newest first.</summary>
    internal List<InternationalView> CountryMatches(long team, int limit = 20) =>
        _conn.Rows<(long Id, string Date, string Window, string Kind, long HomeId, string Home, long AwayId, string Away,
                    long? HomeGoals, long? AwayGoals)>(
                $"SELECT * FROM ({CountryMatchesSql}) ORDER BY Date DESC, Id LIMIT @limit", new { team, limit })
            .Select(r => new InternationalView(r.Id, r.Date, r.Window, r.Kind, r.HomeId, r.Home, r.AwayId, r.Away,
                (int?)r.HomeGoals, (int?)r.AwayGoals))
            .ToList();

    /// <summary>Every national side's results, both kinds, for judging how a country is doing.</summary>
    List<(long Team, long Other, long For, long Against, string Date)> NationalResults()
    {
        var rows = _conn.Rows<(long Team, long Other, long For, long Against, string Date)>("""
            SELECT home_club_id, away_club_id, home_goals, away_goals, date FROM career_international WHERE home_goals IS NOT NULL
            UNION ALL
            SELECT away_club_id, home_club_id, away_goals, home_goals, date FROM career_international WHERE home_goals IS NOT NULL
            UNION ALL
            SELECT home_club_id, away_club_id, home_goals, away_goals, date FROM career_cont_match WHERE home_goals IS NOT NULL
            UNION ALL
            SELECT away_club_id, home_club_id, away_goals, home_goals, date FROM career_cont_match WHERE home_goals IS NOT NULL
            """);
        // the continental table holds the clubs' competitions too, so only the countries are kept
        var nations = _conn.Rows<long>("SELECT id FROM club WHERE kind = @kind", new { kind = Schemas.ClubKindNation }).ToHashSet();
        return rows.Where(r => nations.Contains(r.Team) && nations.Contains(r.Other)).ToList();
    }

    // ---- national jobs falling open ----

    /// <summary>How many of a country's players the squad screen offers: the best of them.</summary>
    const int PoolShown = 150;

    /// <summary>How many of a country's last matches are looked at when judging its manager.</summary>
    const int NationForm = 5;

    /// <summary>
    /// The countries that have had enough of their manager. A national side is judged on its
    /// recent results against what the ranking said it should do: losing to sides it was expected
    /// to beat is what costs a national manager his job, not losing to better ones.
    /// </summary>
    internal int OpenNationVacancies(DateOnly day)
    {
        var c = Require();
        var open = _conn.ExecuteScalar<long>("SELECT count(*) FROM career_vacancy WHERE kind = 'nation'");
        if (open >= MostNationVacancies) return 0;
        var opened = 0;
        foreach (var (team, lost) in BadRuns(day))
        {
            if (open + opened >= MostNationVacancies) break;
            if (team == c.NationClubId) continue;
            var rng = Seeded.Rng(c.Seed, 36, team * 1000 + day.DayOfYear);
            if (rng.NextDouble() > (lost - 1) * 0.2) continue;
            OpenVacancyAt(team, day, $"beaten {lost} times in {NationForm} by sides it was expected to beat", "nation");
            opened++;
        }
        return opened;
    }

    const int MostNationVacancies = 12;

    /// <summary>
    /// Each country and how many of its last few matches it lost to a side the ranking had it
    /// beating. Only countries that have played enough of them are judged at all.
    /// </summary>
    List<(long Team, int Lost)> BadRuns(DateOnly day)
    {
        var rows = NationalResults();
        var result = new List<(long, int)>();
        foreach (var team in rows.GroupBy(r => r.Team))
        {
            var last = team.OrderByDescending(r => r.Date).Take(NationForm).ToList();
            if (last.Count < NationForm) continue;
            var lost = last.Count(r => r.For < r.Against && Expected(RatingOf(r.Team), RatingOf(r.Other)) > 0.6);
            if (lost >= 2) result.Add((team.Key, lost));
        }
        return result;
    }

    /// <summary>
    /// Whether the association has seen enough of you. Same reading as the clubs': the matches
    /// you were expected to win and did not.
    /// </summary>
    internal bool NationSackCheck(DateOnly day)
    {
        var c = Require();
        if (c.NationClubId is not { } team) return false;
        var run = BadRuns(day).FirstOrDefault(r => r.Team == team);
        if (run.Team == 0) return false;
        // only the matches played since you took the job can be held against you
        var started = _conn.ExecuteScalar<string?>(
            "SELECT started FROM career_job WHERE kind = 'nation' AND ended IS NULL ORDER BY id DESC LIMIT 1");
        if (InternationalRecord(team, started ?? "").Played < NationForm) return false;
        var rng = Seeded.Rng(c.Seed, 37, day.DayNumber);
        if (rng.NextDouble() > (run.Lost - 1) * 0.2) return false;
        var name = ClubName(team);
        ReputationSackedByNation(c, day, name);
        LeaveJob(c, day, "sacked", "nation");
        Send(day, "board", $"{name} have sacked you",
             $"The association has decided on a change: {c.ManagerName} leaves {name} after {run.Lost} defeats in {NationForm} " +
             "to sides it was expected to beat.", importance: Importance.Alert,
             data: JobCard("sacked", team, "nation", why: $"{run.Lost} defeats in {NationForm} to sides it was expected to beat."));
        return true;
    }

    // ---- your country's matches ----

    /// <summary>An international of yours that the world has reached and you have not played.</summary>
    internal bool InternationalDue(Row c, DateOnly d) => c.NationClubId is { } team && _conn.ExecuteScalar<long>("""
        SELECT count(*) FROM career_international WHERE home_goals IS NULL AND date <= @day
          AND (home_club_id = @team OR away_club_id = @team)
        """, new { day = Iso(d), team }) > 0;

    /// <summary>The next international of yours still to be played, if there is one.</summary>
    internal (long Id, string Home, string Away, string Date)? NextInternational(Row c)
    {
        if (c.NationClubId is not { } team) return null;
        var row = _conn.Rows<(long Id, string Home, string Away, string Date)>("""
            SELECT m.id, h.name, a.name, m.date FROM career_international m
            JOIN club h ON h.id = m.home_club_id JOIN club a ON a.id = m.away_club_id
            WHERE m.home_goals IS NULL AND (m.home_club_id = @team OR m.away_club_id = @team)
            ORDER BY m.date, m.id
            """, new { team }).FirstOrDefault();
        return row.Id == 0 ? null : row;
    }

    /// <summary>Plays one international — yours — and keeps everything a played one leaves behind.</summary>
    public string SimulateInternational(long id) => PlayInternational(id, null);

    /// <summary>
    /// The score of an international of yours, played in FL26. The rest of the match — who played,
    /// what it cost them — is filled in by the sim around the score you give, as a club match of
    /// yours is.
    /// </summary>
    public string EnterInternationalResult(long id, int home, int away)
    {
        if (home is < 0 or > 30 || away is < 0 or > 30) throw new ArgumentException("a score is between 0 and 30");
        return PlayInternational(id, (home, away));
    }

    string PlayInternational(long id, (int Home, int Away)? score)
    {
        // a friendly on your fixture list is played as the fixture, so it is kept like any match of yours
        if (FriendlyFixture(id) is { } fixture)
        {
            var played = score is { } given ? EnterResult(fixture, given.Home, given.Away) : Simulate(fixture);
            var fx = played.Fixture;
            return $"{fx.Home} {fx.HomeGoals} - {fx.AwayGoals} {fx.Away}";
        }
        var c = Require();
        var m = _conn.Rows<(long Id, string Window, string Date, string Kind, long Home, long Away, long Neutral, long? Goals)>("""
            SELECT id, window, date, kind, home_club_id, away_club_id, neutral, home_goals FROM career_international WHERE id = @id
            """, new { id }).FirstOrDefault();
        if (m.Id == 0) throw new InvalidOperationException("no such international");
        if (m.Goals != null) throw new InvalidOperationException("that match has been played");
        if (c.NationClubId is not { } mine || (m.Home != mine && m.Away != mine))
            throw new InvalidOperationException("that is not your country's match");
        var day = DateOnly.ParseExact(m.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var squads = new[] { m.Home, m.Away }.ToDictionary(t => t, t => NationalSquad(t, m.Window, day));
        var rng = Seeded.Rng(c.Seed, 91, m.Id);
        var result = score is { } s
            ? MatchSim.Play(SideOf(m.Home, squads.GetValueOrDefault(m.Home) ?? []),
                SideOf(m.Away, squads.GetValueOrDefault(m.Away) ?? []), rng, s)
            : PlayWorld([new WorldGame(m.Home, m.Away, rng, Neutral: m.Neutral != 0)], squads, c.ClubId)[0];
        _conn.Execute("UPDATE career_international SET home_goals = @h, away_goals = @a WHERE id = @id",
            new { id = m.Id, h = result.HomeGoals, a = result.AwayGoals });
        RateResult(m.Home, m.Away, result.HomeGoals, result.AwayGoals, ImportanceOf(m.Kind));
        SaveInternationals([new PlayedInternational(m.Home, m.Away, result, m.Kind, null)], squads, day, c.Seed);
        Send(day, "match", $"{ClubName(m.Home)} {result.HomeGoals} - {result.AwayGoals} {ClubName(m.Away)}",
             $"Your country played {ClubName(m.Home == mine ? m.Away : m.Home)}.",
             data: new
             {
                 card = "results",
                 items = new[]
                 {
                     new { fixtureId = 0L, home = CardClubOf(m.Home), away = CardClubOf(m.Away), homeGoals = result.HomeGoals, awayGoals = result.AwayGoals,
                           competition = m.Kind == Friendly ? "Friendly" : "International", country = (string?)null, label = "Your country", text = "",
                           yours = true, haul = (object?)null },
                 },
             });
        return $"{ClubName(m.Home)} {result.HomeGoals} - {result.AwayGoals} {ClubName(m.Away)}";
    }

    /// <summary>What a match of this kind is worth to a country's rating (not <see cref="CareerGame.Importance"/>,
    /// which is what a message is worth to the calendar).</summary>
    static double ImportanceOf(string kind) => kind == Friendly ? MatchImportance.Friendly : MatchImportance.Qualifier;

    // ---- the squad ----

    /// <summary>
    /// Replaces your country's squad for the window it is in. Anyone not eligible, hurt or banned
    /// is left out; an empty list puts the pick back in the selectors' hands.
    /// </summary>
    public int PickNationalSquad(IReadOnlyList<long> players)
    {
        var c = Require();
        var team = c.NationClubId ?? throw new InvalidOperationException("you manage no country");
        var window = WindowOn(c.Date)?.Id ?? throw new InvalidOperationException("there is no international window open");
        if (_conn.ExecuteScalar<long>("""
                SELECT count(*) FROM career_international WHERE home_goals IS NOT NULL AND window = @window
                  AND (home_club_id = @team OR away_club_id = @team)
                """, new { team, window }) > 0)
            throw new InvalidOperationException("your country has already played in this window");
        var eligible = PlayersByNationality(team, c.Date).Where(p => p.Available).ToDictionary(p => p.Id);
        var taken = players.Where(eligible.ContainsKey).Distinct().Take(23).ToList();
        using var tx = _conn.BeginTransaction();
        _conn.Execute("DELETE FROM career_national_squad WHERE club_id = @team AND window = @window", new { team, window }, tx);
        if (taken.Count > 0)
            _conn.Execute("""
                INSERT INTO career_national_squad (club_id, window, player_id, position, picked_at)
                VALUES (@team, @window, @player, @position, @at)
                """, taken.Select(id => new { team, window, player = id, position = eligible[id].Position, at = Iso(c.Date) }), tx);
        tx.Commit();
        return taken.Count;
    }

    // ---- the screen ----

    /// <summary>Your country: where it stands, who is in the squad, and what it has to play.</summary>
    public CountryView? Country()
    {
        var c = Require();
        if (c.NationClubId is not { } team) return null;
        EnsureNationalTeamsOnce();
        SeedRatings();
        var window = WindowOn(c.Date);
        // the window the call-ups are for: the one open, or else the next one
        var next = window ?? Calendar().Windows.Where(w => string.CompareOrdinal(w.To, c.GameDate) >= 0)
            .OrderBy(w => w.From, StringComparer.Ordinal).FirstOrDefault();
        var ranking = FifaRanking();
        var mine = ranking.FirstOrDefault(r => r.Id == team);
        var spell = _conn.Rows<(string Started, string? Ended)>(
            "SELECT started, ended FROM career_job WHERE kind = 'nation' AND ended IS NULL ORDER BY id DESC LIMIT 1").FirstOrDefault();
        var record = spell.Started == null ? (0, 0, 0, 0) : InternationalRecord(team, spell.Started);
        var picked = window == null
            ? []
            : _conn.Rows<long>("SELECT player_id FROM career_national_squad WHERE club_id = @team AND window = @window",
                new { team, window = window.Id }).ToHashSet();
        // Everyone who could play for England is five and a half thousand players, which is a
        // list nobody can pick from. What a selector actually looks at is the best of them, so
        // that is what the screen gets — and whoever is already in the squad, however he is
        // playing, because a squad you cannot see all of is worse than a short list.
        var everyone = PlayersByNationality(team, c.Date);
        var (lastWindow, lastSquad) = LastSquadBefore(team, next?.Id);
        // the side your XI comes from today, so the screen can say who is in it and who each man would displace
        var side = NationalSquadOn(team, c.Date);
        var xi = NationLineup(side);
        var keep = picked.Concat(lastSquad).Concat(xi.Filled.Select(x => x.Player.Id)).ToHashSet();
        var pool = everyone
            .OrderByDescending(p => p.Level).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)
            .Where((p, i) => i < PoolShown || keep.Contains(p.Id))
            .ToList();
        var matches = Named(CountryMatches(team, 60));
        var inWindow = next == null ? [] : matches
            .Where(m => string.CompareOrdinal(m.Date, next.From) >= 0 && string.CompareOrdinal(m.Date, next.To) <= 0)
            .OrderBy(m => m.Date, StringComparer.Ordinal).ThenBy(m => m.Id).ToList();
        var nextView = next == null ? null : new CallUpWindowView(next.Id, next.From, next.To, window != null,
            inWindow.Any(m => m.HomeGoals != null), inWindow.FirstOrDefault()?.Date);
        return new CountryView(team, ClubName(team), mine?.Rank ?? 0, Math.Round(mine?.Points ?? 0, 1),
            window?.Id, spell.Started, new RecordView(record.Item1, record.Item2, record.Item3, record.Item4),
            CallUpRows(team, pool, xi, next),
            picked.ToList(),
            matches.Take(20).ToList(),
            nextView, SquadShape.Select(s => new LabelValue(s.Line, s.Want)).ToList(), lastSquad, lastWindow,
            MyClub(c), inWindow, everyone.Count, Pick(team, c.Date).Select(p => p.Id).ToList());
    }

    /// <summary>
    /// A country's competitive matches as the screen says them: the competition and its stage by
    /// name ("FIFA World Cup qualification", "Group stage") rather than the ids they are kept by.
    /// A friendly keeps its kind, which is how the screen tells what it can play itself.
    /// </summary>
    List<InternationalView> Named(List<InternationalView> matches)
    {
        var national = NationalCompetitions().GroupBy(x => x.Competition.Id).ToDictionary(g => g.Key, g => g.First().Competition);
        return matches.Select(m => national.TryGetValue(m.Window, out var comp)
            ? m with { Kind = comp.Name, Window = comp.Stages.FirstOrDefault(s => s.Id == m.Kind)?.Name ?? m.Kind }
            : m).ToList();
    }

    (int Played, int Won, int Drawn, int Lost) InternationalRecord(long team, string from)
    {
        var played = CountryMatches(team, 500)
            .Where(m => m.HomeGoals != null && string.CompareOrdinal(m.Date, from) > 0).ToList();
        var mine = played.Select(m => m.HomeId == team ? (For: m.HomeGoals!.Value, Against: m.AwayGoals!.Value)
                                                       : (For: m.AwayGoals!.Value, Against: m.HomeGoals!.Value)).ToList();
        return (mine.Count, mine.Count(x => x.For > x.Against), mine.Count(x => x.For == x.Against), mine.Count(x => x.For < x.Against));
    }
}
