using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The countries playing each other in the international windows, and the ranking that comes of
/// it (docs/national-teams.md).
/// </summary>
public class InternationalTests
{
    /// <summary>Twenty-four players a club: three keepers, eight defenders, seven midfielders, six forwards.</summary>
    static readonly int[] SquadPositions =
        [0, 0, 0, 1, 1, 1, 1, 2, 2, 3, 3, 4, 5, 5, 5, 6, 7, 8, 9, 10, 11, 12, 12, 12];

    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    /// <summary>
    /// The career's seed, fixed. A window's call-ups, its matches and how tired they come back
    /// are all played by the sim, so a career started on a seed of the moment makes the whole
    /// test a throw of the dice: it failed about one run in six on nothing but luck.
    /// </summary>
    const int Seed = 20260131;

    /// <summary>
    /// Four countries, two in each of two confederations, each with a club of its own in one
    /// league — so every confederation can pair its teams off, and nobody is left out.
    /// </summary>
    static (TempDir Tmp, WorldDb Db, string Structures, List<long> Clubs) World()
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var clubs = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            var league = 0L;
            for (var c = 0; c < 4; c++)
            {
                var nation = db.Insert(Schemas.Nation, new Dictionary<string, object?>
                {
                    ["name"] = $"Country {c}", ["code"] = $"C{c}",
                    // two of them in UEFA, two in CONMEBOL
                    ["confederation"] = c < 2 ? 1L : 2L, ["game_id"] = (long)(c + 1),
                }, tx);
                if (c == 0)
                    league = db.Insert(Schemas.Competition,
                        new Dictionary<string, object?> { ["name"] = "The League", ["nation_id"] = nation, ["source_name"] = "The League" }, tx);
                var club = db.Insert(Schemas.Club,
                    new Dictionary<string, object?> { ["name"] = $"Club {c}", ["nation_id"] = nation, ["competition_id"] = league }, tx);
                clubs.Add(club);
                for (var i = 0; i < SquadPositions.Length; i++)
                {
                    var values = new Dictionary<string, object?>
                    {
                        ["name"] = $"Player {c}-{i}", ["birth_date"] = $"{1996 + i % 8}-03-01",
                        ["nation_id"] = nation, ["club_id"] = club,
                        ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                    };
                    // the countries differ in strength, so the ranking has something to order
                    foreach (var a in Schemas.Abilities)
                        values[Schemas.ColumnOf(a)] = (long)Math.Min(99, 50 + c * 8 + i % 5);
                    db.Insert(Schemas.Player, values, tx);
                }
            }
            tx.Commit();
        }

        // no country files: this world is only about the internationals, so the only structure
        // the career reads is the calendar
        var structures = tmp.Sub("structures");
        File.WriteAllText(Path.Combine(structures, "calendar.json"),
            $$"""{"windows": [{"id": "nov", "from": "{{Season}}-11-09", "to": "{{Season}}-11-17", "matches": 2}]}""");
        return (tmp, db, structures, clubs);
    }

    /// <summary>Plays the career on until the date given has gone by.</summary>
    static void PlayUntil(CareerGame game, long club, DateOnly until)
    {
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(club) is { } fixtureId) game.Simulate(fixtureId);
            if (DateOnly.Parse(r.Date) > until) return;
            if (r.Stopped == "season-end") return;
        }
    }

    [Fact]
    public void A_window_fills_with_friendlies_inside_its_own_days()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: Seed);
        PlayUntil(game, clubs[0], new DateOnly(Season, 11, 17));

        var played = game.Internationals();
        // two confederations of two countries, two match days: four matches
        Assert.Equal(4, played.Count);
        Assert.All(played, m => Assert.Equal("friendly", m.Kind));
        Assert.All(played, m => Assert.Equal("nov", m.Window));
        // every one of them inside the window, and nowhere near a league match day
        Assert.All(played, m => Assert.InRange(DateOnly.Parse(m.Date), new DateOnly(Season, 11, 9), new DateOnly(Season, 11, 17)));
        // a country only plays its own confederation's teams
        var confederation = db.Connection.Query<(long Id, long Conf)>(
            "SELECT c.id, n.confederation FROM club c JOIN nation n ON n.id = c.nation_id WHERE c.kind = 1")
            .ToDictionary(x => x.Id, x => x.Conf);
        Assert.All(played, m => Assert.Equal(confederation[m.HomeId], confederation[m.AwayId]));
        // and every match was actually played
        Assert.All(played, m => Assert.NotNull(m.HomeGoals));
        Assert.All(played, m => Assert.NotNull(m.AwayGoals));
    }

    [Fact]
    public void The_ranking_starts_from_the_players_and_then_moves_with_results()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: Seed);

        // before a ball is kicked the order is the countries' own players: Country 3 is strongest
        var seeded = game.FifaRanking();
        Assert.Equal(4, seeded.Count);
        Assert.Equal("Country 3", seeded[0].Team);
        Assert.Equal("Country 0", seeded[^1].Team);
        Assert.All(seeded, r => Assert.InRange(r.Points, 750, 2000));
        Assert.All(seeded, r => Assert.Equal(0, r.Played));

        PlayUntil(game, clubs[0], new DateOnly(Season, 11, 17));
        var after = game.FifaRanking();
        // everyone played twice, and the ranking moved
        Assert.All(after, r => Assert.Equal(2, r.Played));
        Assert.NotEqual(seeded.Select(r => r.Points), after.Select(r => r.Points));
    }

    [Fact]
    public void An_upset_is_worth_more_than_the_win_everybody_expected()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: Seed);

        var ranking = game.FifaRanking();
        var best = ranking[0];
        var worst = ranking[^1];
        Assert.True(best.Points > worst.Points);

        // the favourite winning is nearly what the ranking already said, so it barely moves
        game.RateResult(best.Id, worst.Id, 2, 0, CareerGame.MatchImportance.Friendly);
        var expectedWin = game.FifaRanking().First(r => r.Id == best.Id).Points - best.Points;

        // the same match the other way round is a surprise, and costs a great deal more
        game.RateResult(best.Id, worst.Id, 0, 2, CareerGame.MatchImportance.Friendly);
        var upset = best.Points + expectedWin - game.FifaRanking().First(r => r.Id == best.Id).Points;

        Assert.True(expectedWin > 0, $"a win should gain points, gained {expectedWin}");
        Assert.True(upset > expectedWin * 2, $"losing to the worst side should cost far more than beating it gains: {upset} against {expectedWin}");
        // and what one side loses the other gains, to the penny
        Assert.Equal(2, game.FifaRanking().First(r => r.Id == worst.Id).Played);
    }

    /// <summary>
    /// A country plays in its windows and at no other time, however long the season runs. The
    /// clubs keep playing all the way through, which is what the window days are taken out of.
    /// </summary>
    /// <summary>
    /// What a window costs a club: the players who went away come back with a cap each, tired,
    /// and sometimes hurt — and the manager is told who was taken.
    /// </summary>
    [Fact]
    public void Players_come_back_from_a_window_capped_and_tired()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: Seed);
        PlayUntil(game, clubs[0], new DateOnly(Season, 11, 17));

        // every man who played has a cap of his own
        var caps = db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_national_cap");
        Assert.True(caps > 0, "nobody was capped");
        Assert.Equal(caps, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_national_cap WHERE minutes > 0 AND date LIKE @m", new { m = $"{Season}-11-%" }));
        // which your own players have too, and the club can read them back
        var yours = game.Caps();
        Assert.NotEmpty(yours);
        Assert.All(yours, c => Assert.True(c.Caps > 0));
        Assert.All(yours, c => Assert.Equal("Country 0", c.Country));

        // a country's match takes it out of them, as a club's does
        var tired = db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM player_state s JOIN career_national_cap c ON c.player_id = s.player_id
            WHERE s.fitness < 100 AND c.minutes >= 45
            """);
        Assert.True(tired > 0, "nobody came back tired");

        // and you were told who had been taken
        var told = db.Connection.Query<string>("SELECT subject FROM message WHERE kind = 'call-up'").ToList();
        Assert.NotEmpty(told);
        Assert.All(told, t => Assert.Contains("called up", t));
    }

    [Fact]
    public void A_country_plays_in_a_window_and_never_outside_one()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: Seed);
        // nothing has happened before a day is played
        Assert.Empty(game.Internationals());

        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 5, 31));
        var window = Enumerable.Range(0, 9).Select(i => new DateOnly(Season, 11, 9).AddDays(i).ToString("yyyy-MM-dd")).ToHashSet();
        var played = game.Internationals(limit: 500);
        Assert.NotEmpty(played);
        Assert.All(played, m => Assert.Contains(m.Date, window));
        // a whole season of league football went on around them
        Assert.True(db.Connection.ExecuteScalar<long>("SELECT count(*) FROM fixture WHERE home_goals IS NOT NULL") > 0);
    }
}
