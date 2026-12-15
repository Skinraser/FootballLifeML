using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The real Nations League file, both its formats (docs/structures-next-format.md): 2026-27 is
/// played in four leagues, and its promotions and relegations fill 2028-29's three — 18, 18 and,
/// with Russia, 19 in League C, whose group of seven starts on the September window's first day, before the groups of six.
/// </summary>
public class NationsLeagueFormatTests
{
    static readonly int[] SquadPositions =
        [0, 0, 0, 1, 1, 1, 1, 2, 2, 3, 3, 4, 5, 5, 5, 6, 7, 8, 9, 10, 11, 12, 12, 12];

    /// <summary>
    /// A career whose file had no next format when 2028-29 was drawn (so it was drawn in the old
    /// one's four groups, with no League D left), and that was given its next format later: 2028-29
    /// is read by the old rules — A's two worst fourths go down — not the new one's, where only a
    /// sixth would, and League A has none. The old rules know no fifth place, so A's fifths stay:
    /// 20, not the 22 the new rules gave.
    /// </summary>
    [Fact]
    public void An_edition_drawn_in_the_old_groups_is_read_by_the_old_rules()
    {
        var w = NewWorld(withNext: false);
        using var tmp = w.Tmp;
        using var db = w.Db;
        w.PlayUntil(new DateOnly(2028, 10, 1));
        GiveNext(w);
        w.PlayUntil(new DateOnly(2030, 11, 20));

        Assert.Equal(4L, db.Connection.ExecuteScalar<long>(
            "SELECT max(grp) FROM career_cont_match WHERE competition = 'unl' AND edition = 2028 AND stage = 'unl-a'"));
        Assert.Equal(20, w.Leagues(2030).GetValueOrDefault("unl-a"));
    }

    /// <summary>
    /// An edition's leagues entered before it begins (a save's set by hand) are kept: the last
    /// edition's promotions and relegations do not add anyone to them.
    /// </summary>
    [Fact]
    public void Leagues_entered_before_an_edition_are_kept()
    {
        var w = NewWorld(withNext: true);
        using var tmp = w.Tmp;
        using var db = w.Db;
        // before the edition's draw, three months ahead of its September start (DrawOpeningStagesAhead)
        w.PlayUntil(new DateOnly(2030, 5, 1));
        var codes = w.Unl.Entry.Rows.SelectMany(r => r.Members).ToList();
        var stages = new[] { "unl-a", "unl-b", "unl-c" };
        var club = db.Connection.Query<(string Code, long Club)>(
                "SELECT n.code, c.id FROM club c JOIN nation n ON n.id = c.nation_id WHERE c.kind = @kind",
                new { kind = FootballLifeModing.Domain.Schema.Schemas.ClubKindNation })
            .ToDictionary(x => x.Code, x => x.Club);
        // the reverse of what the 2028-29 tables would give: the worst 18 in League A
        var order = Enumerable.Reverse(codes).ToList();
        for (var i = 0; i < order.Count; i++)
            db.Connection.Execute("INSERT INTO career_cont_entry (edition, competition, stage, club_id) VALUES (2030, 'unl', @stage, @club)",
                new { stage = stages[i < 18 ? 0 : i < 36 ? 1 : 2], club = club[order[i]] });
        w.PlayUntil(new DateOnly(2030, 11, 20));

        var leagues = w.Leagues(2030);
        Assert.Equal(18, leagues.GetValueOrDefault("unl-a"));
        Assert.Equal(18, leagues.GetValueOrDefault("unl-b"));
        Assert.Equal(19, leagues.GetValueOrDefault("unl-c"));
        var a = db.Connection.Query<string>("""
            SELECT n.code FROM career_cont_entry e JOIN club c ON c.id = e.club_id JOIN nation n ON n.id = c.nation_id
            WHERE e.competition = 'unl' AND e.edition = 2030 AND e.stage = 'unl-a'
            """).ToHashSet();
        Assert.True(a.SetEquals(order.Take(18)));
        Assert.Equal(3L, db.Connection.ExecuteScalar<long>(
            "SELECT max(grp) FROM career_cont_match WHERE competition = 'unl' AND edition = 2030 AND stage = 'unl-a'"));
    }

    /// <summary>Gives the career's file its next format.</summary>
    static void GiveNext(World w)
    {
        var uefa = Path.Combine(w.Structures, "confederations", "uefa");
        var withNext = BodyStore.Load(uefa);
        var next = w.Unl.Next!;
        withNext.Competitions[0].Next = next;
        BodyStore.Save(uefa, withNext);
        // the career reads its files again when it is opened, as the app does with a save
        w.Game = new CareerGame(w.Db, w.Structures);
    }

    /// <summary>
    /// The 24 countries with Nations League matches in March 2027 — quarter-finals and both
    /// play-offs — go in Euro qualifying's four-team groups, or (55 with Russia: five such groups)
    /// sit out a group of five's March match days: none of them plays both in that window.
    /// </summary>
    [Fact]
    public void Nobody_plays_the_Nations_League_and_Euro_qualifying_in_March()
    {
        var w = NewWorld(withNext: true, "euro-q", "euro-po", "euro");
        using var tmp = w.Tmp;
        using var db = w.Db;
        w.PlayUntil(new DateOnly(2027, 4, 5));

        var march = db.Connection.Query<(string Competition, long Home, long Away)>("""
            SELECT competition, home_club_id, away_club_id FROM career_cont_match
            WHERE competition IN ('unl', 'euro-q') AND date BETWEEN '2027-03-15' AND '2027-04-05'
            """).ToList();
        var nl = march.Where(m => m.Competition == "unl").SelectMany(m => new[] { m.Home, m.Away }).ToHashSet();
        Assert.Equal(24, nl.Count);
        var euro = march.Where(m => m.Competition == "euro-q").SelectMany(m => new[] { m.Home, m.Away }).ToHashSet();
        Assert.NotEmpty(euro);
        Assert.Empty(nl.Intersect(euro));

        // seeded by the Nations League's interim ranking: Russia, in League D, in the fifth pot of
        // seven; every group has one of the first twelve, the five-team groups one of the last seven
        var body = w.Game.Bodies().Single(b => b.Competitions.Any(c => c.Id == "euro-q"));
        var ranking = w.Game.TierRanking(body, body.Competitions.Single(c => c.Id == "euro-q"), "unl", 2027);
        Assert.Equal(55, ranking.Count);
        var russia = db.Connection.ExecuteScalar<long>(
            "SELECT c.id FROM club c JOIN nation n ON n.id = c.nation_id WHERE n.code = 'RUS' AND c.kind = @kind",
            new { kind = Schemas.ClubKindNation });
        Assert.True(ranking.IndexOf(russia) >= 48, $"Russia ranked {ranking.IndexOf(russia) + 1}");
        var groups = db.Connection.Query<(long Group, long Team)>("""
            SELECT grp, home_club_id FROM career_cont_match WHERE competition = 'euro-q' AND edition = 2027
            UNION SELECT grp, away_club_id FROM career_cont_match WHERE competition = 'euro-q' AND edition = 2027
            """).GroupBy(x => x.Group).Select(g => g.Select(x => x.Team).ToList()).ToList();
        Assert.Equal(12, groups.Count);
        Assert.All(groups, g => Assert.Single(g, t => ranking.IndexOf(t) < 12));
        Assert.All(groups.Where(g => g.Count == 5), g => Assert.Single(g, t => ranking.IndexOf(t) >= 48));
        Assert.Equal(7, groups.Count(g => g.Count == 5));
    }

    sealed record World(TempDir Tmp, WorldDb Db, string Structures, CompetitionDef Unl, long Club)
    {
        public CareerGame Game { get; set; } = null!;

        public void PlayUntil(DateOnly until)
        {
            for (var i = 0; i < 3000; i++)
            {
                var r = Game.Continue();
                if (r.Stopped == "match" && Game.NextToPlay(Club) is { } f) Game.Simulate(f);
                if (DateOnly.Parse(r.Date) > until) return;
                if (r.Stopped == "season-end") Game.NextSeason();
            }
        }

        public Dictionary<string, int> Leagues(int edition) => Db.Connection
            .Query<(string Stage, long N)>("SELECT stage, count(*) FROM career_cont_entry WHERE competition = 'unl' AND edition = @edition AND stage IN ('unl-a', 'unl-b', 'unl-c', 'unl-d') GROUP BY stage",
                new { edition })
            .ToDictionary(x => x.Stage, x => (int)x.N);
    }

    static World NewWorld(bool withNext, params string[] also)
    {
        var real = BodyStore.Load(WorldCalendarTests.RepoDir("data", "structures", "confederations", "uefa"));
        var unl = real.Competitions.Single(c => c.Id == "unl");
        var codes = unl.Entry.Rows.SelectMany(r => r.Members).ToList();
        Assert.Equal(55, codes.Count);

        var tmp = new TempDir();
        var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var clubs = new List<long>();
        using (var tx = db.Connection.BeginTransaction())
        {
            long league = 0;
            for (var n = 0; n < codes.Count; n++)
            {
                var nation = db.Insert(Schemas.Nation, new Dictionary<string, object?>
                {
                    ["name"] = $"Country {codes[n]}", ["code"] = codes[n], ["confederation"] = 1L, ["game_id"] = (long)(n + 1),
                }, tx);
                if (n == 0)
                    league = db.Insert(Schemas.Competition,
                        new Dictionary<string, object?> { ["name"] = "The League", ["nation_id"] = nation, ["source_name"] = "The League" }, tx);
                // the career's league is the first four countries' clubs; the rest have clubs in no league
                var club = db.Insert(Schemas.Club, new Dictionary<string, object?>
                {
                    ["name"] = $"Club {codes[n]}", ["nation_id"] = nation, ["competition_id"] = n < 4 ? league : null,
                }, tx);
                clubs.Add(club);
                for (var i = 0; i < SquadPositions.Length; i++)
                {
                    var values = new Dictionary<string, object?>
                    {
                        ["name"] = $"P {codes[n]}-{i}", ["birth_date"] = $"{1996 + i % 8}-03-01", ["nation_id"] = nation, ["club_id"] = club,
                        ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                    };
                    foreach (var a in Schemas.Abilities) values[Schemas.ColumnOf(a)] = (long)Math.Min(99, 80 - n / 2 + i % 5);
                    db.Insert(Schemas.Player, values, tx);
                }
            }
            tx.Commit();
        }
        var structures = tmp.Sub("structures");
        File.WriteAllText(Path.Combine(structures, "calendar.json"), """{"windows": [], "tournaments": []}""");
        var next = unl.Next;
        if (!withNext) unl.Next = null;
        real.Competitions = [unl, .. real.Competitions.Where(c => also.Contains(c.Id))];
        BodyStore.Save(Path.Combine(Directory.CreateDirectory(Path.Combine(structures, "confederations")).FullName, "uefa"), real);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], season: 2026);
        unl.Next = next;
        return new World(tmp, db, structures, unl, clubs[0]) { Game = game };
    }

    [Fact]
    public void The_2026_27_leagues_lead_into_three_leagues_of_18_18_and_19_in_2028()
    {
        var w = NewWorld(withNext: true);
        using var tmp = w.Tmp;
        using var db = w.Db;
        w.PlayUntil(new DateOnly(2028, 11, 20));
        var Leagues = w.Leagues;
        var first = Leagues(2026);
        // the Finals' losing semi-finalists meet for third place on the day of the final
        var third = db.Connection.Query<(string Date, long? Goals)>(
            "SELECT date, home_goals FROM career_cont_match WHERE competition = 'unl' AND edition = 2026 AND stage = 'unl-third'").ToList();
        Assert.Single(third);
        Assert.NotNull(third[0].Goals);
        Assert.Equal(db.Connection.ExecuteScalar<string>(
            "SELECT date FROM career_cont_match WHERE competition = 'unl' AND edition = 2026 AND stage = 'unl-f'"), third[0].Date);
        Assert.Equal(7, first.GetValueOrDefault("unl-d"));
        var next = Leagues(2028);
        Assert.Equal(18, next.GetValueOrDefault("unl-a"));
        Assert.Equal(18, next.GetValueOrDefault("unl-b"));
        Assert.Equal(19, next.GetValueOrDefault("unl-c"));
        Assert.False(next.ContainsKey("unl-d"));

        // League C: a group of seven and two of six; every group of six plays 18 matches, the seven 21
        var groups = db.Connection.Query<(string Stage, long Group, long Matches, long Teams, string First)>("""
            SELECT stage, grp, count(*), (SELECT count(*) FROM (SELECT home_club_id AS t FROM career_cont_match x
                    WHERE x.competition = 'unl' AND x.edition = 2028 AND x.stage = m.stage AND x.grp = m.grp
                    UNION SELECT away_club_id FROM career_cont_match x
                    WHERE x.competition = 'unl' AND x.edition = 2028 AND x.stage = m.stage AND x.grp = m.grp)), min(date)
            FROM career_cont_match m WHERE competition = 'unl' AND edition = 2028 AND stage IN ('unl-a', 'unl-b', 'unl-c')
            GROUP BY stage, grp
            """).ToList();
        Assert.Equal(9, groups.Count);
        Assert.All(groups.Where(g => g.Teams == 6), g => Assert.Equal(18, g.Matches));
        var seven = Assert.Single(groups, g => g.Teams == 7);
        Assert.Equal("unl-c", seven.Stage);
        Assert.Equal(21, seven.Matches);
        Assert.True(string.CompareOrdinal(seven.First, groups.Where(g => g.Teams == 6).Min(g => g.First)) < 0);
    }
}
