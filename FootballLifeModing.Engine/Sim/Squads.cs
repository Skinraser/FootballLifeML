namespace FootballLifeModing.Engine.Sim;

/// <summary>What the engine needs to know about a player to pick and play him.</summary>
/// <param name="PositionRatings">0–2 per position (the game's C/B/A), indexed like <see cref="Positions"/>.</param>
/// <param name="Fitness">0–100: a match takes some, the days after give it back.</param>
/// <param name="Form">His recent ratings, 6.5 on average.</param>
/// <param name="Morale">What he feels about being here, 0-100; <see cref="Sim.Morale.Settled"/> changes nothing.</param>
/// <param name="Available">Not injured and not banned.</param>
/// <param name="Abilities">His 25 abilities, which the match is played with; a typical set for his position and level when unknown.</param>
public sealed record SquadPlayer(long Id, string Name, long ClubId, int Position, int Level, int Age, int Finishing, int[] PositionRatings,
                                 int InjuryResistance = 1, int Aggression = 60, int Stamina = 70, double Fitness = 100, double Form = 6.5,
                                 bool Available = true, PlayerAbilities? Abilities = null, double Morale = Sim.Morale.Settled,
                                 /// <summary>Why he cannot play, when he cannot: the injury and when he is back, or the ban.</summary>
                                 string? Out = null,
                                 /// <summary>The game's Captaincy skill: a captain who has it steadies the side (docs/match-engine.md).</summary>
                                 bool Captaincy = false,
                                 /// <summary>The game's Penalty Specialist skill.</summary>
                                 bool PenaltySpecialist = false)
{
    /// <summary>
    /// Tired players play below their level: from a fitness under 90, a level for every 25 points
    /// of it. It is small on purpose — a level is worth a lot in a duel (MatchEngine.Skill), and a
    /// side that plays twice a week should feel it without being beaten by it.
    /// </summary>
    public double Fatigue => Math.Max(0, 90 - Fitness) * 0.04;

    /// <summary>
    /// Good form lifts him a little, bad form drags him down, by up to half a level. It was two
    /// while a level was worth a quarter of what it is in a duel now (MatchEngine.Skill); half a
    /// level keeps it the nudge it was meant to be.
    /// </summary>
    public double FormBonus => Math.Clamp((Form - 6.5) * 0.4, -0.5, 0.5);

    /// <summary>
    /// A happy player plays a little above himself and a furious one below, by up to half a level —
    /// the same weight as form, because what a man feels about being here is worth about what his
    /// last five games are worth. It is nothing at all at <see cref="Sim.Morale.Settled"/>, which is
    /// where every player of the world sits until somebody starts looking at him.
    /// </summary>
    public double MoraleBonus => Math.Clamp((Morale - Sim.Morale.Settled) / 70, -0.5, 0.5);

    /// <summary>
    /// How much worse than his level he plays in a slot: none in his own position or one he plays as
    /// well, a level in one he can play, four in one he cannot, and a great deal in goal. It used to
    /// be 1, 5 and 14, set while a level was worth a quarter of what it is in a duel now
    /// (MatchEngine.Skill): City's wingers in wide midfield and their central midfielders in the
    /// holding role cost them more than two levels across the side. His abilities are what he plays
    /// with, so a centre-back up front already shoots like a centre-back; this is only the
    /// unfamiliarity on top.
    /// </summary>
    public int Penalty(int slot)
    {
        if (slot == Position) return 0;
        if (slot == Positions.GK || Position == Positions.GK) return 30;
        return PositionRatings[slot] switch { 2 => 0, 1 => 1, _ => 4 };
    }

    /// <summary>How well he plays in a slot today: his level, out of position, tired, in form or not.</summary>
    public int LevelAt(int slot) => (int)Math.Round(Level - Penalty(slot) - Fatigue + FormBonus + MoraleBonus);
}

/// <summary>A chosen XI: one player (or nobody) per slot of the formation.</summary>
public sealed record Lineup(Formation Formation, IReadOnlyList<SquadPlayer?> Players)
{
    /// <summary>What a missing player counts as.</summary>
    public const int Empty = 35;

    /// <summary>The XI's mean level, each player at his slot.</summary>
    public double Strength => Players.Select((p, i) => p?.LevelAt(Formation.Slots[i].Position) ?? Empty).Average();

    public IEnumerable<(SquadPlayer Player, Slot Slot)> Filled =>
        Players.Select((p, i) => (p, Formation.Slots[i])).Where(x => x.p != null).Select(x => (x.p!, x.Item2));
}

public static class Selection
{
    /// <summary>
    /// The best XI for a formation: every (player, slot) pair best first, each taken while both
    /// are free. Not a perfect assignment, but close, and what an AI manager would pick.
    /// </summary>
    public static Lineup BestEleven(Formation formation, IReadOnlyList<SquadPlayer> squad)
    {
        var picked = new SquadPlayer?[formation.Slots.Count];
        var used = new HashSet<long>();
        var pairs = squad.SelectMany(p => formation.Slots.Select((s, i) => (Player: p, Index: i, Level: p.LevelAt(s.Position))))
            .OrderByDescending(x => x.Level).ThenByDescending(x => x.Player.Level);
        foreach (var (player, index, _) in pairs)
        {
            if (picked[index] != null || used.Contains(player.Id)) continue;
            picked[index] = player;
            used.Add(player.Id);
            if (used.Count == picked.Length) break;
        }
        return new Lineup(formation, picked);
    }

    /// <summary>
    /// A saved XI (player ids by slot) checked against the squad as it is now: a player who has
    /// left is replaced by the best one left over.
    /// </summary>
    public static Lineup Restore(Formation formation, IReadOnlyList<long?> saved, IReadOnlyList<SquadPlayer> squad)
    {
        var byId = squad.ToDictionary(p => p.Id);
        var picked = formation.Slots.Select((_, i) => i < saved.Count && saved[i] is { } id && byId.TryGetValue(id, out var p) ? p : null).ToArray();
        var used = picked.OfType<SquadPlayer>().Select(p => p.Id).ToHashSet();
        for (var i = 0; i < picked.Length; i++)
        {
            if (picked[i] != null) continue;
            var slot = formation.Slots[i].Position;
            picked[i] = squad.Where(p => !used.Contains(p.Id)).OrderByDescending(p => p.LevelAt(slot)).FirstOrDefault();
            if (picked[i] != null) used.Add(picked[i]!.Id);
        }
        return new Lineup(formation, picked);
    }
}
