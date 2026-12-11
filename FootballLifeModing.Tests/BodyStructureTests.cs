using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Tests;

public class BodyStructureTests
{
    static List<BodyStructure> LoadAll()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "FootballLifeModing.sln"))) dir = Path.GetDirectoryName(dir);
        return new BodyStore(Path.Combine(dir!, "data", "structures", "confederations")).LoadAll().Select(f => f.Structure).ToList();
    }

    [Fact]
    public void Every_confederation_and_FIFA_is_complete()
    {
        var all = LoadAll();
        Assert.Equal(["afc", "caf", "concacaf", "conmebol", "fifa", "ofc", "uefa"], all.Select(b => b.Id).Order());
        foreach (var b in all) Assert.Equal([], BodyCheck.Problems(b, all).Select(p => $"{b.Id}: {p.Message}"));
    }

    /// <summary>
    /// The World Cup's field adds up across the bodies: every confederation's qualifying sends its
    /// own allocation, and the play-off tournament makes the last two of the forty-eight.
    /// </summary>
    [Fact]
    public void The_confederations_qualifying_fills_the_World_Cup()
    {
        var all = LoadAll();
        var fifa = all.Single(b => b.Id == "fifa");
        var inputs = BodyCheck.Inputs(fifa, all);
        Assert.Equal(48, inputs["wc-gs"].Known);
        Assert.Equal(6, inputs["wc-ipo"].Known);
        // the six confederations each send their own (UEFA its group winners and, as for the Euro,
        // its play-off winners), and the play-off tournament the rest
        Assert.Equal(8, inputs["wc-gs"].Parts.Count);
        foreach (var body in all.Where(b => b.Kind == "confederation"))
            Assert.Contains(body.Competitions, c => c.Id == $"{body.Id}-wcq" && c.Kind == "national_team");
    }

    /// <summary>
    /// No two bodies may name a competition the same. Everything a competition is played with is
    /// keyed by that id alone — its entries, its matches, its standings — so when six
    /// confederations all called their World Cup qualifying "wcq" they shared one draw, one set of
    /// groups and one set of results, and asking for UEFA's gave you AFC's.
    /// </summary>
    [Fact]
    public void A_competition_id_belongs_to_one_body_only()
    {
        var all = LoadAll();
        var shared = all.SelectMany(b => b.Competitions.Select(c => (c.Id, Body: b.Id)))
            .GroupBy(x => x.Id).Where(g => g.Count() > 1)
            .Select(g => $"{g.Key}: {string.Join(", ", g.Select(x => x.Body).Order())}").ToList();
        Assert.Equal([], shared);
        // and no competition may name two stages the same, for the same reason one level down
        foreach (var b in all)
            foreach (var c in b.Competitions)
                Assert.Equal(c.Stages.Count, c.Stages.Select(s => s.Id).Distinct().Count());
    }

    /// <summary>
    /// The Nations Leagues feed what they really feed: UEFA's fills four Euro play-off places,
    /// CONCACAF's fills the whole Gold Cup.
    /// </summary>
    [Fact]
    public void The_Nations_Leagues_fill_what_they_feed()
    {
        var all = LoadAll();

        var uefa = all.Single(b => b.Id == "uefa");
        var unl = uefa.Competitions.Single(c => c.Id == "unl");
        // four leagues, and the top one plays its own finals
        Assert.Equal(["unl-a", "unl-b", "unl-c", "unl-d", "unl-po-ab", "unl-po-bc", "unl-sf", "unl-semi", "unl-third", "unl-f"],
            unl.Stages.Select(s => s.Id));
        // every league's movement is written down, play-offs included: UEFA's 2026-27 rules, which
        // lead to three leagues of 18 — B and C winners up, League A's two worst fourth-placed teams
        // down, the A/B and B/C play-offs for the rest, and all of League D up
        Assert.Equal(8, unl.Movements.Count);
        Assert.DoesNotContain(unl.Movements, m => m.From == "unl-b" && m.To == "unl-c");
        Assert.Contains(unl.Movements, m => m.From == "unl-d" && m.Places.SequenceEqual([1, 4]) && m.To == "unl-c");
        var stage = unl.Stages.ToDictionary(s => s.Id);
        // eight in each play-off: B's runners-up against A's two worst thirds and two best fourths,
        // and C's runners-up against B's fourth-placed teams
        int Into(string po) => unl.Stages.Take(4).Sum(l => l.Out.Where(f => f.To == po)
            .Sum(f => f.Best ?? f.Worst ?? l.Groups ?? 1));
        Assert.Equal(8, Into("unl-po-ab"));
        Assert.Equal(8, Into("unl-po-bc"));
        Assert.Contains(stage["unl-a"].Out, f => f.To == "unl-po-ab" && f.Places.SequenceEqual([3, 3]) && f.Worst == 2);
        Assert.Contains(stage["unl-a"].Out, f => f.To == "unl-po-ab" && f.Places.SequenceEqual([4, 4]) && f.Best == 2);
        Assert.True(unl.Tiers);
        // each league names its countries: the real 2026-27 line-ups, Russia added to League D
        Assert.Equal(55, unl.Entry.Rows.Sum(r => r.Members.Count * r.Places.Sum(p => p.Count)));
        Assert.Equal([16, 16, 16, 7], unl.Entry.Rows.Select(r => r.Members.Count));
        var playOff = BodyCheck.Inputs(uefa, all)["euro-po-f"];
        Assert.Equal(8, playOff.Known);
        // half of them from qualifying's runners-up, half from the Nations League
        Assert.Contains(playOff.Parts, p => p.Contains("places of Group stage"));
        Assert.Equal(24, BodyCheck.Inputs(uefa, all)["euro-gs"].Known);

        var concacaf = all.Single(b => b.Id == "concacaf");
        var cnl = concacaf.Competitions.Single(c => c.Id == "cnl");
        // CONCACAF's forty-one, 16/16/9, League A's four best in the ranking straight to the quarter-finals
        Assert.Equal(41, cnl.Entry.Rows.Where(r => r.Edition == null).Sum(r => r.Places.Sum(p => p.Count)));
        // and the 2026/27 edition's real leagues, 16/16/9
        Assert.Equal([16, 16, 9], cnl.Entry.Rows.Where(r => r.Edition == 2026).Select(r => r.Members.Count));
        Assert.Equal([("cnl-a", 4, "cnl-qf")], cnl.Byes.Select(y => (y.Stage, y.Count, y.To)));
        // the Gold Cup takes nobody off the ranking and invites no guest: the Nations League and
        // its prelims, of sixteen with League B's four runners-up, fill all sixteen places
        Assert.Empty(concacaf.Competitions.Single(c => c.Id == "gold-cup").Entry.Rows);
        Assert.Equal(16, BodyCheck.Inputs(concacaf, all)["gc-prelim"].Known);
        Assert.Equal(16, BodyCheck.Inputs(concacaf, all)["gc-gs"].Known);
    }

    [Fact]
    public void Every_file_saves_back_unchanged()
    {
        using var tmp = new TempDir();
        var all = LoadAll();
        foreach (var b in all)
        {
            var copy = Path.Combine(tmp.Path, b.Id);
            BodyStore.Save(copy, b);
            var again = BodyStore.Load(copy);
            var second = Path.Combine(tmp.Path, b.Id + "-again");
            BodyStore.Save(second, again);
            var files = Directory.GetFiles(copy).Select(Path.GetFileName).Order().ToList();
            Assert.Equal(files, Directory.GetFiles(second).Select(Path.GetFileName).Order().ToList());
            foreach (var f in files)
                Assert.Equal(File.ReadAllText(Path.Combine(copy, f!)), File.ReadAllText(Path.Combine(second, f!)));
            Assert.Empty(BodyCheck.Problems(again, all));
        }
    }

    [Fact]
    public void UEFA_rounds_add_up_with_all_55_associations()
    {
        var all = LoadAll();
        var uefa = all.Single(b => b.Id == "uefa");
        var inputs = BodyCheck.Inputs(uefa);
        Assert.Equal(32, inputs["ucl-q1"].Known);
        Assert.Equal(36, inputs["ucl-lp"].Known);
        Assert.Contains("2 European Performance Spots", inputs["ucl-lp"].Parts);
        Assert.Equal(18, inputs["uel-q1"].Known);
        Assert.Equal(58, inputs["uecl-q1"].Known);
        Assert.Equal(88, inputs["uecl-q2-mp"].Known);
    }

    [Fact]
    public void Excluding_an_association_unbalances_the_rounds_it_played_in()
    {
        // as UEFA excluded Russia: it keeps its rank but gets no places
        var all = LoadAll();
        var uefa = all.Single(b => b.Id == "uefa");
        foreach (var c in uefa.Competitions.Where(c => c.Entry.Ranking != null)) c.Entry.Members.Add(new() { Code = "RUS" });
        Assert.Equal(
        [
            "UCL First qualifying round: 31 clubs come in (31 places by rank), but it's set to 32",
            "UEL First qualifying round: 17 clubs come in (17 places by rank), but it's set to 18",
            "UECL Second qualifying round: 86 clubs come in (48 places by rank, 9 losers of First qualifying round, 29 winners of First qualifying round), but it's set to 88",
        ], BodyCheck.Problems(uefa, all).Select(p => p.Message));
    }

    [Fact]
    public void Rankings_add_up_to_the_published_totals_and_order()
    {
        var all = LoadAll();
        RankingDef Ranking(string body, string id) => all.Single(b => b.Id == body).Rankings.Single(r => r.Id == id);

        // UEFA's 2026 ranking: five seasons summed, cut to 3 decimals; Russia is back in at 28th
        var uefa = RankingTable.Ranked(Ranking("uefa", "uefa-association"));
        Assert.Equal(("ENG", 119.519), (uefa[0].Row.Code, uefa[0].Total));
        Assert.Equal(["ENG", "ITA", "ESP", "GER", "FRA", "POR", "NED", "BEL", "TUR", "CZE"], uefa.Take(10).Select(x => x.Row.Code));
        Assert.Equal(28, uefa.Single(x => x.Row.Code == "RUS").Rank);
        Assert.Equal(("SMR", 2.831), (uefa[^1].Row.Code, uefa[^1].Total));

        // UEFA's 2026 club ranking: all 415 clubs, none below 20% of its association's coefficient
        var uefaBody = all.Single(b => b.Id == "uefa");
        var clubs = RankingTable.Ranked(uefaBody, Ranking("uefa", "uefa-club"));
        Assert.Equal(415, clubs.Count);
        Assert.Equal(("Bayern München", 147.5), (clubs[0].Row.Name, clubs[0].Total));
        var podgorica = clubs.Single(x => x.Row.Name == "Podgorica");
        Assert.True(podgorica.Floored);
        Assert.Equal(1.316, podgorica.Total);

        // FIFA's men's ranking of 7 October 2026
        var fifa = RankingTable.Ranked(Ranking("fifa", "fifa-men"));
        Assert.Equal(211, fifa.Count);
        Assert.Equal(("ESP", 2011.57), (fifa[0].Row.Code, fifa[0].Total));

        // the AFC's eight seasons weighted 1.0 down to 0.3
        var west = RankingTable.Ranked(Ranking("afc", "afc-west"));
        Assert.Equal(("KSA", 132.545), (west[0].Row.Code, west[0].Total));
        Assert.Equal(("JPN", 120.410), (RankingTable.Ranked(Ranking("afc", "afc-east"))[0].Row.Code, RankingTable.Ranked(Ranking("afc", "afc-east"))[0].Total));

        // CAF: the Champions League and Confederation Cup points of each season, weighted 1 to 5
        var caf = RankingTable.Ranked(Ranking("caf", "caf-association"));
        Assert.Equal([190, 162, 140, 127.5, 80.5, 73], caf.Take(6).Select(x => x.Total));
        Assert.Equal("NGA", caf[11].Row.Code);
        Assert.Equal(73, RankingTable.Ranked(Ranking("caf", "caf-club"))[0].Total);

        // CONMEBOL: the historical and performance parts
        var conmebol = RankingTable.Ranked(Ranking("conmebol", "conmebol-club"));
        Assert.Equal(("Palmeiras", 9828.6), (conmebol[0].Row.Name, conmebol[0].Total));
    }

    [Fact]
    public void Problems_name_the_stage_and_the_counts()
    {
        var b = new BodyStructure
        {
            Id = "test", Name = "Test", Confederation = "UEFA",
            Rankings =
            [
                new()
                {
                    Id = "r", Name = "Ranking", Method = "uefa_association", Columns = [new() { Label = "2025/26" }],
                    Table = [new() { Code = "AAA", Values = [3] }, new() { Code = "BBB", Values = [2] }, new() { Code = "CCC", Values = [1] }],
                },
            ],
            Competitions =
            [
                new()
                {
                    Id = "cup", Name = "Cup", Short = "Cup",
                    Entry = new() { Ranking = "r", Rows = [new() { Ranks = [1, 3], Places = [new() { Slot = "CH", Stage = "cup-sf" }] }] },
                    Stages =
                    [
                        new() { Id = "cup-sf", Name = "Semi-finals", Clubs = 4, Out = [new() { Who = "winners", To = "cup-final" }] },
                        new() { Id = "cup-final", Name = "Final", Kind = "final", Clubs = 2, Legs = 1, Out = [new() { Who = "winners", To = "nowhere" }] },
                    ],
                },
            ],
        };
        Assert.Equal(
        [
            "Cup Final: sends its winners to 'nowhere', which isn't a stage",
            "Cup Semi-finals: 3 clubs come in (3 places by rank), but it's set to 4",
        ], BodyCheck.Problems(b, [b]).Select(p => p.Message));
    }

    /// <summary>
    /// One knockout round of six sends on its three winners: a stage that says two go through
    /// is two rounds, and the old one-stage play-off tournament sent three to a World Cup of 48.
    /// </summary>
    [Fact]
    public void A_knockout_round_sends_on_half_its_field()
    {
        var all = LoadAll();
        var fifa = all.Single(b => b.Id == "fifa");
        var wc = fifa.Competitions.Single(c => c.Id == "wc");
        var semis = wc.Stages.Single(s => s.Id == "wc-ipo");
        Assert.Equal("Intercontinental play-off semi-finals", semis.Name);
        semis.SeedsThrough = null;
        semis.Advance = 2;
        Assert.Contains("World Cup Intercontinental play-off semi-finals: one round of 6 clubs sends on 3, not 2: make it several stages",
            BodyCheck.Problems(fifa, all).Select(p => p.Message));
    }
}
