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

    /// <summary>
    /// A career begun at a club of the calendar-year league. On 1 July that league is four months
    /// into its season, and those matches were played before you were appointed — your club's
    /// with the rest. They used to be left unplayed in the past, so the first thing the career
    /// asked of you in July was a match from March.
    /// </summary>
    [Fact]
    public void A_career_in_a_calendar_year_league_walks_in_with_its_first_half_played()
    {
        var season = DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var (tmp, db, structures, _) = World(season);
        using var _t = tmp;
        using var _d = db;
        var club = db.Connection.ExecuteScalar<long>("SELECT id FROM club WHERE name = 'Summer League 0'");
        var game = new CareerGame(db, structures);
        game.Start("Manager", club, seed: 7);

        var july = $"{season}-07-01";
        var before = db.Connection.Query<(long Count, long Played, long Yours)>("""
            SELECT count(*), count(home_goals), sum(home_club_id = @club OR away_club_id = @club) FROM fixture
            WHERE competition_id = (SELECT id FROM competition WHERE name = 'Summer League') AND date < @july
            """, new { club, july }).Single();
        Assert.True(before.Count > 0 && before.Yours > 0, "the league played nothing before July, so there is nothing to test");
        Assert.Equal(before.Count, before.Played);

        // nothing of yours is waiting in the past, and what is left starts after your first day
        Assert.Equal(0L, db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE home_goals IS NULL AND date < @july AND (home_club_id = @club OR away_club_id = @club)
            """, new { club, july }));
        Assert.True(db.Connection.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE home_goals IS NULL AND date >= @july AND (home_club_id = @club OR away_club_id = @club)
            """, new { club, july }) > 0, "the second half of the season was played as well");
    }

    /// <summary>
    /// The same country playing its season as an Apertura and a Clausura, each ended by a knockout,
    /// as Argentina's Liga Profesional does. The tournaments used to be moved into the career's own
    /// July-to-June year as if the league were yours: the Apertura of February to May went to the
    /// following spring, past the country's season, and was crammed into the autumn on top of the
    /// Clausura — so in July the league had played nothing and was playing two tournaments at once.
    /// </summary>
    [Fact]
    public void A_calendar_year_league_of_tournaments_has_played_its_first_on_the_way_in()
    {
        var season = DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var (tmp, db, structures, mine) = World(season);
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "summerland.json");
        var file = StructureStore.Load(path);
        var y = season + 1;
        ChampionPlayoff Knockout(string final) => new() { Name = "knockout", From = ChampionEntry.Table, Places = [1, 4], Final = final };
        file.Leagues[0].Rounds = 1;
        file.Leagues[0].Phases = new SeasonPhases
        {
            Kind = PhaseKinds.Tournaments,
            Tournaments =
            [
                new SeasonTournament { Name = "Apertura", Rounds = 1, Dates = new MatchDates { First = $"{y}-02-06", Last = $"{y}-04-24" },
                                       Playoff = Knockout($"{y}-05-22") },
                new SeasonTournament { Name = "Clausura", Rounds = 1, Dates = new MatchDates { First = $"{y}-07-24", Last = $"{y}-10-30" },
                                       Playoff = Knockout($"{y}-11-27") },
            ],
        };
        StructureStore.Save(path, file);

        var game = new CareerGame(db, structures);
        game.Start("Manager", mine, seed: 7);
        game.EnsureWorldSeason();

        var tournaments = db.Connection.Query<(string Phase, long Count, long Played, string From, string To)>("""
            SELECT phase, count(*), count(home_goals), min(date), max(date) FROM fixture
            WHERE competition_id = (SELECT id FROM competition WHERE name = 'Summer League') AND season = @season
            GROUP BY phase
            """, new { season }).ToDictionary(r => r.Phase);
        var what = string.Join("; ", tournaments.Values.Select(r => $"{r.Phase}: {r.Played}/{r.Count}, {r.From}..{r.To}"));
        Assert.True(tournaments.TryGetValue("Apertura", out var apertura), $"no Apertura was laid out. {what}");
        Assert.True(string.CompareOrdinal(apertura.To, $"{season}-07-01") < 0 && apertura.Played == apertura.Count,
            $"the Apertura is not the one played before the career began. {what}");
        Assert.True(tournaments.TryGetValue("Clausura", out var clausura) && string.CompareOrdinal(clausura.From, $"{season}-07-01") >= 0,
            $"the Clausura is not the one still to come. {what}");
        var final = db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cup_tie WHERE season = @season AND cup = 's-1-ch1' AND winner_club_id IS NOT NULL AND date < @july",
            new { season, july = $"{season}-07-01" });
        Assert.True(final > 0, $"the Apertura's knockout was not played on the way in. {what}");
    }

    /// <summary>
    /// A calendar-year country's cup, whose rounds run February to August, played two years in
    /// a row. Its second year begins in February, while the career is still in its first: the cup
    /// used to be played only under the career's season number, so the February and May rounds of
    /// the country's next season fell in the career's year before and were never drawn, and the
    /// cup was picked up in August with every club still in it at once.
    /// </summary>
    [Fact]
    public void A_calendar_year_cup_plays_its_next_season_from_its_first_round()
    {
        var season = DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var (tmp, db, structures, mine) = World(season);
        using var _t = tmp;
        using var _d = db;
        var path = Path.Combine(structures, "summerland.json");
        var file = StructureStore.Load(path);
        var y = season + 1;
        file.Cups =
        [
            new CupStructure
            {
                Id = "s-cup", Name = "Summer Cup", Kind = CupKinds.Knockout,
                Rounds =
                [
                    new CupRound { Id = "qf", Name = "Quarter-finals", Date = $"{y}-02-20" },
                    new CupRound { Id = "sf", Name = "Semi-finals", Date = $"{y}-05-15" },
                    new CupRound { Id = "f", Name = "Final", Date = $"{y}-08-20" },
                ],
                Entries = [new CupEntry { Round = "qf", League = "s-1", Selection = CupSelections.All }],
            },
        ];
        StructureStore.Save(path, file);

        var game = new CareerGame(db, structures);
        game.Start("Manager", mine, seed: 7);
        var until = $"{season + 1}-09-01";
        for (var i = 0; i < 400 && string.CompareOrdinal(game.Info().Date, until) < 0; i++)
        {
            if (game.Info().SeasonOver) { game.NextSeason(); continue; }
            game.SimulateTo(until);
        }

        var ties = db.Connection.Query<(long Season, string Round, string Date, long Count, long Decided)>("""
            SELECT season, round, min(date), count(*), count(winner_club_id) FROM career_cup_tie
            WHERE cup = 's-cup' GROUP BY season, round ORDER BY season, min(date)
            """).ToList();
        var what = string.Join("; ", ties.Select(t => $"{t.Season} {t.Round} {t.Date} {t.Decided}/{t.Count}"));
        foreach (var year in new[] { season, season + 1 })
        {
            var rounds = ties.Where(t => t.Season == year).ToList();
            Assert.True(rounds.Select(t => t.Round).SequenceEqual(["qf", "sf", "f"]), $"the {year} cup was not played round by round. {what}");
            Assert.True(rounds[0].Date.StartsWith($"{year}-0") && string.CompareOrdinal(rounds[0].Date, $"{year}-04-01") < 0,
                $"the {year} cup did not open in its own February. {what}");
            Assert.True(rounds.All(t => t.Decided == t.Count) && rounds[0].Count == 4 && rounds[^1].Count == 1,
                $"the {year} cup is not a full bracket of eight, played out. {what}");
        }
    }

    /// <summary>
    /// What the World tab offers for each country in February, when the calendar-year country has
    /// opened its next season and the career is still in its year. The seasons used to be one list
    /// for the whole world, and every screen opened on the career's: the July-to-June country was
    /// offered a next season nobody had played in, and the calendar-year one opened on the season
    /// it had finished rather than the one it was playing.
    /// </summary>
    [Fact]
    public void Each_country_offers_its_own_seasons_and_opens_on_the_one_it_is_playing()
    {
        var season = DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;
        var (tmp, db, structures, mine) = World(season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", mine, seed: 7);
        var until = $"{season + 1}-04-15";
        for (var i = 0; i < 100 && string.CompareOrdinal(game.Info().Date, until) < 0; i++)
            game.SimulateTo(until);
        Assert.Equal(season, db.Connection.ExecuteScalar<int>("SELECT season FROM career"));

        var summer = game.CountrySeason('S');
        Assert.Equal(season + 1, summer.Season);
        Assert.Equal([$"{season + 1}", $"{season}"], summer.Seasons.Select(x => x.Label));
        Assert.Equal(season + 1, game.WorldSeasonNow("s-1"));
        Assert.True(game.WorldLeagueOf("s-1")!.Played > 0, "the calendar-year league opens on a season nobody has played in");

        var home = game.CountrySeason('H');
        Assert.Equal(season, home.Season);
        Assert.Equal([$"{season}/{(season + 1) % 100:00}"], home.Seasons.Select(x => x.Label));
    }

    static string Report(List<(long Season, long Count, long Played, string From, string To)> laid) =>
        "What it was given: " + string.Join("; ", laid.Select(r => $"season {r.Season}: {r.Played}/{r.Count}, {r.From}..{r.To}"));
}
