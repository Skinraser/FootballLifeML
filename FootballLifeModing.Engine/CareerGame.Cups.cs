using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// The world's knockout cups. Which clubs enter, and at which round, is settled when the season
// starts, from the entries in the country's structure file. A round is drawn and played when its
// date comes round, so a cup fills in as the career goes on, the way one really does. Ties are
// decided by the same score model the other leagues use (CareerGame.WorldSeason).

public sealed partial class CareerGame
{
    /// <summary>A cup of a country's structure file, with the country it belongs to.</summary>
    internal sealed record WorldCup(CountryStructure Country, CupStructure Cup);

    List<WorldCup>? _worldCups;

    /// <summary>Every knockout cup whose country has leagues the database knows.</summary>
    internal List<WorldCup> WorldCups()
    {
        if (_worldCups != null) return _worldCups;
        // and the countries with no league of their own whose cups name their clubs (Liechtenstein)
        var countries = WorldLeagues().Select(l => l.Country).Concat(LeaguelessCountries()).DistinctBy(c => c.Country).ToList();
        var cups = countries
            .SelectMany(c => c.Cups.Where(cup => cup.Kind == CupKinds.Knockout && cup.Rounds.Count > 0).Select(cup => new WorldCup(c, cup)))
            .ToList();
        // a league's play-off is a small knockout of its own, kept with the cups so a tie of yours
        // is settled the same way (CareerGame.Playoffs)
        cups.AddRange(Playoffs().Select(po => new WorldCup(po.League.Country, po.Cup)));
        // and so is the knockout that decides a champion (CareerGame.Champions)
        cups.AddRange(TitlePlayoffs().Select(t => new WorldCup(t.League.Country, t.Cup)));
        return _worldCups = cups;
    }

    /// <summary>
    /// The clubs of each structure league that may play in a cup, strongest first.
    /// </summary>
    /// <remarks>
    /// A reserve side is left out. Most associations bar them from the national cup — a club
    /// cannot be drawn against itself, and a B team winning a place in Europe is nobody's rule —
    /// and the few that let them in are not worth the corner cases. They are kept out here, where
    /// the entry lists are settled, rather than struck off a file one by one.
    /// </remarks>
    Dictionary<string, List<long>> ClubsByStructureLeague(CountryStructure country)
    {
        var leagues = WorldLeagues().Where(l => l.CountryCode == country.Country).ToList();
        if (leagues.Count == 0) return [];
        var ids = leagues.Select(l => l.CompetitionId).ToList();
        var clubs = _conn.Rows<(long Club, long Competition, double? Strength)>("""
            SELECT c.id, c.competition_id, s.strength FROM club c LEFT JOIN career_strength s ON s.club_id = c.id
            WHERE c.competition_id IN @ids AND c.parent_club_id IS NULL
              AND EXISTS (SELECT 1 FROM player p WHERE p.club_id = c.id)
            """, new { ids })
            // a club another country's cup names is that country's, and plays its cup instead (Vaduz)
            .Where(c => !GuestOfAnother(c.Club, country.Country))
            .ToList();
        var byCompetition = leagues.ToDictionary(l => l.CompetitionId, l => l.League.Id);
        return clubs
            .GroupBy(c => byCompetition[c.Competition])
            .ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.Strength ?? DefaultStrength).Select(c => c.Club).ToList());
    }

    // ---- who enters, and where ----

    /// <summary>
    /// Settles every cup's entry list for the season: each entry takes clubs from its league (or
    /// group of leagues), and a club takes the first entry that selects it, as the files intend.
    /// </summary>
    /// <param name="only">
    /// The cups to begin, when it is not all of them: a calendar-year country's cups whose next
    /// season opens before the career's year turns are begun when that country settles
    /// (<see cref="BeginCupsAhead"/>).
    /// </param>
    void BeginCupSeason(int season, SqliteTransaction tx, IReadOnlyCollection<CupStructure>? only = null)
    {
        var cups = only == null ? WorldCups() : WorldCups().Where(w => only.Contains(w.Cup)).ToList();
        if (cups.Count == 0) return;
        // a cup already under way in this season is left as it is: its country's season began
        // before the career's did — Argentina's cup opens in February — and its entries were
        // settled then, its early rounds played, and an Apertura's knockout won
        var going = only != null ? [] : _conn.Rows<string>("""
            SELECT cup FROM career_cup_entry WHERE season = @season
            UNION SELECT cup FROM career_cup_tie WHERE season = @season AND date < @turn
            """, new { season, turn = Iso(SeasonCalendar.Start(season)) }).ToHashSet(StringComparer.Ordinal);
        cups = cups.Where(w => !going.Contains(w.Cup.Id)).ToList();
        var ids = cups.Select(w => w.Cup.Id).ToList();
        if (only == null)
        {
            _conn.Execute("DELETE FROM career_cup_entry WHERE season = @season AND cup NOT IN @going", new { season, going }, tx);
            _conn.Execute("DELETE FROM career_cup_tie WHERE season = @season AND cup NOT IN @going", new { season, going }, tx);
        }
        else
        {
            _conn.Execute("DELETE FROM career_cup_entry WHERE season = @season AND cup IN @ids", new { season, ids }, tx);
            _conn.Execute("DELETE FROM career_cup_tie WHERE season = @season AND cup IN @ids", new { season, ids }, tx);
        }
        var rows = new List<object>();
        foreach (var country in cups.Select(c => c.Country).DistinctBy(c => c.Country))
        {
            var pools = ClubsByStructureLeague(country);
            foreach (var cup in cups.Where(c => c.Country.Country == country.Country).Select(c => c.Cup))
            {
                var left = pools.ToDictionary(p => p.Key, p => p.Value.ToList());
                var taken = new HashSet<long>();
                foreach (var entry in cup.Entries)
                {
                    if (entry.Clubs.Count > 0)
                    {
                        foreach (var club in NamedClubs(country, entry.Clubs))
                            if (taken.Add(club)) rows.Add(new { season, cup = cup.Id, round = entry.Round, club });
                        continue;
                    }
                    var members = country.Groups.FirstOrDefault(g => g.Id == entry.League)?.Leagues ?? [entry.League];
                    var available = members.SelectMany(m => left.GetValueOrDefault(m) ?? []).ToList();
                    if (available.Count == 0) continue;
                    var want = entry.Selection == CupSelections.All ? available.Count : Math.Min(available.Count, entry.Count ?? 0);
                    // the pools are strongest first, so "highest" takes the front and "lowest" the back
                    var picked = (entry.Selection == CupSelections.Lowest ? Enumerable.Reverse(available) : available).Take(want).ToList();
                    foreach (var club in picked)
                    {
                        if (!taken.Add(club)) continue;
                        rows.Add(new { season, cup = cup.Id, round = entry.Round, club });
                    }
                    foreach (var m in members) left[m] = (left.GetValueOrDefault(m) ?? []).Except(picked).ToList();
                }
            }
        }
        _conn.Execute("INSERT OR IGNORE INTO career_cup_entry (season, cup, round, club_id) VALUES (@season, @cup, @round, @club)", rows, tx);
    }

    // ---- drawing and playing a round ----

    /// <summary>
    /// Every cup round whose first match day is today: drawn from the clubs entering it and the
    /// clubs still in, then played. A second leg is played when its own day comes.
    /// </summary>
    internal int PlayCupDay(DateOnly day)
    {
        var cups = WorldCups();
        if (cups.Count == 0) return 0;
        var c = Require();
        var laid = CountrySeasons(c.SeasonYear);
        var played = 0;
        foreach (var (country, cup) in cups.Select(w => (w.Country, w.Cup)))
        // a cup keeps its own country's year, as that country's league does — and its seasons:
        // Argentina's 2027 cup opens in February, while the career is still in its 2026
        foreach (var season in CupSeasons(country, c, laid))
        {
            var shift = ShiftFor(country, season);
            for (var k = 0; k < cup.Rounds.Count; k++)
            {
                var round = cup.Rounds[k];
                var second = RoundDay(country, round.SecondDate, shift, season);
                // a round is drawn as soon as the one before it is decided (CareerGame.Draws,
                // DrawAhead); one that comes round undrawn — an older save, or a round whose
                // field only settled today — is drawn on its day, and played with the rest
                if (RoundDay(country, round.Date, shift, season) == day && !Drawn(season, cup.Id, round.Id))
                    DrawRound(cup, k, day, season, second);
                if (round.Legs == 2 && second == day) played += PlaySecondLegs(cup, round, season);
            }
        }
        return played;
    }

    /// <summary>The seasons each country has leagues laid out for, around the career's own.</summary>
    ILookup<int, int> CountrySeasons(int year)
    {
        var country = WorldLeagues().GroupBy(l => l.CompetitionId).ToDictionary(g => g.Key, g => g.First().CountryCode);
        return _conn.Rows<(long Competition, long Season)>("""
                SELECT competition_id, season FROM career_competition_season WHERE season BETWEEN @from AND @to
                """, new { from = year - 1, to = year + 1 })
            .Where(r => country.ContainsKey(r.Competition))
            .Select(r => (Country: country[r.Competition], Season: (int)r.Season))
            .Distinct()
            .ToLookup(r => r.Country, r => r.Season);
    }

    /// <summary>
    /// The seasons a country's cups are played in today: every season its leagues are laid out
    /// for. Your own country's go by the career's year, as your league does.
    /// </summary>
    List<int> CupSeasons(CountryStructure country, Row c, ILookup<int, int> laid)
    {
        if (country.Country == YourCareerYearCountry(c) || !laid.Contains(country.Country)) return [c.SeasonYear];
        return laid[country.Country].Order().ToList();
    }

    /// <summary>The country of the league you are in, if a structure file describes it.</summary>
    int? YourCountry(Row c) => WorldLeagues().FirstOrDefault(l => l.CompetitionId == c.CompetitionId)?.CountryCode;

    /// <summary>
    /// A country that has just settled, and whose cups open their next season before the career's
    /// year turns: Argentina's ends in December and its cup's first round is in February. Their
    /// entries are settled now, from the clubs as they stand after the moves, which is when the
    /// country itself would settle them. A cup that opens after the turn is begun with the rest.
    /// </summary>
    internal void BeginCupsAhead(int country, int season)
    {
        var c = Current;
        if (c == null || country == YourCareerYearCountry(c)) return;
        var structure = WorldLeagues().FirstOrDefault(l => l.CountryCode == country)?.Country;
        if (structure == null) return;
        var shift = ShiftFor(structure, season);
        var turn = SeasonCalendar.Start(season);
        var early = structure.Cups
            .Where(cup => cup.Kind == CupKinds.Knockout && cup.Rounds.Count > 0
                          && RoundDate(cup.Rounds[0].Date, shift) is { } first && first < turn)
            .ToList();
        if (early.Count == 0) return;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_cup_entry WHERE season = @season AND cup IN @ids",
                new { season, ids = early.Select(x => x.Id) }) > 0) return;
        using var tx = _conn.BeginTransaction();
        BeginCupSeason(season, tx, early);
        tx.Commit();
    }

    /// <summary>
    /// The first day a cup of the world plays in this season before the career's year turns,
    /// if one does: a calendar-year country's cup can open before any of its leagues' matches.
    /// </summary>
    internal DateOnly? EarliestCupDay(int season)
    {
        var turn = SeasonCalendar.Start(season);
        // only a first round still to be drawn: at a later turn of the year a calendar-year cup
        // has played its February round already, and nothing needs playing again
        return WorldCups()
            .Where(w => w.Cup.Rounds.Count > 0 && !Drawn(season, w.Cup.Id, w.Cup.Rounds[0].Id))
            .Select(w => RoundDay(w.Country, w.Cup.Rounds.FirstOrDefault()?.Date, ShiftFor(w.Country, season), season))
            .Where(d => d is { } x && x < turn)
            .Min();
    }

    static DateOnly? RoundDate(string? iso, int shift) => ParseDate(iso) is { } d ? WorldCalendar.AddYears(d, shift) : null;

    /// <summary>
    /// The day a cup round is really played: a midweek day near the one the file names, far
    /// enough from the country's league days that nobody plays twice in three days. Football is
    /// played at the weekend and the cups midweek, and UEFA's own rule is two clear rest days —
    /// a club playing Saturday is not out again before Tuesday. The files' match dates are
    /// approximate anyway; a season's own start and end are what has to be right
    /// (docs/league-structures.md).
    /// </summary>
    DateOnly? RoundDay(CountryStructure country, string? iso, int shift, int? season = null)
    {
        if (RoundDate(iso, shift) is not { } day) return null;
        return Midweek(day, LeagueDays(country, season), MidweekDays, ClosedDays());
    }

    /// <summary>Tuesday and Wednesday are the cups', leaving Thursday to Europe.</summary>
    static readonly DayOfWeek[] MidweekDays = [DayOfWeek.Tuesday, DayOfWeek.Wednesday];

    /// <summary>
    /// The midweek day nearest <paramref name="day"/> with two clear days either side of every
    /// league day; if the country's calendar is too full for that, the nearest midweek day with
    /// one clear day, and failing even that the nearest midweek day at all.
    /// </summary>
    internal static DateOnly Midweek(DateOnly day, IReadOnlySet<string> leagueDays, DayOfWeek[] wanted,
        IReadOnlySet<string>? closed = null)
    {
        var all = Enumerable.Range(-13, 29).Select(day.AddDays).Where(d => wanted.Contains(d.DayOfWeek))
            .OrderBy(d => Math.Abs(d.DayNumber - day.DayNumber)).ThenBy(d => d.DayNumber).ToList();
        if (all.Count == 0) return day;
        // the days the players are away with their countries are nobody's to play on, so a round
        // that falls in an international window looks further afield than it otherwise would
        var near = all.Where(d => Math.Abs(d.DayNumber - day.DayNumber) <= 7 && Open(d)).ToList();
        if (near.Count == 0) near = all.Where(Open).ToList();
        if (near.Count == 0) near = all;
        foreach (var rest in new[] { 2, 1, 0 })
            if (near.Where(d => Clear(d, rest)).Cast<DateOnly?>().FirstOrDefault() is { } found) return found;
        return near[0];

        bool Open(DateOnly d) => closed == null || !closed.Contains(Iso(d));

        // no league match on the day itself, nor within the rest days either side of it
        bool Clear(DateOnly d, int rest) =>
            Enumerable.Range(-rest, rest * 2 + 1).All(i => !leagueDays.Contains(Iso(d.AddDays(i))));
    }

    readonly Dictionary<(int Country, long Season), HashSet<string>> _leagueDays = [];

    /// <summary>The days this country's leagues are playing in a season, the career's own unless another is named.</summary>
    HashSet<string> LeagueDays(CountryStructure country, int? of = null)
    {
        var season = of ?? Current?.Season ?? 0;
        if (_leagueDays.TryGetValue((country.Country, season), out var days)) return days;
        var ids = WorldLeagues().Where(l => l.CountryCode == country.Country).Select(l => l.CompetitionId).ToList();
        // a country with no league keeps clear of the days of the leagues its clubs play in
        if (ids.Count == 0)
        {
            var clubs = NamedClubs(country);
            if (clubs.Count > 0)
                ids = _conn.Rows<long>("SELECT DISTINCT competition_id FROM club WHERE id IN @clubs AND competition_id IS NOT NULL",
                    new { clubs });
        }
        days = ids.Count == 0
            ? []
            : _conn.Rows<string>("SELECT DISTINCT date FROM fixture WHERE season = @season AND competition_id IN @ids",
                new { season, ids }).ToHashSet(StringComparer.Ordinal);
        return _leagueDays[(country.Country, season)] = days;
    }

    bool Drawn(int season, string cup, string round) =>
        _conn.ExecuteScalar<long>("SELECT count(*) FROM career_cup_tie WHERE season = @season AND cup = @cup AND round = @round",
            new { season, cup, round }) > 0;

    /// <summary>The clubs each round brings in, so the bracket knows how many to send on.</summary>
    Dictionary<string, int> EntrantCounts(int season, string cup) =>
        _conn.Rows<(string Round, long Count)>(
                "SELECT round, count(*) FROM career_cup_entry WHERE season = @season AND cup = @cup GROUP BY round", new { season, cup })
            .ToDictionary(r => r.Round, r => (int)r.Count);

    /// <summary>
    /// A round of a cup drawn: who meets whom, on the round's own day. Nothing is played here —
    /// the ties are played when their day comes (CareerGame.Draws, PlayTiesDueOn) — so the draw
    /// can be made as soon as the round before it is decided rather than on the morning of the match.
    /// </summary>
    /// <param name="day">The round's day: the day its ties are played, not the day of the draw.</param>
    int DrawRound(CupStructure cup, int index, DateOnly day, int season, DateOnly? secondDay)
    {
        var round = cup.Rounds[index];
        // a tie of yours that was played but never decided would keep both clubs in the draw
        HealCupTies(season, cup.Id);
        // everybody who has entered by now and has not lost a tie. Taken this way rather than from
        // the round before, because a round where nobody can be paired up is simply not played: the
        // database stops part-way down some pyramids, so the early rounds of a big cup are thin.
        var entered = cup.Rounds.Take(index + 1).Select(r => r.Id).ToList();
        var pool = _conn.Rows<long>("""
            SELECT club_id FROM career_cup_entry WHERE season = @season AND cup = @cup AND round IN @entered
            EXCEPT
            SELECT club FROM (
                SELECT home_club_id AS club, winner_club_id AS winner FROM career_cup_tie WHERE season = @season AND cup = @cup
                UNION ALL
                SELECT away_club_id, winner_club_id FROM career_cup_tie WHERE season = @season AND cup = @cup AND away_club_id IS NOT NULL
            ) WHERE winner IS NOT NULL AND winner <> club
            """, new { season, cup = cup.Id, entered });
        if (pool.Count == 0) return 0;

        var strengths = Strengths(pool);
        if (pool.Count == 1)
        {
            // nobody left to play: the one club left has won the cup
            Record(season, cup.Id, round, index, 0, day, pool[0], null, null, null, pool[0], "bye");
            return 0;
        }

        // how many this round must send on, so the last rounds are a full bracket (CupRules.Preview)
        var counts = EntrantCounts(season, cup.Id);
        var wanted = new int[cup.Rounds.Count];
        wanted[^1] = 1;
        for (var k = cup.Rounds.Count - 2; k >= 0; k--)
            wanted[k] = Math.Max(0, 2 * wanted[k + 1] - counts.GetValueOrDefault(cup.Rounds[k + 1].Id));
        var matches = Math.Clamp(pool.Count - wanted[index], 0, pool.Count / 2);
        // a round nobody can be paired up for isn't played at all; the clubs simply stay in
        if (matches == 0 && index < cup.Rounds.Count - 1) return 0;
        // the last round is the final, whatever the file's bracket wanted
        if (index == cup.Rounds.Count - 1) matches = pool.Count / 2;
        var byes = pool.Count - 2 * matches;

        // the strongest clubs get the byes, the rest are drawn against each other
        var rng = Seeded.Rng(Require().Seed, 41, HashOf(cup.Id) * 100 + index);
        var ordered = pool.OrderByDescending(p => strengths.GetValueOrDefault(p, DefaultStrength)).ToList();
        var resting = ordered.Take(byes).ToList();
        // once the cup is a full bracket — nobody resting, and everyone left a winner of the round
        // before — the board the last round drew is kept: the winner of its first tie meets the
        // winner of its second. Drawn afresh, a club on the left of the quarters turns up on the
        // right of the semis, and the board stops meaning anything. The thin early rounds, where
        // clubs enter late and others sit out, are drawn as they were.
        var playing = (byes == 0 ? BracketOrder(season, cup.Id, pool) : null)
                      ?? ordered.Skip(byes).OrderBy(_ => rng.Next()).ToList();

        var slot = 0;
        for (var i = 0; i + 1 < playing.Count; i += 2)
        {
            var home = playing[i];
            var away = playing[i + 1];
            // your own tie is a match you play, like any other: it goes into the fixture list
            // with no score, and the tie waits for you (CareerGame.Matches, Finish)
            var tie = Record(season, cup.Id, round, index, slot++, day, home, away, null, null, null, null,
                round.Legs == 2 ? secondDay : null);
            if (home == MyClub(Require()) || away == MyClub(Require()))
            {
                Schedule(tie, season, cup, round, index, day, home, away, 1);
                if (round.Legs == 2 && secondDay is { } back) Schedule(tie, season, cup, round, index, back, away, home, 2);
                TellTheDraw(cup, round, day, home, away);
            }
        }
        foreach (var club in resting) Record(season, cup.Id, round, index, slot++, day, club, null, null, null, club, "bye");
        return matches;
    }

    int PlaySecondLegs(CupStructure cup, CupRound round, int season)
    {
        var ties = _conn.Rows<(long Id, long Home, long? Away, long? Hg, long? Ag)>("""
            SELECT id, home_club_id, away_club_id, home_goals, away_goals FROM career_cup_tie
            WHERE season = @season AND cup = @cup AND round = @round AND winner_club_id IS NULL AND away_club_id IS NOT NULL
              AND id NOT IN (SELECT cup_tie_id FROM fixture WHERE cup_tie_id IS NOT NULL)
            """, new { season, cup = cup.Id, round = round.Id });
        if (ties.Count == 0) return 0;
        var squads = SquadsOf(ties.SelectMany(t => new[] { t.Home, t.Away!.Value }), Require().Date);
        // the second leg is at the club that was away in the first, so the first leg is counted its way round
        var played = ties.Select(t => (Tie: t, Match: PlayTieMatch(t.Away!.Value, t.Home, squads, Seeded.Rng(Require().Seed, 42, t.Id),
            round.IfLevel, settles: true, carry: (int)t.Ag.GetValueOrDefault() - (int)t.Hg.GetValueOrDefault()))).ToList();
        using var tx = _conn.BeginTransaction();
        foreach (var (t, m) in played)
            _conn.Execute("""
                UPDATE career_cup_tie SET second_home_goals = @h, second_away_goals = @a,
                                          extra_home_goals = @eh, extra_away_goals = @ea, pens_home = @ph, pens_away = @pa,
                                          winner_club_id = @winner, decided_by = @decided
                WHERE id = @id
                """, new
            {
                // the tie's columns are the tie's way round: its home side is this match's away side
                id = t.Id, h = m.Home, a = m.Away, eh = m.ExtraAway, ea = m.ExtraHome, ph = m.PensAway, pa = m.PensHome,
                winner = m.HomeWent == true ? t.Away!.Value : t.Home, decided = m.Decided,
            }, tx);
        tx.Commit();
        return ties.Count;
    }

    /// <summary>A tie of yours as a fixture of your season, for you to play.</summary>
    void Schedule(long tie, int season, CupStructure cup, CupRound round, int index, DateOnly day, long home, long away, int leg) =>
        _conn.Execute("""
            INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id, cup, cup_round, cup_tie_id, leg)
            VALUES (@season, NULL, @round, @date, @home, @away, @cup, @cupRound, @tie, @leg)
            """, new { season, round = index + 1, date = Iso(day), home, away, cup = cup.Id, cupRound = round.Id, tie, leg });

    /// <summary>
    /// The clubs in the order the board left them: the winners of the last round that was played,
    /// by slot. Null unless this round is exactly those winners, which is what makes it a bracket.
    /// </summary>
    List<long>? BracketOrder(int season, string cup, List<long> pool)
    {
        var last = _conn.ExecuteScalar<long?>("""
            SELECT max(round_no) FROM career_cup_tie WHERE season = @season AND cup = @cup
            """, new { season, cup });
        if (last is not { } round) return null;
        var winners = _conn.Rows<long?>("""
            SELECT winner_club_id FROM career_cup_tie
            WHERE season = @season AND cup = @cup AND round_no = @round ORDER BY slot
            """, new { season, cup, round })
            .Where(w => w != null).Select(w => w!.Value).ToList();
        return winners.Count == pool.Count && pool.All(winners.Contains) ? winners : null;
    }

    long Record(int season, string cup, CupRound round, int index, int slot, DateOnly day, long home, long? away,
                int? homeGoals, int? awayGoals, long? winner, string? decided, DateOnly? secondDate = null,
                (int Home, int Away) extra = default, (int Home, int Away) pens = default) =>
        _conn.ExecuteScalar<long>("""
            INSERT INTO career_cup_tie (season, cup, round, round_no, slot, date, second_date, home_club_id, away_club_id,
                                        home_goals, away_goals, extra_home_goals, extra_away_goals, pens_home, pens_away,
                                        winner_club_id, decided_by)
            VALUES (@season, @cup, @round, @index, @slot, @date, @secondDate, @home, @away, @homeGoals, @awayGoals,
                    @extraHome, @extraAway, @pensHome, @pensAway, @winner, @decided);
            SELECT last_insert_rowid();
            """, new
        {
            season, cup, round = round.Id, index, slot, date = Iso(day),
            secondDate = secondDate == null ? null : Iso(secondDate.Value),
            home, away, homeGoals, awayGoals, winner, decided,
            extraHome = extra.Home, extraAway = extra.Away, pensHome = pens.Home, pensAway = pens.Away,
        });

    /// <summary>
    /// A cup tie of yours once you have played a leg of it: the score goes into the tie, and when
    /// nothing is left to play the tie is decided — on the aggregate, or the way the round's file
    /// says a level tie is settled.
    /// </summary>
    void SettleCupTie(long fixtureId)
    {
        var f = _conn.Rows<(long? Tie, string? Cup, string? Round, long? Leg, long Home, long Away, long? Hg, long? Ag)>("""
            SELECT cup_tie_id, cup, cup_round, leg, home_club_id, away_club_id, home_goals, away_goals FROM fixture WHERE id = @fixtureId
            """, new { fixtureId }).FirstOrDefault();
        if (f.Tie is not { } tie || f.Cup == null || f.Hg is not { } hg || f.Ag is not { } ag) return;
        _conn.Execute(f.Leg == 2
            ? "UPDATE career_cup_tie SET second_home_goals = @hg, second_away_goals = @ag WHERE id = @tie"
            : "UPDATE career_cup_tie SET home_goals = @hg, away_goals = @ag WHERE id = @tie", new { tie, hg, ag });

        // AllCups, not WorldCups: a super cup of yours is a tie of yours and settles the same way
        var round = AllCups().FirstOrDefault(w => w.Cup.Id == f.Cup)?.Cup.Rounds.FirstOrDefault(r => r.Id == f.Round);
        if (round == null) return;
        // a two-legged tie is open until its second leg has been played
        var left = _conn.ExecuteScalar<long>(
            "SELECT count(*) FROM fixture WHERE cup_tie_id = @tie AND home_goals IS NULL", new { tie });
        if (left > 0) return;

        var t = _conn.Rows<(long Home, long Away, long? Hg, long? Ag, long? Sh, long? Sa)>("""
            SELECT home_club_id, away_club_id, home_goals, away_goals, second_home_goals, second_away_goals
            FROM career_cup_tie WHERE id = @tie
            """, new { tie }).First();
        var homeTotal = (int)t.Hg.GetValueOrDefault() + (int)t.Sa.GetValueOrDefault();
        var awayTotal = (int)t.Ag.GetValueOrDefault() + (int)t.Sh.GetValueOrDefault();
        long winner;
        string? decided = null;
        var pens = (Home: 0, Away: 0);
        var extra = (Home: 0, Away: 0);
        if (homeTotal == awayTotal)
        {
            // the match you played decided it on the pitch: extra time is already in its score,
            // so what is left is its shoot-out
            var shootout = _conn.Rows<(long? Home, long? Away, long? Leg)>(
                "SELECT pens_home, pens_away, leg FROM fixture WHERE cup_tie_id = @tie ORDER BY leg DESC LIMIT 1", new { tie })
                .FirstOrDefault();
            if (shootout.Home is { } ph && shootout.Away is { } pa && ph != pa)
            {
                // the second leg is played the other way round, so its shoot-out is too
                var tieHomeWon = shootout.Leg == 2 ? pa > ph : ph > pa;
                winner = tieHomeWon ? t.Home : t.Away;
                decided = "penalties";
                pens = shootout.Leg == 2 ? (Home: (int)pa, Away: (int)ph) : (Home: (int)ph, Away: (int)pa);
            }
            else
            {
                // nothing settled it on the pitch (a round that is replayed, or a score entered by hand)
                var played = PlayOut(t.Home, t.Away, Seeded.Rng(Require().Seed, 43, tie), round.IfLevel);
                (winner, decided) = (played.Winner, played.Decided);
                pens = (played.PensHome, played.PensAway);
                // what that extra time scored is part of the tie's score: without it the tie reads
                // "0-0, decided by extra time", which says neither who scored nor how it finished.
                // PlayOut is given the tie's own home and away, so its goals are already that way round.
                extra = (played.ExtraHome, played.ExtraAway);
            }
        }
        else winner = homeTotal > awayTotal ? t.Home : t.Away;
        _conn.Execute("""
            UPDATE career_cup_tie SET winner_club_id = @winner, decided_by = @decided, pens_home = @ph, pens_away = @pa,
                                      extra_home_goals = @eh, extra_away_goals = @ea
            WHERE id = @tie
            """, new { tie, winner, decided, ph = pens.Home, pa = pens.Away, eh = extra.Home, ea = extra.Away });
    }

    /// <summary>
    /// Ties of yours whose matches have all been played and that still have no winner are decided now, from the
    /// matches they were played in, so a round is never drawn with the loser of one still in the pool.
    /// </summary>
    void HealCupTies(int season, string cup)
    {
        var played = _conn.Rows<long>("""
            SELECT f.id FROM fixture f JOIN career_cup_tie t ON t.id = f.cup_tie_id
            WHERE t.season = @season AND t.cup = @cup AND t.winner_club_id IS NULL AND f.home_goals IS NOT NULL
            ORDER BY f.cup_tie_id, f.leg
            """, new { season, cup });
        foreach (var id in played) SettleCupTie(id);
    }

    static long HashOf(string s) => s.Aggregate(17L, (h, ch) => h * 31 + ch) & 0x7fffffff;

    // ---- reading a cup ----

    /// <summary>
    /// The day each round of each cup is really played — "cup/round" to an ISO date — so the
    /// screens that read the structure files straight off show the same day the career does.
    /// </summary>
    public Dictionary<string, string> CupRoundDays()
    {
        var c = Current;
        if (c == null) return [];
        var days = new Dictionary<string, string>(StringComparer.Ordinal);
        // each cup in its country's season, which need not be the career's (CountrySeasonNow)
        var now = new Dictionary<int, int>();
        foreach (var (country, cup) in WorldCups().Select(w => (w.Country, w.Cup)))
            foreach (var round in cup.Rounds)
            {
                if (!now.TryGetValue(country.Country, out var season)) now[country.Country] = season = CountrySeasonNow(country.Country);
                var shift = ShiftFor(country, season);
                if (RoundDay(country, round.Date, shift, season) is { } day) days[$"{cup.Id}/{round.Id}"] = Iso(day);
                if (RoundDay(country, round.SecondDate, shift, season) is { } second) days[$"{cup.Id}/{round.Id}/2"] = Iso(second);
            }
        return days;
    }

    /// <summary>A cup's season: every round, its ties, and who went through.</summary>
    /// <param name="of">The season to read, or the one being played when none is given.</param>
    public CupView? Cup(string cupId, int? of = null)
    {
        EnsureWorldSeason();
        // a super cup is a cup of one match, kept the same way: reading it by id finds it too,
        // so the screens draw it like any other knockout rather than showing nothing
        var w = AllCups().FirstOrDefault(w => w.Cup.Id == cupId);
        if (w == null) return null;
        var c = Current;
        if (c == null) return null;
        // a cup is in its country's season, which need not be the career's: Argentina's 2027 cup
        // is under way in February 2027, and that is the edition the screen opens on
        var now = CountrySeasonNow(w.Country.Country);
        var season = of ?? now;
        var shift = ShiftFor(w.Country, season);
        var ties = _conn.Rows<CupTieRow>("""
            SELECT t.id AS Id, t.round AS Round, t.round_no AS RoundNo, t.slot AS Slot, t.date AS Date, t.second_date AS SecondDate,
                   t.home_club_id AS HomeId, h.name AS Home, t.away_club_id AS AwayId, a.name AS Away,
                   t.home_goals AS HomeGoals, t.away_goals AS AwayGoals, t.second_home_goals AS SecondHomeGoals,
                   t.second_away_goals AS SecondAwayGoals, t.extra_home_goals AS ExtraHomeGoals, t.extra_away_goals AS ExtraAwayGoals,
                   t.pens_home AS PensHome, t.pens_away AS PensAway, t.winner_club_id AS WinnerId, t.decided_by AS DecidedBy
            FROM career_cup_tie t JOIN club h ON h.id = t.home_club_id LEFT JOIN club a ON a.id = t.away_club_id
            WHERE t.season = @season AND t.cup = @cup ORDER BY t.round_no, t.slot
            """, new { season, cup = cupId });
        var entering = EntrantCounts(season, cupId);
        var rounds = w.Cup.Rounds.Select((r, i) =>
        {
            var mine = ties.Where(t => t.RoundNo == i).ToList();
            var (drawDay, drawAfter) = mine.Count == 0 && season >= now ? ExpectedCupDraw(w, i, season, shift, entering, c.Date) : (null, null);
            return new CupRoundView(r.Id, r.Name, Iso(RoundDay(w.Country, r.Date, shift, season) ?? SeasonCalendar.Start(season)),
                r.Legs == 2 && RoundDay(w.Country, r.SecondDate, shift, season) is { } sd ? Iso(sd) : null,
                r.Legs, entering.GetValueOrDefault(r.Id), mine.Count(t => t.AwayId != null),
                mine.Select(t => t.View()).ToList(),
                i > 0 && entering.GetValueOrDefault(r.Id) == 0 && mine.All(t => t.AwayId != null),
                drawDay is { } dd ? Iso(dd) : null, drawAfter);
        }).ToList();
        var won = ties.Where(t => t.RoundNo == w.Cup.Rounds.Count - 1 && t.WinnerId != null)
            .Select(t => t.WinnerId == t.HomeId ? t.Home : t.Away).FirstOrDefault();
        // a cup's seasons are its country's, named the way that country names them
        var seasons = CountrySeasons(w.Country.Country, now)
            .Union(_conn.Rows<long>("SELECT DISTINCT season FROM career_cup_tie WHERE cup = @cup", new { cup = cupId }).Select(x => (int)x))
            .OrderDescending()
            .Select(y => new SeasonName(y, WorldCalendar.SeasonLabel(w.Country, y))).ToList();
        return new CupView(cupId, w.Cup.Name, w.Country.Name, rounds, won, season, seasons);
    }

    /// <summary>
    /// When a cup round not drawn yet is expected to be drawn, and the round it waits for: a
    /// country's cup draws its first round the day its entries are settled — the season's turn —
    /// and every later round the day the one before it is over (<see cref="DrawAhead"/>). Never
    /// before today. Nothing for a round whose day has gone by, for the first round of a play-off
    /// (its clubs are the league's, known when the league ends), or for a calendar-year cup whose
    /// entries wait for its country to settle.
    /// </summary>
    (DateOnly? Day, string? After) ExpectedCupDraw(WorldCup w, int index, int season, int shift,
                                                   IReadOnlyDictionary<string, int> entering, DateOnly today)
    {
        var round = w.Cup.Rounds[index];
        if (RoundDay(w.Country, round.Date, shift, season) is not { } own || own < today) return (null, null);
        if (index == 0)
        {
            if (!w.Country.Cups.Contains(w.Cup)) return (null, null);
            // its entries are in: it is drawn tonight
            if (entering.Values.Sum() > 0) return (today, null);
            var turn = SeasonCalendar.Start(season);
            return own >= turn ? (turn < today ? today : turn, null) : (null, null);
        }
        var before = w.Cup.Rounds[index - 1];
        var last = (before.Legs == 2 ? RoundDay(w.Country, before.SecondDate, shift, season) : null)
                   ?? RoundDay(w.Country, before.Date, shift, season);
        if (last is not { } day) return (null, null);
        return (day < today ? today : day, before.Name);
    }

    /// <summary>
    /// A club's cup ties as matches, for the calendar and the fixture list: one line a leg, so a
    /// two-legged tie is two days. A bye isn't a match and is left out. The id is negative,
    /// because a tie is not a row of <c>fixture</c> and has no match report behind it.
    /// </summary>
    public List<FixtureView> CupFixtures(long clubId)
    {
        EnsureWorldSeason();
        var c = Current;
        if (c == null) return [];
        var cups = WorldCups().ToDictionary(w => w.Cup.Id, w => w.Cup);
        if (cups.Count == 0) return [];
        var rows = _conn.Rows<CupFixtureRow>("""
            SELECT t.id AS Id, t.cup AS Cup, t.round AS Round, t.round_no AS RoundNo, t.date AS Date, t.second_date AS SecondDate,
                   t.home_club_id AS HomeId, h.name AS Home, t.away_club_id AS AwayId, a.name AS Away,
                   t.home_goals AS HomeGoals, t.away_goals AS AwayGoals,
                   t.second_home_goals AS SecondHomeGoals, t.second_away_goals AS SecondAwayGoals
            FROM career_cup_tie t JOIN club h ON h.id = t.home_club_id JOIN club a ON a.id = t.away_club_id
            WHERE t.season = @season AND t.away_club_id IS NOT NULL AND (t.home_club_id = @clubId OR t.away_club_id = @clubId)
              -- a tie you play yourself is a fixture, and comes from there (YourCupFixtures)
              AND t.id NOT IN (SELECT cup_tie_id FROM fixture WHERE cup_tie_id IS NOT NULL)
            ORDER BY t.date, t.id
            """, new { season = YourSeason(c), clubId });
        var matches = new List<FixtureView>();
        foreach (var t in rows)
        {
            if (!cups.TryGetValue(t.Cup, out var cup)) continue;
            var round = cup.Rounds.FirstOrDefault(r => r.Id == t.Round)?.Name ?? t.Round;
            var yours = t.HomeId == MyClub(c) || t.AwayId == MyClub(c);
            matches.Add(new FixtureView(-(t.Id * 2), (int)t.RoundNo + 1, t.Date, t.HomeId, t.Home, t.AwayId!.Value, t.Away!,
                (int?)t.HomeGoals, (int?)t.AwayGoals, null, yours, null, cup.Name, WorldCalendar.Cup,
                t.SecondDate == null ? round : $"{round}, first leg", CupBadge.Kind, CupBadge.IdOf(cup.Id)));
            if (t.SecondDate != null)
                // the second leg is at the club that was away in the first
                matches.Add(new FixtureView(-(t.Id * 2 + 1), (int)t.RoundNo + 1, t.SecondDate, t.AwayId.Value, t.Away!, t.HomeId, t.Home,
                    (int?)t.SecondHomeGoals, (int?)t.SecondAwayGoals, null, yours, null, cup.Name, WorldCalendar.Cup,
                    $"{round}, second leg", CupBadge.Kind, CupBadge.IdOf(cup.Id)));
        }
        return matches.OrderBy(f => f.Date, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// The cup rounds a club is still in but has not been drawn for: a round is drawn on the day
    /// it is played, the way a real cup is, so until then the only thing to show is the date.
    /// </summary>
    public List<CupDateView> CupDates(long clubId)
    {
        EnsureWorldSeason();
        var c = Current;
        if (c == null) return [];
        var cups = WorldCups();
        if (cups.Count == 0) return [];
        var season = YourSeason(c);
        var entered = _conn.Rows<(string Cup, string Round)>(
            "SELECT cup, round FROM career_cup_entry WHERE season = @season AND club_id = @clubId", new { season, clubId });
        var dates = new List<CupDateView>();
        foreach (var (cupId, firstRound) in entered)
        {
            var cup = cups.FirstOrDefault(w => w.Cup.Id == cupId)?.Cup;
            if (cup == null) continue;
            if (KnockedOut(season, cupId, clubId)) continue;
            var shift = ShiftFor(cups.First(w => w.Cup.Id == cupId).Country, season);
            var from = Math.Max(0, cup.Rounds.ToList().FindIndex(r => r.Id == firstRound));
            foreach (var round in cup.Rounds.Skip(from))
            {
                if (TiePlayed(season, cupId, round.Id, clubId)) continue;
                if (RoundDay(cups.First(w => w.Cup.Id == cupId).Country, round.Date, shift) is not { } day) continue;
                dates.Add(new CupDateView(Iso(day), cup.Name, round.Name, CupBadge.IdOf(cup.Id)));
                if (round.Legs == 2 && RoundDay(cups.First(w => w.Cup.Id == cupId).Country, round.SecondDate, shift) is { } second)
                    dates.Add(new CupDateView(Iso(second), cup.Name, $"{round.Name}, second leg", CupBadge.IdOf(cup.Id)));
            }
        }
        return dates.OrderBy(d => d.Date, StringComparer.Ordinal).ToList();
    }

    /// <summary>Whether the club has lost a tie in this cup, and so has nothing left to play in it.</summary>
    bool KnockedOut(int season, string cup, long clubId) =>
        _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_cup_tie
            WHERE season = @season AND cup = @cup AND winner_club_id IS NOT NULL AND winner_club_id <> @clubId
              AND (home_club_id = @clubId OR away_club_id = @clubId)
            """, new { season, cup, clubId }) > 0;

    bool TiePlayed(int season, string cup, string round, long clubId) =>
        _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_cup_tie
            WHERE season = @season AND cup = @cup AND round = @round AND (home_club_id = @clubId OR away_club_id = @clubId)
            """, new { season, cup, round, clubId }) > 0;

    sealed record CupFixtureRow(long Id, string Cup, string Round, long RoundNo, string Date, string? SecondDate, long HomeId, string Home,
                                long? AwayId, string? Away, long? HomeGoals, long? AwayGoals, long? SecondHomeGoals, long? SecondAwayGoals);

    sealed record CupTieRow(long Id, string Round, long RoundNo, long Slot, string Date, string? SecondDate, long HomeId, string Home,
                            long? AwayId, string? Away, long? HomeGoals, long? AwayGoals, long? SecondHomeGoals, long? SecondAwayGoals,
                            long? ExtraHomeGoals, long? ExtraAwayGoals, long? PensHome, long? PensAway,
                            long? WinnerId, string? DecidedBy)
    {
        public CupTieView View() => new((int)Slot, Date, SecondDate, HomeId, Home, AwayId, Away, (int?)HomeGoals, (int?)AwayGoals,
            (int?)SecondHomeGoals, (int?)SecondAwayGoals, WinnerId, DecidedBy, AwayId == null,
            (int?)ExtraHomeGoals, (int?)ExtraAwayGoals, (int?)PensHome, (int?)PensAway);
    }
}

/// <summary>A cup round a club is in but has not been drawn for yet: the day, and what it is.</summary>
public sealed record CupDateView(string Date, string Competition, string Round, long BadgeId)
{
    /// <summary>Which folder of data/badges its logo is in, so a screen draws it like any other.</summary>
    public string BadgeKind => CupBadge.Kind;
}

/// <summary>One tie of a cup: a match, two legs, or a bye (<paramref name="Bye"/>, with no opponent).</summary>
/// <param name="ExtraHomeGoals">What extra time added, where the tie went that far.</param>
/// <param name="PensHome">The shoot-out, where it came to one.</param>
public sealed record CupTieView(int Slot, string Date, string? SecondDate, long HomeId, string Home, long? AwayId, string? Away,
                                int? HomeGoals, int? AwayGoals, int? SecondHomeGoals, int? SecondAwayGoals,
                                long? WinnerId, string? DecidedBy, bool Bye,
                                int? ExtraHomeGoals = null, int? ExtraAwayGoals = null, int? PensHome = null, int? PensAway = null);

/// <param name="Bracketed">
/// Whether the round keeps the board the round before it left: nobody enters at it and nobody had
/// a bye, so its ties are the previous round's winners paired in that round's own order and a club
/// stays on its side of the bracket. A round clubs enter at is drawn afresh among them all.
/// </param>
/// <param name="DrawDate">A round not drawn yet: the day it is expected to be drawn (CareerGame.ExpectedCupDraw).</param>
/// <param name="DrawAfter">The round it waits for, when it is drawn once that one is over.</param>
public sealed record CupRoundView(string Id, string Name, string Date, string? SecondDate, int Legs, int Entering, int Matches,
                                  IReadOnlyList<CupTieView> Ties, bool Bracketed = false,
                                  string? DrawDate = null, string? DrawAfter = null);

/// <param name="Year">The season being read.</param>
/// <param name="Seasons">Every season the career has, newest first, for looking back.</param>
public sealed record CupView(string Id, string Name, string Country, IReadOnlyList<CupRoundView> Rounds, string? Winner,
                             int Year = 0, IReadOnlyList<CareerGame.SeasonName>? Seasons = null);
