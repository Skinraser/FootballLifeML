using System.Text.Json.Serialization;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.GameLink;

/// <summary>
/// A side's game plan as the match runner sets it in FL26, translated from the career's seven instructions
/// (tools/game-bridge/FL26CE/HANDOFF_GAME_PLAN.md, section 5). This is the one place that translates: the runner only applies the
/// values. A null means "leave the game's own setting alone".
/// </summary>
/// <param name="Source">user (the side the pad is given to) or manager.</param>
/// <param name="Style">The manager's style by name; null for the user's side.</param>
public sealed record GamePlan(
    [property: JsonPropertyName("source")] string Source,
    [property: JsonPropertyName("style")] string? Style,
    [property: JsonPropertyName("attacking_style")] string AttackingStyle,
    [property: JsonPropertyName("build_up")] string BuildUp,
    [property: JsonPropertyName("attacking_area")] string? AttackingArea,
    [property: JsonPropertyName("positioning")] string? Positioning,
    [property: JsonPropertyName("support_range")] int SupportRange,
    [property: JsonPropertyName("defensive_style")] string? DefensiveStyle,
    [property: JsonPropertyName("containment_area")] string? ContainmentArea,
    [property: JsonPropertyName("pressuring")] string? Pressuring,
    [property: JsonPropertyName("defensive_line")] int DefensiveLine,
    [property: JsonPropertyName("compactness")] int Compactness,
    [property: JsonPropertyName("advanced")] AdvancedInstructions Advanced)
{
    /// <summary>The game has two slots each for these.</summary>
    const int AdvancedSlots = 2;

    public static GamePlan Of(TeamPlan p, string source, string? style)
    {
        var counter = p.Counter || (p.Passing == PassingStyle.Direct && p.Mentality <= Mentality.Balanced);
        var attacking = p.Mentality >= Mentality.Attacking;
        var line = p.Line switch { Engine.Sim.DefensiveLine.Deep => 3, Engine.Sim.DefensiveLine.High => 8, _ => 5 }
                   + (p.Mentality == Mentality.VeryDefensive ? -1 : p.Mentality == Mentality.VeryAttacking ? 1 : 0);

        var attack = new List<string>();
        if (p.Passing == PassingStyle.Short && p.Tempo == Tempo.Slow) attack.Add("tiki_taka");
        if (p.Width == TeamWidth.Wide && attacking) attack.Add("wing_rotation");
        var defence = new List<string>();
        if (p.Pressing == Engine.Sim.Pressing.High && p.Line == Engine.Sim.DefensiveLine.High && attacking) defence.Add("gegenpress");
        if (p.Line == Engine.Sim.DefensiveLine.Deep && p.Mentality <= Mentality.Defensive) defence.Add("deep_line");
        // The game lists the counter target among the defensive instructions. It goes last: it needs a chosen
        // player, which the runner can't pick yet, so it must not push another instruction out of a slot.
        if (p.Counter) defence.Add("counter_target");

        return new GamePlan(
            source, style,
            AttackingStyle: counter ? "counter" : "possession",
            BuildUp: p.Passing switch { PassingStyle.Short => "short", PassingStyle.Direct => "long", _ => counter ? "long" : "short" },
            AttackingArea: p.Width switch { TeamWidth.Wide => "wide", TeamWidth.Narrow => "centre", _ => null },
            Positioning: p.Mentality == Mentality.VeryAttacking || (p.Mentality == Mentality.Attacking && p.Tempo == Tempo.Fast) ? "flexible" : null,
            SupportRange: Math.Clamp(p.Passing switch { PassingStyle.Short => 3, PassingStyle.Direct => 7, _ => 5 }
                                     + p.Width switch { TeamWidth.Wide => 1, TeamWidth.Narrow => -1, _ => 0 }, 1, 10),
            DefensiveStyle: p.Pressing == Engine.Sim.Pressing.High || p.Line == Engine.Sim.DefensiveLine.High ? "frontline_pressure"
                          : p.Pressing == Engine.Sim.Pressing.Low || p.Line == Engine.Sim.DefensiveLine.Deep ? "all_out_defence" : null,
            ContainmentArea: p.Width switch { TeamWidth.Narrow => "middle", TeamWidth.Wide => "wings", _ => null },
            Pressuring: p.Pressing switch { Engine.Sim.Pressing.High => "aggressive", Engine.Sim.Pressing.Low => "conservative", _ => null },
            DefensiveLine: Math.Clamp(line, 1, 10),
            Compactness: Math.Clamp(p.Width switch { TeamWidth.Narrow => 8, TeamWidth.Wide => 3, _ => 5 }
                                    + (p.Pressing == Engine.Sim.Pressing.High ? 1 : 0), 1, 10),
            Advanced: new AdvancedInstructions([.. attack.Take(AdvancedSlots)], [.. defence.Take(AdvancedSlots)]));
    }
}

/// <summary>The instruction keys for the game's two attacking and two defensive slots.</summary>
public sealed record AdvancedInstructions(
    [property: JsonPropertyName("attack")] IReadOnlyList<string> Attack,
    [property: JsonPropertyName("defence")] IReadOnlyList<string> Defence);
