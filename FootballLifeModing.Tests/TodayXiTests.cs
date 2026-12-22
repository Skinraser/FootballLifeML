using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// Today's XI (docs/today-xi.md): a side and a bench picked for the next match only. It plays in
/// that match, the tactics sheet is left as it was, and the match after is played from the sheet.
/// </summary>
public class TodayXiTests
{
    /// <summary>Continues to the day of your next match and hands back its fixture.</summary>
    static long ToMatchDay(CareerGame game, long club)
    {
        for (var guard = 0; guard < 200; guard++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(club) is { } next) return next;
        }
        throw new InvalidOperationException("no match day came");
    }

    [Fact]
    public void A_pick_for_the_next_match_plays_in_it_and_leaves_the_sheet_alone()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);
        var club = clubs[0];
        var fixture = ToMatchDay(game, club);

        var sheet = game.Tactics()!;
        var sheetXi = sheet.Slots.Select(s => s.Player?.Id).ToList();
        var sheetBench = (sheet.Subs ?? []).Select(p => p.Id).ToList();
        // the sheet's centre-forward (or last man) rests; the best fit man not in the eighteen plays
        // instead, or, when the squad has nobody fit outside it (a thin squad with a man hurt in
        // training), the last fit sub, the rested man taking his place on the bench
        var place = sheet.Slots.Count - 1;
        var rested = sheetXi[place]!.Value;
        var fit = sheet.Bench.Where(p => p.Unavailable == null).Select(p => p.Id).ToList();
        var fresh = fit.Where(id => !sheetBench.Contains(id)).Cast<long?>().FirstOrDefault()
                    ?? sheetBench.Last(fit.Contains);
        var players = sheetXi.ToList();
        players[place] = fresh;
        var bench = sheetBench.Select(id => (long?)id).ToList();
        bench[sheetBench.Contains(fresh) ? sheetBench.IndexOf(fresh) : bench.Count - 1] = rested;

        var today = game.SetTodayXi(fixture, players, bench);
        Assert.True(today.Picked);
        Assert.Equal(fresh, today.Side.Slots[place].Player?.Id);
        Assert.Contains(today.Side.Subs!, p => p.Id == rested);

        // the sheet is as it was, on Tactics and in what it says it plays
        var after = game.Tactics()!;
        Assert.Equal(sheetXi, after.Slots.Select(s => s.Player?.Id).ToList());
        Assert.Equal(sheetBench, (after.Subs ?? []).Select(p => p.Id).ToList());

        game.Simulate(fixture);
        var started = db.Connection.Query<long>(
            "SELECT player_id FROM player_match WHERE fixture_id = @fixture AND club_id = @club AND started = 1", new { fixture, club }).ToHashSet();
        Assert.Contains(fresh, started);
        Assert.DoesNotContain(rested, started);

        // the match after is the sheet's again: no pick is read for it
        var next = ToMatchDay(game, club);
        var view = game.TodayXi(next);
        Assert.False(view.Picked);
    }

    [Fact]
    public void A_pick_the_same_as_the_sheet_is_no_pick_and_back_to_the_sheet_clears_it()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        using var _t = tmp;
        using var _d = db;
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);
        var fixture = ToMatchDay(game, clubs[0]);
        var sheet = game.Tactics()!;
        var xi = sheet.Slots.Select(s => s.Player?.Id).ToList();
        var bench = (sheet.Subs ?? []).Select(p => (long?)p.Id).ToList();

        Assert.False(game.SetTodayXi(fixture, xi, bench).Picked);

        // two men of the XI trade places: that is a pick
        (xi[1], xi[2]) = (xi[2], xi[1]);
        Assert.True(game.SetTodayXi(fixture, xi, bench).Picked);
        Assert.False(game.ResetTodayXi(fixture).Picked);
        Assert.Equal(0, db.Connection.ExecuteScalar<long>("SELECT count(*) FROM career_match_lineup"));
    }
}
