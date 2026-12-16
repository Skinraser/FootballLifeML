using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The country you manage as a side of yours, the way your club is: a squad you can read player by
// player, a shape, an XI and instructions that its matches are played with. A country has no
// contracts, wages, training or academy, so only what a national side has is mirrored; its squad
// is whoever the window called up (CareerGame.Nations), and between windows the side the
// selectors would pick today, so the XI can be set before the squad is named.
public sealed partial class CareerGame
{
    TeamPlan? _nationPlan;

    sealed record NationTacticsRow(string Formation, long Mentality, long Pressing, long Line, long Tempo, long Width, long Passing, long Counter);

    NationTacticsRow? NationTacticsSaved() => _conn.Rows<NationTacticsRow>("""
        SELECT formation AS Formation, mentality AS Mentality, pressing AS Pressing, line AS Line, tempo AS Tempo, width AS Width,
               passing AS Passing, counter AS Counter FROM career_nation_tactics WHERE id = 1
        """).FirstOrDefault();

    /// <summary>The country's instructions: the defaults until you change them.</summary>
    internal TeamPlan NationPlan() => _nationPlan ??= NationTacticsSaved() is { } r
        ? new TeamPlan((Mentality)r.Mentality, (Pressing)r.Pressing, (DefensiveLine)r.Line, (Tempo)r.Tempo,
            (TeamWidth)r.Width, (PassingStyle)r.Passing, r.Counter != 0)
        : TeamPlan.Default;

    string NationFormation() => NationTacticsSaved()?.Formation ?? Formations.Default;

    List<long?> NationSavedLineup()
    {
        if (TodaysPick(true) is { } pick) return pick.Xi;
        var rows = _conn.Rows<(long Slot, long Player)>($"SELECT slot, player_id FROM career_nation_lineup WHERE slot < {BenchFrom} ORDER BY slot");
        var list = new List<long?>(new long?[11]);
        foreach (var (slot, player) in rows) if (slot is >= 0 and < 11) list[(int)slot] = player;
        return rows.Count == 0 ? [] : list;
    }

    /// <summary>
    /// The country's XI from a squad: the one you picked, with anybody not called up, hurt or
    /// banned replaced by the best left; the best eleven when you have picked nobody.
    /// </summary>
    Lineup NationLineup(IReadOnlyList<SquadPlayer> squad)
    {
        var formation = Formations.ByName(NationFormation());
        var available = squad.Where(p => p.Available).ToList();
        var saved = NationSavedLineup();
        return saved.Count == 0 ? Selection.BestEleven(formation, available) : Selection.Restore(formation, saved, available);
    }

    long YourCountry() => Require().NationClubId ?? throw new InvalidOperationException("you manage no country");

    /// <summary>The side of yours playing a match: the country when it is the country's, the club otherwise.</summary>
    long YourSideIn(Row c, (long Home, long Away) f) =>
        c.NationClubId is { } nation && (f.Home == nation || f.Away == nation) ? nation : c.ClubId;

    // ---- the squad ----

    /// <summary>
    /// The country's squad as a list, the club's columns where a country has them: caps, goals and
    /// ratings are its own internationals, and each player's club is named beside him.
    /// </summary>
    public List<SquadRow> NationSquadList()
    {
        var c = Require();
        if (c.NationClubId is not { } team) return [];
        var squad = NationalSquadOn(team, c.Date);
        var slots = OnSheet(() => NationLineup(squad)).Filled.ToDictionary(x => x.Player.Id, x => x.Slot.Name);
        return NationRows(team, squad.OrderBy(p => Order(p.Position)).ThenByDescending(p => p.Level).ToList(), slots);
    }

    List<SquadRow> NationRows(long team, IReadOnlyList<SquadPlayer> squad, IReadOnlyDictionary<long, string> slots)
    {
        var c = Require();
        var ids = squad.Select(p => p.Id).ToList();
        if (ids.Count == 0) return [];
        var caps = _conn.Rows<(long Player, long Caps, long Minutes, long Goals, long Assists, double? Rating)>("""
                SELECT player_id, count(*), sum(minutes), sum(goals), sum(assists), avg(rating) FROM career_national_cap
                WHERE club_id = @team AND player_id IN @ids GROUP BY player_id
                """, new { team, ids }).ToDictionary(x => x.Player);
        var state = _conn.Rows<StateRow>($"SELECT {StateColumns} FROM player_state s WHERE s.player_id IN @ids", new { ids })
            .ToDictionary(x => x.PlayerId);
        var clubs = ClubNamesOf(squad.Select(p => p.ClubId));
        return squad.Select(p =>
        {
            var k = caps.GetValueOrDefault(p.Id);
            var st = state.GetValueOrDefault(p.Id);
            return new SquadRow(p.Id, p.Name, Positions.Names[p.Position], Positions.Line(p.Position), p.Age, p.Level,
                Economy.Value(p.Level, p.Age), 0, (int)k.Goals, (int)k.Assists, slots.GetValueOrDefault(p.Id), null, null, null, 0,
                (int)k.Caps, (int)k.Minutes, k.Rating is { } r ? Math.Round(r, 2) : null, 0, 0,
                (int)Math.Round(st?.Fitness ?? 100), st?.Form ?? 6.5, p.Available ? null : p.Out ?? st?.Unavailable(c.GameDate),
                null, clubs.GetValueOrDefault(p.ClubId, FreeAgent), p.ClubId);
        }).ToList();
    }

    // ---- tactics ----

    /// <summary>The country's side: its shape, XI and instructions; null when you manage no country.</summary>
    public TacticsView? NationTactics() => OnSheet(NationTacticsNow);

    /// <summary>The country's side as it plays right now: the sheet, or the pick for the match being looked at.</summary>
    TacticsView? NationTacticsNow()
    {
        var c = Require();
        if (c.NationClubId is not { } team) return null;
        var squad = NationalSquadOn(team, c.Date);
        var lineup = NationLineup(squad);
        var inXi = lineup.Filled.ToDictionary(x => x.Player.Id, x => x.Slot.Name);
        var rows = NationRows(team, squad, inXi).ToDictionary(r => r.Id);
        var slots = lineup.Formation.Slots.Select((s, i) =>
        {
            var p = lineup.Players[i];
            return new SlotView(i, s.Name, s.X, s.Y, p == null ? null : rows.GetValueOrDefault(p.Id), p?.LevelAt(s.Position),
                squad.ToDictionary(m => m.Id, m => m.LevelAt(s.Position)));
        }).ToList();
        var bench = squad.Where(p => !inXi.ContainsKey(p.Id)).OrderBy(p => Order(p.Position)).ThenByDescending(p => p.Level)
            .Select(p => rows[p.Id]).ToList();
        // where it stands is the world ranking: a country has no league of sides to be measured against
        var ranking = FifaRanking();
        var rank = ranking.FirstOrDefault(r => r.Id == team)?.Rank ?? ranking.Count;
        var plan = NationPlan();
        var subs = FillBench(lineup, squad, SavedBench(true)).Select(p => rows[p.Id]).ToList();
        return new TacticsView(lineup.Formation.Name, Formations.All.Select(f => f.Name).ToList(), slots, Math.Round(lineup.Strength, 1),
            bench, rank, ranking.Count, Of(plan), Shape(lineup, plan), subs, SetPiecesOf(lineup, NamedFor(true)));
    }

    /// <summary>Sets the country's shape and XI (player ids by slot; null leaves a slot to the best left).</summary>
    public TacticsView SetNationTactics(string formation, IReadOnlyList<long?> players, IReadOnlyList<long?>? bench = null) =>
        OnSheet(() => SetNationSheet(formation, players, bench));

    TacticsView SetNationSheet(string formation, IReadOnlyList<long?> players, IReadOnlyList<long?>? bench)
    {
        var c = Require();
        var team = YourCountry();
        var f = Formations.ByName(formation);
        if (players.Count > f.Slots.Count) throw new ArgumentException($"{formation} has {f.Slots.Count} places");
        var squad = NationalSquadOn(team, c.Date);
        var ids = players.OfType<long>().ToList();
        if (ids.Any(id => squad.All(p => p.Id != id))) throw new ArgumentException("only the players in the squad can be picked");
        if (ids.Distinct().Count() != ids.Count) throw new ArgumentException("a player can only play in one place");
        if (bench != null) SaveBench(true, bench, squad.Select(p => p.Id).ToHashSet());
        SaveNationShape(f.Name);
        SaveNationLineup(players.Select((p, i) => (Slot: i, Player: p)).Where(x => x.Player != null).Select(x => (x.Slot, x.Player!.Value)));
        // fill the gaps now, so what is saved is what plays
        SaveNationLineup(NationLineup(squad).Players.Select((p, i) => (Slot: i, Player: p?.Id)).Where(x => x.Player != null)
            .Select(x => (x.Slot, x.Player!.Value)));
        return NationTactics()!;
    }

    /// <summary>The best XI of the squad in a shape, picked by your staff.</summary>
    public TacticsView AutoPickNation(string? formation = null)
    {
        var c = Require();
        var team = YourCountry();
        var f = Formations.ByName(formation ?? NationFormation());
        SaveNationShape(f.Name);
        var best = Selection.BestEleven(f, NationalSquadOn(team, c.Date).Where(p => p.Available).ToList());
        SaveNationLineup(best.Players.Select((p, i) => (Slot: i, Player: p?.Id)).Where(x => x.Player != null).Select(x => (x.Slot, x.Player!.Value)));
        ClearBench(true);
        return NationTactics()!;
    }

    /// <summary>Saves the country's instructions; they play in its next match.</summary>
    public TacticsView SetNationInstructions(InstructionsView i)
    {
        YourCountry();
        var p = PlanOf(i);
        _conn.Execute("""
            INSERT INTO career_nation_tactics (id, mentality, pressing, line, tempo, width, passing, counter)
            VALUES (1, @m, @pr, @l, @t, @w, @pa, @c)
            ON CONFLICT(id) DO UPDATE SET mentality = excluded.mentality, pressing = excluded.pressing, line = excluded.line,
                tempo = excluded.tempo, width = excluded.width, passing = excluded.passing, counter = excluded.counter
            """, new { m = (int)p.Mentality, pr = (int)p.Pressing, l = (int)p.Line, t = (int)p.Tempo, w = (int)p.Width,
                       pa = (int)p.Passing, c = p.Counter ? 1 : 0 });
        _nationPlan = p;
        return NationTactics()!;
    }

    void SaveNationShape(string formation) => _conn.Execute("""
        INSERT INTO career_nation_tactics (id, formation) VALUES (1, @formation)
        ON CONFLICT(id) DO UPDATE SET formation = excluded.formation
        """, new { formation });

    void SaveNationLineup(IEnumerable<(int Slot, long Player)> lineup)
    {
        using var tx = _conn.BeginTransaction();
        _conn.Execute($"DELETE FROM career_nation_lineup WHERE slot < {BenchFrom}", transaction: tx);
        _conn.Execute("INSERT INTO career_nation_lineup (slot, player_id) VALUES (@Slot, @Player)",
            lineup.Select(x => new { x.Slot, x.Player }), tx);
        tx.Commit();
        OffTheBenchIfPlaying(true);
    }
}
