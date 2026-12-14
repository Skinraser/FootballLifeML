using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A club making up its mind about you: your case against the manager it could get otherwise,
/// never a roll — and the Jobs screen reading the same case the club decides on.
/// </summary>
public class JobCaseTests
{
    const int Seed = 20260131;

    static (TempDir Tmp, WorldDb Db, CareerGame Game, List<long> Clubs) Career()
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0], seed: Seed);
        return (tmp, db, game, clubs);
    }

    static void Open(WorldDb db, long club, int size, string opened = "2026-07-01", string closes = "2026-07-29", string? need = null)
    {
        var competition = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club });
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation, need)
            VALUES (@club, @competition, @opened, @closes, 'between managers', @size, @need)
            """, new { club, competition, opened, closes, size, need });
    }

    /// <summary>
    /// How far you clear a club's bar on <paramref name="day"/> for a job of <paramref name="size"/>,
    /// the board's own taste in: what it acts on, read before the job is put up for real.
    /// </summary>
    static int Margin(CareerGame game, WorldDb db, long club, int size, string opened, string closes, string day, string need)
    {
        Open(db, club, size, opened, closes, need);
        var c = game.Require();
        var j = game.Weigh(c, game.CaseFor(c), game.Vacancies().Single(v => v.ClubId == club), DateOnly.Parse(day));
        db.Connection.Execute("DELETE FROM career_vacancy WHERE club_id = @club", new { club });
        return j.Score + j.Taste - j.Bar;
    }

    static string? Status(WorldDb db, long club) => db.Connection.ExecuteScalar<string?>(
        "SELECT kind || ':' || status FROM career_job_offer WHERE club_id = @club ORDER BY id DESC LIMIT 1", new { club });

    [Fact]
    public void A_job_your_assistant_calls_yours_is_offered_and_one_he_calls_out_of_it_is_not()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var me = game.Jobs().Reputation;
        // the bar is the best of the other names, so on the day a job opens a manager in his first
        // season is never clearly better than the man between jobs; a club nearly out of time is
        // another matter. And a job far above you is out of it whenever you ask.
        Open(db, clubs[4], me - 15, opened: "2026-06-01", closes: "2026-07-10");
        Open(db, clubs[5], me + 25);
        var jobs = game.Jobs();
        var small = jobs.Vacancies.Single(v => v.ClubId == clubs[4]);
        var big = jobs.Vacancies.Single(v => v.ClubId == clubs[5]);
        Assert.Equal("yes", small.Verdict);
        Assert.Equal("no", big.Verdict);
        Assert.NotNull(small.Factors);
        Assert.Contains(small.Factors!, f => f.Label == "Your name");

        game.Apply(clubs[4]);
        game.Apply(clubs[5]);
        game.SimulateTo("2026-07-09");

        // the one he said would have you did; the other turned you down, as he said it would
        Assert.Equal("approach:open", Status(db, clubs[4]));
        Assert.Equal("application:rejected", Status(db, clubs[5]));
    }

    [Fact]
    public void The_same_case_gets_the_same_answer_every_time()
    {
        string? Run()
        {
            var (tmp, db, game, clubs) = Career();
            using var _t = tmp;
            using var _d = db;
            var me = game.Jobs().Reputation;
            Open(db, clubs[4], me);
            game.Apply(clubs[4]);
            game.SimulateTo("2026-07-09");
            return Status(db, clubs[4]);
        }
        Assert.Equal(Run(), Run());
    }

    [Fact]
    public void A_club_lowers_its_bar_as_its_month_runs_out()
    {
        // the bar is the best name on its shortlist, settled for as the month runs out (CareerGame.Shortlist)
        var v = new CareerGame.VacancyRow(1, null, "2026-07-01", "2026-07-29", "between managers", 60, "club");
        var first = CareerGame.BarOn(v, 60, new DateOnly(2026, 7, 1));
        var last = CareerGame.BarOn(v, 60, new DateOnly(2026, 7, 28));
        Assert.True(first > 60, $"a club on its first day wants better than its best other name; bar {first}");
        Assert.True(last < 60, $"a club in its last days takes less than its best other name; bar {last}");
        Assert.True(CareerGame.BarOn(v, 60, new DateOnly(2026, 7, 15)) < first);
    }

    [Fact]
    public void A_club_that_turned_you_down_will_not_read_you_again_for_three_weeks()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var me = game.Jobs().Reputation;
        Open(db, clubs[5], me + 14, closes: "2026-08-29");
        game.Apply(clubs[5]);
        game.SimulateTo("2026-07-09");
        Assert.Equal("application:rejected", Status(db, clubs[5]));

        var refused = Assert.Throws<InvalidOperationException>(() => game.Apply(clubs[5]));
        Assert.Contains("turned you down", refused.Message);
        Assert.NotNull(game.Jobs().Vacancies.Single(v => v.ClubId == clubs[5]).TurnedDownUntil);
        // and the screen lists who said no, with the day they will read you again
        var no = Assert.Single(game.Jobs().Refused!);
        Assert.Equal(clubs[5], no.ClubId);
        Assert.Equal("rejected", no.Status);
        Assert.Equal(game.Jobs().Vacancies.Single(v => v.ClubId == clubs[5]).TurnedDownUntil, no.By);
    }

    [Fact]
    public void An_application_can_be_taken_back_before_the_club_answers()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var me = game.Jobs().Reputation;
        Open(db, clubs[4], me - 15);
        game.Apply(clubs[4]);
        var talk = Assert.Single(game.Jobs().Talking);
        game.WithdrawApplication(talk.Id);
        Assert.Empty(game.Jobs().Talking);
        game.SimulateTo("2026-07-09");
        // nothing was left for the club to answer
        Assert.Equal("application:withdrawn", Status(db, clubs[4]));
        Assert.Throws<InvalidOperationException>(() => game.WithdrawApplication(talk.Id));
    }

    [Fact]
    public void A_close_call_against_you_names_the_day_it_would_lean_your_way()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        // some job a little above what you bring, open a whole month: its bar comes down to you before it closes
        for (var size = 5; size <= 95; size++)
        {
            db.Connection.Execute("DELETE FROM career_vacancy");
            Open(db, clubs[4], size, closes: "2026-08-15");
            var v = game.Jobs().Vacancies.Single(x => x.ClubId == clubs[4]);
            if (v.BetterFrom is null) continue;
            Assert.Equal("close", v.Verdict);
            Assert.Contains(DateOnly.Parse(v.BetterFrom).ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture), v.Read);
            return;
        }
        Assert.Fail("no job size gave a close call that tips later");
    }

    [Fact]
    public void A_club_comes_to_you_only_when_you_clear_its_bar_by_enough()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        const string need = CareerGame.ClubNeeds.Survival;
        // a job open for most of the month that you clear, even on its last day, but never by the
        // margin worth prising a man out of a job for (6): no call comes, however many Mondays pass
        var near = Enumerable.Range(5, 91).First(size =>
            Margin(game, db, clubs[5], size, "2026-07-01", "2026-07-27", "2026-07-27", need) is >= 0 and < 6);
        Open(db, clubs[5], near, closes: "2026-07-27", need: need);
        game.SimulateTo("2026-07-20");
        Assert.Null(Status(db, clubs[5]));
        // a job that has been looking for weeks, which you clear by enough, is worth the call on
        // the first Monday it can be made
        var clear = Enumerable.Range(5, 91).Last(size =>
            Margin(game, db, clubs[4], size, "2026-06-20", "2026-08-03", "2026-07-20", need) >= 6);
        Open(db, clubs[4], clear, opened: "2026-06-20", closes: "2026-08-03", need: need);
        game.SimulateTo("2026-07-28");
        Assert.Equal("approach:open", Status(db, clubs[4]));
    }

    [Fact]
    public void A_job_gets_a_need_when_first_seen_and_keeps_it()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var me = game.Jobs().Reputation;
        Open(db, clubs[4], me);
        var v = game.Jobs().Vacancies.Single(x => x.ClubId == clubs[4]);
        Assert.False(string.IsNullOrEmpty(v.Need));
        Assert.False(string.IsNullOrEmpty(v.NeedTitle));
        Assert.False(string.IsNullOrEmpty(v.Wants));
        // written to the job, so the board acts on the need you were shown
        Assert.Equal(v.Need, db.Connection.ExecuteScalar<string>("SELECT need FROM career_vacancy WHERE club_id = @c", new { c = clubs[4] }));
        game.SimulateTo("2026-07-05");
        Assert.Equal(v.Need, game.Jobs().Vacancies.Single(x => x.ClubId == clubs[4]).Need);
    }

    [Fact]
    public void Clubs_with_different_needs_weigh_you_differently()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var me = game.Jobs().Reputation;
        Open(db, clubs[4], me, need: CareerGame.ClubNeeds.Survival);
        Open(db, clubs[5], me, need: CareerGame.ClubNeeds.Honours);
        var jobs = game.Jobs();
        var fight = jobs.Vacancies.Single(x => x.ClubId == clubs[4]);
        var title = jobs.Vacancies.Single(x => x.ClubId == clubs[5]);
        Assert.Equal("Keep us up", fight.NeedTitle);
        Assert.Equal("Win now", title.NeedTitle);

        // each asks whether you are known for what its kind of club wants
        Assert.Contains("keep us up", fight.Factors!.Single(f => f.Label == "Known for").Read);
        Assert.Contains("win now", title.Factors!.Single(f => f.Label == "Known for").Read);
        Assert.Equal("most", fight.Factors!.Single(f => f.Label == "Known for").Weight);
        Assert.Equal("some", title.Factors!.Single(f => f.Label == "Known for").Weight);

        // and weighs the common ones differently: names matter little in a relegation fight
        Assert.Equal("little", fight.Factors!.Single(f => f.Label == "Your name").Weight);
        Assert.Equal("most", title.Factors!.Single(f => f.Label == "Your name").Weight);
        Assert.Equal("most", fight.Factors!.Single(f => f.Label == "Availability").Weight);
        Assert.Equal("little", title.Factors!.Single(f => f.Label == "Availability").Weight);

        // what matters most to the club comes first
        static int Rank(string w) => w == "most" ? 0 : w == "some" ? 1 : 2;
        foreach (var v in new[] { fight, title })
            Assert.Equal(v.Factors!.Select(f => Rank(f.Weight)).Order(), v.Factors!.Select(f => Rank(f.Weight)));
    }

    [Fact]
    public void A_big_name_counts_for_more_at_a_club_built_to_win_than_in_a_relegation_fight()
    {
        var (tmp, db, game, clubs) = Career();
        using var _t = tmp;
        using var _d = db;
        var me = game.Jobs().Reputation;
        // the same job size, well under your name, at two clubs of the same country
        Open(db, clubs[4], me - 12, need: CareerGame.ClubNeeds.Survival);
        Open(db, clubs[5], me - 12, need: CareerGame.ClubNeeds.Steady);
        Open(db, clubs[6], me - 12, need: CareerGame.ClubNeeds.Honours);
        var jobs = game.Jobs();
        string Verdict(long club) => jobs.Vacancies.Single(x => x.ClubId == club).Verdict;
        int Rank(string v) => v == "yes" ? 0 : v == "close" ? 1 : 2;
        // the club that wants a name can only like you more than the one that barely asks
        Assert.True(Rank(Verdict(clubs[6])) <= Rank(Verdict(clubs[4])));
    }
}
