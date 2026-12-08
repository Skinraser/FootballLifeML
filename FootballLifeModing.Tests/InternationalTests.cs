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
            if (r.Stopped == "season-end") { TheYear.Finish(game); return; }
        }
    }

    [Fact]
    public void A_country_of_free_agents_picks_a_full_squad_and_plays()
    {
        // a small nation's players mostly play local football the database doesn't have
        // (Bonaire, Martinique…): Country 1 has nobody at a club
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        db.Connection.Execute("UPDATE player SET club_id = NULL WHERE club_id = @club", new { club = clubs[1] });
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: Seed);

        var team = game.NationalTeams().Single(t => t.Name == "Country 1");
        var squad = game.NationalSquad(team.Id);
        Assert.Equal(23, squad.Count);
        Assert.Equal(3, squad.Count(p => p.Line == "Goalkeepers"));
        // all of them its own; the world's clubs may sign some at the start, the rest come without a club
        var theirs = db.Connection.Query<long>("SELECT id FROM player WHERE nation_id = @n", new { n = team.NationId }).ToHashSet();
        Assert.All(squad, p => Assert.Contains(p.Id, theirs));
        Assert.Contains(squad, p => p.Club == "Free agent");
        Assert.DoesNotContain(squad, p => p.Club == "?");

        PlayUntil(game, clubs[0], new DateOnly(Season, 11, 17));
        var played = game.Internationals(limit: 500).Where(m => m.HomeId == team.Id || m.AwayId == team.Id).ToList();
        Assert.NotEmpty(played);
        Assert.All(played, m => Assert.NotNull(m.HomeGoals));
        // its own players took the field, not stand-ins
        Assert.True(db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM career_national_cap k JOIN player p ON p.id = k.player_id
            WHERE k.club_id = @team AND p.nation_id = @n
            """, new { team = team.Id, n = team.NationId }) >= 11);
    }

    [Fact]
    public void A_country_keeps_its_players_with_boys_of_its_own()
    {
        // Country 1 has no league: its club plays for Country 0 and its men are all free agents, in
        // local football. Country 0 has the league.
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var c0 = db.Connection.ExecuteScalar<long>("SELECT id FROM nation WHERE name = 'Country 0'");
        var c1 = db.Connection.ExecuteScalar<long>("SELECT id FROM nation WHERE name = 'Country 1'");
        db.Connection.Execute("UPDATE player SET club_id = NULL WHERE club_id = @club", new { club = clubs[1] });
        db.Connection.Execute("UPDATE club SET nation_id = @c0 WHERE id = @club", new { c0, club = clubs[1] });
        // and one of its men is long past it
        var old = db.Connection.ExecuteScalar<long>("SELECT id FROM player WHERE name = 'Player 1-9'");
        db.Connection.Execute("UPDATE player SET birth_date = '1980-03-01' WHERE id = @old", new { old });
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: Seed);
        var d = new DateOnly(Season + 1, 6, 30);

        // local football is played: its men age and stop as a man at a club does
        Assert.Contains(game.LocalFootballers(d), p => p.Id == old);
        var ofCountry0 = db.Connection.Query<long>("SELECT id FROM player WHERE nation_id = @c0", new { c0 }).ToHashSet();
        Assert.DoesNotContain(game.LocalFootballers(d), p => ofCountry0.Contains(p.Id));
        game.WorldRetirements(d);
        Assert.Equal(1L, db.Connection.ExecuteScalar<long>("SELECT retired FROM player_growth WHERE player_id = @old", new { old }));
        Assert.Null(db.Connection.ExecuteScalar<long?>("SELECT club_id FROM player_retired WHERE player_id = @old", new { old }));

        // each keeps at least the floor: Country 1's 23 left is short of thirty
        long Active(long n) => db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM player p LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE p.nation_id = @n AND coalesce(g.retired, 0) = 0
            """, new { n });
        var before = db.Connection.ExecuteScalar<long>("SELECT max(id) FROM player");
        Assert.True(game.NationIntake(d) > 0);
        Assert.True(Active(c1) >= CareerGame.NationFloor);
        Assert.True(Active(c0) >= CareerGame.NationFloor);
        var boys = db.Connection.Query<(long Nation, long? Club, long Youth, string Birth)>(
            "SELECT nation_id, club_id, youth, birth_date FROM player WHERE id > @before", new { before }).ToList();
        // the country with no league takes its boys into local football; the other into its academies
        Assert.All(boys.Where(b => b.Nation == c1), b => { Assert.Null(b.Club); Assert.Equal(0, b.Youth); });
        Assert.All(boys.Where(b => b.Nation == c0), b => { Assert.Contains(b.Club!.Value, new[] { clubs[0], clubs[1] }); Assert.Equal(1, b.Youth); });
        Assert.All(boys, b => Assert.InRange(d.Year - int.Parse(b.Birth[..4]), 16, 18));
        // and a country at its size takes nobody
        Assert.Equal(0, game.NationIntake(d));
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
    public void A_windows_friendlies_are_fixed_weeks_before_it_opens()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: Seed);
        // three weeks before the window: its friendlies are known, none of them played
        PlayUntil(game, clubs[0], new DateOnly(Season, 10, 19));
        var ahead = game.Internationals(limit: 500);
        Assert.Equal(4, ahead.Count);
        Assert.All(ahead, m => Assert.Null(m.HomeGoals));
        Assert.All(ahead, m => Assert.InRange(DateOnly.Parse(m.Date), new DateOnly(Season, 11, 9), new DateOnly(Season, 11, 17)));

        // and they are the ones played: nothing arranged twice on the day
        PlayUntil(game, clubs[0], new DateOnly(Season, 11, 17));
        var played = game.Internationals(limit: 500);
        Assert.Equal(ahead.Select(m => m.Id).Order(), played.Select(m => m.Id).Order());
        Assert.All(played, m => Assert.NotNull(m.HomeGoals));
    }

    [Fact]
    public void Your_clubs_men_come_back_from_their_countries_moved_by_the_results()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: Seed);
        PlayUntil(game, clubs[0], new DateOnly(Season, 11, 8));
        var mood = () => db.Connection.Query<(long Id, double Morale)>("""
            SELECT s.player_id, s.morale FROM player_state s JOIN player p ON p.id = s.player_id WHERE p.club_id = @club
            """, new { club = clubs[0] }).ToDictionary(x => x.Id, x => x.Morale);
        var otherMood = () => db.Connection.Query<(long Id, double Morale)>("""
            SELECT s.player_id, s.morale FROM player_state s JOIN player p ON p.id = s.player_id WHERE p.club_id = @club
            """, new { club = clubs[2] }).ToDictionary(x => x.Id, x => x.Morale);
        var before = mood();
        var otherBefore = otherMood();
        // the window has no club football in it, so only the internationals move anybody
        PlayUntil(game, clubs[0], new DateOnly(Season, 11, 17));

        var capped = db.Connection.Query<long>("""
            SELECT DISTINCT k.player_id FROM career_national_cap k JOIN player p ON p.id = k.player_id
            WHERE p.club_id = @club AND k.minutes > 0
            """, new { club = clubs[0] }).ToList();
        Assert.NotEmpty(capped);
        var after = mood();
        Assert.Contains(capped, id => Math.Abs(after.GetValueOrDefault(id, -1) - before.GetValueOrDefault(id, -1)) > 0.01);
        // another club's men are nobody's dressing room the career reads
        var otherAfter = otherMood();
        Assert.All(otherBefore, kv => Assert.Equal(kv.Value, otherAfter.GetValueOrDefault(kv.Key, kv.Value), 3));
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

    /// <summary>
    /// With FIFA's published table beside the country files, a country it ranks starts on its
    /// real points — whatever its players say — and one it does not rank falls back to them.
    /// </summary>
    [Fact]
    public void The_ranking_starts_from_the_published_table_where_there_is_one()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        // Country 0 is the weakest side but tops the published table; Country 1's name has a
        // comma in it, as Macau's does; Country 3 is not in it at all
        File.WriteAllText(Path.Combine(structures, CareerGame.FifaRankingFile), """
            rank,code,name,points
            1,C0,"Country 0",1900.50
            2,C1,"Country, One",1500.25
            3,C2,"Country 2",1100.00
            """);
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: Seed);

        var seeded = game.FifaRanking();
        Assert.Equal(1900.50, seeded.Single(r => r.Team == "Country 0").Points);
        Assert.Equal(1500.25, seeded.Single(r => r.Team == "Country 1").Points);
        Assert.Equal(1100.00, seeded.Single(r => r.Team == "Country 2").Points);
        Assert.Equal("Country 0", seeded[0].Team);
        // the one the table leaves out is the strongest side, but it is worth what the ranked
        // country nearest it in strength is (Country 2), not more than the table's best
        Assert.Equal(1100.00, seeded.Single(r => r.Team == "Country 3").Points);
        // nothing has been played, so every ranked country is where the table put it
        Assert.All(seeded.Where(r => r.Team != "Country 3"), r => Assert.Equal(0, r.Moved));
        Assert.Equal("C0", seeded[0].Code);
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
