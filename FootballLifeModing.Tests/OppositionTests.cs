using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// Reading the other side (docs/opposition.md). Every match in the world is played by the real
/// engine and leaves possession, shots, corners, fouls and expected goals behind it, and almost
/// none of it was ever read back: you walked into a match knowing the other club's name.
/// </summary>
public class OppositionTests
{
    // ---- what a report says, without a world around it ----

    [Fact]
    public void What_your_people_can_tell_you_depends_on_who_you_employ()
    {
        Assert.Equal(Depth.Thin, Opposition.DepthOf(0));
        Assert.Equal(Depth.Thin, Opposition.DepthOf(29));
        Assert.Equal(Depth.Fair, Opposition.DepthOf(30));
        Assert.Equal(Depth.Fair, Opposition.DepthOf(64));
        Assert.Equal(Depth.Full, Opposition.DepthOf(65));
        Assert.Equal(Depth.Full, Opposition.DepthOf(99));
        Assert.All(new[] { Depth.Thin, Depth.Fair, Depth.Full },
            d => Assert.False(string.IsNullOrWhiteSpace(Opposition.Says(d))));
    }

    [Fact]
    public void Instructions_are_read_back_as_a_sentence_about_what_they_do()
    {
        var park = new TeamPlan(Mentality.VeryDefensive, Pressing.Low, DefensiveLine.Deep, Tempo.Slow,
            TeamWidth.Narrow, PassingStyle.Direct, Counter: true);
        var said = Opposition.Read(park);
        Assert.Contains("defend in numbers", said, StringComparison.Ordinal);
        Assert.Contains("the line is deep", said, StringComparison.Ordinal);
        Assert.Contains("break on you", said, StringComparison.Ordinal);

        // and a side set up the other way does not read the same
        var go = new TeamPlan(Mentality.VeryAttacking, Pressing.High, DefensiveLine.High, Tempo.Fast,
            TeamWidth.Wide, PassingStyle.Short);
        var other = Opposition.Read(go);
        Assert.Contains("throw everybody forward", other, StringComparison.Ordinal);
        Assert.Contains("the line is high", other, StringComparison.Ordinal);
        Assert.DoesNotContain("break on you", other, StringComparison.Ordinal);
    }

    [Fact]
    public void The_verdict_is_drawn_from_the_numbers_and_not_from_how_good_they_are()
    {
        var plan = new TeamPlan();
        // scoring far more than the chances have been worth is the one thing a table cannot say
        var lucky = Opposition.Verdict(plan, scored: 2.1, xgFor: 1.1, conceded: 1.0, xgAgainst: 1.0,
            possession: 50, foulsPerGame: 10, form: "WWWWW");
        Assert.Contains(lucky, s => s.Contains("more than their chances deserve", StringComparison.Ordinal));
        Assert.Contains(lucky, s => s.Contains("on a run", StringComparison.Ordinal));

        var wasteful = Opposition.Verdict(plan, 0.8, 1.9, 1.0, 1.0, 50, 10, "LLLLL");
        Assert.Contains(wasteful, s => s.Contains("Somebody is missing them", StringComparison.Ordinal));
        Assert.Contains(wasteful, s => s.Contains("lost three in a row", StringComparison.Ordinal));

        // a keeper standing on his head, against a defence being punished
        Assert.Contains(Opposition.Verdict(plan, 1, 1, 0.6, 1.6, 50, 10, ""),
            s => s.Contains("keeper has been", StringComparison.Ordinal));
        Assert.Contains(Opposition.Verdict(plan, 1, 1, 1.8, 1.0, 50, 10, ""),
            s => s.Contains("punished", StringComparison.Ordinal));

        // and a side that is doing exactly what its chances deserve gets no luck sentence at all
        var fair = Opposition.Verdict(plan, 1.3, 1.3, 1.2, 1.2, 50, 10, "WDLWD");
        Assert.DoesNotContain(fair, s => s.Contains("deserve", StringComparison.Ordinal));
        Assert.DoesNotContain(fair, s => s.Contains("keeper", StringComparison.Ordinal));
    }

    [Fact]
    public void Who_keeps_the_ball_and_who_fouls_is_said_only_when_it_is_true()
    {
        var plan = new TeamPlan();
        Assert.Contains(Opposition.Verdict(plan, 1, 1, 1, 1, 61, 10, ""),
            s => s.Contains("They will have the ball", StringComparison.Ordinal));
        Assert.Contains(Opposition.Verdict(plan, 1, 1, 1, 1, 41, 10, ""),
            s => s.Contains("do not want the ball", StringComparison.Ordinal));
        Assert.DoesNotContain(Opposition.Verdict(plan, 1, 1, 1, 1, 50, 10, ""),
            s => s.Contains("the ball", StringComparison.Ordinal));
        Assert.Contains(Opposition.Verdict(plan, 1, 1, 1, 1, 50, 16, ""),
            s => s.Contains("There will be set pieces", StringComparison.Ordinal));
    }

    // ---- against a world that has actually played some football ----

    /// <summary>
    /// A career far enough into a season that the other clubs have a record to read, and not so
    /// far that the season is over: this world plays a whole one in about 130 steps, so counting
    /// steps is no way to stop in the middle of it.
    /// </summary>
    static (TempDir Tmp, WorldDb Db, CareerGame Game, long Mine) Played(int matches = 3)
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        var game = new CareerGame(db, structures);
        var mine = clubs[0];
        game.Start("Manager", mine, seed: 3);
        for (var i = 0; i < 400; i++)
        {
            if (db.Connection.ExecuteScalar<long>("""
                    SELECT count(*) FROM fixture WHERE home_goals IS NOT NULL
                      AND (home_club_id = @club OR away_club_id = @club)
                    """, new { club = mine }) >= matches
                && game.NextToPlay(mine) != null) break;
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match" && game.NextToPlay(mine) is { } next) game.Simulate(next);
        }
        Assert.True(game.NextToPlay(mine) != null,
            "the harness ran the season out before anybody had a match left to be scouted for");
        return (tmp, db, game, mine);
    }

    [Fact]
    public void A_report_reads_the_season_the_other_club_has_actually_had()
    {
        var (tmp, db, game, mine) = Played();
        using (tmp)
        using (db)
        {
            var next = game.NextToPlay(mine);
            var where = game.Current!.Date;
            Assert.True(next != null, $"no next match at {where}");
            var r = game.Opposition();
            Assert.True(r != null, $"fixture {next} gave no report at {where}");
            Assert.NotEqual(mine, r!.ClubId);
            Assert.False(string.IsNullOrWhiteSpace(r.Club));
            Assert.False(string.IsNullOrWhiteSpace(r.Manager));
            Assert.False(string.IsNullOrWhiteSpace(r.Says));

            // the numbers are measured, not invented: they have to agree with the fixtures
            if (r.Numbers is { Matches: > 0 } n)
            {
                var played = db.Connection.ExecuteScalar<long>("""
                    SELECT count(*) FROM fixture
                    WHERE season = @season AND home_goals IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
                      AND id IN (SELECT fixture_id FROM match_stats)
                    """, new { season = game.Current!.SeasonYear, club = r.ClubId });
                Assert.Equal((int)played, n.Matches);
                Assert.InRange(n.Possession, 1, 99);
                Assert.True(n.XgFor > 0, "a season of football with no chances in it");
                Assert.True(n.Scored >= 0 && n.Conceded >= 0);
            }
        }
    }

    [Fact]
    public void A_better_scouting_department_tells_you_more()
    {
        var (tmp, db, game, mine) = Played();
        using (tmp)
        using (db)
        {
            db.Connection.Execute("DELETE FROM staff WHERE club_id = @club AND role = @role",
                new { club = mine, role = StaffRole.Scout });
            db.Connection.Execute("UPDATE staff SET quality = 5 WHERE club_id = @club", new { club = mine });
            game.ForgetStaff();
            var thin = game.Opposition()!;
            Assert.Equal("thin", thin.Depth);
            Assert.Null(thin.Shape);
            Assert.Null(thin.Instructions);
            Assert.Null(thin.Numbers);
            Assert.Empty(thin.Danger);
            Assert.Empty(thin.LikelyXi);
            // the table is the table: anybody can read that much
            Assert.False(string.IsNullOrWhiteSpace(thin.Form) && thin.Played == 0);

            db.Connection.Execute("""
                INSERT INTO staff (name, nation_id, role, quality, wage, born, club_id, contract_ends)
                VALUES ('Best Scout', NULL, 'scout', 95, 1000, 1975, @club, '2030-06-30')
                """, new { club = mine });
            game.ForgetStaff();
            var full = game.Opposition()!;
            Assert.Equal("full", full.Depth);
            Assert.False(string.IsNullOrWhiteSpace(full.Shape));
            Assert.False(string.IsNullOrWhiteSpace(full.Instructions));
            Assert.NotNull(full.Numbers);
            Assert.NotEmpty(full.LikelyXi);
            Assert.Equal(11, full.LikelyXi.Count);
        }
    }

    [Fact]
    public void The_men_in_it_are_read_through_what_you_know_of_them()
    {
        var (tmp, db, game, mine) = Played();
        using (tmp)
        using (db)
        {
            db.Connection.Execute("""
                INSERT INTO staff (name, nation_id, role, quality, wage, born, club_id, contract_ends)
                VALUES ('Best Scout', NULL, 'scout', 95, 1000, 1975, @club, '2030-06-30')
                """, new { club = mine });
            game.ForgetStaff();
            var r = game.Opposition()!;
            Assert.NotEmpty(r.LikelyXi);
            // a level is a number or a range, never blank, and never the raw truth dressed up
            Assert.All(r.LikelyXi, m => Assert.False(string.IsNullOrWhiteSpace(m.Level)));
            Assert.All(r.Danger, m => Assert.True(m.Goals + m.Assists > 0, "a danger man who has done nothing"));

            // they are their players, not somebody else's
            var theirs = game.SquadList(r.ClubId).Select(p => p.Id).ToHashSet();
            Assert.All(r.LikelyXi, m => Assert.Contains(m.PlayerId, theirs));
            Assert.All(r.Danger, m => Assert.Contains(m.PlayerId, theirs));
        }
    }

    [Fact]
    public void There_is_nothing_to_report_on_between_jobs_or_for_somebody_elses_match()
    {
        var (tmp, db, game, mine) = Played(matches: 1);
        using (tmp)
        using (db)
        {
            // a fixture you are not in is not your report to read
            var elsewhere = db.Connection.ExecuteScalar<long?>("""
                SELECT id FROM fixture WHERE home_club_id <> @club AND away_club_id <> @club LIMIT 1
                """, new { club = mine });
            if (elsewhere is { } other) Assert.Null(game.Opposition(other));
            Assert.Null(game.Opposition(-1));
        }
    }
}
