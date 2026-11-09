using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A country that plays over the calendar year and writes its season out in stages: Argentina's
/// Torneo Federal A opens in four zones in March and splits into four groups again in August.
///
/// What these found: it is not the career's turn of the year that stops the second stage — the
/// same thing happens with both stages inside one career year. It is that the league is not the
/// career's own. Its first stage is laid out from the country's own season start, which for a
/// calendar-year country is months before the career's first day, and the first matchday of each
/// group is never played:
///
///   season 2026 Zona A: 10/12 played, 2026-02-07..2026-05-16, unplayed on 2026-02-07, 2026-02-07
///
/// Two fixtures short, so the stage never finishes, so <c>StagePlayed</c> is false and the stage
/// after it is never laid out. The career's own league does not suffer from it, which is why every
/// staged league in the files today works.
/// </summary>
public class CalendarYearStagesTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];

    /// <param name="over">
    /// Whether the first stage runs past the career's turn of the year. False puts both stages
    /// inside one career year, which is the control: it tells a stage that cannot be laid out at
    /// all from one that cannot be laid out across the year.
    /// </param>
    static (TempDir Tmp, WorldDb Db, string Structures, List<long> Clubs) World(int season, bool over)
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var clubs = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            var nation = db.Insert(Schemas.Nation,
                new Dictionary<string, object?> { ["name"] = "Testland", ["game_id"] = 1L, ["code"] = "TST" }, tx);
            foreach (var (name, n) in new[] { ("Top Flight", 8), ("Second Flight", 8) })
            {
            var competition = db.Insert(Schemas.Competition,
                new Dictionary<string, object?> { ["name"] = name, ["nation_id"] = nation, ["source_name"] = name }, tx);
            for (var c = 0; c < n; c++)
            {
                var club = db.Insert(Schemas.Club,
                    new Dictionary<string, object?> { ["name"] = $"{name} {c}", ["nation_id"] = nation, ["competition_id"] = competition }, tx);
                if (name == "Top Flight") clubs.Add(club);
                for (var i = 0; i < SquadPositions.Length; i++)
                {
                    var values = new Dictionary<string, object?>
                    {
                        ["name"] = $"{name}{c}-{i}", ["birth_date"] = $"{1990 + i}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                        ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                    };
                    foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = (long)Math.Min(99, 60 + c * 3 + i % 3);
                    db.Insert(Schemas.Player, values, tx);
                }
            }
            }
            tx.Commit();
        }

        // a calendar-year season: it opens in February and closes in December, so the career's
        // own year turns in the middle of it
        var year = season + 1;
        var firstEnds = over ? $"{year}-07-24" : $"{year}-05-16";
        var secondFrom = over ? $"{year}-08-07" : $"{year}-05-23";
        var secondTo = over ? $"{year}-10-30" : $"{year}-06-20";

        var structures = tmp.Sub("structures");
        StructureStore.Save(Path.Combine(structures, "testland.json"), new CountryStructure
        {
            Country = 1, Name = "Testland",
            Season = new SeasonDates { Starts = $"{year}-02-06", Ends = $"{year}-12-19" },
            Leagues =
            [
                new LeagueStructure
                {
                    Id = "t-0", Name = "Top Flight", Source = ["Top Flight"], Level = 1, Clubs = 8, Rounds = 2,
                    Tiebreakers = ["points"],
                    Dates = new MatchDates { First = $"{year}-02-06", Last = $"{year}-11-28" },
                    Relegation = [new Movement { To = "t-1", Places = [8, 8] }],
                },
                new LeagueStructure
                {
                    Id = "t-1", Name = "Second Flight", Source = ["Second Flight"], Level = 2, Clubs = 8, Rounds = 2,
                    Bottom = true, Tiebreakers = ["points"],
                    Promotion = [new Movement { To = "t-0", Places = [1, 1], Group = "Championship group" }],
                    Dates = new MatchDates { First = $"{year}-02-06", Last = secondTo },
                    Phases = new SeasonPhases
                    {
                        Kind = PhaseKinds.Stages,
                        Stages =
                        [
                            new SeasonStage
                            {
                                Name = "First stage", Carry = PhaseCarry.None,
                                Dates = new MatchDates { First = $"{year}-02-06", Last = firstEnds },
                                Groups =
                                [
                                    new StageGroup { Name = "Zona A", Rounds = 2 },
                                    new StageGroup { Name = "Zona B", Rounds = 2 },
                                ],
                            },
                            new SeasonStage
                            {
                                Name = "Second stage", Carry = PhaseCarry.None,
                                Dates = new MatchDates { First = secondFrom, Last = secondTo },
                                Groups =
                                [
                                    new StageGroup
                                    {
                                        Name = "Championship group", Rounds = 1,
                                        From = [new GroupEntry { Group = "Zona A", Places = [1, 2] },
                                                new GroupEntry { Group = "Zona B", Places = [1, 2] }],
                                    },
                                    new StageGroup
                                    {
                                        Name = "Relegation group", Rounds = 1,
                                        From = [new GroupEntry { Group = "Zona A", Places = [3, 4] },
                                                new GroupEntry { Group = "Zona B", Places = [3, 4] }],
                                    },
                                ],
                            },
                        ],
                    },
                },
            ],
        });
        return (tmp, db, structures, clubs);
    }

    /// <summary>What the league has actually been given, by season and phase, for the message.</summary>
    static string Laid(WorldDb db) => string.Join("\n  ", db.Connection
        .Query<(long Season, string? Phase, long Count, long Played, string From, string To, string? Left)>("""
            SELECT season, phase, count(*), count(home_goals), min(date), max(date),
                   (SELECT group_concat(date) FROM fixture x
                     WHERE x.season = f.season AND coalesce(x.phase,'-') = coalesce(f.phase,'-') AND x.home_goals IS NULL)
            FROM fixture f GROUP BY season, phase ORDER BY season, phase
            """)
        .Select(r => $"season {r.Season} {r.Phase ?? "(no phase)"}: {r.Played}/{r.Count} played, "
                   + $"{r.From}..{r.To}" + (r.Left is { Length: > 0 } ? $", unplayed on {r.Left}" : "")));

    [Theory]
    [InlineData(false)]   // both stages inside one career year
    [InlineData(true)]    // the first stage runs past the career's turn of the year
    public void The_stage_after_the_first_is_laid_out(bool over)
    {
        var season = DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var (tmp, db, structures, clubs) = World(season, over);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 7);

        // played to the end of the country's own season, rolling the career's year when it turns
        for (var i = 0; i < 900; i++)
        {
            if (string.CompareOrdinal(game.Info().Date, $"{season + 1}-12-19") >= 0) break;
            if (game.Info().SeasonOver) { game.NextSeason(); continue; }
            var r = game.Continue();
            if (r.Stopped == "match") game.Simulate(game.NextToPlay(clubs[0])!.Value);
        }

        var days = string.Join(", ", db.Connection.Query<(string Date, long N, long Played)>(
            "SELECT date, count(*), count(home_goals) FROM fixture WHERE phase = 'Zona A' AND season = (SELECT min(season) FROM fixture) GROUP BY date ORDER BY date")
            .Select(r => $"{r.Date}:{r.Played}/{r.N}"));
        var second = db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM fixture WHERE phase IN ('Championship group', 'Relegation group')");
        Assert.True(second > 0, $"the second stage was never laid out.\n  Zona A by day: {days}\n  {Laid(db)}");
    }
}
