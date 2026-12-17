using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// How you work your squad (docs/training-and-staff.md): what the whole side trains at and how
// hard, and what one player works on of his own. It decides which abilities rise when a player
// improves, how fast he improves at all, how much fitness he gets back each day, and how often
// somebody is hurt doing it.
public sealed partial class CareerGame
{
    internal (string Emphasis, string Intensity) Plan()
    {
        var row = _conn.Rows<(string Emphasis, string Intensity)>("SELECT emphasis, intensity FROM career_training WHERE id = 1")
            .FirstOrDefault();
        return row.Emphasis == null ? (Emphasis.Balanced, Intensity.Normal) : row;
    }

    /// <summary>What each of your players works on of his own, where he works on anything.</summary>
    Dictionary<long, string> Focuses() =>
        _conn.Rows<(long Player, string Focus)>("SELECT player_id, focus FROM player_training WHERE focus <> @none",
                new { none = Emphasis.None })
            .ToDictionary(f => f.Player, f => f.Focus);

    public TrainingView? Training()
    {
        var c = Require();
        if (MyClub(c) is not { } club) return null;
        var (emphasis, intensity) = Plan();
        var staff = StaffAt(club);
        var focuses = Focuses();
        var squad = SquadList().Select(p => new TrainingPlayer(p.Id, p.Name, p.Position, p.Age, p.Level, p.Potential,
            focuses.GetValueOrDefault(p.Id, Emphasis.None))).ToList();
        return new TrainingView(emphasis, intensity, Sim.Emphasis.All, Intensity.All, Sim.Emphasis.Focuses, squad,
            staff.With(StaffRole.Coach), staff.With(StaffRole.Goalkeeping), staff.With(StaffRole.Fitness),
            staff.With(StaffRole.Physio), staff.With(StaffRole.Youth), staff.Assistant,
            Math.Round(TrainingRules.RecoveryPercent(staff, intensity)),
            // the chance is each player's, and the screen says what it comes to for the whole
            // squad: 0.85% a man was shown as the risk while a squad of sixty-five lost someone
            // nearly every other week
            Math.Round((1 - Math.Pow(1 - TrainingRules.InjuryChance(staff, intensity), squad.Count)) * 100));
    }

    /// <summary>Sets what the squad trains at and how hard.</summary>
    public TrainingView SetTraining(string emphasis, string intensity)
    {
        AtWork();
        if (!Sim.Emphasis.All.Contains(emphasis)) throw new ArgumentException($"'{emphasis}' isn't something to train at");
        if (!Intensity.All.Contains(intensity)) throw new ArgumentException($"'{intensity}' isn't a way to work");
        _conn.Execute("""
            INSERT INTO career_training (id, emphasis, intensity) VALUES (1, @emphasis, @intensity)
            ON CONFLICT(id) DO UPDATE SET emphasis = excluded.emphasis, intensity = excluded.intensity
            """, new { emphasis, intensity });
        return Training()!;
    }

    /// <summary>Sets what one of your players works on of his own.</summary>
    public TrainingView SetFocus(long playerId, string focus)
    {
        var c = Require();
        AtWork(c);
        if (!Sim.Emphasis.Focuses.Contains(focus)) throw new ArgumentException($"'{focus}' isn't something to work on");
        if (!Player(playerId).Yours) throw new InvalidOperationException("only your own players train with you");
        _conn.Execute("""
            INSERT INTO player_training (player_id, focus) VALUES (@playerId, @focus)
            ON CONFLICT(player_id) DO UPDATE SET focus = excluded.focus
            """, new { playerId, focus });
        return Training()!;
    }

    // ---- what it changes ----

    /// <summary>
    /// A week of training at your club: whoever is worked hard enough may pull something. It is
    /// the price of training hard, and a fitness coach is what keeps it from being paid.
    /// </summary>
    void TrainingInjuries(DateOnly d)
    {
        var c = Require();
        if (!Managing(c)) return;
        var (_, intensity) = Plan();
        var staff = StaffAt(AtWork(c));
        // and the medical centre: fewer hurt in a hard week, sooner back, and only so many on the
        // treatment table at once (CareerGame.Facilities)
        var club = AtWork(c);
        var medical = LevelOf(club, Sim.Facilities.Medical);
        var average = LevelAverage(Sim.Facilities.Medical);
        var chance = TrainingRules.InjuryChance(staff, intensity)
                     * (intensity == Intensity.Hard ? Sim.Facilities.HardWeekInjuries(medical, average) : 1);
        var waiting = (int)_conn.ExecuteScalar<long>("""
            SELECT count(*) FROM player_state s JOIN player p ON p.id = s.player_id WHERE p.club_id = @club AND s.injured_until > @d
            """, new { club, d = Iso(d) });
        var hurt = new List<(long Id, string Name, int Days)>();
        foreach (var p in Squad(club, d))
        {
            var rng = Seeded.Rng(c.Seed, 32, p.Id * 1000 + d.DayNumber);
            if (rng.NextDouble() >= chance) continue;
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM player_state WHERE player_id = @id AND injured_until > @d",
                    new { id = p.Id, d = Iso(d) }) > 0) continue;
            var share = waiting++ >= Sim.Facilities.TreatedAtOnce(medical) ? 0 : StaffShareAt(club, Sim.Facilities.Medical);
            hurt.Add((p.Id, p.Name, Sim.Facilities.Treated(TrainingRules.Treated(TrainingRules.InjuryDays(rng), staff, share), medical, average)));
        }
        if (hurt.Count == 0) return;
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("INSERT INTO player_state (player_id) VALUES (@id) ON CONFLICT(player_id) DO NOTHING",
                hurt.Select(h => new { id = h.Id }), tx);
            _conn.Execute("""
                UPDATE player_state SET injury = 'Hurt in training', injured_until = @until WHERE player_id = @id
                """, hurt.Select(h => new { id = h.Id, until = Iso(d.AddDays(h.Days)) }), tx);
            _conn.Execute("DELETE FROM career_lineup WHERE player_id IN @ids", new { ids = hurt.Select(h => h.Id).ToList() }, tx);
            tx.Commit();
        }
        Send(d, "medical", hurt.Count == 1 ? $"{hurt[0].Name} hurt in training" : $"{hurt.Count} hurt in training",
            string.Join(" ", hurt.Select(h => $"{h.Name} is out for about {h.Days} days.")), importance: Importance.Alert,
            data: new { card = "medical", players = hurt.OrderByDescending(h => h.Days).Select(h => new { player = CardPlayerOf(h.Id, d),
                what = (string?)"Hurt in training", days = h.Days, until = (string?)Iso(d.AddDays(h.Days)), banned = 0 }).ToList() });
    }

    /// <summary>
    /// The extra point a player's training puts into the abilities he is working on, when his
    /// level goes up at all. His own focus comes first; failing that, what the squad is doing.
    /// </summary>
    IReadOnlyList<string> BiasFor(long playerId, long club, long myClub, string emphasis, Dictionary<long, string> focuses)
    {
        if (club != myClub) return [];
        var focus = focuses.GetValueOrDefault(playerId, Emphasis.None);
        return Sim.Emphasis.Columns(focus != Emphasis.None ? focus : emphasis);
    }
}
