using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using static FootballLifeModing.Tests.ContinentalTests;

namespace FootballLifeModing.Tests;

/// <summary>
/// When the places of an edition come from (<see cref="RankingDef.Delay"/>), and CAF's ranking,
/// which counts its two competitions apart and scores the round each club reached
/// (<see cref="RankingDef.Split"/>).
/// </summary>
public sealed class RankingDelayTests
{
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    static List<long> ClubsOf(WorldDb db, string code) => db.Connection.Query<long>(
        "SELECT c.id FROM club c JOIN nation n ON n.id = c.nation_id WHERE n.code = @code ORDER BY c.id", new { code }).ToList();

    static void Match(WorldDb db, int edition, string stage, long home, long away, int hg, int ag, long? winner = null, int tie = 0) =>
        db.Connection.Execute("""
            INSERT INTO career_cont_match (edition, competition, stage, grp, matchday, tie, leg, date, home_club_id, away_club_id, home_goals, away_goals, winner_club_id)
            VALUES (@edition, 'tcl', @stage, 1, 1, @tie, 1, '2020-01-01', @home, @away, @hg, @ag, @winner)
            """, new { edition, stage, home, away, hg, ag, winner, tie });

    static void Enter(WorldDb db, int edition, IEnumerable<long> clubs)
    {
        foreach (var club in clubs)
            db.Connection.Execute("INSERT OR IGNORE INTO career_cont_entry (edition, competition, stage, club_id) VALUES (@edition, 'tcl', 'tcl-grp', @club)",
                new { edition, club });
    }

    static BodyStructure Edit(string structures, Action<RankingDef> change)
    {
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        change(body.Rankings[0]);
        BodyStore.Save(file, body);
        return BodyStore.Load(file);
    }

    /// <summary>
    /// A ranking that sets places two seasons on fills the next edition from the one before the
    /// newest: the season just played moves the ranking as shown, not the places of the edition
    /// about to be filled. With a delay of one, it moves both.
    /// </summary>
    [Theory]
    [InlineData(2, "TSA")]
    [InlineData(1, "TSD")]
    public void The_places_come_from_the_ranking_the_delay_names(int delay, string bestForPlaces)
    {
        var (tmp, db, structures, first) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        // one season counted, so the season played decides the order on its own
        var body = Edit(structures, r => { r.Delay = delay; r.Seasons = 1; });
        var game = new CareerGame(db, structures);
        game.Start("Manager", first[0]);

        // the worst-ranked association has a season to remember: its one club wins every match
        var tsd = ClubsOf(db, "TSD")[0];
        var others = new[] { "TSA", "TSB", "TSC" }.Select(c => ClubsOf(db, c)[0]).ToList();
        Enter(db, Season, others.Append(tsd));
        foreach (var other in others) Match(db, Season, "tcl-grp", tsd, other, 3, 0);

        Assert.Equal("TSD", game.LiveOrder(body, "tbf-assoc", now: true)[0]);
        Assert.Equal(bestForPlaces, game.LiveOrder(body, "tbf-assoc")[0]);
    }

    /// <summary>
    /// CAF: a column for each competition every season, scored by the round each club reached and
    /// added up over an association's clubs, not averaged — the file's own numbers.
    /// </summary>
    [Fact]
    public void A_split_ranking_scores_each_competition_by_the_round_reached()
    {
        var (tmp, db, structures, first) = Continent(Season);
        using var _t = tmp;
        using var _d = db;
        var body = Edit(structures, r =>
        {
            r.Method = "caf_association";
            r.Seasons = 2;
            r.Split = ["tcl"];
            r.Columns = [new RankingColumn { Label = "old TCL", Weight = 1 }, new RankingColumn { Label = "last TCL", Weight = 2 }];
            foreach (var row in r.Table) row.Values = [row.Values[0], row.Values[0]];
            r.Points = new Dictionary<string, double>
            {
                ["tcl_winner"] = 6, ["tcl_runner_up"] = 5, ["tcl_semi_final"] = 4,
                ["tcl_group_third"] = 2, ["tcl_group_fourth"] = 1,
            };
        });
        var game = new CareerGame(db, structures);
        game.Start("Manager", first[0]);
        // the career's first day drew the edition (a club edition is drawn as soon as it can be):
        // its matches are set by hand below instead
        db.Connection.Execute("DELETE FROM career_cont_match WHERE competition = 'tcl'");

        var (a, b, c, d) = (ClubsOf(db, "TSA"), ClubsOf(db, "TSB"), ClubsOf(db, "TSC"), ClubsOf(db, "TSD"));
        // one group of four, played out: TSD 0 first, TSC 0 second, TSB 0 third, TSA 0 fourth
        Match(db, Season, "tcl-grp", d[0], c[0], 1, 0);
        Match(db, Season, "tcl-grp", d[0], b[0], 1, 0);
        Match(db, Season, "tcl-grp", d[0], a[0], 1, 0);
        Match(db, Season, "tcl-grp", c[0], b[0], 1, 0);
        Match(db, Season, "tcl-grp", c[0], a[0], 1, 0);
        Match(db, Season, "tcl-grp", b[0], a[0], 1, 0);
        // the semi-finals: TSD 1 and TSC 1 go out; the final: TSD 0 beats TSC 0
        Match(db, Season, "tcl-sf", d[0], d[1], 2, 0, d[0], tie: 1);
        Match(db, Season, "tcl-sf", c[0], c[1], 2, 0, c[0], tie: 2);
        Match(db, Season, "tcl-final", d[0], c[0], 1, 0, d[0], tie: 1);

        var def = body.Rankings[0];
        var (columns, rows) = game.LiveAssociation(body, def);
        // two seasons of one column each: the file's newest, then the one just played
        Assert.Equal(2, columns.Count);
        Assert.Equal("last TCL", columns[0]);
        Assert.EndsWith(" TCL", columns[1]);
        double Last(string code) => rows.Single(r => r.Code == code).Values[^1] ?? 0;
        Assert.Equal(6 + 4, Last("TSD"));   // the winner, and its other club out in the semis
        Assert.Equal(5 + 4, Last("TSC"));   // the runner-up, and its other club out in the semis
        Assert.Equal(2, Last("TSB"));       // third in the group
        Assert.Equal(1, Last("TSA"));       // fourth
    }
}
