using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// A club and its reserve sides are one club (docs/b-team-plan.md): one wallet, one market, one
/// rule for who may play where, and moves between the sides that are not transfers.
/// </summary>
public class BTeamTests
{
    static int Season => SplitSeasonTests.Season;

    /// <summary>
    /// The two-flight world, with the second flight's first club the B team of the top flight's
    /// first (yours) and its second club the B team of the top flight's second (the world's).
    /// </summary>
    static (TempDir Tmp, WorldDb Db, CareerGame Game, long Mine, long MyB, long Theirs, long TheirB) Families()
    {
        var (tmp, db, structures, top) = SplitSeasonTests.World(Season, null);
        var second = db.Connection.Query<long>(
            "SELECT id FROM club WHERE competition_id = (SELECT id FROM competition WHERE name = 'Second Flight') ORDER BY id").ToList();
        db.Connection.Execute("UPDATE club SET parent_club_id = @parent WHERE id = @reserve", new { parent = top[0], reserve = second[0] });
        db.Connection.Execute("UPDATE club SET parent_club_id = @parent WHERE id = @reserve", new { parent = top[1], reserve = second[1] });
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 5);
        return (tmp, db, game, top[0], second[0], top[1], second[1]);
    }

    static void RunTo(CareerGame game, string date)
    {
        for (var i = 0; i < 400 && string.CompareOrdinal(game.Info().Date!, date) < 0; i++) game.SimulateTo(date);
    }

    [Fact]
    public void The_age_rule_is_read_on_the_seasons_first_of_January()
    {
        Assert.Equal(new DateOnly(2027, 1, 1), ReserveTeams.AgeDay(new DateOnly(2026, 8, 1)));
        Assert.Equal(new DateOnly(2027, 1, 1), ReserveTeams.AgeDay(new DateOnly(2027, 3, 1)));
        Assert.True(ReserveTeams.UnderLimit(22));
        Assert.False(ReserveTeams.UnderLimit(23));
        Assert.True(ReserveTeams.SitsOut(started: true, minutes: 10));
        Assert.True(ReserveTeams.SitsOut(started: false, minutes: 46));
        Assert.False(ReserveTeams.SitsOut(started: false, minutes: 45));
    }

    [Fact]
    public void A_reserve_side_keeps_no_money_and_signs_nobody()
    {
        var (tmp, db, game, mine, myB, theirs, theirB) = Families();
        using var _t = tmp;
        using var _d = db;
        RunTo(game, $"{Season}-09-15");

        foreach (var side in new[] { myB, theirB })
        {
            var row = db.Connection.QuerySingle<(long Balance, long Bill, long Budget)>(
                "SELECT balance, wage_bill, transfer_budget FROM career_club WHERE club_id = @side", new { side });
            Assert.Equal((0L, 0L, 0L), row);
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM transfer WHERE to_club_id = @side", new { side }));
            Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM loan WHERE club_id = @side", new { side }));
        }
        // the first team's books carry the B team's wages
        var f = game.Finance(mine);
        Assert.True(f.ReserveWages > 0);
        Assert.True(f.WageBill > f.ReserveWages);
    }

    [Fact]
    public void A_young_man_moves_down_and_back_up_on_any_day_with_the_same_contract()
    {
        var (tmp, db, game, mine, myB, _, _) = Families();
        using var _t = tmp;
        using var _d = db;
        RunTo(game, $"{Season}-10-10");
        var day = DateOnly.Parse(game.Info().Date!);
        var young = db.Connection.Query<(long Id, string Birth)>("SELECT id, birth_date FROM player WHERE club_id = @mine AND youth = 0", new { mine })
            .First(p => CareerGame.UnderAgeLimit(p.Birth, day)).Id;
        var wage = db.Connection.ExecuteScalar<long?>("SELECT wage FROM contract WHERE player_id = @young", new { young });

        var preview = game.SideMove(young);
        Assert.Equal(myB, preview.ToId);
        Assert.True(preview.Down);
        Assert.True(preview.Now);
        Assert.Null(preview.Blocked);

        game.MoveSide(young, myB);
        Assert.Equal(myB, db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @young", new { young }));
        Assert.Equal(wage, db.Connection.ExecuteScalar<long?>("SELECT wage FROM contract WHERE player_id = @young", new { young }));
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM transfer WHERE player_id = @young", new { young }));
        // he is still yours, and shows in the B team's squad with its marks
        Assert.True(game.Player(young).Yours);
        var row = game.SquadAsSeen(myB).Single(r => r.Id == young);
        Assert.False(row.OverAge);

        var back = game.SideMove(young);
        Assert.Equal(mine, back.ToId);
        Assert.False(back.Down);
        game.MoveSide(young, mine);
        Assert.Equal(mine, db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @young", new { young }));
    }

    [Fact]
    public void An_over_age_man_moves_only_in_a_window()
    {
        var (tmp, db, game, mine, myB, _, _) = Families();
        using var _t = tmp;
        using var _d = db;
        RunTo(game, $"{Season}-10-10");
        var day = DateOnly.Parse(game.Info().Date!);
        var old = db.Connection.Query<(long Id, string Birth)>("SELECT id, birth_date FROM player WHERE club_id = @mine AND youth = 0", new { mine })
            .First(p => !CareerGame.UnderAgeLimit(p.Birth, day)).Id;
        var view = game.SideMove(old, myB);
        Assert.False(view.Now);
        Assert.NotNull(view.Blocked);
        Assert.Throws<InvalidOperationException>(() => game.MoveSide(old, myB));
    }

    [Fact]
    public void A_B_man_named_for_the_first_team_plays_for_it_without_moving()
    {
        var (tmp, db, game, mine, myB, _, _) = Families();
        using var _t = tmp;
        using var _d = db;
        RunTo(game, $"{Season}-10-10");
        var day = DateOnly.Parse(game.Info().Date!);
        // the B team's best young man, named up front on the sheet
        var young = db.Connection.Query<(long Id, string Birth, long Level)>(
                "SELECT id, birth_date, level FROM player WHERE club_id = @myB AND youth = 0 ORDER BY level DESC", new { myB })
            .First(p => CareerGame.UnderAgeLimit(p.Birth, day)).Id;
        var sheet = game.Tactics()!;
        Assert.Contains(sheet.Bench, r => r.Id == young && r.ClubId == myB);
        var players = sheet.Slots.Select(s => s.Player?.Id).ToList();
        players[^1] = young;
        game.SetTactics(sheet.Formation, players);
        Assert.Equal(young, game.Tactics()!.Slots[^1].Player?.Id);

        // the first team's next match
        for (var guard = 0; guard < 60; guard++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(mine) is { } fixture)
            {
                var f = db.Connection.QuerySingle<(long Home, long Away)>("SELECT home_club_id, away_club_id FROM fixture WHERE id = @fixture", new { fixture });
                if (f.Home != mine && f.Away != mine) continue;
                game.Simulate(fixture);
                Assert.Equal(mine, db.Connection.ExecuteScalar<long>(
                    "SELECT club_id FROM player_match WHERE fixture_id = @fixture AND player_id = @young", new { fixture, young }));
                Assert.Equal(myB, db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @young", new { young }));
                Assert.Equal(1, db.Connection.ExecuteScalar<long>(
                    "SELECT count(*) FROM career_family_played WHERE player_id = @young AND club_id = @mine", new { young, mine }));
                return;
            }
        }
        Assert.Fail("no match of the first team came");
    }

    [Fact]
    public void A_man_who_played_for_the_first_team_sits_out_the_B_match_and_three_over_age_men_play()
    {
        var (tmp, db, game, mine, myB, _, _) = Families();
        using var _t = tmp;
        using var _d = db;
        var day = DateOnly.Parse(game.Info().Date!);
        var squad = game.Squad(myB, day);
        var young = squad.First(p => CareerGame.UnderAgeLimit(db.Connection.ExecuteScalar<string>("SELECT birth_date FROM player WHERE id = @id", new { id = p.Id })!, day));
        db.Connection.Execute("INSERT INTO career_family_played (player_id, date, club_id, started, minutes) VALUES (@id, @date, @mine, 0, 60)",
            new { id = young.Id, date = day.AddDays(-1).ToString("yyyy-MM-dd"), mine });

        var squads = new Dictionary<long, List<SquadPlayer>> { [myB] = squad.ToList() };
        game.WithFamilies(squads, day, [myB]);
        var list = squads[myB];
        Assert.False(list.Single(p => p.Id == young.Id).Available);
        var overAge = list.Where(p => !CareerGame.UnderAgeLimit(db.Connection.ExecuteScalar<string>("SELECT birth_date FROM player WHERE id = @id", new { id = p.Id })!, day)).ToList();
        Assert.True(overAge.Count > ReserveTeams.OverAgeMen);
        Assert.Equal(ReserveTeams.OverAgeMen, overAge.Count(p => p.Available));
    }

    [Fact]
    public void The_worlds_clubs_send_their_spare_young_men_down()
    {
        var (tmp, db, game, _, _, theirs, theirB) = Families();
        using var _t = tmp;
        using var _d = db;
        var day = DateOnly.Parse(game.Info().Date!);
        // four more young men at the world's first team, weaker than all of its own
        var nation = db.Connection.ExecuteScalar<long>("SELECT nation_id FROM club WHERE id = @theirs", new { theirs });
        var added = new List<long>();
        for (var i = 0; i < 4; i++)
        {
            var values = new Dictionary<string, object?>
            {
                ["name"] = $"Spare {i}", ["birth_date"] = $"{day.Year - 19}-03-01", ["nation_id"] = nation, ["club_id"] = theirs,
                ["registered_position"] = 9L, ["height"] = 180L, ["weight"] = 75L,
            };
            foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = 45L;
            using var tx = db.Connection.BeginTransaction();
            added.Add(db.Insert(Schemas.Player, values, tx));
            tx.Commit();
        }
        game.FamilyMoves(day);
        Assert.Equal(CareerGame.MinSquad, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM player WHERE club_id = @theirs AND youth = 0", new { theirs }));
        Assert.All(added, id => Assert.Equal(theirB, db.Connection.ExecuteScalar<long>("SELECT club_id FROM player WHERE id = @id", new { id })));
    }

    [Fact]
    public void With_the_switch_on_you_play_both_matches_of_a_shared_day_the_first_team_first()
    {
        var (tmp, db, game, mine, myB, _, _) = Families();
        using var _t = tmp;
        using var _d = db;
        game.SetYouPlay(myB, true);
        // a day both sides play
        var shared = db.Connection.Query<string>("""
            SELECT f.date FROM fixture f WHERE f.season = @season AND (f.home_club_id = @myB OR f.away_club_id = @myB)
              AND EXISTS (SELECT 1 FROM fixture g WHERE g.date = f.date AND (g.home_club_id = @mine OR g.away_club_id = @mine))
            ORDER BY f.date
            """, new { season = Season, myB, mine }).FirstOrDefault();
        Assert.NotNull(shared);
        // on to that day: Continue stops for each match of yours, and those before it are played as they come
        string DateOf(long id) => db.Connection.ExecuteScalar<string>("SELECT date FROM fixture WHERE id = @id", new { id })!;
        for (var guard = 0; guard < 400; guard++)
        {
            if (game.NextToPlay([mine, myB]) is { } next && DateOf(next) == shared && game.Info().Date == shared) break;
            if (game.NextToPlay([mine, myB]) is { } due && string.CompareOrdinal(DateOf(due), game.Info().Date!) <= 0 && DateOf(due) != shared)
                game.Simulate(due);
            else game.Continue();
        }
        Assert.Equal(shared, game.Info().Date);
        var first = game.NextToPlay([mine, myB])!.Value;
        var firstSides = db.Connection.QuerySingle<(long Home, long Away)>("SELECT home_club_id, away_club_id FROM fixture WHERE id = @first", new { first });
        Assert.True(firstSides.Home == mine || firstSides.Away == mine);
        game.Simulate(first);

        // the B team's match is still yours to play that day, not its coach's
        var b = game.NextToPlay(myB)!.Value;
        Assert.Equal(shared, db.Connection.ExecuteScalar<string>("SELECT date FROM fixture WHERE id = @b", new { b }));
        Assert.Null(db.Connection.ExecuteScalar<string?>("SELECT played_by FROM fixture WHERE id = @b", new { b }));
        game.Simulate(b);
        Assert.NotEqual("coach", db.Connection.ExecuteScalar<string?>("SELECT played_by FROM fixture WHERE id = @b", new { b }));
    }
}
