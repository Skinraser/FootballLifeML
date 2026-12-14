using Dapper;
using FootballLifeModing.Data;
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
                                 string? Player = null, int Goals = 0, int Assists = 0, bool Cup = false);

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
        var label = s.Haul ? (s.Goals >= WorldNews.ManyGoals ? (s.Goals == 3 ? "Hat-trick" : $"{s.Goals} goals") : $"{s.Assists} assists")
            : Math.Abs(hg - ag) >= 4 ? "Thrashing" : s.Cup ? "Cup shock" : "Upset";
        return new
        {
            fixtureId = s.Fixture, home, away = CardClubOf(f.Away), homeGoals = hg, awayGoals = ag,
            competition, country = home.Country, label, text = s.Text, yours = s.Yours,
            haul = s.Haul ? new { name = s.Player, goals = s.Goals, assists = s.Assists } : null,
        };
    }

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
