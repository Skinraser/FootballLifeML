using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The ranking the career hands continental places out by keeps the file's weights. Counted at 1
/// a season, the AFC's 2017 weighed as much as its 2025/26: Saudi Arabia had 187.717 rather than
/// the AFC's 132.545, and India was 13th in the West rather than 15th, with a place it hasn't got.
/// </summary>
public sealed class LiveRankingWeightsTests
{
    static BodyStructure Afc() =>
        new BodyStore(StructureTests.RepoFile("data", "structures", "confederations")).LoadAll()
            .Select(f => f.Structure).Single(b => b.Id == "afc");

    static List<RankedRow> West(BodyStructure afc)
    {
        var def = afc.Rankings.Single(r => r.Id == "afc-west");
        var rows = def.Table.Select(r => new RankingRow { Code = r.Code, Values = r.Values.ToList() }).ToList();
        return RankingTable.Ranked(CareerGame.LiveDef(def, def.Columns.Select(c => c.Label).ToList(), rows));
    }

    /// <summary>
    /// The Club World Cup names FIFA's club ranking, a row a club: read as an order of countries it
    /// had Saudi Arabia twice, and the 2033 draw stopped the career on 13 June.
    /// </summary>
    [Fact]
    public void A_club_ranking_named_by_a_competition_is_no_order_of_countries()
    {
        var fifa = new BodyStore(StructureTests.RepoFile("data", "structures", "confederations")).LoadAll()
            .Select(f => f.Structure).Single(b => b.Id == "fifa");
        Assert.Contains(fifa.Rankings, r => r.Id == "cwc-clubs" && r.Of == "club");
        Assert.Null(CareerGame.AssociationRanking(fifa, "cwc-clubs"));
        Assert.Null(BodyPlaces.RankingOf(fifa, "cwc-clubs", null));
        // an association ranking named by id is still found
        Assert.Equal("afc-west", CareerGame.AssociationRanking(Afc(), "afc-west", "west")?.Id);
    }

    [Fact]
    public void The_AFC_ranking_is_its_own_weighted_total()
    {
        var west = West(Afc());
        Assert.Equal(132.545, west.Single(r => r.Row.Code == "KSA").Total, 3);
        // the AFC's own order for 2027/28 (docs/continental/afc.md, "2025/26 ranking")
        Assert.Equal(["KSA", "UAE", "IRN", "QAT", "UZB", "JOR", "IRQ", "BHR", "OMA", "KUW", "TKM", "TJK", "KGZ", "LBN", "IND"],
            west.Take(15).Select(r => r.Row.Code).ToList());
    }

    [Fact]
    public void A_season_played_in_the_career_takes_the_newest_weight()
    {
        var afc = Afc();
        var def = afc.Rankings.Single(r => r.Id == "afc-west");
        // one season on: the oldest drops out and the rest move down a weight
        var labels = def.Columns.Skip(1).Select(c => c.Label).Append("2026/27").ToList();
        var live = CareerGame.LiveDef(def, labels, []);
        Assert.Equal(def.Columns.Select(c => c.Weight), live.Columns.Select(c => c.Weight));
        Assert.Equal("2026/27", live.Columns[^1].Label);
        Assert.Equal(1, live.Columns[^1].Weight);
    }
}
