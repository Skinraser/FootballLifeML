using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A play-off written out as stages, played. Each stage says where its winners and its losers go,
/// so one bracket can knock clubs out of the division at two different rounds.
/// </summary>
public class PlayoffStagePlayTests
{
    [Fact]
    public void Each_stage_sends_its_winners_and_its_losers_where_it_says()
    {
        var season = SplitSeasonTests.Season;
        var playoff = new Playoff
        {
            Seeding = PlayoffSeeding.Seeded,
            Stages =
            [
                new PlayoffStage
                {
                    Id = "po-semi", Name = "Semi-finals", Legs = 1,
                    From = [new StageSource { Places = [5, 8] }],
                    WinnersTo = "po-final", LosersTo = "test-2",
                },
                new PlayoffStage
                {
                    Id = "po-final", Name = "Final", Legs = 1, Date = $"{season + 1}-06-02",
                    From = [new StageSource { Stage = "po-semi", Of = StageOutcome.Winners }],
                    WinnersTo = null, LosersTo = "test-2",
                },
            ],
        };
        var (tmp, db, structures, clubs) = SplitSeasonTests.World(season, null, topPlayoffs: [playoff]);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        SplitSeasonTests.PlayOut(game, clubs[0]);

        var ties = db.Connection.Query<(string Round, long Home, long? Away, long? Winner)>("""
            SELECT round, home_club_id, away_club_id, winner_club_id FROM career_cup_tie
            WHERE cup = 'test-1-po1' ORDER BY round_no, slot
            """).ToList();
        Assert.Equal(3, ties.Count);                                  // two semi-finals and a final
        Assert.All(ties, t => Assert.NotNull(t.Winner));

        var beaten = ties.Where(t => t.Away != null)
            .Select(t => t.Winner == t.Home ? t.Away!.Value : t.Home).ToList();
        var second = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Second Flight'");
        var moves = game.Moves(season);

        // all three beaten clubs go down — two at the semi-finals, one at the final
        Assert.Equal(3, beaten.Count);
        Assert.All(beaten, club => Assert.Contains(moves, m => m.ClubId == club && !m.Up && m.ToId == second));
        // and the one that won it keeps its place
        var champion = ties[^1].Winner!.Value;
        Assert.DoesNotContain(moves, m => m.ClubId == champion);
    }

    /// <summary>
    /// A reserve side never takes a place in the league its first team plays in, whichever way
    /// the place is won. The rule is the career's, not a file's: no country says it, and every
    /// country keeps it. The place goes on down the table to the best club that can take it.
    /// </summary>
    [Fact]
    public void A_reserve_side_is_left_out_of_a_play_off_that_would_promote_it()
    {
        var season = SplitSeasonTests.Season;
        var playoff = new Playoff
        {
            For = "promotion", Seeding = PlayoffSeeding.Seeded,
            Stages =
            [
                new PlayoffStage
                {
                    Id = "po-final", Name = "Final", Legs = 1, Date = $"{season + 1}-06-02",
                    From = [new StageSource { Places = [1, 2] }],
                    WinnersTo = "test-1", LosersTo = null,
                },
            ],
        };
        var (tmp, db, structures, top) = SplitSeasonTests.World(season, null, playoffs: [playoff]);
        using var _t = tmp;
        using var _d = db;

        // the second flight's strongest club is the top flight's own reserve side, so the place
        // it would win is one it cannot have (the squads are built best-last)
        var second = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE name = 'Second Flight'");
        var reserve = db.Connection.ExecuteScalar<long>(
            "SELECT id FROM club WHERE competition_id = @second ORDER BY id DESC LIMIT 1", new { second });
        db.Connection.Execute("UPDATE club SET parent_club_id = @parent WHERE id = @reserve",
            new { parent = top[0], reserve });

        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        SplitSeasonTests.PlayOut(game, top[0]);

        var drawn = db.Connection.Query<long>("""
            SELECT home_club_id FROM career_cup_tie WHERE cup = 'test-2-po1'
            UNION SELECT away_club_id FROM career_cup_tie WHERE cup = 'test-2-po1' AND away_club_id IS NOT NULL
            """).ToList();
        Assert.Equal(2, drawn.Count);
        Assert.DoesNotContain(reserve, drawn);
        Assert.DoesNotContain(game.Moves(season), m => m.ClubId == reserve);
    }
}
