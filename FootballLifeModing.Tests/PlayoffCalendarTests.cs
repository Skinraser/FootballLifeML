using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Tests;

/// <summary>
/// A league's play-off is a competition of its own on the world calendar: it is declared on the
/// league whose places it decides, but it is not that league's matches and it shows as its own row.
/// </summary>
public class PlayoffCalendarTests
{
    static CountryStructure Country() => new()
    {
        Country = 1, Name = "Testland",
        Season = new SeasonDates { Starts = "2026-07-01", Ends = "2027-06-30" },
        Leagues =
        [
            new LeagueStructure
            {
                Id = "t-1", Name = "Top Flight", Level = 1, Clubs = 20, Rounds = 2,
                Dates = new MatchDates { First = "2026-08-08", Last = "2027-05-16" },
            },
            new LeagueStructure
            {
                Id = "t-2", Name = "Second Tier", Level = 2, Clubs = 24, Rounds = 2, Bottom = true,
                Dates = new MatchDates { First = "2026-08-08", Last = "2027-05-08" },
                Playoffs =
                [
                    new Playoff { For = "promotion", To = "t-1", Places = [3, 6], Format = "knockout", Final = "2027-05-29" },
                ],
            },
        ],
    };

    [Fact]
    public void A_leagues_play_off_is_a_row_of_its_own_not_part_of_the_league()
    {
        var rows = WorldCalendar.All([Country()], []);
        var po = Assert.Single(rows.Where(r => r.Kind == WorldCalendar.Playoff));
        Assert.Equal("t-2-po1", po.Id);
        Assert.Equal("Second Tier promotion play-off", po.Name);
        Assert.Equal("Testland", po.Scope);
        Assert.Equal(2, po.Level);
        // four clubs, so semi-finals and a final, ending on the day the file gives
        Assert.Equal(2, po.Stages.Count);
        Assert.Equal("Final", po.Stages[^1].Name);
        Assert.Equal(new DateOnly(2027, 5, 29), po.Ends);
        Assert.Equal(new DateOnly(2027, 5, 22), po.Starts);
        // and it runs after the league it belongs to has finished
        var league = rows.First(r => r.Id == "t-2");
        Assert.True(po.Starts > league.Ends, "the play-off starts before its league is over");
    }

    [Fact]
    public void A_league_with_no_play_off_adds_no_row()
    {
        var country = Country();
        country.Leagues[1].Playoffs = [];
        Assert.Empty(WorldCalendar.All([country], []).Where(r => r.Kind == WorldCalendar.Playoff));
    }

    [Fact]
    public void Moldovas_promotion_play_off_shows_as_its_own_competition()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "../../../../data/structures");
        if (!Directory.Exists(dir)) return;
        var moldova = new StructureStore(dir).LoadAll().Select(f => f.Structure)
            .FirstOrDefault(s => s.Name == "Moldova");
        if (moldova == null) return;
        // the Super Liga's: Liga 2 has a play-off of its own
        var po = Assert.Single(WorldCalendar.Of(moldova).Where(r => r.Kind == WorldCalendar.Playoff && r.Id == "mol-1-po1"));
        // the bracket as the file writes it out: the four rounds it names, under their own names
        Assert.Equal(["Round 1", "Quarter-final", "Semi-final", "Final"], po.Stages.Select(st => st.Name));
        // it gives none of them a day, so they fall a week apart after the league's last match
        Assert.Equal(new DateOnly(2027, 6, 20), po.Ends);
        Assert.Equal(new DateOnly(2027, 5, 30), po.Starts);
    }
    static CountryStructure? Load(string name)
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "../../../../data/structures");
        return !Directory.Exists(dir)
            ? null
            : new StructureStore(dir).LoadAll().Select(f => f.Structure).FirstOrDefault(s => s.Name == name);
    }

    [Fact]
    public void A_league_of_two_tournaments_has_a_champion_play_off_for_each_named_for_it()
    {
        if (Load("Mexico") is not { } mexico) return;
        var rows = WorldCalendar.Of(mexico).Where(r => r.Id.StartsWith("mex-1-ch")).ToList();
        // the Apertura and the Clausura each decide a champion: two competitions, not one
        Assert.Equal(2, rows.Count);
        Assert.Contains(rows, r => r.Name.Contains("Liguilla") && r.Name.Contains("(Apertura)"));
        Assert.Contains(rows, r => r.Name.Contains("Liguilla") && r.Name.Contains("(Clausura)"));
        // eight clubs: quarter-finals, semi-finals and a final
        Assert.All(rows, r => Assert.Equal(3, r.Stages.Count));
        // and they are months apart, one ending each half of the season
        Assert.True(rows.Min(r => r.Ends) < rows.Max(r => r.Starts), "the two liguillas overlap");
    }

    /// <summary>
    /// Ecuador's Serie A as LigaPro plays it since 2026: thirty rounds, then a split three ways
    /// with every point carried. The title is the hexagonal's to decide, so there is no final and
    /// no title play-off on the calendar.
    /// </summary>
    [Fact]
    public void Ecuadors_title_is_decided_by_a_hexagonal_not_a_final()
    {
        if (Load("Ecuador") is not { } ecuador) return;
        Assert.DoesNotContain(WorldCalendar.Of(ecuador), r => r.Id == "ecu-1-ch");
        var top = ecuador.Leagues.Single(l => l.Id == "ecu-1");
        Assert.Equal(16, top.Clubs);
        Assert.Equal(2, top.Rounds);
        Assert.Equal(PhaseKinds.Split, top.Phases!.Kind);
        Assert.Equal(PhaseCarry.Full, top.Phases.Carry);
        Assert.Equal([[1, 6], [7, 10], [11, 16]], top.Phases.Groups.Select(g => g.Places));
        Assert.All(top.Phases.Groups, g => Assert.Equal(2, g.Rounds));
    }

    [Fact]
    public void A_club_that_waits_at_the_final_adds_the_round_it_waits_for()
    {
        if (Load("Uruguay") is not { } uruguay) return;
        var row = Assert.Single(WorldCalendar.Of(uruguay).Where(r => r.Id == "uru-1-ch"));
        // the two tournament winners settle it between them, then the annual table's leader
        Assert.Equal(2, row.Stages.Count);
        Assert.Equal("Final", row.Stages[^1].Name);
    }
}
