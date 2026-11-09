using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The manager's instructions: what they are, and what they do to the team.
public sealed partial class CareerGame
{
    TeamPlan? _plan;

    sealed record PlanRow(long Mentality, long Pressing, long Line, long Tempo, long Width, long Passing, long Counter);

    /// <summary>Your instructions, as they are saved (the defaults until you change them).</summary>
    internal TeamPlan MyPlan() => _plan ??= Read();

    TeamPlan Read()
    {
        var r = _conn.Rows<PlanRow>("""
            SELECT mentality AS Mentality, pressing AS Pressing, line AS Line, tempo AS Tempo, width AS Width,
                   passing AS Passing, counter AS Counter FROM career_tactics WHERE id = 1
            """).FirstOrDefault();
        return r == null
            ? TeamPlan.Default
            : new TeamPlan((Mentality)r.Mentality, (Pressing)r.Pressing, (DefensiveLine)r.Line, (Tempo)r.Tempo,
                (TeamWidth)r.Width, (PassingStyle)r.Passing, r.Counter != 0);
    }

    public InstructionsView Instructions() => Of(MyPlan());

    static InstructionsView Of(TeamPlan p) =>
        new((int)p.Mentality, (int)p.Pressing, (int)p.Line, (int)p.Tempo, (int)p.Width, (int)p.Passing, p.Counter);

    static TeamPlan PlanOf(InstructionsView i) => new(
        (Mentality)Clamp(i.Mentality, InstructionsView.Mentalities.Count),
        (Pressing)Clamp(i.Pressing, InstructionsView.Pressings.Count),
        (DefensiveLine)Clamp(i.Line, InstructionsView.Lines.Count),
        (Tempo)Clamp(i.Tempo, InstructionsView.Tempos.Count),
        (TeamWidth)Clamp(i.Width, InstructionsView.Widths.Count),
        (PassingStyle)Clamp(i.Passing, InstructionsView.Passings.Count),
        i.Counter);

    static int Clamp(int v, int count) => Math.Clamp(v, 0, count - 1);

    /// <summary>Saves the instructions; they play in your next match, and in one you are watching from the next minute.</summary>
    public TacticsView SetInstructions(InstructionsView i)
    {
        AtWork();
        var p = PlanOf(i);
        _conn.Execute("""
            INSERT INTO career_tactics (id, mentality, pressing, line, tempo, width, passing, counter)
            VALUES (1, @m, @pr, @l, @t, @w, @pa, @c)
            ON CONFLICT(id) DO UPDATE SET mentality = excluded.mentality, pressing = excluded.pressing, line = excluded.line,
                tempo = excluded.tempo, width = excluded.width, passing = excluded.passing, counter = excluded.counter
            """, new { m = (int)p.Mentality, pr = (int)p.Pressing, l = (int)p.Line, t = (int)p.Tempo, w = (int)p.Width,
                       pa = (int)p.Passing, c = p.Counter ? 1 : 0 });
        _plan = p;
        return Tactics()!;
    }

    /// <summary>
    /// What the XI and the instructions together are worth in each third of the pitch: a summary
    /// for the tactics screen. The match itself is played player against player (MatchEngine).
    /// </summary>
    IReadOnlyList<LabelValue> Shape(Lineup lineup, TeamPlan plan)
    {
        var r = TeamRatings.Of(lineup.Filled.Select(x => (x.Slot.Position, (double)x.Player.LevelAt(x.Slot.Position), x.Player.Finishing)), plan);
        return
        [
            new LabelValue("Attack", (int)Math.Round(r.Attack)),
            new LabelValue("Midfield", (int)Math.Round(r.Midfield)),
            new LabelValue("Defence", (int)Math.Round(r.Defence)),
            new LabelValue("Keeper", (int)Math.Round(r.Keeper)),
        ];
    }
}
