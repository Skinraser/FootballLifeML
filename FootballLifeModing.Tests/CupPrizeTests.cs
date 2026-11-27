using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>What each of a country's cups pays: its real prize where it has one, an estimate from the clubs in it where not.</summary>
public class CupPrizeTests
{
    static int Season => WorldSeasonTests.Season;

    static CupStructure Cup(string id, string first, params (string Round, string League)[] entries) => new()
    {
        Id = id, Name = id, Kind = CupKinds.Knockout,
        Rounds =
        [
            new CupRound { Id = "r1", Name = "First round", Date = $"{Season}-09-05" },
            new CupRound { Id = "sf", Name = "Semi-finals", Date = $"{Season}-11-07" },
            new CupRound { Id = "f", Name = "Final", Date = $"{Season + 1}-05-22" },
        ],
        Entries = entries.Select(e => new CupEntry { Round = e.Round, League = e.League }).ToList(),
    };

    [Fact]
    public void Each_cup_pays_its_own_prize_and_a_second_or_lower_cup_pays_less()
    {
        var (tmp, db, structures, _, top) = WorldSeasonTests.World(Season);
        using var _t = tmp;
        using var _d = db;
        var file = Path.Combine(structures, "testland.json");
        var s = StructureStore.Load(file);
        s.Cups.RemoveAll(c => c.Kind == CupKinds.Knockout);
        // the national cup, with its real prize; the second flight comes in a round before the first
        var national = Cup("test-cup", "r1", ("r1", "test-2"), ("sf", "test-1"));
        national.Prize = 1_000_000;
        s.Cups.Insert(0, national);
        // a league cup for the same top-flight clubs, and a cup for the second flight alone, neither with a figure
        s.Cups.Add(Cup("test-lc", "r1", ("r1", "test-1")));
        s.Cups.Add(Cup("test-trophy", "r1", ("r1", "test-2")));
        StructureStore.Save(file, s);

        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0]);
        var cups = game.NationalCups();

        // the real figure, counted from the semi-finals, where the top flight comes in
        var cup = cups["test-cup"];
        Assert.Equal(1_000_000, cup.Prize);
        Assert.Equal(1, cup.From);
        Assert.InRange(ClubFinance.CupRoundPrize(cup.Prize, 1, 3, cup.From) + ClubFinance.CupRoundPrize(cup.Prize, 2, 3, cup.From),
            980_000, 1_020_000);

        // estimated from what the clubs in it earn: a second cup of the top flight's at a quarter,
        // a cup for the second flight alone at what the second flight earns
        double Tv(string league) => db.Connection.ExecuteScalar<double>("""
            SELECT avg(k.tv_income) FROM career_club k JOIN club c ON c.id = k.club_id
            JOIN competition co ON co.id = c.competition_id WHERE co.name = @league
            """, new { league });
        var topTv = Tv("Top Flight");
        var secondTv = Tv("Second Flight");
        Assert.True(secondTv < topTv);
        Assert.InRange(cups["test-lc"].Prize, topTv * ClubFinance.CupWinnerShare * ClubFinance.SecondCupShare * 0.95,
            topTv * ClubFinance.CupWinnerShare * ClubFinance.SecondCupShare * 1.05);
        Assert.InRange(cups["test-trophy"].Prize, secondTv * ClubFinance.CupWinnerShare * 0.95, secondTv * ClubFinance.CupWinnerShare * 1.05);
        Assert.True(cups["test-trophy"].Prize < topTv * ClubFinance.CupWinnerShare);
    }
}
