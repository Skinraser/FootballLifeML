using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Pre-season friendlies (docs/pre-season.md).
//
// A few weeks before your first competitive match of a season, clubs ask for a friendly: a local
// side down the divisions that wants its biggest gate of the summer, a club of your own country
// looking for a test, a club abroad with a reason to want you — a player of yours who came from
// them or is from their country, a player of theirs who used to be yours — and a club further
// away that pays well for the trip. The dates are the free Saturdays and Wednesdays before the
// season. The assistant puts six of them together; you change any date or keep it free, and the
// six go into the fixture list as plain friendlies.
//
// A friendly is played like any match of yours, and counts for none of what a competitive one
// does: no board, no morale, no table, no season's appearances, no cards carried over. What it
// does is through what exists already — the money agreed, a little goodwill from the supporters
// for a home match or a local trip, and minutes on the pitch, which is what players grow from.
public sealed partial class CareerGame
{
    /// <summary>Most friendlies a pre-season holds; there may be more dates than this to choose from.</summary>
    internal const int FriendliesRoom = 6;

    /// <summary>How long before the first match the invitations come, at most and at least.</summary>
    const int FriendliesEarliest = 70, FriendliesLatest = 14;

    /// <summary>The parts of the world an invitation comes from, nearest first.</summary>
    /// <summary>
    /// The rules invitations are made by. Raise it when who asks, or on what terms, changes: a set
    /// made under lower rules that is still waiting on you is asked again (AskAgainIfStale).
    /// </summary>
    const int FriendlyRules = 6;

    internal static readonly string[] FriendlyRegions = ["country", "continent", "world"];

    /// <summary>
    /// Whether clubs ask for friendlies at all. Always in the game; the test assembly turns it off
    /// for the careers whose tests were written about the season alone (Tests/PreSeasonOff.cs).
    /// </summary>
    internal static bool PreSeasonByDefault = true;
    internal bool PreSeasonOn { get; init; } = PreSeasonByDefault;

    /// <summary>Whether a fixture is one of your club's friendlies (not your country's, which stands for an international).</summary>
    internal bool IsClubFriendly(long fixtureId) => _conn.ExecuteScalar<long>(
        "SELECT count(*) FROM fixture WHERE id = @fixtureId AND cup = @friendly AND international_id IS NULL",
        new { fixtureId, friendly = Friendly }) > 0;

    /// <summary>A condition on a fixture alias that leaves friendlies out, for what counts competitive matches only.</summary>
    internal static string NotFriendly(string alias) => $"coalesce({alias}.cup, '') <> '{Friendly}'";

    /// <summary>
    /// The day's look at pre-season: the invitations come when the first competitive match is a few
    /// weeks off, and what is still unanswered the day before the first date is settled by the
    /// assistant's pick.
    /// </summary>
    void PreSeasonFriendlies(Row c, DateOnly d)
    {
        // friendlies of a club no longer yours are not played by anybody
        _conn.Execute($"""
            DELETE FROM fixture WHERE cup = @friendly AND international_id IS NULL AND home_goals IS NULL
              AND home_club_id <> @club AND away_club_id <> @club
            """, new { friendly = Friendly, club = MyClub(c) ?? 0 });
        if (MyClub(c) is not { } club || !PreSeasonOn) return;
        AskAgainIfStale(club, d);
        var open = _conn.Rows<(long Season, string? Answered)>(
            "SELECT season, answered FROM career_friendlies WHERE club_id = @club ORDER BY season DESC LIMIT 1", new { club }).FirstOrDefault();
        if (open.Season != 0 && open.Answered == null)
        {
            var firstDate = _conn.ExecuteScalar<string?>(
                "SELECT min(date) FROM career_friendly_offer WHERE season = @season AND club_id_for = @club", new { season = open.Season, club });
            if (firstDate == null || string.CompareOrdinal(Iso(d.AddDays(1)), firstDate) >= 0)
                ConfirmFriendlies(d, byAssistant: true);
            return;
        }
        var next = NextCompetitive(club, d);
        if (next is not { } first) return;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_friendlies WHERE club_id = @club AND season = @season",
                new { club, season = first.Season }) > 0) return;
        var gap = first.Date.DayNumber - d.DayNumber;
        if (gap is > FriendliesEarliest or < FriendliesLatest) return;
        // a season already under way has had its summer
        if (_conn.ExecuteScalar<long>($"""
                SELECT count(*) FROM fixture f WHERE f.season = @season AND f.home_goals IS NOT NULL
                  AND (f.home_club_id = @club OR f.away_club_id = @club) AND {NotFriendly("f")}
                """, new { season = first.Season, club }) > 0) return;
        Invite(c, club, first.Season, d, first.Date);
    }

    /// <summary>Your next competitive match after a day, and the season it belongs to.</summary>
    (int Season, DateOnly Date)? NextCompetitive(long club, DateOnly d)
    {
        var row = _conn.Rows<(long Season, string Date)>($"""
            SELECT f.season, f.date FROM fixture f
            WHERE f.date > @day AND f.home_goals IS NULL AND (f.home_club_id = @club OR f.away_club_id = @club) AND {NotFriendly("f")}
            ORDER BY f.date LIMIT 1
            """, new { day = Iso(d), club }).FirstOrDefault();
        return row.Date == null ? null : ((int)row.Season, DateOnly.ParseExact(row.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture));
    }

    /// <summary>The free Saturdays and Wednesdays between today and the season, three days apart at least, the last eight of them.</summary>
    List<DateOnly> FriendlyDates(long club, DateOnly today, DateOnly first)
    {
        var busy = _conn.Rows<string>("""
                SELECT date FROM fixture WHERE (home_club_id = @club OR away_club_id = @club) AND date >= @from AND date <= @to
                """, new { club, from = Iso(today), to = Iso(first) })
            .Select(s => DateOnly.ParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture)).ToList();
        var dates = new List<DateOnly>();
        for (var day = today.AddDays(5); day <= first.AddDays(-4); day = day.AddDays(1))
        {
            if (day.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Wednesday)) continue;
            if (busy.Any(b => Math.Abs(b.DayNumber - day.DayNumber) <= 2)) continue;
            if (dates.Count > 0 && day.DayNumber - dates[^1].DayNumber < 3) continue;
            dates.Add(day);
        }
        return dates.Count > 8 ? dates[^8..] : dates;
    }

    sealed record FriendlyClub(long Id, string Name, long CompetitionId, string League, long NationId, string Country, string? Code,
                               long Confederation, double Strength, long Gate);

    sealed record Invitation(FriendlyClub Club, string Region, bool Home, long Money, string Reason, List<string> Gives);

    /// <summary>Who asks, for which date, and the assistant's six.</summary>
    void Invite(Row c, long club, int season, DateOnly today, DateOnly first, bool quietly = false)
    {
        var dates = FriendlyDates(club, today, first);
        _conn.Execute("INSERT INTO career_friendlies (club_id, season, offered, first_match, rules) VALUES (@club, @season, @today, @first, @rules)",
            new { club, season, today = Iso(today), first = Iso(first), rules = FriendlyRules });
        if (dates.Count == 0)
        {
            _conn.Execute("UPDATE career_friendlies SET answered = @today WHERE club_id = @club AND season = @season",
                new { club, season, today = Iso(today) });
            return;
        }
        var byDate = Invitations(club, dates.Count);
        if (byDate.All(d => d.Count == 0))
        {
            _conn.Execute("UPDATE career_friendlies SET answered = @today WHERE club_id = @club AND season = @season",
                new { club, season, today = Iso(today) });
            return;
        }
        // the assistant's choice for each date, and the dates he would leave free
        // he wants a mix: each club he already has from a part of the world, or at the same ground,
        // counts against the next one like it
        var choice = new Dictionary<int, Invitation>();
        var had = new Dictionary<string, int>();
        // and as many away as at home: a ground he already has more of counts against the next one there
        double Mixed(Invitation x, int i) => AssistantScore(x, i, dates.Count)
            - 0.6 * had.GetValueOrDefault(x.Region)
            - 1.5 * Math.Max(0, had.GetValueOrDefault(x.Home ? "home" : "away") - had.GetValueOrDefault(x.Home ? "away" : "home"));
        for (var i = 0; i < dates.Count; i++)
            if (byDate[i].Count > 0)
            {
                var best = byDate[i].OrderByDescending(x => Mixed(x, i)).First();
                choice[i] = best;
                had[best.Region] = had.GetValueOrDefault(best.Region) + 1;
                var at = best.Home ? "home" : "away";
                had[at] = had.GetValueOrDefault(at) + 1;
            }
        // the dates he leaves free come from the side he has more of, the weakest first
        while (choice.Count > FriendliesRoom)
        {
            var home = choice.Count(kv => kv.Value.Home);
            var away = choice.Count - home;
            var drop = choice.Where(kv => home == away || kv.Value.Home == home > away)
                .OrderBy(kv => AssistantScore(kv.Value, kv.Key, dates.Count)).First().Key;
            choice.Remove(drop);
        }
        using (var tx = _conn.BeginTransaction())
        {
            for (var i = 0; i < dates.Count; i++)
                foreach (var x in byDate[i])
                {
                    var chosen = choice.TryGetValue(i, out var ch) && ch == x ? 1 : 0;
                    _conn.Execute("""
                        INSERT INTO career_friendly_offer (season, club_id_for, date, club_id, region, home, money, reason, gives, suggested, picked)
                        VALUES (@season, @club, @date, @other, @region, @home, @money, @reason, @gives, @chosen, @chosen)
                        """, new { season, club, date = Iso(dates[i]), other = x.Club.Id, region = x.Region, home = x.Home ? 1 : 0, money = x.Money,
                                   reason = x.Reason, gives = string.Join(",", x.Gives), chosen }, tx);
                }
            // a date nobody asked for is still a date: it shows as free
            for (var i = 0; i < dates.Count; i++)
                if (byDate[i].Count == 0)
                    _conn.Execute("""
                        INSERT INTO career_friendly_offer (season, club_id_for, date, club_id, region, home, money, reason, gives, suggested, picked)
                        VALUES (@season, @club, @date, 0, '', 0, 0, '', '', 0, 0)
                        """, new { season, club, date = Iso(dates[i]) }, tx);
            tx.Commit();
        }
        var asked = byDate.Sum(d => d.Count);
        if (quietly) return;
        Send(today, "fixtures", $"Pre-season: {asked} clubs have asked for a friendly",
            $"Your first match is on {FriendlyDay(first)}. The assistant has put together {choice.Count} friendlies from {asked} invitations; " +
            "change any date or keep it free, then they go into Fixtures.",
            linkKind: "friendlies", importance: Importance.Stop);
    }

    static string FriendlyDay(DateOnly d) => d.ToString("ddd d MMM", CultureInfo.InvariantCulture);

    /// <summary>What the assistant looks for on a date: minutes and the crowd early on, a test at the end. Money is not his to choose by.</summary>
    static double AssistantScore(Invitation x, int i, int count)
    {
        var share = count == 1 ? 1.0 : (double)i / (count - 1);
        var score = 0.0;
        foreach (var g in x.Gives)
            score += g switch
            {
                "fans" => share < 0.3 ? 1.2 : 0.5,
                "youth" => share < 0.3 ? 1.0 : 0.1,
                "test" => share >= 0.75 ? 1.5 : share >= 0.3 ? 0.6 : 0.1,
                _ => 0,
            };
        return score;
    }

    /// <summary>
    /// The clubs that ask, each with the reason it has: a link to your club where there is one —
    /// a player of yours who came from them or is from their country, one of theirs who was yours —
    /// and otherwise what a club like that wants from a summer match against a club like yours.
    /// Every part of the world brings two or three clubs for each date, three for a bigger club,
    /// each club asking for one date; the strongest are spread over the dates rather than all on the first.
    /// </summary>
    List<List<Invitation>> Invitations(long club, int dates)
    {
        var you = _conn.Rows<(long Nation, long Competition, double Strength, long Gate, long Conf)>("""
            SELECT c.nation_id, c.competition_id, coalesce(s.strength, (SELECT avg(level) FROM player WHERE club_id = c.id), 50),
                   coalesce(cc.gate_match, 0), n.confederation
            FROM club c JOIN nation n ON n.id = c.nation_id LEFT JOIN career_strength s ON s.club_id = c.id
            LEFT JOIN career_club cc ON cc.club_id = c.id WHERE c.id = @club
            """, new { club }).FirstOrDefault();
        var levels = new Dictionary<long, int>();
        foreach (var l in WorldLeagues()) levels.TryAdd(l.CompetitionId, l.League.Level);
        var yourLevel = levels.GetValueOrDefault(you.Competition, 1);
        // a league the structures do not know is no division anybody can place: your own is yours
        int LevelOf(FriendlyClub x) => x.CompetitionId == you.Competition ? yourLevel : levels.GetValueOrDefault(x.CompetitionId, 99);
        var gate = Math.Max(you.Gate, 150_000);
        var clubs = _conn.Rows<FriendlyClub>("""
            SELECT c.id AS Id, c.name AS Name, c.competition_id AS CompetitionId, co.name AS League, c.nation_id AS NationId,
                   n.name AS Country, n.code AS Code, n.confederation AS Confederation,
                   coalesce(s.strength, (SELECT avg(level) FROM player WHERE club_id = c.id), 0) AS Strength,
                   coalesce(cc.gate_match, 0) AS Gate
            FROM club c JOIN nation n ON n.id = c.nation_id JOIN competition co ON co.id = c.competition_id
            LEFT JOIN career_strength s ON s.club_id = c.id LEFT JOIN career_club cc ON cc.club_id = c.id
            WHERE coalesce(c.kind, 0) = 0 AND c.parent_club_id IS NULL AND c.id <> @club
            """, new { club }).ToList();

        // the links: who came from where, who went where, and where your players are from
        var since = Iso(Require().Date.AddYears(-3));
        var cameFrom = _conn.Rows<(long Club, string Player)>("""
            SELECT t.from_club_id, p.name FROM transfer t JOIN player p ON p.id = t.player_id
            WHERE t.to_club_id = @club AND p.club_id = @club AND t.from_club_id IS NOT NULL AND t.date >= @since ORDER BY t.date DESC
            """, new { club, since }).GroupBy(x => x.Club).ToDictionary(g => g.Key, g => g.First().Player);
        var wentTo = _conn.Rows<(long Club, string Player)>("""
            SELECT t.to_club_id, p.name FROM transfer t JOIN player p ON p.id = t.player_id
            WHERE t.from_club_id = @club AND p.club_id = t.to_club_id AND t.date >= @since ORDER BY t.date DESC
            """, new { club, since }).GroupBy(x => x.Club).ToDictionary(g => g.Key, g => g.First().Player);
        var countrymen = _conn.Rows<(long Nation, string Player)>(
                "SELECT nation_id, name FROM player WHERE club_id = @club AND nation_id <> @nation ORDER BY level DESC", new { club, nation = you.Nation })
            .GroupBy(x => x.Nation).ToDictionary(g => g.Key, g => g.First().Player);

        string? Link(FriendlyClub x) =>
            cameFrom.TryGetValue(x.Id, out var p) ? $"{p} came from them, and they want to see him again."
            : wentTo.TryGetValue(x.Id, out var q) ? $"{q} plays for them now, and they want him back at his old club."
            : x.NationId != you.Nation && countrymen.TryGetValue(x.NationId, out var r) ? $"{r} is from {x.Country}, and they want a side with him in it."
            : null;
        // a player is one club's reason: the second club of his country asks for its own
        var usedLinks = new HashSet<string>();
        string? LinkOnce(FriendlyClub x) => Link(x) is { } l && usedLinks.Add(l) ? l : null;

        var oceania = Array.IndexOf(Schemas.Confederations, "OFC");
        var rng = Seeded.Rng(Require().Seed, 0xF41E, club * 31 + Require().Season);
        // clubs your size: up to 5 stronger, and from a few weaker; where there are not enough of
        // them — a strong club has few above it — the reach goes further down, a step at a time, so
        // a big club is still asked by the strong and by some a little weaker
        List<FriendlyClub> YourSize(IEnumerable<FriendlyClub> from, int below, int wanted)
        {
            var all = from.Where(x => x.Strength <= you.Strength + 5).ToList();
            var reach = below;
            while (reach < below + 8 && all.Count(x => x.Strength >= you.Strength - reach) < wanted) reach++;
            return all.Where(x => x.Strength >= you.Strength - reach).ToList();
        }
        // abroad, the clubs that ask come from many countries, not the top of the few strongest
        // leagues: the linked first, then one club a country in turn, the countries in a different
        // order every summer, each country's club the nearest to your strength first
        List<FriendlyClub> AcrossCountries(IEnumerable<FriendlyClub> from)
        {
            var all = from.ToList();
            // a link puts one club forward: a countryman links every club of his country, and only
            // the one nearest your strength goes first, the rest wait their country's turn
            var linked = all.Where(x => Link(x) != null).GroupBy(x => Link(x))
                .Select(g => g.OrderBy(x => Math.Abs(x.Strength - you.Strength)).First()).ToList();
            var queues = all.Except(linked).GroupBy(x => x.NationId)
                .Select(g => new Queue<FriendlyClub>(g.OrderBy(x => Math.Abs(x.Strength - you.Strength))))
                // a country with more clubs your size tends to come earlier in the turn
                .OrderByDescending(q => Math.Pow(rng.NextDouble(), 1.0 / q.Count)).ToList();
            var result = new List<FriendlyClub>(linked);
            while (queues.Any(q => q.Count > 0))
                foreach (var q in queues.Where(q => q.Count > 0))
                    result.Add(q.Dequeue());
            return result;
        }
        var pools = new Dictionary<string, List<FriendlyClub>>
        {
            // a club of your own country from a division above yours down to three below, picked by
            // strength rather than division: a strong side lower down asks like any other, a much
            // weaker one does not
            ["country"] = YourSize(clubs.Where(x => x.NationId == you.Nation && LevelOf(x) is var lv && lv >= yourLevel - 1 && lv <= yourLevel + 3),
                                   6, dates * 2).OrderByDescending(x => Link(x) != null).ThenBy(x => Math.Abs(x.Strength - you.Strength)).ToList(),
            // a club abroad, of your confederation, as good as you or better
            ["continent"] = AcrossCountries(YourSize(clubs.Where(x => x.NationId != you.Nation && x.Confederation == you.Conf), 3, dates * 4)),
            // and one further away
            ["world"] = AcrossCountries(YourSize(clubs.Where(x => x.Confederation != you.Conf && x.Confederation != oceania && x.Confederation > 0), 3, dates * 2)),
        };
        // how many of each part of the world ask for a date, one to three (to six from your continent), or none: what the date
        // suits decides the range — the lower divisions early, the trips in the middle, the tests
        // late — and a bigger club is asked by more, a small one by fewer
        // the top tenth of the world's clubs is asked by more, the bottom four tenths by fewer
        var bigger = you.Strength >= 76 ? 1 : you.Strength < 68 ? -1 : 0;
        var counts = new int[dates, FriendlyRegions.Length];
        for (var i = 0; i < dates; i++)
        {
            var share = dates == 1 ? 1.0 : (double)i / (dates - 1);
            var part = share < 0.3 ? 0 : share < 0.75 ? 1 : 2;
            for (var r = 0; r < FriendlyRegions.Length; r++)
            {
                var (lo, hi) = Suited[FriendlyRegions[r]][part];
                var most = FriendlyRegions[r] == "continent" ? 6 : 3;
                // a big club is never short of offers: one more at the least as well as at the most
                if (bigger > 0) lo = Math.Min(lo + 1, most);
                hi = Math.Clamp(hi + bigger * (most / 3), lo, most);
                counts[i, r] = rng.Next(lo, hi + 1);
            }
        }
        var byDate = Enumerable.Range(0, dates).Select(_ => new List<Invitation>()).ToList();
        var taken = new HashSet<long>();
        var next = FriendlyRegions.ToDictionary(r => r, _ => 0);
        // a club asks for one date: each part of the world deals its clubs out a round at a time
        // over the dates, so the strongest and the linked are spread across the summer
        for (var round = 0; round < 6; round++)
            for (var i = 0; i < dates; i++)
                for (var r = 0; r < FriendlyRegions.Length; r++)
                {
                    if (counts[i, r] <= round) continue;
                    var region = FriendlyRegions[r];
                    var pool = pools[region];
                    while (next[region] < pool.Count && taken.Contains(pool[next[region]].Id)) next[region]++;
                    if (next[region] >= pool.Count) continue;
                    var x = pool[next[region]++];
                    taken.Add(x.Id);
                    byDate[i].Add(Offer(x, region, region == "country" && LevelOf(x) > yourLevel, LinkOnce(x), you.Strength, gate, rng));
                }
        return byDate;
    }

    /// <summary>How many of each part of the world ask for a date early in the summer, in the middle and late: (fewest, most).</summary>
    static readonly Dictionary<string, (int Lo, int Hi)[]> Suited = new()
    {
        ["country"] = [(1, 3), (1, 2), (1, 3)],
        // your continent has the room of two: up to six of its clubs on a date
        ["continent"] = [(1, 4), (2, 6), (2, 6)],
        ["world"] = [(0, 1), (1, 2), (0, 1)],
    };

    /// <param name="lower">A club of your country from a division below yours: you are the biggest gate of its summer, at its ground.</param>
    static Invitation Offer(FriendlyClub x, string region, bool lower, string? link, double yours, long gate, Random rng)
    {
        // who comes to whom: a local side and anybody further away has you at their ground; a club
        // of your own country, or of your confederation, that is smaller than you comes to yours
        var home = !lower && region is "country" or "continent" && x.Strength < yours;
        // the money is the match's, wherever the club is from: at yours, your gate, bigger the better
        // the side that comes; at theirs, the share of their gate a side that draws their crowd is paid
        var money = home
            ? 0.30 * gate * Math.Clamp(x.Strength / Math.Max(1, yours), 0.5, 1.3)
            : 0.30 * Math.Max(x.Gate, 100_000) * Math.Clamp(yours / Math.Max(1, x.Strength), 0.5, 1.3);
        money *= 0.9 + rng.NextDouble() * 0.2;
        var rounded = Math.Max(10_000, (long)Math.Round(money / 10_000) * 10_000);
        var reason = link ?? (lower ? $"A {x.League} side: a match against you is the biggest gate of their summer." : null) ?? region switch
        {
            "country" => home ? "They want a test against a bigger side before their season starts." : "They want a test against a side of their level before the season.",
            "continent" => home ? "They want a stronger opponent for their summer and will come to you." : "They want a strong summer opponent for their home crowd.",
            _ => "They want a side from abroad for a summer match in front of their crowd.",
        };
        var gives = new List<string>();
        if (home) gives.Add("fans");
        if (x.Strength < yours - 4) gives.Add("youth");
        if (x.Strength >= yours - 1) gives.Add("test");
        return new Invitation(x, region, home, rounded, reason, gives);
    }

    // ---- the popup ----

    /// <summary>The pre-season of your club waiting for an answer, or null when there is none.</summary>
    public FriendliesView? Friendlies()
    {
        var c = Require();
        if (MyClub(c) is not { } club) return null;
        AskAgainIfStale(club, c.Date);
        var state = _conn.Rows<(long Season, string FirstMatch, string? Answered)>(
            "SELECT season, first_match, answered FROM career_friendlies WHERE club_id = @club ORDER BY season DESC LIMIT 1", new { club })
            .FirstOrDefault();
        if (state.Season == 0) return null;
        var rows = _conn.Rows<(long Id, string Date, long Club, string Region, long Home, long Money, string Reason, string Gives, long Suggested, long Picked)>("""
            SELECT id, date, club_id, region, home, money, reason, gives, suggested, picked FROM career_friendly_offer
            WHERE season = @season AND club_id_for = @club ORDER BY date, id
            """, new { season = state.Season, club }).ToList();
        var others = rows.Where(r => r.Club != 0).Select(r => r.Club).Distinct().ToList();
        var info = _conn.Rows<(long Id, string Name, string League, string Country, long Nation)>("""
            SELECT c.id, c.name, co.name, n.name, n.id FROM club c JOIN competition co ON co.id = c.competition_id JOIN nation n ON n.id = c.nation_id
            WHERE c.id IN @others
            """, new { others }).ToDictionary(x => x.Id);
        var you = _conn.Rows<(string Country, long Conf)>(
            "SELECT n.name, n.confederation FROM club c JOIN nation n ON n.id = c.nation_id WHERE c.id = @club", new { club }).FirstOrDefault();
        var regions = new List<FriendlyRegionView>
        {
            // in the order the popup shows them: your country and the world side by side, your continent under them
            new("country", you.Country ?? "Your country"), new("world", "Rest of the world"),
            new("continent", ContinentName(you.Conf)),
        };
        var dates = rows.GroupBy(r => r.Date).Select(g => new FriendlyDateView(g.Key,
            g.Where(r => r.Club != 0).Select(r =>
            {
                var i = info.GetValueOrDefault(r.Club);
                return new FriendlyOfferView(r.Id, r.Club, i.Name ?? ClubName(r.Club), i.League ?? "", i.Country ?? "", r.Region, r.Home != 0, r.Money,
                    r.Reason, r.Gives.Split(',', StringSplitOptions.RemoveEmptyEntries).ToList(), r.Suggested != 0, r.Picked != 0);
            }).ToList())).ToList();
        var picked = dates.SelectMany(d => d.Offers).Where(o => o.Picked).ToList();
        return new FriendliesView((int)state.Season, state.FirstMatch, state.Answered != null, FriendliesRoom, regions, dates,
            picked.Count, picked.Sum(o => o.Money), picked.Count(o => o.Home), picked.Count(o => !o.Home),
            dates.Sum(d => d.Offers.Count));
    }


    /// <summary>Whether there is a pre-season waiting for your answer.</summary>
    /// <summary>
    /// Invitations still unanswered that were made under the rules of an earlier build are asked
    /// again today under the rules of this one, so a save waiting on the popup does not keep a summer
    /// the game would no longer make.
    /// </summary>
    void AskAgainIfStale(long club, DateOnly today)
    {
        var open = _conn.Rows<(long Season, string FirstMatch)>(
            "SELECT season, first_match FROM career_friendlies WHERE club_id = @club AND answered IS NULL AND rules < @rules",
            new { club, rules = FriendlyRules }).FirstOrDefault();
        if (open.Season == 0) return;
        // the first date has to be still to come for the summer to be asked again
        if (DateOnly.Parse(open.FirstMatch, CultureInfo.InvariantCulture).DayNumber - today.DayNumber < 10) return;
        var c = Require();
        _conn.Execute("DELETE FROM career_friendly_offer WHERE season = @season AND club_id_for = @club", new { season = open.Season, club });
        _conn.Execute("DELETE FROM career_friendlies WHERE season = @season AND club_id = @club", new { season = open.Season, club });
        Invite(c, club, (int)open.Season, today, DateOnly.Parse(open.FirstMatch, CultureInfo.InvariantCulture), quietly: true);
    }

    bool FriendliesToChoose(Row c) => MyClub(c) is { } club && _conn.ExecuteScalar<long>(
        "SELECT count(*) FROM career_friendlies WHERE club_id = @club AND answered IS NULL", new { club }) > 0;

    (long Season, long Club) OpenFriendlies()
    {
        var c = Require();
        if (MyClub(c) is not { } club) throw new InvalidOperationException("you have no club");
        var season = _conn.ExecuteScalar<long?>(
            "SELECT season FROM career_friendlies WHERE club_id = @club AND answered IS NULL ORDER BY season DESC LIMIT 1", new { club });
        return season is { } s ? (s, club) : throw new InvalidOperationException("there are no friendlies to choose");
    }

    /// <summary>Puts a club on a date, in place of what was there; no club keeps the date free.</summary>
    public FriendliesView PickFriendly(string date, long? offerId)
    {
        var (season, club) = OpenFriendlies();
        if (offerId is { } id)
        {
            var at = _conn.ExecuteScalar<string?>(
                "SELECT date FROM career_friendly_offer WHERE id = @id AND season = @season AND club_id_for = @club AND club_id <> 0",
                new { id, season, club });
            if (at != date) throw new ArgumentException("that club did not ask for that date");
            var others = _conn.ExecuteScalar<long>(
                "SELECT count(*) FROM career_friendly_offer WHERE season = @season AND club_id_for = @club AND picked = 1 AND date <> @date",
                new { season, club, date });
            if (others >= FriendliesRoom) throw new InvalidOperationException($"there is room for {FriendliesRoom}; keep another date free first");
        }
        _conn.Execute("UPDATE career_friendly_offer SET picked = (id = @id) WHERE season = @season AND club_id_for = @club AND date = @date",
            new { id = offerId ?? 0, season, club, date });
        return Friendlies()!;
    }

    /// <summary>The assistant's six again.</summary>
    public FriendliesView ResetFriendlies()
    {
        var (season, club) = OpenFriendlies();
        _conn.Execute("UPDATE career_friendly_offer SET picked = suggested WHERE season = @season AND club_id_for = @club", new { season, club });
        return Friendlies()!;
    }

    /// <summary>The picks go into the fixture list, and the clubs that were turned down are told.</summary>
    public string ConfirmFriendlies() => ConfirmFriendlies(Require().Date, byAssistant: false);

    string ConfirmFriendlies(DateOnly today, bool byAssistant)
    {
        var (season, club) = OpenFriendlies();
        var picks = _conn.Rows<(long Id, string Date, long Other, long Home)>("""
            SELECT id, date, club_id, home FROM career_friendly_offer WHERE season = @season AND club_id_for = @club AND picked = 1 AND club_id <> 0
            ORDER BY date
            """, new { season, club }).ToList();
        var c = Require();
        using (var tx = _conn.BeginTransaction())
        {
            foreach (var p in picks)
            {
                var (home, away) = p.Home != 0 ? (club, p.Other) : (p.Other, club);
                // the fixture is in the season its day falls in: a friendly on 28 June is still the
                // old season's, which is the one the calendar looks for your matches in until 1 July
                var fixture = _conn.ExecuteScalar<long>("""
                    INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id, cup)
                    VALUES (@season, NULL, 0, @date, @home, @away, @friendly) RETURNING id
                    """, new { season = FriendlySeason(c, (int)season, p.Date), date = p.Date, home, away, friendly = Friendly }, tx);
                _conn.Execute("UPDATE career_friendly_offer SET fixture_id = @fixture WHERE id = @id", new { fixture, id = p.Id }, tx);
            }
            _conn.Execute("UPDATE career_friendlies SET answered = @today WHERE club_id = @club AND season = @season",
                new { today = Iso(today), club, season }, tx);
            tx.Commit();
        }
        var line = picks.Count == 0 ? "No friendlies this summer." :
            $"{picks.Count} friendl{(picks.Count == 1 ? "y" : "ies")} in Fixtures, the first on {FriendlyDay(DateOnly.ParseExact(picks[0].Date, "yyyy-MM-dd", CultureInfo.InvariantCulture))}.";
        Send(today, "fixtures", byAssistant ? "The assistant arranged the friendlies" : "Friendlies arranged",
            byAssistant ? $"Nobody answered the clubs, so the assistant took his own pick. {line}" : line, linkKind: "fixtures", read: true);
        return line;
    }

    /// <summary>The season of yours a friendly's day falls in: the one before when it is played before the new one opens.</summary>
    int FriendlySeason(Row c, int season, string date) =>
        DateOnly.ParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture) < YourSeasonOpens(c, season) ? season - 1 : season;

    /// <summary>
    /// Friendlies arranged before they took the season of their own day: one before 1 July carried
    /// the next season, which the calendar does not look in until 1 July, so it went by unplayed
    /// and was found only once its day had gone. One still to come is put in its day's season; one
    /// whose day has already gone is called off, as it can no longer be played on its day.
    /// </summary>
    void MendFriendlies(Row c)
    {
        if (MyClub(c) is not { } club) return;
        var today = Iso(c.Date);
        var rows = _conn.Rows<(long Id, long Season, string Date, long Home, long Away)>("""
            SELECT id, season, date, home_club_id, away_club_id FROM fixture
            WHERE cup = @friendly AND international_id IS NULL AND home_goals IS NULL
              AND (home_club_id = @club OR away_club_id = @club)
            """, new { friendly = Friendly, club }).ToList();
        foreach (var f in rows)
        {
            if (string.CompareOrdinal(f.Date, today) < 0)
            {
                _conn.Execute("UPDATE career_friendly_offer SET fixture_id = NULL WHERE fixture_id = @id", new { id = f.Id });
                _conn.Execute("DELETE FROM fixture WHERE id = @id", new { id = f.Id });
                var other = ClubName(f.Home == club ? f.Away : f.Home);
                var day = FriendlyDay(DateOnly.ParseExact(f.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture));
                Send(c.Date, "fixtures", $"Friendly against {other} called off",
                    $"The friendly on {day} went by without being played, so it is off. The rest stand.", linkKind: "fixtures");
                continue;
            }
            var season = FriendlySeason(c, (int)f.Season, f.Date);
            if (season != f.Season)
                _conn.Execute("UPDATE fixture SET season = @season WHERE id = @id", new { season, id = f.Id });
        }
    }

    /// <summary>The money a friendly of yours was agreed for, or null for a fixture that is not one.</summary>
    (long Money, string Region, bool Home)? FriendlyTerms(long fixtureId) =>
        _conn.Rows<(long Money, string Region, long Home)>(
            "SELECT money, region, home FROM career_friendly_offer WHERE fixture_id = @fixtureId", new { fixtureId })
            .Select(r => ((long, string, bool)?)(r.Money, r.Region, r.Home != 0)).FirstOrDefault();

    /// <summary>
    /// A friendly of yours once played: the money agreed comes in, a home match or a local trip
    /// pleases the supporters a little, and an injury is still an injury. Nothing else follows.
    /// </summary>
    void AfterFriendly(Row c, long fixtureId, long home, long away, SimResult result, Dictionary<long, List<SquadPlayer>> squads)
    {
        var club = c.ClubId;
        var terms = FriendlyTerms(fixtureId);
        var money = terms?.Money ?? 0;
        if (money > 0)
            _conn.Execute("UPDATE career_club SET balance = balance + @money, in_gate = in_gate + @money WHERE club_id = @club", new { money, club });
        if (terms is { } t && t.Home)
            SetConfidence(club, Confidence(club) + 1.0, c.Date, "friendly", $"Friendly {(t.Home ? "at home to" : "at")} {ClubName(t.Home ? away : home)}");
        var (hg, ag) = (result.HomeGoals, result.AwayGoals);
        var names = squads.GetValueOrDefault(club)?.ToDictionary(p => p.Id, p => p.Name) ?? [];
        Send(c.Date, "match", $"Friendly: {ClubName(home)} {hg}–{ag} {ClubName(away)}",
            $"A pre-season friendly.{(money > 0 ? $" It brought in {Money(money)}." : "")}", read: true);
        var mine = result.Players.Where(p => p.Home == (home == club) && p.InjuryDays > 0).ToList();
        if (mine.Count == 0) return;
        var state = _conn.Rows<(long Id, string? Injury, string? Until)>(
            "SELECT player_id, injury, injured_until FROM player_state WHERE player_id IN @ids", new { ids = mine.Select(p => p.PlayerId).ToList() })
            .ToDictionary(s => s.Id);
        foreach (var p in mine)
            if (state.TryGetValue(p.PlayerId, out var s))
                Send(c.Date, "medical", $"{names.GetValueOrDefault(p.PlayerId, "A player")} injured in the friendly",
                    $"{names.GetValueOrDefault(p.PlayerId, "He")} has a {s.Injury?.ToLowerInvariant()} and is out until {s.Until}.", "player", p.PlayerId,
                    data: new { card = "medical", players = new[] { new { player = CardPlayerOf(p.PlayerId, c.Date), what = s.Injury,
                        days = p.InjuryDays, until = s.Until, banned = 0 } } });
    }

}

public sealed record FriendlyRegionView(string Id, string Name);

/// <param name="Suggested">The assistant's pick for its date.</param>
/// <param name="Picked">On the date now.</param>
public sealed record FriendlyOfferView(long Id, long ClubId, string Club, string League, string Country, string Region, bool Home, long Money,
                                       string Reason, List<string> Gives, bool Suggested, bool Picked);

/// <summary>A free Saturday or Wednesday, and the clubs that asked for it; none picked keeps it free.</summary>
public sealed record FriendlyDateView(string Date, List<FriendlyOfferView> Offers);

/// <param name="Room">The most friendlies there is room for.</param>
/// <param name="Asked">How many clubs asked, over all the dates.</param>
public sealed record FriendliesView(int Season, string FirstMatch, bool Answered, int Room, List<FriendlyRegionView> Regions,
                                    List<FriendlyDateView> Dates, int Picked, long Money, int Home, int Away, int Asked);
