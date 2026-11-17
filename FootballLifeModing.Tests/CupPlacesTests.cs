using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// What an association's rank is worth: how many places it gets in each of its confederation's
/// club competitions, and where each of them enters. The rankings screen puts this beside the
/// coefficients, because the coefficient only matters for what it buys (CareerGame.Qualification,
/// AssociationPlaces; docs/continental).
/// </summary>
public class CupPlacesTests
{
    static (TempDir Tmp, WorldDb Db, CareerGame Game) World()
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        return (tmp, db, new CareerGame(db, StructureTests.RepoFile("data", "structures")));
    }

    static CareerGame.NationRankingView Uefa(CareerGame game) =>
        game.NationRankings().Single(r => r.BodyId == "uefa" && r.Region == null);

    [Fact]
    public void A_rankings_table_names_the_cups_its_places_are_in()
    {
        var (tmp, db, game) = World();
        using var _t = tmp;
        using var _d = db;

        var uefa = Uefa(game);

        // the three club competitions, in the file's own order; the Super Cup is not one of them,
        // because nobody enters it by rank
        Assert.Equal(["ucl", "uel", "uecl"], uefa.Competitions.Select(c => c.Id).ToArray());
        Assert.Equal(["UCL", "UEL", "UECL"], uefa.Competitions.Select(c => c.Short).ToArray());
    }

    [Fact]
    public void The_best_association_takes_four_into_the_league_phase()
    {
        var (tmp, db, game) = World();
        using var _t = tmp;
        using var _d = db;

        var top = Uefa(game).Rows[0];
        var ucl = Assert.Single(top.Places!, p => p.CompetitionId == "ucl");

        // ranks 1 to 4 each put four clubs straight into the league phase, and the best two
        // associations of the season just gone get a fifth — UEFA's European Performance Spot,
        // which is handed out by a rule rather than by rank and is a place all the same
        Assert.Equal(5, ucl.Count);
        Assert.All(ucl.Entries, e => Assert.Equal("League phase", e.Stage));
        Assert.Equal(["Champions", "2nd", "3rd", "4th"],
                     ucl.Entries.Where(e => e.Slot != "EXTRA").Select(e => e.Label).ToArray());
        Assert.Contains(ucl.Entries, e => e.Slot == "EXTRA" && e.Label.Contains("Performance"));
    }

    [Fact]
    public void A_small_association_takes_its_champion_to_the_first_qualifying_round()
    {
        var (tmp, db, game) = World();
        using var _t = tmp;
        using var _d = db;

        var uefa = Uefa(game);
        var last = uefa.Rows[^1];
        var ucl = Assert.Single(last.Places!, p => p.CompetitionId == "ucl");

        // ranks 23 to 55 get one place, and it starts in the first qualifying round
        Assert.Equal(1, ucl.Count);
        var entry = Assert.Single(ucl.Entries);
        Assert.Equal("Champions", entry.Label);
        Assert.Contains("qualifying", entry.Stage, StringComparison.OrdinalIgnoreCase);

        // and the places it has are fewer than the best association's, which is the whole point
        Assert.True(last.Places!.Sum(p => p.Count) < uefa.Rows[0].Places!.Sum(p => p.Count));
    }

    [Fact]
    public void A_cup_winners_place_is_counted_too_though_no_table_has_a_place_for_it()
    {
        var (tmp, db, game) = World();
        using var _t = tmp;
        using var _d = db;

        // the Europa League takes the cup winners of every association down to 33rd; a league
        // table has no position that means "won the cup", so this is a place only the country's
        // own reading of the access lists can show
        var uefa = Uefa(game);
        var row = uefa.Rows[0];
        var uel = Assert.Single(row.Places!, p => p.CompetitionId == "uel");
        Assert.Contains(uel.Entries, e => e.Slot == "CW" && e.Label == "Cup winners");
    }

    [Fact]
    public void Every_ranked_association_is_told_what_its_rank_is_worth()
    {
        var (tmp, db, game) = World();
        using var _t = tmp;
        using var _d = db;

        foreach (var ranking in game.NationRankings())
        {
            Assert.All(ranking.Rows, r => Assert.NotNull(r.Places));
            // every place names a competition the table has a column for
            var known = ranking.Competitions.Select(c => c.Id).ToHashSet(StringComparer.Ordinal);
            Assert.All(ranking.Rows, r => Assert.All(r.Places!, p => Assert.Contains(p.CompetitionId, known)));
            // and a count is the number of entries behind it
            Assert.All(ranking.Rows, r => Assert.All(r.Places!, p => Assert.Equal(p.Entries.Count, p.Count)));
        }
    }

    /// <summary>
    /// The real files, read the way the cup table reads them: what each run of places in a table
    /// is worth. This is the one thing a group table never said, and it is the whole reason a
    /// club is playing the group (CareerGame.Continental, ZonesOf; docs/continental.md).
    /// </summary>
    [Fact]
    public void The_league_phase_of_the_Champions_League_says_who_goes_straight_through_and_who_plays_off()
    {
        var (tmp, db, game) = World();
        using var _t = tmp;
        using var _d = db;

        var uefa = game.Bodies().Single(b => b.Id == "uefa");
        var ucl = uefa.Competitions.Single(c => c.Id == "ucl");
        var phase = ucl.Stages.Single(s => s.Id == "ucl-lp");

        var zones = game.ZonesOf(uefa, ucl, phase);
        Assert.Equal(2, zones.Count);
        Assert.Equal((1, 8, "through"), (zones[0].From, zones[0].To, zones[0].Kind));
        Assert.Equal((9, 24, "playoff"), (zones[1].From, zones[1].To, zones[1].Kind));
        // a round of this competition is named by itself, with no competition in front of it
        Assert.DoesNotContain("·", zones[0].Leads);
        Assert.DoesNotContain("·", zones[1].Leads);
        // and 25th to 36th are in no zone at all: they are out, which the table says for itself
        Assert.DoesNotContain(zones, z => z.To > 24);
    }

    [Fact]
    public void A_group_that_feeds_another_competition_says_which_one()
    {
        var (tmp, db, game) = World();
        using var _t = tmp;
        using var _d = db;

        // the Libertadores group stage: its top two go to the last sixteen, its third into the
        // Sudamericana. One is going on, the other is going down, and they are not the same thing.
        var conmebol = game.Bodies().Single(b => b.Id == "conmebol");
        var lib = conmebol.Competitions.Single(c => c.Id == "lib");
        var zones = game.ZonesOf(conmebol, lib, lib.Stages.Single(s => s.Id == "lib-gs"));

        Assert.Equal(2, zones.Count);
        Assert.Equal((1, 2, "through"), (zones[0].From, zones[0].To, zones[0].Kind));
        Assert.Equal((3, 3, "drop"), (zones[1].From, zones[1].To, zones[1].Kind));
        Assert.Contains("·", zones[1].Leads);
        Assert.StartsWith(ShortOf(conmebol, "sud"), zones[1].Leads);
    }

    /// <summary>
    /// A qualifying group's winners reach the finals. That is a different competition, but it is
    /// not a drop — the best places in a table are going through, wherever through is.
    /// </summary>
    [Fact]
    public void Winning_a_qualifying_group_is_going_through_not_dropping_out()
    {
        var (tmp, db, game) = World();
        using var _t = tmp;
        using var _d = db;

        var uefa = game.Bodies().Single(b => b.Id == "uefa");
        var q = uefa.Competitions.Single(c => c.Id == "euro-q");
        var zones = game.ZonesOf(uefa, q, q.Stages.Single(s => s.Id == "euro-q-gs"));

        Assert.NotEmpty(zones);
        Assert.Equal("through", zones[0].Kind);
        Assert.DoesNotContain(zones, z => z.Kind == "drop");
        // the runners-up have two routes written for them: the best eight join the winners, and
        // the rest play off for the places left. The second route is a play-off, not a drop.
        var second = zones.Where(z => z.From == 2).ToList();
        Assert.Equal(["through", "playoff"], second.Select(z => z.Kind).ToArray());
    }

    static string ShortOf(FootballLifeModing.Domain.Structures.BodyStructure body, string competition)
    {
        var c = body.Competitions.Single(x => x.Id == competition);
        return c.Short.Length > 0 ? c.Short : c.Name;
    }
}
