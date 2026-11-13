using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Import;

namespace FootballLifeModing.Tests;

public class StructureTests
{
    internal static string RepoFile(params string[] parts)
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "FootballLifeModing.sln"))) dir = Path.GetDirectoryName(dir);
        return Path.Combine([dir!, .. parts]);
    }

    [Fact]
    public void England_loads_and_saves_back_unchanged()
    {
        var path = RepoFile("data", "structures", "england.json");
        var england = StructureStore.Load(path);
        // the pyramid stops at level 6: the lower English leagues were deleted from the data on 2026-10-27
        Assert.Equal(7, england.Leagues.Count);
        Assert.Equal(2, england.Leagues.Count(l => l.Bottom));
        Assert.Empty(england.Groups.Single(g => g.Id == "eng-6").Feeders);

        using var tmp = new TempDir();
        var copy = Path.Combine(tmp.Path, "england.json");
        StructureStore.Save(copy, england);
        StructureStore.Save(Path.Combine(tmp.Path, "again.json"), StructureStore.Load(copy));
        Assert.Equal(File.ReadAllText(copy), File.ReadAllText(Path.Combine(tmp.Path, "again.json")));
    }

    [Fact]
    public void Moldovas_second_tier_is_one_league_whose_season_is_written_out_in_stages()
    {
        var moldova = StructureStore.Load(RepoFile("data", "structures", "moldova.json"));
        // Liga 1 is one competition of twelve clubs; the groups of its first phase are dealt from
        // it each season, which is what the FMF does — the data used to hold them as two leagues
        var liga1 = moldova.Leagues.Single(l => l.Id == "mol-2");
        Assert.Equal(["Moldovan Liga 1"], liga1.Source);
        Assert.Equal(2, liga1.Level);
        Assert.Equal(12, liga1.Clubs);   // EFA Visoca fills the place Floreşti and Sheriff-2 left

        var stages = SeasonStages.Of(liga1);
        Assert.Equal(2, stages.Count);
        // the FMF plays the first phase in two groups of six, three meetings each; the clubs are
        // dealt into them, so neither group names where its clubs come from
        Assert.Equal(["Group A", "Group B"], stages[0].Groups.Select(g => g.Name));
        Assert.All(stages[0].Groups, g => { Assert.Equal(3, g.Rounds); Assert.Empty(g.From); });

        // the second phase starts from nothing, both groups of the first feeding its own
        Assert.Equal(PhaseCarry.None, stages[1].Carry);
        var groups = stages[1].Groups;
        Assert.Equal(["Liga 1 Relegation Group"], groups.Select(g => g.Name));
        // everyone but the best two of each group: eight clubs, seven matches each
        Assert.Equal([(null, "Group A", new[] { 3, 6 }), (null, "Group B", [3, 6])],
            groups[0].From.Select(f => (f.League, f.Group, f.Places.ToArray())));
        Assert.Equal(1, groups[0].Rounds);

        // the best two of each group go up into the Super Liga's own second stage, where they
        // play its bottom two for the two places the two divisions share
        var superLiga = moldova.Leagues.Single(l => l.Id == "mol-1");
        var shared = SeasonStages.Of(superLiga)[1].Groups.Single(g => g.Name == "Super Liga Relegation Group");
        Assert.Equal([(null, null, new[] { 7, 8 }), ("mol-2", "Group A", [1, 2]), ("mol-2", "Group B", [1, 2])],
            shared.From.Select(f => (f.League, f.Group, f.Places.ToArray())));

        // that group's winner takes one of the two places; the other is played for in a bracket
        // of eight, whose losers all end up in Liga 1 and whose winner is in the Super Liga
        var up = liga1.Promotion.Single();
        Assert.Equal(("mol-1", "Super Liga Relegation Group", "mol-1"), (up.To, up.Group, up.In));
        Assert.Equal([1, 1], up.Places);
        Assert.Empty(superLiga.Relegation);
        var bracket = PlayoffStages.Of(superLiga.Playoffs.Single());
        Assert.Equal(["Round 1", "Quarter-final", "Semi-final", "Final"], bracket.Select(st => st.Name));
        Assert.All(bracket, st => Assert.Equal("mol-2", st.LosersTo));
        Assert.Equal(["po-r2", "po-r3", "po-r4", "mol-1"], bracket.Select(st => st.WinnersTo));
        Assert.Equal([4, 8, 4, 2], bracket.Select(st => PlayoffStages.Size(st,
            bracket.ToDictionary(x => x.Id, StringComparer.OrdinalIgnoreCase), bracket)));

        // it enters the cup once, and every club of the country is in it: Liga 2's lowest four
        // play a qualifying round and the rest come in at the first round, which leaves it 32
        var cup = moldova.Cups.Single(c => c.Id == "mol-cup");
        Assert.Equal(["mol-3", "mol-3", "mol-2", "mol-1"], cup.Entries.Select(e => e.League));
        Assert.Equal(["pr", "r1", "r1", "r1"], cup.Entries.Select(e => e.Round));
        Assert.Equal(2, CupRules.Preview(moldova, cup)[^1].Clubs);

        var clubs = new Dictionary<string, long>
        {
            ["Moldovan Super Liga"] = 8, ["Moldovan Liga 1"] = 12, ["Moldovan Liga 2"] = 14,
        };
        Assert.Empty(StructureCheck.Problems(moldova, clubs).Select(x => x.Message));
    }

    static CountryStructure TwoLeagues(SeasonPhases phases)
    {
        var s = new CountryStructure
        {
            Country = 1, Name = "Test", Season = new() { Starts = "2026-07-01", Ends = "2027-06-30" },
            Leagues =
            [
                new() { Id = "t-1", Name = "Top", Source = ["Top"], Clubs = 8, Tiebreakers = ["points"],
                        Dates = new() { First = "2026-08-01", Last = "2027-05-01" }, Phases = phases,
                        Relegation = [new() { To = "t-2", Places = [8, 8] }] },
                new() { Id = "t-2", Name = "Second", Source = ["Second"], Level = 2, Clubs = 8, Tiebreakers = ["points"],
                        Dates = new() { First = "2026-08-01", Last = "2027-05-01" }, Bottom = true,
                        Promotion = [new() { To = "t-1", Places = [1, 1] }] },
            ],
        };
        return s;
    }

    static List<string> PhaseProblems(CountryStructure s) =>
        StructureCheck.Problems(s, new Dictionary<string, long> { ["Top"] = 8, ["Second"] = 8 })
            .Where(p => p.LeagueId == "t-1").Select(p => p.Message).ToList();

    [Fact]
    public void A_season_written_out_in_stages_is_checked_stage_by_stage()
    {
        // what a split cannot say: a first stage already played in groups, and a third stage after it
        var ok = new SeasonPhases
        {
            Kind = PhaseKinds.Stages,
            Stages =
            [
                new() { Name = "Group stage", Carry = PhaseCarry.None, Dates = new() { First = "2026-08-01", Last = "2026-11-01" },
                        Groups = [new() { Name = "Group A", Rounds = 2, From = [new() { Places = [1, 4] }] },
                                  new() { Name = "Group B", Rounds = 2, From = [new() { Places = [5, 8] }] }] },
                new() { Name = "Championship group", Carry = PhaseCarry.Halved, Dates = new() { First = "2026-11-15", Last = "2027-05-01" },
                        Groups = [new() { Name = "Championship group", Rounds = 2,
                                          From = [new() { Group = "Group A", Places = [1, 2] }, new() { Group = "Group B", Places = [1, 2] }] }] },
            ],
        };
        Assert.Empty(PhaseProblems(TwoLeagues(ok)));

        var bad = new SeasonPhases
        {
            Kind = PhaseKinds.Stages,
            Stages =
            [
                new() { Name = "", Carry = PhaseCarry.None, Dates = new() { First = "2026-11-01", Last = "2026-08-01" },
                        Groups = [new() { Name = "A", Rounds = 0, From = [new() { Places = [1, 4] }] },
                                  new() { Name = "", Rounds = 2, From = [new() { League = "t-9", Places = [1, 4] }] }] },
                new() { Name = "Final group", Carry = PhaseCarry.None, Dates = new() { First = "2026-11-15", Last = "2027-05-01" },
                        Groups = [new() { Name = "Final group", Rounds = 2, From = [new() { League = "t-2", Places = [1, 9] }] },
                                  new() { Name = "Left over", Rounds = 2, From = [] }] },
            ],
        };
        Assert.Equal(
        [
            "Top: stage 1 needs a name",
            "Top: stage 1: its last match day is before its first",
            "Top: 'A' needs each pair to meet at least once",
            "Top: stage 1 is played in groups, so each one needs a name",
            "Top: a group of stage 1 takes clubs from 't-9', which is not a league of this country",
            "Top: Second has no 9th place for 'Final group' to take",
            "Top: 'Left over' doesn't say which clubs play in it",
        ], PhaseProblems(TwoLeagues(bad)));
    }

    [Fact]
    public void Problems_name_what_keeps_a_league_out()
    {
        var s = new CountryStructure
        {
            Country = 1, Name = "Test", Season = new() { Starts = "2026-07-01", Ends = "2027-06-30" },
            Leagues =
            [
                new() { Id = "t-1", Name = "Top", Source = ["Top"], Clubs = 4, Tiebreakers = ["points"], Dates = new() { First = "2026-08-01", Last = "2027-05-01" },
                        Relegation = [new() { To = "t-2", Places = [4, 4] }] },
                new() { Id = "t-2", Name = "Second", Source = ["Second"], Level = 2, Clubs = 4, Tiebreakers = ["points"], Dates = new() { First = "2026-08-01", Last = "" },
                        Promotion = [new() { To = "t-1", Places = [1, 5] }] },
            ],
        };
        var problems = StructureCheck.Problems(s, new Dictionary<string, long> { ["Top"] = 4, ["Second"] = 3 }).Select(p => p.Message);
        Assert.Equal(
        [
            "Second: needs the first and last match dates",
            "Second: set to 4 clubs, the data has 3",
            "Second: more places move up and down than it has clubs",
            "Second: is the lowest level: mark it as the bottom of the pyramid",
            "Between level 1 and 2: 1 club goes down but 5 come up, so the leagues would change size",
        ], problems);

        StructureRules.SetMovement(s.Leagues[1], new LeagueMovement(2, "t-1", [], 0, null, Bottom: true));
        problems = StructureCheck.Problems(s, new Dictionary<string, long> { ["Top"] = 4, ["Second"] = 4 }).Select(p => p.Message);
        Assert.Equal(
        [
            "Second: needs the first and last match dates",
            "Between level 1 and 2: 1 club goes down but 2 come up, so the leagues would change size",
        ], problems);
    }

    [Fact]
    public void Movement_is_set_as_counts_and_read_back()
    {
        var l = new LeagueStructure { Id = "x-2", Level = 2, Clubs = 24 };
        StructureRules.SetMovement(l, new LeagueMovement(2, "x-1", [new PlayoffTie("eliminator2-semis2-final1", "x-1", "2027-05-29", null)], 3, "x-3", false));
        Assert.Equal([1, 2], l.Promotion.Single().Places);
        Assert.Equal([3, 8], l.Playoffs.Single().Places);
        Assert.Equal([22, 24], l.Relegation.Single().Places);
        var m = StructureRules.Movement(l)!;
        Assert.Equal((2, 6, 3, 3), (m.Up, m.PlayoffTeams, m.Promoted, m.Down));

        // a second tie, against a club of the league above: it takes the place after the first bracket
        StructureRules.SetMovement(l, m with { Playoffs = [.. m.Playoffs, new PlayoffTie("final2", "x-1", null, new PlayoffOpponent { League = "x-1", Place = 15 })] });
        Assert.Equal([[3, 8], [9, 9]], l.Playoffs.Select(p => p.Places));
        m = StructureRules.Movement(l)!;
        Assert.Equal((7, 4, 3), (m.PlayoffTeams, m.Promoted, m.Down));

        l.Promotion[0].Places = [2, 3];                      // not from the top: written by hand
        Assert.Null(StructureRules.Movement(l));
    }

    [Fact]
    public void Groups_and_their_feeders_follow_the_leagues()
    {
        var england = StructureStore.Load(RepoFile("data", "structures", "england.json"));
        england.Groups.Clear();
        StructureRules.SyncGroups(england, StructureRules.Prefix(england));
        Assert.Equal(["eng-6"], england.Groups.Select(g => g.Id));
        var six = england.Groups[0];
        Assert.Empty(six.Feeders);                           // nothing is promoted into level 6: it's the bottom
        Assert.Equal(["eng-6n", "eng-6s"], six.Leagues);
        Assert.Contains(StructureRules.Targets(england, england.Leagues.First(l => l.Id == "eng-5"), up: false), t => t is { Id: "eng-6", IsGroup: true });
    }

    [Fact]
    public void A_draft_orders_the_leagues_by_strength()
    {
        var s = StructureRules.Draft(1, "Testland", [("Second", 18, 55.5), ("Top", 16, 63.0)], 2026);
        Assert.Equal(["Top", "Second"], s.Leagues.Select(l => l.Name));
        Assert.Equal([1, 2], s.Leagues.Select(l => l.Level));
        Assert.Equal([16, 18], s.Leagues.Select(l => l.Clubs));
        Assert.True(s.Leagues[1].Bottom);
        Assert.All(s.Leagues, l => Assert.NotEmpty(l.Verify));
    }

    [Fact]
    public void England_cups_make_brackets_that_end_in_a_final_of_two()
    {
        var england = StructureStore.Load(RepoFile("data", "structures", "england.json"));
        Assert.Equal(["eng-fa", "eng-lc", "eng-ft", "eng-cs"], england.Cups.Select(c => c.Id));
        foreach (var cup in england.Cups.Where(c => c.Kind == CupKinds.Knockout))
            Assert.Equal(2, CupRules.Preview(england, cup)[^1].Clubs);

        // the League Cup's ties match the real 2026/27 rounds: 2, 35, 23, 16
        var lc = CupRules.Preview(england, england.Cups.Single(c => c.Id == "eng-lc"));
        Assert.Equal([2, 35, 23, 16, 8, 4, 2, 1], lc.Select(r => r.Matches));
        Assert.Equal([4, 68, 11, 9, 0, 0, 0, 0], lc.Select(r => r.Entering));
    }

    [Fact]
    public void A_group_and_its_own_leagues_dont_enter_the_same_club_twice()
    {
        var england = StructureStore.Load(RepoFile("data", "structures", "england.json"));
        var cup = new CupStructure
        {
            Id = "eng-x", Name = "Test Cup", Kind = CupKinds.Knockout,
            Rounds = [new CupRound { Id = "r1", Name = "First round", Date = "2026-08-08" }],
            // National League North enters, then the level-6 group it belongs to: 24 + 24, not 24 + 48
            Entries = [new CupEntry { Round = "r1", League = "eng-6n" }, new CupEntry { Round = "r1", League = "eng-6" }],
        };
        Assert.Equal(48, CupRules.Entrants(england, cup)["r1"]);
    }

    [Fact]
    public void A_cup_that_doesnt_add_up_is_reported()
    {
        var england = StructureStore.Load(RepoFile("data", "structures", "england.json"));
        var clubs = england.Leagues.SelectMany(l => l.Source.Select(src => (src, (long)l.Clubs))).ToDictionary(x => x.src, x => x.Item2);
        Assert.DoesNotContain(StructureCheck.Problems(england, clubs), p => p.LeagueId!.StartsWith("eng-") && england.Cups.Any(c => c.Id == p.LeagueId));

        var fa = england.Cups.Single(c => c.Id == "eng-fa");
        fa.Entries.Single(e => e.League == "eng-1").Round = "r4";                    // 20 more clubs late
        fa.Entries.Add(new CupEntry { Round = "zz", League = "eng-9" });
        var cs = england.Cups.Single(c => c.Id == "eng-cs");
        cs.Participants[1].Cup = "eng-nope";
        var problems = StructureCheck.Problems(england, clubs).Where(p => p.LeagueId is "eng-fa" or "eng-cs").Select(p => p.Message).ToList();
        Assert.Contains("FA Cup: an entry names the round 'zz', which it doesn't have", problems);
        Assert.Contains("FA Cup: an entry names 'eng-9', which isn't a league of this country", problems);
        Assert.Contains(problems, m => m.StartsWith("FA Cup: the final would have "));
        Assert.Contains("Community Shield: a place names a cup this country doesn't have", problems);
    }

    /// <summary>Every country file: no problems but sizes (checked against themselves), and every knockout cup ends in a final of 2.</summary>
    [Fact]
    public void Every_country_file_holds_together()
    {
        var files = new StructureStore(RepoFile("data", "structures")).LoadAll();
        Assert.True(files.Count >= 5);
        foreach (var (file, s) in files)
        {
            StructureRules.SyncGroups(s, StructureRules.Prefix(s));
            // sizes checked against themselves: a league of several sources (Moldova's Liga 1,
            // whose two groups are two competitions in the data) shares its clubs between them
            var clubs = s.Leagues
                .SelectMany(l => l.Source.Select((src, i) => (src, size: (long)(l.Clubs / l.Source.Count + (i == 0 ? l.Clubs % l.Source.Count : 0)))))
                .GroupBy(x => x.src).ToDictionary(g => g.Key, g => g.First().size);
            var problems = StructureCheck.Problems(s, clubs).Select(p => $"{s.Name}: {p.Message}").ToList();
            Assert.Empty(problems);
            foreach (var cup in s.Cups.Where(c => c.Kind == CupKinds.Knockout))
            {
                var preview = CupRules.Preview(s, cup);
                Assert.True(preview[^1].Clubs == 2, $"{s.Name} {cup.Name}: final of {preview[^1].Clubs}");
            }
        }
    }

        [Fact]
    public void A_season_in_phases_counts_its_matches_and_takes_every_place()
    {
        var scotland = StructureStore.Load(RepoFile("data", "structures", "scotland.json"));
        var top = scotland.Leagues[0];
        // 12 clubs meet three times (33), then the top six and bottom six play five more
        Assert.Equal((38, 38), StructureRules.MatchesPerClub(top));

        var mexico = StructureStore.Load(RepoFile("data", "structures", "mexico.json"));
        var liga = mexico.Leagues[0];
        Assert.Equal(["Apertura", "Clausura"], liga.Phases!.Tournaments.Select(t => t.Name));
        Assert.Equal((34, 34), StructureRules.MatchesPerClub(liga));          // two 17-round tournaments

        var clubs = scotland.Leagues.SelectMany(l => l.Source.Select(src => (src, (long)l.Clubs))).ToDictionary(x => x.src, x => x.Item2);
        Assert.Empty(StructureCheck.Problems(scotland, clubs));

        top.Phases!.Groups[1].Places = [8, 12];                                // 7th would be in no group
        top.Phases.Carry = "doubled";
        Assert.Equal(
        [
            "William Hill Premiership: the split's groups have to take the places in order, from 1st down to the last club",
            "William Hill Premiership: unknown rule for the points taken into the split, 'doubled'",
        ], StructureCheck.Problems(scotland, clubs).Select(p => p.Message).Order());
    }

    [Fact]
    public void A_league_can_carry_more_than_one_promotion_tie()
    {
        var ukraine = StructureStore.Load(RepoFile("data", "structures", "ukraine.json"));
        StructureRules.SyncGroups(ukraine, StructureRules.Prefix(ukraine));         // the level-3 group is a relegation target
        var first = ukraine.Leagues.Single(l => l.Id == "ukr-2");
        var m = StructureRules.Movement(first)!;
        // two up directly, then 3rd and 4th against the Premier League's 14th and 13th
        Assert.Equal([14, 13], m.Playoffs.Select(t => t.Against!.Place));
        Assert.Equal([[3, 3], [4, 4]], first.Playoffs.Select(p => p.Places));
        Assert.Equal((2, 2, 4), (m.Up, m.PlayoffTeams, m.Promoted));

        var clubs = ukraine.Leagues.SelectMany(l => l.Source.Select(src => (src, (long)l.Clubs))).ToDictionary(x => x.src, x => x.Item2);
        Assert.Empty(StructureCheck.Problems(ukraine, clubs));

        // both ties against the same club: the level balance still adds up, so it needs saying on its own
        first.Playoffs[1].Against!.Place = 14;
        Assert.Equal(
            ["Ukrainian First League: two of its play-offs are against the same club, Ukrainian Premier League's 14th"],
            StructureCheck.Problems(ukraine, clubs).Select(p => p.Message));
    }

    /// <summary>England against the real NewLife Europe data, when the release is in the checkout.</summary>
    [Fact]
    public void England_matches_the_NewLife_clubs()
    {
        var europe = RepoFile("NewLife-1.5b7", "NewLife-1.5b7-Europe");
        if (!Directory.Exists(europe)) return;
        using var tmp = new TempDir();
        using var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        NewLifeImporter.Import(db, europe);

        var england = StructureStore.Load(RepoFile("data", "structures", "england.json"));
        var problems = StructureCheck.Problems(england, db.ClubsBySourceLeague(204)).Select(p => p.Message);
        Assert.Empty(problems);
    }
}
