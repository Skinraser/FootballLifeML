using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What happened everywhere else (docs/world-news.md).
//
// Every league in the world plays a full season, every match of it through the real engine, and
// none of it ever reached you: you could manage ten years in Ukraine without once hearing that the
// European champions had gone out to a third-division side.
//
// The hard part is not finding things, it is NOT telling you about them. Twelve thousand clubs
// play on a Saturday, and a feed of everything is a feed of nothing. So a day's news is two
// bounded queries over the matches actually played that day, a weight on each result, and the best
// few — and a club has to be one you would have heard of, which is a lower bar in your own
// country, because that is where you work.
public sealed partial class CareerGame
{
    /// <param name="Fixture">Which match it came out of, so one match is not reported twice.</param>
    /// <param name="Haul">One man's afternoon rather than a result, which is capped separately.</param>
    /// <param name="Yours">It happened in your own country.</param>
    /// <param name="Player">The man whose afternoon it was, for a haul.</param>
    readonly record struct Story(int Weight, string Text, long Fixture, bool Haul, bool Yours,
                                 string? Player = null, int Goals = 0, int Assists = 0, bool Cup = false, string? Label = null);

    /// <summary>
    /// The day's news from everywhere else. Run once a day after the world has played, inside the
    /// career's own loop.
    /// </summary>
    internal void WorldNewsFor(DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } mine) return;
        var home = _conn.ExecuteScalar<long?>("SELECT nation_id FROM club WHERE id = @mine", new { mine });

        var stories = new List<Story>();
        stories.AddRange(Results(d, mine, home));
        stories.AddRange(OneManShows(d, mine, home));
        // and what needs history rather than a day: runs, and a boy scoring on his debut (docs/history.md)
        stories.AddRange(WorldRuns(d, mine, home));
        stories.AddRange(DebutGoals(d, mine, home));
        if (stories.Count == 0) return;

        // one match, one line: a hat-trick in a 4-0 was being reported twice, once as the haul and
        // once as the scoreline, which is the same news told in two voices
        var picked = new List<Story>();
        var seen = new HashSet<long>();
        var hauls = 0;
        // whatever else happens in the world, something from your own country goes in first: a
        // round-up that found room for Bahrain and not for the league you work in is the wrong
        // round-up
        foreach (var s in stories.OrderByDescending(s => s.Yours).ThenByDescending(s => s.Weight))
        {
            if (picked.Count >= WorldNews.MostInADay) break;
            if (!seen.Add(s.Fixture)) continue;
            if (s.Haul && hauls >= WorldNews.MostHauls) continue;
            if (s.Haul) hauls++;
            picked.Add(s);
        }
        var ordered = picked.OrderByDescending(s => s.Weight).ToList();
        var best = ordered.Select(s => s.Text).ToList();
        // and the paper keeps the day's best for the week's edition (CareerGame.Paper)
        foreach (var s in ordered.Take(3))
            NewsItem(d, s.Haul ? "haul" : "result", "world", s.Weight, s.Text.TrimEnd('.'), fixture: s.Fixture, yours: s.Yours);
        Send(d, "news", best.Count == 1 ? "Elsewhere" : "Around the grounds", string.Join("\n", best),
            data: new { card = "results", items = ordered.Select(ResultCard).Where(x => x != null).ToList() });
    }

    /// <summary>
    /// The day's results that were not supposed to happen. One query: the matches played today,
    /// with both sides' standing beside them, which is a row a club the career already keeps.
    /// </summary>
    IEnumerable<Story> Results(DateOnly d, long mine, long? homeNation)
    {
        var played = _conn.Rows<(long Id, string Home, string Away, long HomeGoals, long AwayGoals,
                                 double HomeStrength, double AwayStrength, long? HomeNation, long? AwayNation,
                                 string? Cup)>("""
            SELECT f.id, h.name, a.name, f.home_goals, f.away_goals, sh.strength, sa.strength,
                   h.nation_id, a.nation_id, f.cup
            FROM fixture f
            JOIN club h ON h.id = f.home_club_id
            JOIN club a ON a.id = f.away_club_id
            JOIN career_strength sh ON sh.club_id = f.home_club_id
            JOIN career_strength sa ON sa.club_id = f.away_club_id
            WHERE f.date = @day AND f.home_goals IS NOT NULL
              AND f.home_club_id <> @mine AND f.away_club_id <> @mine
              -- a B team beating another B team is not news in any country
              AND h.parent_club_id IS NULL AND a.parent_club_id IS NULL
            """, new { day = Iso(d), mine });

        foreach (var f in played)
        {
            if (f.HomeGoals == f.AwayGoals) continue;
            var hs = Standing(f.HomeStrength);
            var as_ = Standing(f.AwayStrength);
            var yours = homeNation != null && (f.HomeNation == homeNation || f.AwayNation == homeNation);
            if (!WorldNews.WorthWatching(hs, as_, yours)) continue;

            var homeWon = f.HomeGoals > f.AwayGoals;
            var (winner, loser) = homeWon ? (hs, as_) : (as_, hs);
            var margin = (int)Math.Abs(f.HomeGoals - f.AwayGoals);
            var weight = WorldNews.Weight(winner, loser, margin, f.Cup != null);
            if (weight == 0) continue;

            yield return new Story(weight, WorldNews.Result(
                homeWon ? f.Home : f.Away, homeWon ? f.Away : f.Home,
                (int)Math.Max(f.HomeGoals, f.AwayGoals), (int)Math.Min(f.HomeGoals, f.AwayGoals),
                homeWon, loser - winner, margin, f.Cup != null, f.Id), f.Id, Haul: false, yours, Cup: f.Cup != null);
        }
    }

    /// <summary>
    /// And the afternoons one man had to himself. Goals and assists are kept for every player in
    /// the world (docs/match-detail.md), which is exactly what this needs and all it needs.
    /// </summary>
    IEnumerable<Story> OneManShows(DateOnly d, long mine, long? homeNation)
    {
        var hauls = _conn.Rows<(string Player, string Club, long ClubId, long Goals, long Assists, long Fixture,
                                double Strength, long? Nation)>($"""
            SELECT p.name, cl.name, m.club_id, m.goals, m.assists, m.fixture_id, s.strength, cl.nation_id
            FROM player_match m
            JOIN fixture f ON f.id = m.fixture_id
            JOIN player p ON p.id = m.player_id
            JOIN club cl ON cl.id = m.club_id
            JOIN career_strength s ON s.club_id = m.club_id
            WHERE f.date = @day AND m.club_id <> @mine AND cl.parent_club_id IS NULL
              AND (m.goals >= @goals OR m.assists >= @assists) AND ({NotFriendly("f")} OR f.international_id IS NOT NULL)
            """, new { day = Iso(d), mine, goals = WorldNews.ManyGoals, assists = WorldNews.ManyAssists });

        foreach (var h in hauls)
        {
            var standing = Standing(h.Strength);
            var yours = homeNation != null && h.Nation == homeNation;
            if (!WorldNews.WorthWatching(standing, standing, yours)) continue;
            if (Against(h.Fixture, h.ClubId) is not { } game) continue;

            // four goals beats a hat-trick beats three made, and a bigger club beats a smaller one
            var weight = WorldNews.HaulWeight((int)h.Goals, (int)h.Assists, standing);
            yield return new Story(weight, h.Goals >= WorldNews.ManyGoals
                ? WorldNews.Haul(h.Player, h.Club, (int)h.Goals, game.Opponent, game.For, game.Against)
                : WorldNews.Made(h.Player, h.Club, (int)h.Assists, game.Opponent),
                h.Fixture, Haul: true, yours, h.Player, (int)h.Goals, (int)h.Assists);
        }
    }

    /// <summary>
    /// One story as its card draws it: the match it came from, both sides, and what kind of news
    /// it is — a beating, a shock, or one man's afternoon.
    /// </summary>
    object? ResultCard(Story s)
    {
        var f = _conn.Rows<(long Home, long Away, long? Hg, long? Ag)>(
            "SELECT home_club_id, away_club_id, home_goals, away_goals FROM fixture WHERE id = @id", new { id = s.Fixture }).FirstOrDefault();
        if (f.Hg is not { } hg || f.Ag is not { } ag) return null;
        var (competition, _) = CardCompetitionOf(s.Fixture);
        var home = CardClubOf(f.Home);
        var label = s.Label ?? (s.Haul ? (s.Goals >= WorldNews.ManyGoals ? (s.Goals == 3 ? "Hat-trick" : $"{s.Goals} goals") : $"{s.Assists} assists")
            : Math.Abs(hg - ag) >= 4 ? "Thrashing" : s.Cup ? "Cup shock" : "Upset");
        return new
        {
            fixtureId = s.Fixture, home, away = CardClubOf(f.Away), homeGoals = hg, awayGoals = ag,
            competition, country = home.Country, label, text = s.Text, yours = s.Yours,
            haul = s.Haul ? new { name = s.Player, goals = s.Goals, assists = s.Assists } : null,
        };
    }

    /// <summary>
    /// The runs the day's results started counting or brought to an end, for clubs you would have
    /// heard of. Their results over the last year and a bit are read in one go through the date
    /// index — a run longer than that is rare enough to be counted short.
    /// </summary>
    IEnumerable<Story> WorldRuns(DateOnly d, long mine, long? homeNation)
    {
        var sides = _conn.Rows<(long Fixture, long Club, double Strength, long? Nation, string Name, long Opponent)>("""
            SELECT f.id, f.home_club_id, s.strength, c.nation_id, c.name, f.away_club_id FROM fixture f
            JOIN club c ON c.id = f.home_club_id JOIN career_strength s ON s.club_id = f.home_club_id
            WHERE f.date = @day AND f.home_goals IS NOT NULL AND c.parent_club_id IS NULL AND f.international_id IS NULL
            UNION ALL
            SELECT f.id, f.away_club_id, s.strength, c.nation_id, c.name, f.home_club_id FROM fixture f
            JOIN club c ON c.id = f.away_club_id JOIN career_strength s ON s.club_id = f.away_club_id
            WHERE f.date = @day AND f.home_goals IS NOT NULL AND c.parent_club_id IS NULL AND f.international_id IS NULL
            """, new { day = Iso(d) })
            .Where(x => x.Club != mine)
            .Select(x => (x.Fixture, x.Club, x.Name, x.Opponent, Standing: Standing(x.Strength), Yours: homeNation != null && x.Nation == homeNation))
            .Where(x => WorldNews.WorthWatching(x.Standing, x.Standing, x.Yours))
            .ToList();
        if (sides.Count == 0) yield break;
        var clubs = sides.Select(x => x.Club).ToHashSet();
        var played = _conn.Rows<(long Id, long Home, long Away, long Hg, long Ag)>($"""
            SELECT id, home_club_id, away_club_id, home_goals, away_goals FROM fixture f
            WHERE f.date > @from AND f.date <= @day AND f.home_goals IS NOT NULL AND {NotFriendly("f")} AND f.international_id IS NULL
              AND (f.home_club_id IN (SELECT value FROM json_each(@ids)) OR f.away_club_id IN (SELECT value FROM json_each(@ids)))
            ORDER BY f.date, f.id
            """, new { from = Iso(d.AddDays(-430)), day = Iso(d), ids = SqlExtensions.IdList(clubs) });
        var byClub = new Dictionary<long, List<(int For, int Against)>>();
        var lastOf = new Dictionary<long, long>();
        foreach (var f in played)
        {
            lastOf[f.Home] = f.Id;
            lastOf[f.Away] = f.Id;
            if (clubs.Contains(f.Home)) (byClub.TryGetValue(f.Home, out var h) ? h : byClub[f.Home] = []).Add(((int)f.Hg, (int)f.Ag));
            if (clubs.Contains(f.Away)) (byClub.TryGetValue(f.Away, out var a) ? a : byClub[f.Away] = []).Add(((int)f.Ag, (int)f.Hg));
        }
        foreach (var x in sides)
        {
            // today's match has to be the run's latest: a friendly counts for no run
            if (!byClub.TryGetValue(x.Club, out var results) || results.Count < 2 || lastOf.GetValueOrDefault(x.Club) != x.Fixture) continue;
            var now = History.Runs(results);
            var before = History.Runs(results.Take(results.Count - 1).ToList());
            // the longest thing to say about the club today, said once
            var said = History.Kinds
                .Select(k => now[k] == 0 && History.WorldEndIsNews(k, before[k])
                    ? (Kind: k, Length: before[k], Ended: true)
                    : History.WorldMilestone(k, now[k]) ? (Kind: k, Length: now[k], Ended: false) : (Kind: k, Length: 0, Ended: false))
                .Where(s => s.Length > 0)
                .OrderByDescending(s => s.Ended).ThenByDescending(s => s.Length).FirstOrDefault();
            if (said.Length == 0) continue;
            var opponent = ClubName(x.Opponent);
            yield return new Story(History.RunWeight(said.Length, said.Ended, x.Standing),
                said.Ended ? History.Ended(said.Kind, x.Name, said.Length, opponent) : History.Reached(said.Kind, x.Name, said.Length),
                x.Fixture, Haul: false, x.Yours,
                Label: said.Ended ? "Run over" : History.Line(said.Kind, said.Length));
        }
    }

    /// <summary>
    /// A boy scoring on his first appearance in senior football. Everybody's season is kept at
    /// every club (player_season), so a first appearance anywhere is a total of one; and only a
    /// made-up boy, or a real one too young to have played before the career, can be making his.
    /// </summary>
    IEnumerable<Story> DebutGoals(DateOnly d, long mine, long? homeNation)
    {
        var began = DateOnly.Parse(CareerBegan());
        var boys = _conn.Rows<(string Player, string Birth, long Generated, string Club, long ClubId, long Goals, long Fixture,
                               double Strength, long? Nation, long Apps)>($"""
            SELECT p.name, p.birth_date, coalesce(p.generated, 0), cl.name, m.club_id, m.goals, m.fixture_id, s.strength, cl.nation_id,
                   (SELECT sum(apps) FROM player_season x WHERE x.player_id = m.player_id)
            FROM player_match m
            JOIN fixture f ON f.id = m.fixture_id
            JOIN player p ON p.id = m.player_id
            JOIN club cl ON cl.id = m.club_id
            JOIN career_strength s ON s.club_id = m.club_id
            WHERE f.date = @day AND m.club_id <> @mine AND cl.parent_club_id IS NULL AND m.goals > 0
              AND {NotFriendly("f")} AND f.international_id IS NULL
            """, new { day = Iso(d), mine });
        foreach (var b in boys)
        {
            if (b.Apps != 1) continue;
            var age = PlayerItem.AgeAt(b.Birth, d);
            if (age > History.Youngster) continue;
            if (b.Generated == 0 && PlayerItem.AgeAt(b.Birth, began) > History.UnplayedBefore) continue;
            var standing = Standing(b.Strength);
            var yours = homeNation != null && b.Nation == homeNation;
            if (!WorldNews.WorthWatching(standing, standing, yours)) continue;
            if (Against(b.Fixture, b.ClubId) is not { } game) continue;
            yield return new Story(History.DebutGoalWeight(age, standing),
                $"{b.Player}, {age}, scored {(b.Goals > 1 ? TimesWord(b.Goals) : "")}{(b.Goals > 1 ? " " : "")}on his debut for {b.Club} against {game.Opponent} ({game.For}–{game.Against}).",
                b.Fixture, Haul: true, yours, b.Player, (int)b.Goals, 0, Label: "Debut goal");
        }
    }

    static string TimesWord(long n) => n switch { 2 => "twice", 3 => "three times", 4 => "four times", _ => $"{n} times" };

    /// <summary>Who they played and what it finished, from the fixture the haul was in.</summary>
    (string Opponent, int For, int Against)? Against(long fixtureId, long club)
    {
        var f = _conn.Rows<(long Home, long Away, long? HomeGoals, long? AwayGoals, string Hn, string An)>("""
            SELECT f.home_club_id, f.away_club_id, f.home_goals, f.away_goals, h.name, a.name
            FROM fixture f JOIN club h ON h.id = f.home_club_id JOIN club a ON a.id = f.away_club_id
            WHERE f.id = @fixtureId
            """, new { fixtureId }).FirstOrDefault();
        if (f.HomeGoals is not { } hg || f.AwayGoals is not { } ag) return null;
        return f.Home == club ? (f.An, (int)hg, (int)ag) : (f.Hn, (int)ag, (int)hg);
    }
}
