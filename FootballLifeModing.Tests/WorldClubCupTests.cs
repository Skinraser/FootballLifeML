using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// FIFA's competitions for clubs (the Club World Cup, the Intercontinental Cup): played like a
/// confederation's, their field taken from what clubs won in the confederations' own cups
/// (CareerGame.WorldClubCups).
/// </summary>
public class WorldClubCupTests
{
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    static BodyStructure Fifa(int? every = null, string? date = null, bool adds = false) => new()
    {
        Id = "fifa", Name = "FIFA", Kind = "world",
        Competitions =
        [
            new CompetitionDef
            {
                Id = "world-club-cup", Name = "World Club Final", Kind = "club", Edition = $"{Season + 1}", Every = every,
                Entry = new EntryRules
                {
                    Rows = [new AccessRow { Members = ["UEFA"], Places = [new SlotPlace { Slot = "ranking", Stage = "wcc-f", Count = 1 }] }],
                    Holders = [new HolderEntry { Of = "tbf/tcl", Place = "winner", Stage = "wcc-f", Adds = adds }],
                    CountryCap = 1,
                },
                Stages =
                [
                    new StageDef
                    {
                        Id = "wcc-f", Name = "Final", Kind = "final", Clubs = 2, Legs = 1, ExtraTime = true, Penalties = true, Neutral = true,
                        Dates = [date ?? $"{Season + 1}-01-21"],
                    },
                ],
            },
        ],
    };

    /// <summary>ContinentalTests' four countries and their confederation, made UEFA's, with FIFA over them.</summary>
    static (TempDir, WorldDb, string, List<long>) World()
    {
        var (tmp, db, structures, first) = ContinentalTests.Continent(Season);
        db.Connection.Execute("UPDATE nation SET confederation = 1");
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        body.Confederation = "UEFA";
        BodyStore.Save(file, body);
        return (tmp, db, structures, first);
    }

    static void PlayUntil(CareerGame game, long club, DateOnly until)
    {
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(club) is { } fixtureId) game.Simulate(fixtureId);
            if (DateOnly.Parse(r.Date) > until || r.Stopped == "season-end") return;
        }
    }

    [Fact]
    public void The_holder_meets_the_best_club_of_its_confederation()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        BodyStore.Save(Path.Combine(structures, "confederations", "fifa"), Fifa());
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        // the confederation's cup was won by one of TSA's clubs the season before the career
        db.Connection.Execute("INSERT INTO career_cont_won (edition, competition, club_id) VALUES (@e, 'tcl', @club)",
            new { e = Season - 1, club = clubs[1] });
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 28));

        var entered = db.Connection.Query<long>("SELECT club_id FROM career_cont_entry WHERE competition = 'world-club-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'world-club-cup')").ToList();
        Assert.Equal(2, entered.Count);
        Assert.Contains(clubs[1], entered);
        // one club a country: the other is not TSA's
        var nations = db.Connection.Query<long>("SELECT nation_id FROM club WHERE id IN @entered", new { entered }).Distinct().Count();
        Assert.Equal(2, nations);
        // the other place is the confederation's best club not in yet: with no results in its own
        // cups, its best association's champion
        Assert.Equal(1, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'world-club-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'world-club-cup') AND home_goals IS NOT NULL"));
        Assert.NotNull(db.Connection.ExecuteScalar<long?>(
            "SELECT club_id FROM career_cont_won WHERE competition = 'world-club-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'world-club-cup')"));
    }

    [Fact]
    public void A_holder_the_career_has_not_crowned_yet_is_stood_in_for_by_its_confederation()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        BodyStore.Save(Path.Combine(structures, "confederations", "fifa"), Fifa(adds: true));
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        // nobody has won the confederation's cup in this career: its best club takes the place
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 28));

        Assert.Equal(2, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_cont_entry WHERE competition = 'world-club-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'world-club-cup')"));
        Assert.Equal(1, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'world-club-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'world-club-cup') AND home_goals IS NOT NULL"));
    }

    [Fact]
    public void A_competition_played_every_four_years_skips_the_years_between()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        // written for an edition a year before this one, every four years: this year has none
        BodyStore.Save(Path.Combine(structures, "confederations", "fifa"), Fifa(every: 4, date: $"{Season}-01-21"));
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        db.Connection.Execute("INSERT INTO career_cont_won (edition, competition, club_id) VALUES (@e, 'tcl', @club)",
            new { e = Season - 1, club = clubs[1] });
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 28));

        // its own edition, in January of the career's first year, is played on the way in; the
        // next year has none
        Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE competition = 'world-club-cup' AND edition = @e", new { e = Season + 1 }));
    }
}
