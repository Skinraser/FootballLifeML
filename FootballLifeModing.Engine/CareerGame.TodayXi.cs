using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

/// <summary>
/// Today's XI: the eleven and the bench picked for your next match only, from the match-day
/// screen (docs/today-xi.md). The tactics sheet is never touched: the pick is kept on its own in
/// career_match_lineup, one per side (the club, the country), with the match it is for.
///
/// It plays only in that match, on its day: <see cref="SavedLineup"/>, <see cref="NationSavedLineup"/>
/// and <see cref="SavedBench"/> read it instead of the sheet while that fixture is unplayed and
/// dated today, so watching it here, the FL26 export and a simulated or entered score all get the
/// same side. Once the match is played, or it moves to another day, the pick is no longer read.
/// The formation, the instructions and the takers stay the sheet's; a taker left out is covered as
/// he would be after a substitution (the best on the pitch).
/// </summary>
public sealed partial class CareerGame
{
    /// <summary>Set while the sheet itself is being read or written: the Tactics screen and its saving.</summary>
    bool _onSheet;

    /// <summary>The fixture a pick is being looked at for, before its day (the popup on match day).</summary>
    long? _pickFor;

    T OnSheet<T>(Func<T> read)
    {
        var was = _onSheet;
        _onSheet = true;
        try { return read(); }
        finally { _onSheet = was; }
    }

    T WithPick<T>(long fixtureId, Func<T> read)
    {
        var (was, wasFor) = (_onSheet, _pickFor);
        (_onSheet, _pickFor) = (false, fixtureId);
        try { return read(); }
        finally { (_onSheet, _pickFor) = (was, wasFor); }
    }

    /// <summary>
    /// The side's pick for one match, when it is the one to play: the fixture being looked at, or
    /// otherwise a fixture of the side's that is unplayed and dated today. Null reads the sheet.
    /// </summary>
    (List<long?> Xi, List<long> Bench)? TodaysPick(bool nation)
    {
        if (_onSheet) return null;
        var rows = _conn.Rows<(long Fixture, long Slot, long Player)>(
            "SELECT fixture_id, slot, player_id FROM career_match_lineup WHERE nation = @n ORDER BY slot", new { n = nation ? 1 : 0 });
        if (rows.Count == 0) return null;
        var fixture = rows[0].Fixture;
        if (_pickFor is { } wanted)
        {
            if (fixture != wanted) return null;
        }
        else
        {
            var c = Require();
            if ((nation ? c.NationClubId : MyClub(c)) is not { } side) return null;
            var live = _conn.ExecuteScalar<long>("""
                SELECT count(*) FROM fixture WHERE id = @fixture AND home_goals IS NULL AND date = @day
                  AND (home_club_id = @side OR away_club_id = @side)
                """, new { fixture, day = Iso(c.Date), side });
            if (live == 0) return null;
        }
        var xi = new List<long?>(new long?[11]);
        foreach (var (_, slot, player) in rows) if (slot is >= 0 and < 11) xi[(int)slot] = player;
        return (xi, rows.Where(r => r.Slot >= BenchFrom).Select(r => r.Player).ToList());
    }

    /// <summary>
    /// Which of your sides plays a fixture, and that it is that side's next match, not yet started:
    /// a pick is only for the match coming up.
    /// </summary>
    (bool Nation, long Side) NextMatchOf(long fixtureId)
    {
        var c = Require();
        var f = _conn.Rows<(long Home, long Away, string Date, long? Goals)>(
            "SELECT home_club_id, away_club_id, date, home_goals FROM fixture WHERE id = @fixtureId", new { fixtureId }).FirstOrDefault();
        if (f.Date == null) throw new InvalidOperationException("no such match");
        if (f.Goals != null) throw new InvalidOperationException("that match has been played");
        var nation = c.NationClubId is { } n && (f.Home == n || f.Away == n);
        var side = nation ? c.NationClubId!.Value : MyClub(c) ?? throw new InvalidOperationException("you manage no club");
        if (f.Home != side && f.Away != side) throw new InvalidOperationException("that is not your match");
        var earlier = _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE home_goals IS NULL AND (home_club_id = @side OR away_club_id = @side)
              AND (date < @date OR (date = @date AND id < @fixtureId))
            """, new { side, date = f.Date, fixtureId });
        if (earlier > 0) throw new InvalidOperationException("only your next match can have its own XI");
        return (nation, side);
    }

    IReadOnlyList<SquadPlayer> SideSquad(bool nation, long side) =>
        nation ? NationalSquadOn(side, Require().Date) : PlayingSquad(side, Require().Date);

    /// <summary>
    /// The side for a match: as it plays today (the pick, or the sheet when there is none), and the
    /// sheet's XI and bench to tell the changes by.
    /// </summary>
    public TodayXiView TodayXi(long fixtureId)
    {
        var (nation, side) = NextMatchOf(fixtureId);
        var squad = SideSquad(nation, side);
        var (sheetXi, sheetBench) = OnSheet(() => XiAndBench(side, squad));
        var today = WithPick(fixtureId, () => nation ? NationTacticsNow() : TacticsNow())!;
        var picked = _conn.ExecuteScalar<long>("SELECT count(*) FROM career_match_lineup WHERE nation = @n AND fixture_id = @fixtureId",
            new { n = nation ? 1 : 0, fixtureId }) > 0;
        var started = _conn.ExecuteScalar<long>("SELECT count(*) FROM match_live WHERE fixture_id = @fixtureId", new { fixtureId }) > 0;
        return new TodayXiView(fixtureId, nation, picked, started, today, sheetXi, sheetBench);
    }

    (List<long?> Xi, List<long> Bench) XiAndBench(long side, IReadOnlyList<SquadPlayer> squad)
    {
        var c = Require();
        var xi = LineupOf(side, squad);
        var bench = FillBench(xi, squad, SavedBench(side == c.NationClubId));
        return (xi.Players.Select(p => p?.Id).ToList(), bench.Select(p => p.Id).ToList());
    }

    /// <summary>
    /// Picks the XI (player ids by place, in the sheet's formation; null leaves a place to the best
    /// left) and the bench (ids in order; null leaves a place to the day) for this match only. A pick
    /// that comes out the same as the sheet is no pick at all.
    /// </summary>
    public TodayXiView SetTodayXi(long fixtureId, IReadOnlyList<long?> players, IReadOnlyList<long?>? bench)
    {
        var (nation, side) = NextMatchOf(fixtureId);
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM match_live WHERE fixture_id = @fixtureId", new { fixtureId }) > 0)
            throw new InvalidOperationException("the match has kicked off: make changes from the touchline");
        var squad = SideSquad(nation, side);
        // your own men and the B team's under the age limit, whom a pick may name without moving them (CareerGame.Family)
        var ids = squad.Select(p => p.Id).Concat(nation ? [] : BelowForFirstTeam(side, Require().Date).Select(p => p.Id)).ToHashSet();
        var slots = OnSheet(() => LineupOf(side, squad)).Formation.Slots.Count;
        if (players.Count > slots) throw new ArgumentException($"the side has {slots} places");
        var xi = players.OfType<long>().ToList();
        if (xi.Any(id => !ids.Contains(id))) throw new ArgumentException("only your own players can be picked");
        if (xi.Distinct().Count() != xi.Count) throw new ArgumentException("a player can only play in one place");
        var named = (bench ?? []).ToList();
        if (named.Count > BenchSize) throw new ArgumentException($"the bench has {BenchSize} places");
        var subs = named.OfType<long>().ToList();
        if (subs.Any(id => !ids.Contains(id))) throw new ArgumentException("only your own players can be named");
        if (subs.Distinct().Count() != subs.Count) throw new ArgumentException("a player can only sit in one place");

        WritePick(nation, fixtureId, players, named);
        // the side as it now plays, with the B team's men just named in it
        squad = WithPick(fixtureId, () => SideSquad(nation, side));
        // fill the gaps now, as the sheet does, so what is kept is what plays
        var (filledXi, filledBench) = WithPick(fixtureId, () => XiAndBench(side, squad));
        var (sheetXi, sheetBench) = OnSheet(() => XiAndBench(side, squad));
        if (filledXi.SequenceEqual(sheetXi) && filledBench.ToHashSet().SetEquals(sheetBench))
            ClearPick(nation);
        else
            WritePick(nation, fixtureId, filledXi, named);
        return TodayXi(fixtureId);
    }

    /// <summary>Back to the sheet for this match.</summary>
    public TodayXiView ResetTodayXi(long fixtureId)
    {
        var (nation, _) = NextMatchOf(fixtureId);
        ClearPick(nation);
        return TodayXi(fixtureId);
    }

    void WritePick(bool nation, long fixtureId, IReadOnlyList<long?> xi, IReadOnlyList<long?> bench)
    {
        using var tx = _conn.BeginTransaction();
        _conn.Execute("DELETE FROM career_match_lineup WHERE nation = @n", new { n = nation ? 1 : 0 }, tx);
        var rows = xi.Select((p, i) => (p, slot: i)).Concat(bench.Select((p, i) => (p, slot: BenchFrom + i)))
            .Where(x => x.p != null).Select(x => new { n = nation ? 1 : 0, x.slot, player = x.p, fixtureId });
        _conn.Execute("INSERT INTO career_match_lineup (nation, slot, player_id, fixture_id) VALUES (@n, @slot, @player, @fixtureId)", rows, tx);
        tx.Commit();
    }

    void ClearPick(bool nation) =>
        _conn.Execute("DELETE FROM career_match_lineup WHERE nation = @n", new { n = nation ? 1 : 0 });
}
