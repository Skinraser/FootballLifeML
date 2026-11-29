using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The real Nations League file, both its formats (docs/structures-next-format.md): 2026-27 is
/// played in four leagues, and its promotions and relegations fill 2028-29's three — 18, 18 and,
/// with Russia, 19 in League C, whose group of seven starts a window earlier.
/// </summary>
public class NationsLeagueFormatTests
{
    static readonly int[] SquadPositions =
        [0, 0, 0, 1, 1, 1, 1, 2, 2, 3, 3, 4, 5, 5, 5, 6, 7, 8, 9, 10, 11, 12, 12, 12];

    [Fact]
    public void The_2026_27_leagues_lead_into_three_leagues_of_18_18_and_19_in_2028()
    {
        var real = BodyStore.Load(WorldCalendarTests.RepoDir("data", "structures", "confederations", "uefa"));
        var unl = real.Competitions.Single(c => c.Id == "unl");
        var codes = unl.Entry.Rows.SelectMany(r => r.Members).ToList();
        Assert.Equal(55, codes.Count);

        using var tmp = new TempDir();
        using var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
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
        real.Competitions = [unl];
        BodyStore.Save(Path.Combine(Directory.CreateDirectory(Path.Combine(structures, "confederations")).FullName, "uefa"), real);

        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], season: 2026);
        void PlayUntil(DateOnly until)
        {
            for (var i = 0; i < 3000; i++)
            {
                var r = game.Continue();
                if (r.Stopped == "match" && game.NextToPlay(clubs[0]) is { } f) game.Simulate(f);
                if (DateOnly.Parse(r.Date) > until) return;
                if (r.Stopped == "season-end") game.NextSeason();
            }
        }
        PlayUntil(new DateOnly(2028, 11, 20));

        Dictionary<string, int> Leagues(int edition) => db.Connection
            .Query<(string Stage, long N)>("SELECT stage, count(*) FROM career_cont_entry WHERE competition = 'unl' AND edition = @edition GROUP BY stage",
                new { edition })
            .ToDictionary(x => x.Stage, x => (int)x.N);
        var first = Leagues(2026);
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
