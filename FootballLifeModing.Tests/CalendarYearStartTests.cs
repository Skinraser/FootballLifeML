using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// A country that plays over the calendar year, and a career that begins in the middle of one.
///
/// The structure files do not all describe the same year: England's season starts in July 2026
/// and Norway's on 1 January 2027, and both describe the football of the same moment. The years
/// between a file's season and the season being played used to be worked out once for the whole
/// world, from whichever country happened to come first — so with an England in the files, every
/// calendar-year country was placed a year late. A career beginning in July 2026 found Brazil,
/// Norway, Sweden and Argentina's lower tiers with a season laid out from the following spring
/// and not a match played: no champion, no final table, and nothing for their continental places
/// to be read from.
///
/// It takes two countries to see it, which is why it survived: with one country in the files the
/// world's one base season is that country's own, and the placing comes out right by accident.
/// </summary>
public class CalendarYearStartTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];

    /// <summary>
    /// Two countries: the career's own, playing July to June, and another that plays the calendar
    /// year and whose file therefore describes the year after. Both describe the same moment.
    /// </summary>
    static (TempDir Tmp, WorldDb Db, string Structures, long Mine) World(int season)
    {
        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        long mine = 0;
        using (var tx = db.Connection.BeginTransaction())
        {
            foreach (var (country, league, code) in new[] { ("Homeland", "Home League", "HOM"), ("Summerland", "Summer League", "SUM") })
            {
                var nation = db.Insert(Schemas.Nation,
                    new Dictionary<string, object?> { ["name"] = country, ["game_id"] = (long)code[0], ["code"] = code }, tx);
                var competition = db.Insert(Schemas.Competition,
                    new Dictionary<string, object?> { ["name"] = league, ["nation_id"] = nation, ["source_name"] = league }, tx);
                for (var c = 0; c < 8; c++)
                {
                    var club = db.Insert(Schemas.Club,
                        new Dictionary<string, object?> { ["name"] = $"{league} {c}", ["nation_id"] = nation, ["competition_id"] = competition }, tx);
                    if (league == "Home League" && c == 0) mine = club;
                    for (var i = 0; i < SquadPositions.Length; i++)
                    {
                        var values = new Dictionary<string, object?>
                        {
                            ["name"] = $"{league}{c}-{i}", ["birth_date"] = $"{1990 + i}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                            ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                        };
                        foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = (long)Math.Min(99, 60 + c * 3 + i % 3);
                        db.Insert(Schemas.Player, values, tx);
                    }
                }
            }
            tx.Commit();
        }

        var structures = tmp.Sub("structures");
        // the career's own country: July to June, so its file describes the season being started
        StructureStore.Save(Path.Combine(structures, "homeland.json"), new CountryStructure
        {
            Country = 'H', Name = "Homeland",
            Season = new SeasonDates { Starts = $"{season}-07-01", Ends = $"{season + 1}-06-30" },
            Leagues =
            [
                new LeagueStructure
                {
                    Id = "h-1", Name = "Home League", Source = ["Home League"], Level = 1, Clubs = 8, Rounds = 2,
                    Bottom = true, Tiebreakers = ["points"],
                    Dates = new MatchDates { First = $"{season}-08-08", Last = $"{season + 1}-05-15" },
                },
            ],
        });
        // and a calendar-year country, whose file describes the year after, as Norway's and
        // Brazil's do. The career begins in July, four months into this country's own season.
        StructureStore.Save(Path.Combine(structures, "summerland.json"), new CountryStructure
        {
            Country = 'S', Name = "Summerland",
            Season = new SeasonDates { Starts = $"{season + 1}-01-01", Ends = $"{season + 1}-12-31" },
            Leagues =
            [
                new LeagueStructure
                {
                    Id = "s-1", Name = "Summer League", Source = ["Summer League"], Level = 1, Clubs = 8, Rounds = 2,
                    Bottom = true, Tiebreakers = ["points"],
                    Dates = new MatchDates { First = $"{season + 1}-03-28", Last = $"{season + 1}-11-28" },
                },
            ],
        });
        return (tmp, db, structures, mine);
    }

    [Fact]
    public void A_calendar_year_league_plays_the_season_it_is_already_in()
    {
        var season = DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var (tmp, db, structures, mine) = World(season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", mine, seed: 7);

        var laid = db.Connection.Query<(long Season, long Count, long Played, string From, string To)>("""
            SELECT season, count(*), count(home_goals), min(date), max(date) FROM fixture
            WHERE competition_id = (SELECT id FROM competition WHERE name = 'Summer League')
            GROUP BY season ORDER BY season
            """).ToList();
        Assert.True(laid.Count > 0, "the calendar-year league was never laid out at all");
        var first = laid[0];

        // its first season is the one under way on the career's first day — March of the career's
        // own year — and not the one beginning the following March
        Assert.True(first.From.StartsWith($"{season}-"),
            $"it opens on {first.From}, a year after the career began in July {season}. {Report(laid)}");

        // and because it opened before the career's first day, the world has played those months
        // on the way in: a league the career has not reached is not a league that has played nothing
        Assert.True(first.Played > 0,
            $"not one of its {first.Count} matches was played on the way in. {Report(laid)}");
    }

    static string Report(List<(long Season, long Count, long Played, string From, string To)> laid) =>
        "What it was given: " + string.Join("; ", laid.Select(r => $"season {r.Season}: {r.Played}/{r.Count}, {r.From}..{r.To}"));
}
