using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Tournaments played in zones (TournamentZones): the Liga Profesional draws its thirty clubs into
/// two zones of fifteen for the year, plays each Apertura and Clausura inside them with a round
/// against the other zone, and sends the best eight of each zone into a knockout, first of one
/// zone against eighth of the other. Here it is ten clubs in two zones of five.
/// </summary>
public class ZonedTournamentTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    static (TempDir Tmp, WorldDb Db, string Structures, List<long> TopClubs, List<long> SecondClubs) World(
        int season, int topClubs, SeasonPhases top, List<Playoff>? secondPlayoffs = null)
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var clubs = new Dictionary<int, List<long>> { [1] = [], [2] = [] };
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation,
                new Dictionary<string, object?> { ["name"] = "Testland", ["game_id"] = 1L, ["code"] = "TST" }, tx);
            foreach (var (name, level, count) in new[] { ("Top Flight", 1, topClubs), ("Second Flight", 2, 8) })
            {
                var league = db.Insert(Schemas.Competition,
                    new Dictionary<string, object?> { ["name"] = name, ["nation_id"] = nation, ["source_name"] = name }, tx);
                for (var c = 0; c < count; c++)
                {
                    var club = db.Insert(Schemas.Club,
                        new Dictionary<string, object?> { ["name"] = $"{name} {c}", ["nation_id"] = nation, ["competition_id"] = league }, tx);
                    clubs[level].Add(club);
                    for (var i = 0; i < SquadPositions.Length; i++)
                    {
                        var values = new Dictionary<string, object?>
                        {
                            ["name"] = $"{name}{c}-{i}", ["birth_date"] = $"{1990 + i}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                            ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                        };
                        foreach (var a in Schemas.Abilities)
                            values[Schemas.ColumnOf(a)] = (long)Math.Min(99, (level == 1 ? 60 : 48) + c * 3 + i % 3);
                        db.Insert(Schemas.Player, values, tx);
                    }
                }
            }
            tx.Commit();
        }

        var structures = tmp.Sub("structures");
        StructureStore.Save(Path.Combine(structures, "testland.json"), new CountryStructure
        {
            Country = 1,
            Name = "Testland",
            Season = new SeasonDates { Starts = $"{season}-07-01", Ends = $"{season + 1}-06-30" },
            Leagues =
            [
                new LeagueStructure
                {
                    Id = "test-1", Name = "Top Flight", Source = ["Top Flight"], Level = 1, Clubs = topClubs, Rounds = 1,
                    Phases = top,
                    Dates = new MatchDates { First = $"{season}-08-08", Last = $"{season + 1}-05-16" },
                },
                new LeagueStructure
                {
                    Id = "test-2", Name = "Second Flight", Source = ["Second Flight"], Level = 2, Clubs = 8, Rounds = 2,
                    Playoffs = secondPlayoffs ?? [], Bottom = true,
                    Dates = new MatchDates { First = $"{season}-08-08", Last = $"{season + 1}-05-16" },
                },
            ],
        });
        return (tmp, db, structures, clubs[1], clubs[2]);
    }

    static void PlayOut(CareerGame game, long club)
    {
        for (var i = 0; i < 500; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); return; }
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(club)!.Value);
        }
        throw new InvalidOperationException("the season never ended");
    }

    static SeasonPhases Zoned(int season, int interzonal = 1, ChampionPlayoff? apertura = null) => new()
    {
        Kind = PhaseKinds.Tournaments,
        Table = PhaseTables.Aggregate,
        Zones = ["Zona A", "Zona B"],
        Interzonal = interzonal,
        Tournaments =
        [
            new SeasonTournament
            {
                Name = "Apertura", Rounds = 1, Playoff = apertura,
                Dates = new MatchDates { First = $"{season}-08-08", Last = $"{season}-12-12" },
            },
            new SeasonTournament
            {
                Name = "Clausura", Rounds = 1,
                Dates = new MatchDates { First = $"{season + 1}-01-16", Last = $"{season + 1}-05-16" },
            },
        ],
    };

    static List<(long Home, long Away, string? Phase)> Fixtures(WorldDb db, long competition) =>
        db.Connection.Query<(long Home, long Away, string? Phase)>("""
            SELECT home_club_id, away_club_id, phase FROM fixture WHERE competition_id = @competition AND cup IS NULL
            """, new { competition }).ToList();

    static long CompetitionOf(WorldDb db, long club) =>
        db.Connection.ExecuteScalar<long>("SELECT competition_id FROM club WHERE id = @club", new { club });

    [Fact]
    public void Each_tournament_is_played_inside_the_zones_drawn_for_the_season()
    {
        var (tmp, db, structures, clubs, _) = World(Season, 10, Zoned(Season));
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        var fixtures = Fixtures(db, CompetitionOf(db, clubs[0]));

        Dictionary<long, string> ZonesOf(string tournament) => fixtures
            .Where(f => f.Phase?.StartsWith(tournament + TournamentZones.Separator) == true)
            .SelectMany(f => new[] { (f.Home, f.Phase!), (f.Away, f.Phase!) })
            .Distinct()
            .ToDictionary(x => x.Item1, x => x.Item2[(tournament.Length + TournamentZones.Separator.Length)..]);

        var apertura = ZonesOf("Apertura");
        var clausura = ZonesOf("Clausura");
        // every club in exactly one zone of five, and the same zone in both tournaments
        Assert.Equal(10, apertura.Count);
        Assert.All(apertura.GroupBy(x => x.Value), g => Assert.Equal(5, g.Count()));
        Assert.All(apertura, x => Assert.Equal(x.Value, clausura[x.Key]));

        foreach (var tournament in new[] { "Apertura", "Clausura" })
        {
            var mine = fixtures.Where(f => f.Phase == tournament || f.Phase?.StartsWith(tournament + TournamentZones.Separator) == true).ToList();
            // a zone's matches are between two clubs of that zone, and a match carrying the
            // tournament's own name is between two zones
            Assert.All(mine.Where(f => f.Phase != tournament), f => Assert.Equal(apertura[f.Home], apertura[f.Away]));
            Assert.All(mine.Where(f => f.Phase == tournament), f => Assert.NotEqual(apertura[f.Home], apertura[f.Away]));
            // four inside the zone, one on the day it is free, one interzonal round: six each
            Assert.All(clubs, c => Assert.Equal(6, mine.Count(f => f.Home == c || f.Away == c)));
            // and nobody meets the same club twice in one tournament
            Assert.Equal(mine.Count, mine.Select(f => (Math.Min(f.Home, f.Away), Math.Max(f.Home, f.Away))).Distinct().Count());
        }
    }

    [Fact]
    public void A_zone_has_its_own_table_counting_the_matches_against_the_other_zone()
    {
        var (tmp, db, structures, clubs, _) = World(Season, 10, Zoned(Season));
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var whole = game.WorldTable("test-1", "Apertura");
        var a = game.WorldTable("test-1", TournamentZones.Phase("Apertura", "Zona A"));
        var b = game.WorldTable("test-1", TournamentZones.Phase("Apertura", "Zona B"));
        Assert.Equal(10, whole.Count);
        Assert.Equal(5, a.Count);
        Assert.Equal(5, b.Count);
        Assert.Empty(a.Select(r => r.ClubId).Intersect(b.Select(r => r.ClubId)));
        // a zone's table is its clubs' whole tournament, interzonal matches included
        Assert.All(a.Concat(b), r => Assert.Equal(6, r.Played));
        Assert.All(a.Concat(b), r => Assert.Equal(whole.Single(w => w.ClubId == r.ClubId).Points, r.Points));
        // and the season's table is both tournaments
        Assert.All(game.WorldTable("test-1"), r => Assert.Equal(12, r.Played));

        // the screens list each tournament and then its zones
        var phases = game.LeaguePhases(CompetitionOf(db, clubs[0])).Select(p => p.Phase).ToList();
        Assert.Equal(["Apertura", "Apertura · Zona A", "Apertura · Zona B", "Clausura", "Clausura · Zona A", "Clausura · Zona B"], phases);
    }

    /// <summary>
    /// What the World tab shows for a tournament played in zones: the zones' tables, one under the
    /// other and each numbered from its own first, with the places into the knockout marked on each.
    /// It used to show one table of every club, which is not how the tournament is decided.
    /// </summary>
    [Fact]
    public void A_zoned_tournament_is_shown_as_its_zones_tables()
    {
        var (tmp, db, structures, clubs, _) = World(Season, 10, Zoned(Season,
            apertura: new ChampionPlayoff { Name = "Apertura knockout", Places = [1, 2], Format = "", Final = $"{Season + 1}-01-09" }));
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var shown = game.WorldZoneTables("test-1", "Apertura")!;
        Assert.Equal(["Zona A", "Zona B"], shown.Select(r => r.Group).Distinct());
        Assert.All(shown.GroupBy(r => r.Group), g => Assert.Equal([1, 2, 3, 4, 5], g.Select(r => r.Position)));
        Assert.Equal(game.WorldTable("test-1", TournamentZones.Phase("Apertura", "Zona A")).Select(r => r.ClubId),
            shown.Where(r => r.Group == "Zona A").Select(r => r.ClubId));

        var marks = game.TableMarks("test-1", "Apertura", null);
        Assert.Equal([("Zona A", 1), ("Zona A", 2), ("Zona B", 1), ("Zona B", 2)], marks.Select(m => (m.Group!, m.Position)));
        // a zone, the season and a tournament without zones are shown as they always were
        Assert.Null(game.WorldZoneTables("test-1", TournamentZones.Phase("Apertura", "Zona A")));
        Assert.Null(game.WorldZoneTables("test-2", "Apertura"));
    }

    [Fact]
    public void The_knockout_takes_the_best_of_each_zone_first_of_one_against_last_of_the_other()
    {
        var (tmp, db, structures, clubs, _) = World(Season, 10, Zoned(Season,
            apertura: new ChampionPlayoff { Name = "Apertura knockout", Places = [1, 2], Format = "", Final = $"{Season + 1}-01-09" }));
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var a = game.WorldTable("test-1", TournamentZones.Phase("Apertura", "Zona A")).Select(r => r.ClubId).ToList();
        var b = game.WorldTable("test-1", TournamentZones.Phase("Apertura", "Zona B")).Select(r => r.ClubId).ToList();
        var first = db.Connection.Query<(long Home, long Away)>("""
            SELECT home_club_id, away_club_id FROM career_cup_tie WHERE cup = 'test-1-ch1' AND round_no = 0
            """).Select(t => (Math.Min(t.Home, t.Away), Math.Max(t.Home, t.Away))).ToHashSet();
        // four clubs, two semi-finals: 1st A v 2nd B and 1st B v 2nd A
        Assert.Equal(
            new[] { (a[0], b[1]), (b[0], a[1]) }.Select(t => (Math.Min(t.Item1, t.Item2), Math.Max(t.Item1, t.Item2))).ToHashSet(),
            first);
        Assert.NotNull(game.ChampionOf("test-1", "Apertura"));
    }

    [Fact]
    public void The_structure_counts_a_zoned_tournament_s_matches()
    {
        var league = new LeagueStructure { Id = "x", Clubs = 30, Phases = Zoned(2026) };
        // fourteen in the zone, one on the free day, one interzonal: sixteen a tournament
        Assert.Equal((32, 32), StructureRules.MatchesPerClub(league));
        league.Phases.Tournaments[0].Playoff = new ChampionPlayoff { Places = [1, 16], Final = "2027-01-09" };
        var country = new CountryStructure { Country = 1, Name = "X", Leagues = [league] };
        Assert.Contains(StructureCheck.Problems(country, new Dictionary<string, long>()), p => p.Message.Contains("of each zone"));
    }

    [Fact]
    public void A_bracket_written_out_round_by_round_pairs_every_club_it_is_given()
    {
        // six clubs: three ties, nobody through without playing — a format would have given the
        // best two a bye to make a bracket of eight
        var (tmp, db, structures, clubs, second) = World(Season, 10, Zoned(Season), secondPlayoffs:
        [
            new Playoff
            {
                For = "promotion", Format = "knockout", Final = $"{Season + 1}-06-13",
                Stages =
                [
                    new PlayoffStage { Id = "r1", Name = "First round", Date = $"{Season + 1}-05-30", From = [new StageSource { Places = [1, 6] }], WinnersTo = "r2" },
                    new PlayoffStage { Id = "r2", Name = "Semi-final", Date = $"{Season + 1}-06-06", From = [new StageSource { Stage = "r1", Of = StageOutcome.Winners }], WinnersTo = "r3" },
                    new PlayoffStage { Id = "r3", Name = "Final", Date = $"{Season + 1}-06-13", From = [new StageSource { Stage = "r2", Of = StageOutcome.Winners }], WinnersTo = "test-1" },
                ],
            },
        ]);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        PlayOut(game, clubs[0]);

        var ties = db.Connection.Query<(long Round, long? Away)>("""
            SELECT round_no, away_club_id FROM career_cup_tie WHERE cup LIKE 'test-2-po%' ORDER BY round_no
            """).ToList();
        Assert.Equal(3, ties.Count(t => t.Round == 0 && t.Away != null));
        Assert.DoesNotContain(ties, t => t.Round == 0 && t.Away == null);
        // three winners: one bye, one semi-final, then the final
        Assert.Single(ties, t => t.Round == 1 && t.Away == null);
        Assert.Single(ties, t => t.Round == 1 && t.Away != null);
        Assert.Single(ties, t => t.Round == 2);
    }
}
