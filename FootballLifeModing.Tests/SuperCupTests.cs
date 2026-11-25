using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The super cups: one match between last season's champions and last season's cup winners.
/// Nearly every country's file has one and until now none was ever played — <c>WorldCups</c> took
/// knockouts only — so a Community Shield existed in the structures as a competition the world
/// knew about and never staged (docs/objectives.md, CareerGame.SuperCups).
/// </summary>
public class SuperCupTests
{
    const string Shield = "test-shield";

    static int Season => WorldSeasonTests.Season;

    [Fact]
    public void The_super_cup_is_played_and_has_a_winner()
    {
        var (tmp, db, structures, _, clubs) = WorldSeasonTests.World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        // a club of the SECOND flight, so the shield is the world's to play rather than ours
        var mine = db.Connection.ExecuteScalar<long>(
            "SELECT id FROM club WHERE name = 'Second Flight 0'");
        game.Start("Manager", mine, seed: 3);
        SharedPhaseTests.PlayOut(game, mine);

        var tie = db.Connection.Rows<(long Home, long? Away, long? Winner, string? Decided)>("""
            SELECT home_club_id, away_club_id, winner_club_id, decided_by FROM career_cup_tie
            WHERE season = @season AND cup = @cup
            """, new { season = Season, cup = Shield });
        var one = Assert.Single(tie);
        Assert.NotNull(one.Away);
        Assert.NotNull(one.Winner);
        Assert.True(one.Winner == one.Home || one.Winner == one.Away, "somebody who was not playing won it");

        // and the trophy is in the cabinet, through the same route every other cup takes
        var won = db.Connection.ExecuteScalar<long?>(
            "SELECT club_id FROM career_cup_won WHERE season = @season AND cup = @cup", new { season = Season, cup = Shield });
        Assert.Equal(one.Winner, won);
    }

    [Fact]
    public void Its_two_clubs_are_the_places_the_file_names()
    {
        var (tmp, db, structures, top, clubs) = WorldSeasonTests.World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = db.Connection.ExecuteScalar<long>("SELECT id FROM club WHERE name = 'Second Flight 0'");
        game.Start("Manager", mine, seed: 3);
        SharedPhaseTests.PlayOut(game, mine);

        var sides = db.Connection.Rows<long>("""
            SELECT home_club_id FROM career_cup_tie WHERE season = @season AND cup = @cup
            UNION ALL
            SELECT away_club_id FROM career_cup_tie WHERE season = @season AND cup = @cup
            """, new { season = Season, cup = Shield });
        Assert.Equal(2, sides.Count);

        // the first place is the top flight's champions. A career's first season has no last
        // season, so the strongest squad stands in for the champions (FinalOrder) — and it is the
        // top flight's, not the second's, because that is the league the file names
        var order = game.Table(top).Select(r => r.ClubId).ToList();
        var topFlight = db.Connection.Rows<long>("SELECT id FROM club WHERE competition_id = @top", new { top }).ToHashSet();
        Assert.Contains(sides[0], topFlight);
        // and the two are never the same club: where one place would repeat the other, the file's
        // fallback takes it
        Assert.NotEqual(sides[0], sides[1]);
    }

    [Fact]
    public void A_super_cup_of_yours_is_a_match_you_play_yourself()
    {
        var (tmp, db, structures, top, _) = WorldSeasonTests.World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        // the strongest club of the top flight, which stands in for last season's champions
        var mine = db.Connection.ExecuteScalar<long>("SELECT id FROM club WHERE name = 'Top Flight 3'");
        game.Start("Manager", mine, seed: 3);

        // it arrives as a fixture of your own, not as a result the world handed you
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped != "match") continue;
            var next = game.NextToPlay(mine)!.Value;
            var cup = db.Connection.ExecuteScalar<string?>("SELECT cup FROM fixture WHERE id = @id", new { id = next });
            game.Simulate(next);
            if (cup != Shield) continue;
            var won = db.Connection.ExecuteScalar<long?>(
                "SELECT winner_club_id FROM career_cup_tie WHERE season = @season AND cup = @cup",
                new { season = Season, cup = Shield });
            Assert.NotNull(won);
            return;
        }
        Assert.Fail("the champions were never given their own super cup to play");
    }

    [Fact]
    public void Every_super_cup_in_the_real_files_has_a_day_to_be_played_on()
    {
        // a competition with no date is never staged at all — the schedulers are date-driven —
        // which is how UEFA's sat in the file unplayed. The two places it is between are no use
        // without a day to play them on.
        var countries = new StructureStore(WorldCalendarTests.RepoDir("data", "structures")).LoadAll()
            .Select(f => f.Structure).ToList();
        var domestic = countries.SelectMany(c => c.Cups.Where(cup => cup.Kind == CupKinds.SingleMatch)
            .Select(cup => (c.Name, cup))).ToList();
        Assert.NotEmpty(domestic);
        Assert.All(domestic, x =>
        {
            Assert.True(x.cup.Rounds.Count == 1, $"{x.Name}: {x.cup.Id} is one match but has {x.cup.Rounds.Count} rounds");
            Assert.False(string.IsNullOrWhiteSpace(x.cup.Rounds[0].Date), $"{x.Name}: {x.cup.Id} has no date");
            Assert.True(x.cup.Participants.Count == 2, $"{x.Name}: {x.cup.Id} is between {x.cup.Participants.Count} places");
        });

        var bodies = new BodyStore(WorldCalendarTests.RepoDir("data", "structures", "confederations")).LoadAll()
            .Select(f => f.Structure).ToList();
        var continental = bodies.SelectMany(b => b.Competitions.Where(c => c.Kind == "super_cup").Select(c => (b.Id, c))).ToList();
        Assert.NotEmpty(continental);
        Assert.All(continental, x => Assert.All(x.c.Stages, st =>
            Assert.True(st.Dates.Count > 0, $"{x.Id}: {x.c.Id} stage {st.Id} has no date, so it would never be played")));
    }

    [Fact]
    public void The_board_asks_for_the_trophy_and_judges_it()
    {
        var (tmp, db, structures, _, _) = WorldSeasonTests.World(Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        var mine = db.Connection.ExecuteScalar<long>("SELECT id FROM club WHERE name = 'Top Flight 3'");
        game.Start("Manager", mine, seed: 3);
        SharedPhaseTests.PlayOut(game, mine);

        var shield = game.Objectives().SingleOrDefault(o => o.Competition == Shield);
        Assert.NotNull(shield);
        // one match: the only thing that can be asked for is the trophy, and winning it is one
        // past the only round there is
        Assert.StartsWith("Win the", shield.Text, StringComparison.Ordinal);
        Assert.Equal(1, shield.Target);
        Assert.True(shield.Detail.Contains("One match", StringComparison.Ordinal),
            $"the ask said nothing about it being one match: '{shield.Detail}'");
        Assert.True(shield.Outcome is CareerGame.ObjectiveOutcomes.Met or CareerGame.ObjectiveOutcomes.Missed,
            $"the super cup was never judged: '{shield.Outcome}'");

        var won = db.Connection.ExecuteScalar<long?>(
            "SELECT club_id FROM career_cup_won WHERE season = @season AND cup = @cup", new { season = Season, cup = Shield });
        Assert.Equal(won == mine ? CareerGame.ObjectiveOutcomes.Met : CareerGame.ObjectiveOutcomes.Missed, shield.Outcome);
    }
}
