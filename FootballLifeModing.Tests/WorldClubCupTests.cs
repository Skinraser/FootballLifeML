using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// FIFA's competitions for clubs (the Club World Cup, the Intercontinental Cup): played like a
/// confederation's, their field taken from what clubs won in the confederations' own cups
/// (CareerGame.WorldClubCups).
/// </summary>
public class WorldClubCupTests
{
    static int Season => DateTime.Today.Month >= 7 ? DateTime.Today.Year : DateTime.Today.Year - 1;

    static BodyStructure Fifa(int? every = null, string? date = null, bool adds = false, bool window = false, int years = 1,
                              int rankingPlaces = 1, RankingDef? ranking = null) => new()
    {
        Id = "fifa", Name = "FIFA", Kind = "world",
        Rankings = ranking != null ? [ranking] : [],
        Competitions =
        [
            new CompetitionDef
            {
                Id = "world-club-cup", Name = "World Club Final", Kind = "club", Edition = $"{Season + 1}", Every = every,
                Entry = new EntryRules
                {
                    Ranking = ranking?.Id,
                    Rows = rankingPlaces > 0
                        ? [new AccessRow { Members = ["UEFA"], Places = [new SlotPlace { Slot = "ranking", Stage = "wcc-f", Count = rankingPlaces }] }]
                        : [],
                    Holders = [new HolderEntry { Of = "tbf/tcl", Place = "winner", Stage = "wcc-f", Adds = adds, Window = window, Years = years }],
                    CountryCap = 1,
                },
                Stages =
                [
                    new StageDef
                    {
                        Id = "wcc-f", Name = "Final", Kind = "final", Clubs = 2, Legs = 1, ExtraTime = true, Penalties = true, Neutral = true,
                        Dates = [date ?? $"{Season + 1}-01-21"],
                    },
                ],
            },
        ],
    };

    /// <summary>ContinentalTests' four countries and their confederation, made UEFA's, with FIFA over them.</summary>
    static (TempDir, WorldDb, string, List<long>) World()
    {
        var (tmp, db, structures, first) = ContinentalTests.Continent(Season);
        db.Connection.Execute("UPDATE nation SET confederation = 1");
        var file = Path.Combine(structures, "confederations", "test");
        var body = BodyStore.Load(file);
        body.Confederation = "UEFA";
        BodyStore.Save(file, body);
        return (tmp, db, structures, first);
    }

    static void PlayUntil(CareerGame game, long club, DateOnly until)
    {
        for (var i = 0; i < 400; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(club) is { } fixtureId) game.Simulate(fixtureId);
            if (DateOnly.Parse(r.Date) > until || r.Stopped == "season-end") return;
        }
    }

    [Fact]
    public void The_holder_meets_the_best_club_of_its_confederation()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        BodyStore.Save(Path.Combine(structures, "confederations", "fifa"), Fifa());
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        // the confederation's cup was won by one of TSA's clubs the season before the career
        db.Connection.Execute("INSERT INTO career_cont_won (edition, competition, club_id) VALUES (@e, 'tcl', @club)",
            new { e = Season - 1, club = clubs[1] });
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 28));

        var entered = db.Connection.Query<long>("SELECT club_id FROM career_cont_entry WHERE competition = 'world-club-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'world-club-cup')").ToList();
        Assert.Equal(2, entered.Count);
        Assert.Contains(clubs[1], entered);
        // one club a country: the other is not TSA's
        var nations = db.Connection.Query<long>("SELECT nation_id FROM club WHERE id IN @entered", new { entered }).Distinct().Count();
        Assert.Equal(2, nations);
        // the other place is the confederation's best club not in yet: with no results in its own
        // cups, its best association's champion
        Assert.Equal(1, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'world-club-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'world-club-cup') AND home_goals IS NOT NULL"));
        Assert.NotNull(db.Connection.ExecuteScalar<long?>(
            "SELECT club_id FROM career_cont_won WHERE competition = 'world-club-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'world-club-cup')"));
    }

    [Fact]
    public void A_holder_the_career_has_not_crowned_yet_is_stood_in_for_by_its_confederation()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        BodyStore.Save(Path.Combine(structures, "confederations", "fifa"), Fifa(adds: true));
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        // nobody has won the confederation's cup in this career: its best club takes the place
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 28));

        Assert.Equal(2, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_cont_entry WHERE competition = 'world-club-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'world-club-cup')"));
        Assert.Equal(1, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_match WHERE competition = 'world-club-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'world-club-cup') AND home_goals IS NOT NULL"));
    }

    [Fact]
    public void A_competition_played_every_four_years_skips_the_years_between()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        // written for an edition a year before this one, every four years: this year has none
        BodyStore.Save(Path.Combine(structures, "confederations", "fifa"), Fifa(every: 4, date: $"{Season}-01-21"));
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        db.Connection.Execute("INSERT INTO career_cont_won (edition, competition, club_id) VALUES (@e, 'tcl', @club)",
            new { e = Season - 1, club = clubs[1] });
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 28));

        // its own edition, in January of the career's first year, is played on the way in; the
        // next year has none
        Assert.Equal(0, db.Connection.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE competition = 'world-club-cup' AND edition = @e", new { e = Season + 1 }));
    }

    /// <summary>FIFA's Club World Cup ranking, with the numbers of 2025's: 3 a win, 1 a draw, 3 a round; UEFA's coefficient's.</summary>
    static RankingDef CwcRanking(params RankingRow[] seed) => new()
    {
        Id = "cwc-clubs", Name = "Club World Cup ranking", Of = "club", Method = "fifa_cwc_club", Seasons = 4,
        Points = new()
        {
            ["win"] = 3, ["draw"] = 1, ["main"] = 0, ["stage"] = 3,
            ["uefa_win"] = 2, ["uefa_draw"] = 1, ["uefa_main"] = 4, ["uefa_early"] = 0, ["uefa_round_of_16"] = 5, ["uefa_stage"] = 1,
        },
        Columns = [new RankingColumn { Label = $"tbf/tcl {Season - 1}/{Season % 100:00}", Weight = 1 }],
        Table = seed.ToList(),
    };

    static List<long> Entered(WorldDb db) => db.Connection.Query<long>(
        "SELECT club_id FROM career_cont_entry WHERE competition = 'world-club-cup' AND edition = (SELECT max(edition) FROM career_cont_entry WHERE competition = 'world-club-cup')").ToList();

    static long ClubNamed(WorldDb db, string name) => db.Connection.ExecuteScalar<long>("SELECT id FROM club WHERE name = @name", new { name });

    [Fact]
    public void The_winners_are_those_of_the_editions_completed_in_the_years_before_not_the_latest()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        // two winners' places, the editions whose final was in the two years before this one's
        BodyStore.Save(Path.Combine(structures, "confederations", "fifa"), Fifa(window: true, years: 2, rankingPlaces: 0));
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        var tsb = ClubNamed(db, "TSB Club 1");
        var tsc = ClubNamed(db, "TSC Club 1");
        // finals in Season - 1 and Season are in; the one in Season - 2 is a year too old
        db.Connection.Execute("INSERT INTO career_cont_won (edition, competition, club_id) VALUES (@a, 'tcl', @x), (@b, 'tcl', @y), (@c, 'tcl', @z)",
            new { a = Season - 1, x = clubs[1], b = Season - 2, y = tsb, c = Season - 3, z = tsc });
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 28));

        var entered = Entered(db);
        Assert.Equal(2, entered.Count);
        Assert.Contains(clubs[1], entered);
        Assert.Contains(tsb, entered);
        Assert.DoesNotContain(tsc, entered);
    }

    [Fact]
    public void A_ranking_place_goes_to_the_best_club_of_the_ranking_and_a_season_before_the_career_is_read_from_its_table()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        // TSB's weakest club did best in the season before the career: it, not TSB's champion, is in
        BodyStore.Save(Path.Combine(structures, "confederations", "fifa"), Fifa(window: true, ranking: CwcRanking(
            new RankingRow { Code = "TSA", Name = "TSA Club 2", Values = [30] },
            new RankingRow { Code = "TSB", Name = "TSB Club 0", Values = [20] },
            new RankingRow { Code = "TSC", Name = "TSC Club 3", Values = [10] })));
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        db.Connection.Execute("INSERT INTO career_cont_won (edition, competition, club_id) VALUES (@e, 'tcl', @club)",
            new { e = Season - 1, club = clubs[1] });
        PlayUntil(game, clubs[0], new DateOnly(Season + 1, 1, 28));

        var entered = Entered(db);
        Assert.Equal(2, entered.Count);
        Assert.Contains(clubs[1], entered);
        // TSA Club 2 ranks first, but TSA has its one club already
        Assert.Contains(ClubNamed(db, "TSB Club 0"), entered);
    }

    [Fact]
    public void A_season_is_counted_from_the_main_stage_with_a_bonus_for_each_round_reached()
    {
        var (tmp, db, structures, clubs) = World();
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0]);
        var cup = new CompetitionDef
        {
            Id = "xcl", Name = "X", Kind = "club",
            Stages =
            [
                new StageDef { Id = "x-q", Kind = "knockout" }, new StageDef { Id = "x-lp", Kind = "league_phase" },
                new StageDef { Id = "x-kpo", Kind = "knockout" }, new StageDef { Id = "x-r16", Kind = "knockout" },
                new StageDef { Id = "x-qf", Kind = "knockout" }, new StageDef { Id = "x-sf", Kind = "knockout" },
                new StageDef { Id = "x-f", Kind = "final" },
            ],
        };
        var (a, b) = (clubs[0], clubs[1]);
        void Match(string stage, long hg, long ag, long? eh = null, long? ea = null) => db.Connection.Execute("""
            INSERT INTO career_cont_match (edition, competition, stage, date, home_club_id, away_club_id, home_goals, away_goals, extra_home_goals, extra_away_goals)
            VALUES (1990, 'xcl', @stage, '1990-10-01', @a, @b, @hg, @ag, @eh, @ea)
            """, new { stage, a, b, hg, ag, eh, ea });
        Match("x-q", 5, 0);         // qualifying: not counted
        Match("x-lp", 2, 0);        // a win
        Match("x-lp", 1, 1);        // a draw
        Match("x-kpo", 1, 0);       // a win
        Match("x-r16", 2, 1, 1, 0); // won in extra time, which is in the score: a win
        Match("x-qf", 0, 0, 0, 0);  // lost on penalties: a draw

        var ranking = CwcRanking();
        // UEFA: 2 × 3 wins + 2 draws, 4 for the league phase, nothing for the play-offs, 5 for the
        // round of 16, 1 for the quarter-finals
        Assert.Equal(18, game.CwcPoints(ranking, cup, 1990, "UEFA")[a]);
        // the others: 3 × 3 wins + 2 draws, 3 for each round after the main stage (play-offs, last 16, quarters)
        Assert.Equal(20, game.CwcPoints(ranking, cup, 1990, "CAF")[a]);
        // the side that lost every counted match still has its rounds
        Assert.Equal(2 + 4 + 5 + 1, game.CwcPoints(ranking, cup, 1990, "UEFA")[b]);
    }
}
