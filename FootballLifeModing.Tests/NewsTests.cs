using Dapper;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>The paper, the press after the match, the storylines, the diary and the world's awards (docs/news-and-stories.md).</summary>
public class NewsTests
{
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    [Fact]
    public void A_season_fills_the_paper_the_diary_and_the_season_review()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 7);
        SharedPhaseTests.PlayOut(game, top[0], keepTheJob: db);
        var conn = db.Connection;

        // an edition every Monday after a week you played in (a quiet week with no news has none)
        var weeks = conn.Query<string>("""
            SELECT DISTINCT date(f.date, '-' || ((cast(strftime('%w', f.date) AS INTEGER) + 6) % 7) || ' days', '+7 days') FROM fixture f
            WHERE (f.home_club_id = @club OR f.away_club_id = @club) AND f.home_goals IS NOT NULL
            """, new { club = top[0] }).ToList();
        var mondays = conn.Query<string>("SELECT date FROM career_edition WHERE kind = 'weekly'").ToHashSet();
        var missing = weeks.Where(w => !mondays.Contains(w) && string.CompareOrdinal(w, weeks.Max()) < 0).ToList();
        Assert.True(missing.Count == 0, $"no edition on {string.Join(", ", missing)}");
        var latest = game.LatestEdition();
        Assert.NotNull(latest);
        Assert.NotEqual("", latest!.Lead);
        Assert.NotNull(latest.Items);
        Assert.Equal(latest.Of, latest.Number);
        Assert.NotNull(latest.Older);
        var ticker = game.Ticker();
        Assert.NotNull(ticker);
        Assert.Contains(latest.Lead, ticker!.Headlines);
        // every edition is in the inbox as one card that opens it
        Assert.Equal(conn.ExecuteScalar<long>("SELECT count(*) FROM career_edition"),
            conn.ExecuteScalar<long>("SELECT count(*) FROM message WHERE json_extract(data, '$.card') = 'edition'"));

        // a game of the week picked from what was at stake, and never a match already played when picked
        var gotw = conn.Query<(string Week, long Fixture, string Stakes)>("SELECT week, fixture_id, stakes FROM career_game_week").ToList();
        Assert.NotEmpty(gotw);
        Assert.All(gotw, w => Assert.NotEqual("[]", w.Stakes));
        Assert.All(gotw, w => Assert.True(string.CompareOrdinal(
            conn.ExecuteScalar<string>("SELECT date FROM fixture WHERE id = @f", new { f = w.Fixture }), w.Week) >= 0,
            "a game of the week from before the week"));

        // the diary: a month for every month of the season you were in the job
        var months = game.DiaryMonths();
        Assert.True(months.Count >= 8, $"only {months.Count} months in the diary");
        var diary = game.Diary(months[^1].Month);
        Assert.NotNull(diary);
        Assert.Null(diary!.Older);
        Assert.NotNull(diary.Newer);

        // the press asked after matches that gave them something, and only those; each can be met with no comment
        var after = conn.Query<long>("SELECT id FROM career_conversation WHERE json_extract(facts, '$.after') = 1").ToList();
        Assert.NotEmpty(after);
        var fixture = conn.ExecuteScalar<long>("SELECT fixture_id FROM career_conversation WHERE id = @id", new { id = after[^1] });
        var press = game.PressAfter(fixture);
        Assert.NotNull(press);
        // the season's stories, kept for its review
        var review = game.SeasonReview(Season);
        Assert.NotNull(review);
        Assert.NotNull(review!.Stories);
        Assert.NotNull(review.ManagerOfTheSeason);
    }

    [Fact]
    public void A_question_after_a_match_can_be_answered_with_no_comment_and_the_paper_quotes_you()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 7);
        var conn = db.Connection;
        long? asked = null;
        for (var i = 0; i < 400 && asked == null; i++)
        {
            conn.Execute("UPDATE career SET board_confidence = max(board_confidence, 50)");
            var r = game.ContinueStep();
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(top[0])!.Value);
            asked = conn.ExecuteScalar<long?>("SELECT id FROM career_conversation WHERE json_extract(facts, '$.after') = 1 AND answer IS NULL AND lapsed = 0");
        }
        Assert.NotNull(asked);
        var open = game.Conversation(asked!.Value)!;
        Assert.Contains(open.Choices, ch => ch.Key == "quiet");
        var said = game.Answer(asked.Value, "quiet");
        Assert.Equal("No comment.", said.Said);
        Assert.Contains("declines to comment", said.Printed);
    }

    [Fact]
    public void The_ballon_d_or_weighs_more_than_the_rating()
    {
        // the best-rated man of a mid-table side in a middling league against a slightly lower-rated
        // man who won the league and the continent's top trophy in a strong one
        var rated = new BallonDor.Season(BallonDor.FormOf(7.9, 84), BallonDor.OutputOf(3, 34, 30, 8), BallonDor.MinutesOf(3000),
            BallonDor.LeagueOf(62), BallonDor.TrophiesOf(false, 0, 0), BallonDor.RunOf(0), 0, BallonDor.HonoursOf(true, true, true, 2),
            BallonDor.ProfileOf(84, 66));
        var winner = new BallonDor.Season(BallonDor.FormOf(7.4, 88), BallonDor.OutputOf(3, 33, 24, 10), BallonDor.MinutesOf(2850),
            BallonDor.LeagueOf(90), BallonDor.TrophiesOf(true, 0, 2), BallonDor.RunOf(5), BallonDor.InternationalOf(false, 2, 2, 5),
            BallonDor.HonoursOf(false, false, true, 1), BallonDor.ProfileOf(88, 92));
        Assert.True(BallonDor.Score(winner) > BallonDor.Score(rated),
            $"{BallonDor.Score(winner):0.000} for the man who won everything against {BallonDor.Score(rated):0.000} for the best rating");
        Assert.Contains("club", BallonDor.Strongest(winner));
        // the best season in a weak league — the title, thirty-five goals, every honour — is not seen
        // by the voters as a good season in a strong one is
        var weak = new BallonDor.Season(BallonDor.FormOf(8.0, 74), BallonDor.OutputOf(3, 32, 35, 9), BallonDor.MinutesOf(2900),
            BallonDor.LeagueOf(48), BallonDor.TrophiesOf(true, 1, 0), BallonDor.RunOf(0), 0, BallonDor.HonoursOf(true, true, true, 4),
            BallonDor.ProfileOf(74, 70));
        var good = new BallonDor.Season(BallonDor.FormOf(7.2, 85), BallonDor.OutputOf(3, 31, 16, 7), BallonDor.MinutesOf(2600),
            BallonDor.LeagueOf(88), BallonDor.TrophiesOf(false, 0, 0), BallonDor.RunOf(2), 0, BallonDor.HonoursOf(false, false, true, 0),
            BallonDor.ProfileOf(85, 85));
        Assert.True(BallonDor.Score(good) > BallonDor.Score(weak),
            $"{BallonDor.Score(good):0.000} for a good season in a strong league against {BallonDor.Score(weak):0.000} for a great one in a weak league");
        // no part decides it alone
        Assert.All(BallonDor.Weights, w => Assert.True(w.Weight <= 0.2, $"{w.Part} weighs {w.Weight}"));
        Assert.Equal(1.0, BallonDor.Weights.Sum(w => w.Weight), 3);
    }

    [Fact]
    public void A_game_of_the_week_is_weighed_by_its_stakes()
    {
        Assert.True(Paper.Weight(new Paper.Stakes(Derby: false, TitleRace: true, Europe: false, Drop: false, LateCup: false, GiantKilling: false))
                    > Paper.Weight(new Paper.Stakes(Derby: true, TitleRace: false, Europe: false, Drop: false, LateCup: false, GiantKilling: false)));
        Assert.Equal(0, Paper.Weight(default));
        Assert.Equal(["Title race", "Derby"], Paper.Words(new Paper.Stakes(true, true, false, false, false, false)));
        Assert.True(Paper.Late(26, 38));
        Assert.False(Paper.Late(20, 38));
        Assert.True(Paper.RecordFee(30_000_000, 25_000_000, 10_000_000));
        Assert.False(Paper.RecordFee(9_000_000, 1_000_000, 10_000_000));
    }

    [Fact]
    public void The_world_awards_are_judged_once_and_named_on_the_night()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 7);
        SharedPhaseTests.PlayOut(game, top[0], keepTheJob: db);
        var conn = db.Connection;
        // the small test world has nobody of the level the real one judges, so lift them
        conn.Execute("UPDATE player SET level = max(level, 80)");
        game.JudgeWorldAwards(Season, new DateOnly(Season + 1, 9, 20));
        var count = conn.ExecuteScalar<long>("SELECT count(*) FROM career_world_award WHERE season = @Season AND award = @a",
            new { Season, a = CareerGame.BallonDorAward });
        Assert.InRange(count, 1, 30);
        // judged once: a second day changes nothing
        game.JudgeWorldAwards(Season, new DateOnly(Season + 1, 9, 21));
        Assert.Equal(count, conn.ExecuteScalar<long>("SELECT count(*) FROM career_world_award WHERE season = @Season AND award = @a",
            new { Season, a = CareerGame.BallonDorAward }));
        Assert.All(conn.Query<string?>("SELECT why FROM career_world_award WHERE season = @Season AND award = @a",
            new { Season, a = CareerGame.BallonDorAward }), w => Assert.False(string.IsNullOrEmpty(w)));
        game.NameWorldAwards(Season, new DateOnly(Season + 1, 12, 1));
        Assert.Equal(1, conn.ExecuteScalar<long>("SELECT count(*) FROM message WHERE json_extract(data, '$.card') = 'breaking' AND json_extract(data, '$.kind') = 'ballon'"));
    }

    [Fact]
    public void Home_news_holds_the_last_run_and_the_world_never_stops_it()
    {
        var (tmp, db, structures, top) = SharedPhaseTests.World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], seed: 7);
        var conn = db.Connection;
        var today = conn.ExecuteScalar<string>("SELECT game_date FROM career")!;
        var day = DateOnly.Parse(today, System.Globalization.CultureInfo.InvariantCulture);

        // before the first run: the last week
        game.NewsItem(day, "sacked", "world", 50, "An old story", club: top[1]);
        Assert.Contains(game.Feed().Items, i => i.Headline == "An old story");

        // a run starts: what came before it has had its turn, and only the run's stories show
        game.MarkFeed();
        game.NewsItem(day, "title", "world", 60, "A new story", club: top[1]);
        game.Breaking(day, "sacked", "A big club sacks its man", "", top[2]);
        var feed = game.Feed();
        Assert.DoesNotContain(feed.Items, i => i.Headline == "An old story");
        Assert.Equal(["A big club sacks its man", "A new story"], feed.Items.Select(i => i.Headline).ToArray());
        Assert.Equal(today, feed.From);

        // the world's breaking news is read on Home: it neither stops the day nor waits unread
        Assert.Equal(0, conn.ExecuteScalar<long>(
            "SELECT count(*) FROM message WHERE subject = 'A big club sacks its man' AND (importance <> 'normal' OR read = 0)"));
    }
}
