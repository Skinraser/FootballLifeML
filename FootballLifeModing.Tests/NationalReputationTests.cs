using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Managing a country counts toward your reputation, at half the weight of a club season: each
/// campaign is written up on the day it is over (docs/reputation.md, "A country's campaigns").
/// </summary>
public class NationalReputationTests
{
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    /// <summary>The little cup's world, with you managing one of its countries beside your club.</summary>
    static (TempDir Tmp, WorldDb Db, CareerGame Game, long Team) Managing(string country, int seed)
    {
        var (tmp, db, structures, clubs) = NationalCupTests.World();
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: seed);
        var team = db.Connection.ExecuteScalar<long>(
            "SELECT c.id FROM club c JOIN nation n ON n.id = c.nation_id WHERE c.kind = @kind AND n.name = @country",
            new { kind = Schemas.ClubKindNation, country });
        db.Connection.Execute("""
            INSERT INTO career_vacancy (club_id, competition_id, opened, closes, reason, reputation, kind)
            VALUES (@team, NULL, @day, @day, 'between managers', 50, 'nation')
            """, new { team, day = $"{Season}-07-01" });
        var offer = db.Connection.ExecuteScalar<long>("""
            INSERT INTO career_job_offer (club_id, competition_id, kind, date, decides, expires, status, note, job)
            VALUES (@team, NULL, 'approach', @day, @day, @day, 'open', 'They want you.', 'nation')
            RETURNING id
            """, new { team, day = $"{Season}-07-01" });
        game.AcceptJob(offer);
        return (tmp, db, game, team);
    }

    /// <summary>Runs the career past the cup's final, playing your club's and your country's matches.</summary>
    static void PastTheFinal(CareerGame game)
    {
        var to = $"{Season + 1}-02-10";
        for (var i = 0; i < 200 && string.CompareOrdinal(game.Info().Date, to) < 0; i++)
        {
            var r = game.SimulateTo(to);
            if (r.Stopped is "season-end" or "season") return;
        }
    }

    static List<(string Tag, long Delta, string Reason, string Detail)> NationMoves(WorldDb db) =>
        db.Connection.Query<(string, long, string, string)>(
            "SELECT tag, delta, reason, detail FROM career_reputation WHERE tag LIKE 'nation:%'").ToList();

    [Fact]
    public void A_finished_tournament_is_written_up_once_at_half_a_club_seasons_weight()
    {
        var (tmp, db, game, _) = Managing("Country 3", seed: 5);
        using var _t = tmp;
        using var _d = db;

        PastTheFinal(game);

        var move = Assert.Single(NationMoves(db));
        Assert.Equal("nation:afc/little-cup:" + (Season + 1), move.Tag);
        Assert.Contains("Little Cup", move.Reason);
        // half a club season: four either way, six only for winning a finals tournament
        Assert.InRange(move.Delta, -4, 6);
        Assert.Contains("seeded", move.Detail);
        // and the news writes the campaign up once, so the inbox and the manager screen agree
        Assert.Equal(1, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM message WHERE subject LIKE '%Little Cup% with %'"));

        // the day loop runs every day; a campaign already written is never written again
        game.SettleNationalCampaigns(DateOnly.Parse(game.Info().Date!).AddDays(3));
        Assert.Single(NationMoves(db));
    }

    [Fact]
    public void The_strongest_country_comes_out_of_a_tournament_better_than_the_weakest()
    {
        static long Delta(string country)
        {
            var (tmp, db, game, _) = Managing(country, seed: 9);
            using var _t = tmp;
            using var _d = db;
            db.Connection.Execute("UPDATE career SET reputation = 50");
            PastTheFinal(game);
            return Assert.Single(NationMoves(db)).Delta;
        }

        // Country 7's players are the best of the eight by a distance and Country 0's the worst,
        // so the one gets far and the other goes out early: a campaign is worth what it is worth
        var strong = Delta("Country 7");
        var weak = Delta("Country 0");
        Assert.True(strong > weak, $"the strongest side's campaign moved a reputation of 50 by {strong}, the weakest's by {weak}");
    }

    [Fact]
    public void A_country_is_a_job_so_a_national_manager_is_not_out_of_work()
    {
        var (tmp, db, game, _) = Managing("Country 3", seed: 5);
        using var _t = tmp;
        using var _d = db;
        // no club any more: a manager with only a country
        game.Resign();
        var c = game.Require();
        Assert.False(game.Managing(c));
        Assert.NotNull(c.NationClubId);

        game.ReputationIdle(c, c.Date, Season);
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_reputation WHERE tag = 'idle'"));
    }

    [Fact]
    public void Being_sacked_by_an_association_costs_half_what_a_club_sacking_does()
    {
        var (tmp, db, game, _) = Managing("Country 3", seed: 5);
        using var _t = tmp;
        using var _d = db;
        db.Connection.Execute("UPDATE career SET reputation = 50");
        var c = game.Require();

        game.ReputationSackedByNation(c, c.Date, "Country 3");

        Assert.Equal(47, db.Connection.ExecuteScalar<long>("SELECT reputation FROM career"));
    }

    [Fact]
    public void Every_country_of_a_tournament_is_asked_a_month_before_and_judged_against_it_once_it_is_over()
    {
        var (tmp, db, game, team) = Managing("Country 3", seed: 5);
        using var _t = tmp;
        using var _d = db;
        PastTheFinal(game);

        var asks = db.Connection.Query<(long Team, string SetOn, long Seed, string Text, string? Outcome, double? Points, string? Line)>(
            "SELECT team, set_on, seed, text, outcome, points, result_text FROM career_nation_ask").ToList();
        // the cup's eight countries, one ask each, made before its first match and closed after its last
        Assert.Equal(8, asks.Count);
        Assert.Equal(8, asks.Select(a => a.Team).Distinct().Count());
        var first = db.Connection.ExecuteScalar<string>("SELECT min(date) FROM career_cont_match WHERE competition = 'little-cup' AND edition = @edition", new { edition = Season + 1 });
        Assert.All(asks, a => Assert.True(string.CompareOrdinal(a.SetOn, first) < 0, $"asked {a.SetOn}, first match {first}"));
        Assert.All(asks, a => Assert.Contains(a.Outcome, new[] { "met", "missed" }));
        // the top seed was asked to win it; the winner did no worse than it was asked
        Assert.StartsWith("Win the", asks.Single(a => a.Seed == 1).Text);
        Assert.Contains(asks, a => a.Line!.StartsWith("won ") && a.Points <= 0 && a.Outcome == "met");

        // the association acted on yours exactly when it was past its patience
        var c = game.Current!;
        var mine = asks.Single(a => a.Team == team);
        var sacked = db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_job WHERE kind = 'nation' AND why = 'sacked'") > 0;
        Assert.Equal(mine.Points >= game.NationPatience(c, team), sacked);
        if (!sacked)
        {
            var board = game.NationBoard()!;
            var judged = Assert.Single(board.Objectives);
            Assert.Equal(mine.Outcome, judged.Outcome);
            Assert.Equal(CareerGame.NationConfidence(board.Disappointment, board.Patience), board.Confidence);
        }

        // and a day later nothing is judged twice
        Assert.Empty(game.JudgeNationalCampaigns(DateOnly.Parse(game.Info().Date!).AddDays(1)));
    }

    [Fact]
    public void Before_a_tournament_your_association_shows_what_it_expects()
    {
        var (tmp, db, game, team) = Managing("Country 3", seed: 5);
        using var _t = tmp;
        using var _d = db;
        var first = FirstCupDay(game);
        // two months out nothing is asked yet; a month out it is
        game.SetNationalObjectives(first.AddDays(-60));
        Assert.Empty(db.Connection.Query<long>("SELECT team FROM career_nation_ask"));
        game.SetNationalObjectives(first.AddDays(-CareerGame.NationNoticeDays));
        var board = game.NationBoard()!;
        var ask = Assert.Single(board.Objectives);
        Assert.Null(ask.Outcome);
        Assert.Contains("Little Cup", ask.Name);
        Assert.Equal(60, board.Confidence);
        Assert.False(string.IsNullOrEmpty(ask.Stakes));
        Assert.Equal(8, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_nation_ask"));
    }

    /// <summary>The cup's first day, by its own file.</summary>
    static DateOnly FirstCupDay(CareerGame game) =>
        game.NationalCompetitions().Single(x => x.Competition.Id == "little-cup").Competition
            .Stages.SelectMany(s => s.Dates).Select(DateOnly.Parse).Min();

    [Fact]
    public void A_world_cup_seed_is_asked_for_the_round_its_seed_reaches()
    {
        var (tmp, db, _) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, StructureTests.RepoFile("data", "structures"));
        var wc = game.NationalCompetitions().Single(x => x.Body.Id == "fifa" && x.Competition.Id == "wc").Competition;
        var field = Enumerable.Range(1, 48).Select(i => ("wc-gs", (long)i)).ToList();
        var points = field.ToDictionary(x => x.Item2, x => 2000.0 - x.Item2);
        string Asked(long team) => game.FinalsAsk(wc, field, points, team, "FIFA World Cup 2030")!.Value.Text;
        Assert.StartsWith("Win the", Asked(1));
        Assert.Equal("Reach the final", Asked(2));
        Assert.Equal("Reach the semi-finals", Asked(4), ignoreCase: true);
        Assert.Contains("quarter", Asked(7), StringComparison.OrdinalIgnoreCase);
        Assert.Contains("16", Asked(12));
        Assert.Contains("32", Asked(30));
        Assert.StartsWith("Do yourselves justice", Asked(40));
        // what each would cost: the top seed going out in the groups is a sacking anywhere, losing the final is not
        var top = game.FinalsAsk(wc, field, points, 1, "FIFA World Cup 2030")!.Value.Misses;
        Assert.Equal(2, top.Count);
        Assert.StartsWith("going out in the group", top[0].What);
        Assert.True(top[0].Cost >= 1.75, $"{top[0].Cost:0.00}");
        Assert.Equal("losing the final", top[1].What);
        Assert.True(top[1].Cost < 0.25, $"{top[1].Cost:0.00}");
        // nothing at stake for a side asked only to take part
        Assert.Empty(game.FinalsAsk(wc, field, points, 40, "FIFA World Cup 2030")!.Value.Misses);
    }

    [Fact]
    public void A_qualifying_campaign_qualifies_for_its_own_finals_and_not_for_a_play_off_or_another_cup()
    {
        var (tmp, db, _) = CareerTests.League();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, StructureTests.RepoFile("data", "structures"));
        HashSet<string> Places(string body, string id)
        {
            var (b, c) = game.NationalCompetitions().Single(x => x.Body.Id == body && x.Competition.Id == id);
            return game.FinalsPlaces(b, c);
        }

        // Asia's World Cup qualifying: the World Cup's group stage, not its play-off tournament, and
        // not the Asian Cup that an early round of it also feeds
        var afc = Places("afc", "afc-wcq");
        Assert.Contains("fifa/wc-gs", afc);
        Assert.DoesNotContain("fifa/wc-ipo", afc);
        Assert.DoesNotContain("ac-gs", afc);
        // CONCACAF's third place goes to the play-off tournament: that is not qualifying either
        Assert.Equal(["fifa/wc-gs"], Places("concacaf", "concacaf-wcq"));
        // the Euro's group runners-up who go to the play-offs have not qualified yet
        var euro = Places("uefa", "euro-q");
        Assert.Contains("euro-gs", euro);
        Assert.DoesNotContain("euro-po-f", euro);
    }
}
