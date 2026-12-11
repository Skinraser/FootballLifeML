using Dapper;
using FootballLifeModing.Engine;
using static FootballLifeModing.Engine.CareerGame;

namespace FootballLifeModing.Tests;

/// <summary>
/// The interview a board holds when you apply: its questions come from the club's situation and
/// your record, and each answer lands, and says why, by the situation on the day it decides.
/// </summary>
public class InterviewTests
{
    static readonly ManagerHistory NoHistory = new(0, 0, 0, 0, 0, new HashSet<long>(), new HashSet<long>());

    static InterviewScene Scene(string need, int position = 18, int played = 25, int safety = -2, int gamesLeft = 9,
                                IReadOnlyList<ManagerLabel>? labels = null, string? window = null, bool nation = false,
                                Rival? rival = null, int known = 1, bool fits = false) =>
        new(nation, "Kettering", "England", need,
            new StandingRow(position, 7, "Kettering", played, 5, 5, played - 10, 20, 40, 20, "LLDWL", false),
            20, 17, gamesLeft, safety, 2, 0, false, window, null, "", 0, null,
            NoHistory, labels ?? [], false, false, known, fits, rival, 0);

    [Fact]
    public void A_side_in_the_drop_zone_asks_with_its_place_its_gap_and_its_games_left()
    {
        var (_, question, _) = NeedQuestion("The chairman", Scene(ClubNeeds.Survival));
        Assert.Equal("We are 18th, 2 points from safety with 9 games left. What do you change first?", question);

        var (_, early, _) = NeedQuestion("The chairman", Scene(ClubNeeds.Survival, played: 2));
        Assert.Contains("Everyone has us down to go down", early);
    }

    [Fact]
    public void Only_a_record_you_have_is_offered_as_your_record()
    {
        var (_, _, without) = NeedQuestion("The chairman", Scene(ClubNeeds.Survival));
        Assert.DoesNotContain(without, a => a.Kind == "record");

        var kept = new ManagerLabel("survival", "Keeps sides up", "Kept a side up when it was in danger.", "good");
        var (_, _, with) = NeedQuestion("The chairman", Scene(ClubNeeds.Survival, labels: [kept]));
        Assert.Contains(with, a => a.Kind == "record" && a.Text.Contains("Kept a side up when it was in danger."));
    }

    [Fact]
    public void Asking_for_signings_speaks_of_the_window_as_the_calendar_has_it()
    {
        var (_, _, shut) = NeedQuestion("The chairman", Scene(ClubNeeds.Survival));
        Assert.Contains(shut, a => a.Topic == "signings" && a.Text.Contains("when the window opens"));
        var (_, _, open) = NeedQuestion("The chairman", Scene(ClubNeeds.Survival, window: "January window"));
        Assert.Contains(open, a => a.Topic == "signings" && a.Text.Contains("while the january window is open"));
    }

    [Fact]
    public void The_same_answer_lands_by_what_the_club_needs_and_says_why()
    {
        var building = new InterviewAnswer("Give me three seasons.", "long", "asking them to build with you");
        var (atRisk, why) = Judge(building, Scene(ClubNeeds.Survival));
        Assert.Equal(-1, atRisk);
        Assert.Contains("2 points from safety", why);

        var (atBuilder, because) = Judge(building, Scene(ClubNeeds.Build, position: 14, safety: 8));
        Assert.Equal(2, atBuilder);
        Assert.Contains("growing", because);
    }

    [Fact]
    public void Signings_asked_for_in_a_fight_with_the_window_shut_are_read_as_such()
    {
        var ask = new InterviewAnswer("Two players.", "ask", "asking for signings", "signings");
        Assert.Contains("window is shut", Judge(ask, Scene(ClubNeeds.Survival)).Because);
        Assert.DoesNotContain("window is shut", Judge(ask, Scene(ClubNeeds.Survival, window: "January window")).Because);
    }

    [Fact]
    public void The_third_question_names_the_front_runner_and_answers_him()
    {
        var gone = new Rival("The man Hannover let go", "Out of work since March 2026", ["Sacked", "Can start tomorrow"], "Known in Germany", 50);
        var (_, question, answers) = RivalQuestion("The chairman", Scene(ClubNeeds.Survival, rival: gone));
        Assert.Equal("Why you, and not the man Hannover let go? Out of work since March 2026.", question);
        Assert.Equal(3, answers.Length);
        Assert.Contains(answers, a => a.Topic == "rival" && a.Text.Contains("let go for a reason"));
        Assert.Equal(3, answers.Select(a => a.Kind).Distinct().Count());
    }

    [Fact]
    public void An_application_brings_three_questions_out_of_the_clubs_situation()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db);
        game.Start("Manager", clubs[0], seed: 20260131);
        var competition = db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club = clubs[5] });
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation)
            VALUES (@club, @competition, '2026-07-01', '2026-07-29', 'between managers', 45)
            """, new { club = clubs[5], competition });
        game.Apply(clubs[5]);
        var offer = Assert.Single(game.Jobs().Talking);
        var interview = game.Interview(offer.Id);
        Assert.Equal(3, interview.Questions.Count);
        Assert.All(interview.Questions, q => Assert.Equal(3, q.Answers.Count));
        // you are in work, at a club that is not a country: the board asks why you would leave it
        Assert.Contains(interview.Questions, q => q.Question.Contains(db.Connection.ExecuteScalar<string>(
            "SELECT name FROM club WHERE id = @club", new { club = clubs[0] })!));
    }
}
