using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Who a national-team competition takes in: a league's byes (the CONCACAF Nations League's best
/// four, straight to the quarter-finals) and the countries it leaves out (CONCACAF's non-FIFA
/// members in World Cup qualifying).
/// </summary>
public class NationalEntryTests
{
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    static StageDef Groups(string id, int clubs, List<Flow>? outs = null) => new()
    {
        Out = outs ?? [],
        Id = id, Name = id, Kind = "groups", Clubs = clubs, Groups = 1, Meetings = 1, Draw = "pots",
        Tiebreakers = ["points", "goal_difference", "goals_for"],
        Dates = [$"{Season}-11-10", $"{Season}-11-14", $"{Season}-11-18"],
    };

    [Fact]
    public void A_leagues_best_in_the_ranking_skip_its_groups_and_stay_in_it()
    {
        var (tmp, db, structures, clubs) = NationalCupTests.World();
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        body.Competitions.Clear();
        body.Competitions.Add(new CompetitionDef
        {
            Id = "bye-league", Name = "Bye League", Short = "BL", Kind = "national_team", Edition = $"{Season}", Tiers = true,
            Entry = new EntryRules
            {
                Rows =
                [
                    new AccessRow { Places = [new SlotPlace { Slot = "ranking", Stage = "bl-a", Count = 6 }] },
                    new AccessRow { Places = [new SlotPlace { Slot = "ranking", Stage = "bl-b", Count = 2 }] },
                ],
            },
            Byes = [new TierBye { Stage = "bl-a", Count = 2, To = "bl-qf" }],
            Stages =
            [
                Groups("bl-a", 4, [new Flow { Who = "places", Places = [1, 2], To = "bl-qf" }]),
                Groups("bl-b", 2),
                new StageDef
                {
                    Id = "bl-qf", Name = "Semi-finals", Kind = "knockout", Clubs = 4, Advance = 2, Legs = 1,
                    ExtraTime = true, Draw = "seeded", Dates = [$"{Season}-11-25"],
                },
            ],
        });
        BodyStore.Save(path, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        var loaded = BodyStore.Load(path);
        var league = loaded.Competitions.Single();
        game.BeginNationalEdition(loaded, league, Season);

        List<long> In(string stage) => db.Connection.Query<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @Season AND competition = 'bye-league' AND stage = @stage",
            new { Season, stage }).ToList();
        var order = game.NationalTeamsOf(loaded);
        // the two best of the six in League A start in the knockout, the other four play the groups
        Assert.Equal(order.Take(2).Order(), In("bl-qf").Order());
        Assert.Equal(order.Skip(2).Take(4).Order(), In("bl-a").Order());
        Assert.Equal(2, In("bl-b").Count);

        // and next time the byes are still League A's, not newcomers sent to the bottom
        var next = game.TiersFromLastEdition(loaded, league, Season + 1);
        Assert.NotNull(next);
        Assert.Equal(order.Take(6).Order(), next["bl-a"].Order());
        Assert.Equal(2, next["bl-b"].Count);
    }

    [Fact]
    public void A_country_the_competition_leaves_out_never_enters()
    {
        var (tmp, db, structures, clubs) = NationalCupTests.World();
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "confederations", "afc");
        var body = BodyStore.Load(path);
        body.Competitions[0].Entry.Exclude = ["N3"];
        BodyStore.Save(path, body);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        var loaded = BodyStore.Load(path);
        game.BeginNationalEdition(loaded, loaded.Competitions[0], Season + 1);

        var codes = db.Connection.Query<string>("""
            SELECT n.code FROM career_cont_entry e JOIN club c ON c.id = e.club_id JOIN nation n ON n.id = c.nation_id
            WHERE e.competition = 'little-cup' AND e.edition = @edition
            """, new { edition = Season + 1 }).ToList();
        Assert.Equal(7, codes.Count);
        Assert.DoesNotContain("N3", codes);
    }
}
