using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Albania, whose season ends in a shape nothing else in the data has: ten clubs play each other
/// four times, and then only the top four play on, once each, with the points they took halved.
/// Fifth to tenth play no more at all and finish exactly where the regular season left them — the
/// bottom two go down, and the 8th plays the Kategoria e Pare's play-off winner for its place.
/// </summary>
public class AlbaniaStructureTests
{
    static readonly int[] SquadPositions = [0, 0, 1, 1, 1, 1, 2, 3, 4, 5, 5, 5, 6, 7, 8, 10, 9, 12, 12, 11];

    static CountryStructure Albania() => StructureStore.Load(StructureTests.RepoFile("data", "structures", "albania.json"));

    [Fact]
    public void Only_the_top_four_play_on_and_the_rest_finish_where_they_stood()
    {
        var top = Albania().Leagues.Single(l => l.Id == "alb-1");
        Assert.Equal(10, top.Clubs);
        Assert.Equal(4, top.Rounds);
        var group = Assert.Single(top.Phases!.Groups);
        Assert.Equal("Championship round", group.Name);
        Assert.Equal([1, 4], group.Places);
        // the six the group does not reach are not a group of their own: they simply stop playing
        Assert.Equal(1, group.Rounds);
        Assert.Equal(PhaseCarry.Halved, top.Phases.Carry);
        Assert.Equal([9, 10], top.Relegation.Single().Places);
    }

    [Fact]
    public void The_second_tier_sends_up_two_and_plays_off_with_the_next_four()
    {
        var second = Albania().Leagues.Single(l => l.Id == "alb-2");
        Assert.Equal([1, 2], second.Promotion.Single().Places);
        var po = second.Playoffs.Single();
        // 3rd to 6th, and the winner of those meets the Superiore's 8th for its place
        Assert.Equal([3, 6], po.Places);
        Assert.Equal("knockout", po.Format);
        Assert.Equal(("alb-1", 8), (po.Against!.League, po.Against.Place));
        Assert.True(second.Bottom, "Kategoria e Dyte is not in the data, so nobody goes down");
    }

    [Fact]
    public void A_season_played_out_comes_to_the_shape_the_file_describes()
    {
        using var tmp = new TempDir();
        using var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        var structures = tmp.Sub("structures");
        File.Copy(StructureTests.RepoFile("data", "structures", "albania.json"), Path.Combine(structures, "albania.json"));
        var top = Clubs(db);

        const int season = 2026;
        var game = new CareerGame(db, structures);
        game.Start("Manager", top[0], season: season, seed: 11);
        for (var i = 0; i < 2000; i++)
        {
            var r = game.Continue();
            if (r.Stopped == "season-end") { TheYear.Finish(game); break; }
            if (r.Stopped == "match" && game.NextToPlay(top[0]) is { } f) game.Simulate(f);
        }

        var topId = db.Connection.ExecuteScalar<long>("SELECT id FROM competition WHERE source_name = 'Albanian Superleague'");
        var byPhase = db.Connection.Query<(string? Phase, long N)>(
            "SELECT phase, count(*) FROM fixture WHERE competition_id = @c AND season = @s GROUP BY phase",
            new { c = topId, s = season }).ToDictionary(x => x.Phase ?? "", x => x.N);
        // ten clubs four times over, then four clubs once over and nothing else
        Assert.Equal(180, byPhase[""]);
        Assert.Equal(6, byPhase["Championship round"]);

        // 39 matchdays between 21 August and 9 May means midweeks, and the championship round
        // still has to come after the last of the regular ones
        var dates = db.Connection.QuerySingle<(string RegularLast, string GroupFirst, string GroupLast)>("""
            SELECT (SELECT max(date) FROM fixture WHERE competition_id = @c AND season = @s AND phase IS NULL),
                   (SELECT min(date) FROM fixture WHERE competition_id = @c AND season = @s AND phase IS NOT NULL),
                   (SELECT max(date) FROM fixture WHERE competition_id = @c AND season = @s AND phase IS NOT NULL)
            """, new { c = topId, s = season });
        Assert.True(string.CompareOrdinal(dates.GroupFirst, dates.RegularLast) > 0,
            $"the championship round starts {dates.GroupFirst}, the regular season ends {dates.RegularLast}");
        Assert.True(string.CompareOrdinal(dates.GroupLast, $"{season + 1}-06-30") < 0);

        var table = game.Table(topId, season: season);
        var regular = game.Table(topId, regularOnly: true, season: season);
        Assert.Equal(["Championship round", "Championship round", "Championship round", "Championship round"],
            table.Take(4).Select(r => r.Group));
        Assert.All(table.Skip(4), r => Assert.Null(r.Group));
        // 5th to 10th played no more, so they stand exactly where the regular season left them
        Assert.Equal(regular.Skip(4).Select(r => r.ClubId), table.Skip(4).Select(r => r.ClubId));
        Assert.All(table.Skip(4), r => Assert.Equal(36, r.Played));
        // the four carry their halved points into a clean sheet, so their table counts the
        // championship round's own matches (CareerGame.Phases): three each, not thirty-nine
        Assert.All(table.Take(4), r => Assert.Equal(3, r.Played));

        // the bottom two go down, and the 8th is in the play-off rather than down with them
        var moves = game.Moves(season);
        var down = moves.Where(m => !m.Up).Select(m => m.ClubId).ToList();
        Assert.Contains(table[8].ClubId, down);
        Assert.Contains(table[9].ClubId, down);

        // the inbox says which leagues moved which clubs, not a count of the world's
        var news = Assert.Single(game.Inbox(), m => m.Subject.StartsWith("Promotion and relegation"));
        Assert.Equal("Promotion and relegation in Albania", news.Subject);
        Assert.Contains("Albanian Superleague:", news.Body);
        Assert.Contains("Albanian First Category:", news.Body);
        Assert.Contains("down to", news.Body);
        Assert.Contains("up to", news.Body);
        foreach (var club in down.Select(id => table.Single(r => r.ClubId == id).Club))
            Assert.Contains(club, news.Body);

        var ties = db.Connection.Query<(long RoundNo, long Home, long Away)>("""
            SELECT round_no, home_club_id, away_club_id FROM career_cup_tie WHERE season = @s AND cup LIKE 'alb-2%' ORDER BY round_no
            """, new { s = season }).ToList();
        // semi-finals among four, a final between the winners, then the decider with the 8th
        Assert.Equal(2, ties.Count(t => t.RoundNo == 0));
        Assert.Single(ties, t => t.RoundNo == 1);
        var decider = Assert.Single(ties, t => t.RoundNo == 2);
        var eighth = table[7].ClubId;
        Assert.True(decider.Home == eighth || decider.Away == eighth,
            "the club with its place to lose is the one the final table puts 8th");
    }

    /// <summary>Ten clubs in the Superleague and twelve in the First Category, as the data has them.</summary>
    static List<long> Clubs(WorldDb db)
    {
        var top = new List<long>();
        using var tx = db.Connection.BeginTransaction();
        var nation = db.Insert(Schemas.Nation,
            new Dictionary<string, object?> { ["name"] = "Albania", ["game_id"] = 191L, ["code"] = "ALB" }, tx);
        foreach (var (source, count, level) in new[] { ("Albanian Superleague", 10, 1), ("Albanian First Category", 12, 2) })
        {
            var league = db.Insert(Schemas.Competition,
                new Dictionary<string, object?> { ["name"] = source, ["nation_id"] = nation, ["source_name"] = source }, tx);
            for (var c = 0; c < count; c++)
            {
                var club = db.Insert(Schemas.Club,
                    new Dictionary<string, object?> { ["name"] = $"{(level == 1 ? "Sup" : "Pare")} {c:00}", ["nation_id"] = nation, ["competition_id"] = league }, tx);
                if (level == 1) top.Add(club);
                for (var i = 0; i < SquadPositions.Length; i++)
                {
                    var values = new Dictionary<string, object?>
                    {
                        ["name"] = $"P{level}{c:00}-{i:00}", ["birth_date"] = $"{1995 + i % 10}-03-01", ["nation_id"] = nation,
                        ["club_id"] = club, ["registered_position"] = (long)SquadPositions[i], ["height"] = 180L, ["weight"] = 75L,
                    };
                    foreach (var a in Schemas.Abilities)
                        values[Schemas.ColumnOf(a)] = (long)Math.Min(99, (level == 1 ? 58 : 50) + c + i % 3);
                    db.Insert(Schemas.Player, values, tx);
                }
            }
        }
        tx.Commit();
        return top;
    }
}
