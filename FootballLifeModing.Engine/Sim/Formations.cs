namespace FootballLifeModing.Engine.Sim;

/// <summary>One place in a formation: the position it asks for, and where it's drawn on the pitch (0–100, own goal at the bottom).</summary>
public sealed record Slot(int Position, int X, int Y)
{
    public string Name => Positions.Names[Position];
}

public sealed record Formation(string Name, IReadOnlyList<Slot> Slots);

/// <summary>Position indexes, as the player table stores them (Schemas.Positions).</summary>
public static class Positions
{
    public const int GK = 0, CB = 1, LB = 2, RB = 3, DMF = 4, CMF = 5, LMF = 6, RMF = 7, AMF = 8, LWF = 9, RWF = 10, SS = 11, CF = 12;
    public static readonly string[] Names = Domain.Schema.Schemas.Positions;

    /// <summary>Goalkeeper, defender, midfielder or forward, for grouping a squad.</summary>
    public static string Line(int position) => position switch
    {
        GK => "Goalkeepers",
        CB or LB or RB => "Defenders",
        DMF or CMF or LMF or RMF or AMF => "Midfielders",
        _ => "Forwards",
    };
}

/// <summary>The formations a manager can pick. The 11 slots go from the keeper forwards.</summary>
public static class Formations
{
    public const string Default = "4-3-3";

    public static readonly IReadOnlyList<Formation> All =
    [
        new("4-4-2", [new(Positions.GK, 50, 6), new(Positions.LB, 14, 28), new(Positions.CB, 38, 24), new(Positions.CB, 62, 24), new(Positions.RB, 86, 28),
            new(Positions.LMF, 14, 56), new(Positions.CMF, 38, 52), new(Positions.CMF, 62, 52), new(Positions.RMF, 86, 56), new(Positions.CF, 38, 82), new(Positions.CF, 62, 82)]),
        new("4-3-3", [new(Positions.GK, 50, 6), new(Positions.LB, 14, 28), new(Positions.CB, 38, 24), new(Positions.CB, 62, 24), new(Positions.RB, 86, 28),
            new(Positions.CMF, 28, 52), new(Positions.DMF, 50, 44), new(Positions.CMF, 72, 52), new(Positions.LWF, 16, 78), new(Positions.CF, 50, 84), new(Positions.RWF, 84, 78)]),
        new("4-2-3-1", [new(Positions.GK, 50, 6), new(Positions.LB, 14, 28), new(Positions.CB, 38, 24), new(Positions.CB, 62, 24), new(Positions.RB, 86, 28),
            new(Positions.DMF, 38, 44), new(Positions.DMF, 62, 44), new(Positions.LMF, 16, 66), new(Positions.AMF, 50, 66), new(Positions.RMF, 84, 66), new(Positions.CF, 50, 86)]),
        new("4-1-2-1-2", [new(Positions.GK, 50, 6), new(Positions.LB, 14, 28), new(Positions.CB, 38, 24), new(Positions.CB, 62, 24), new(Positions.RB, 86, 28),
            new(Positions.DMF, 50, 42), new(Positions.CMF, 30, 56), new(Positions.CMF, 70, 56), new(Positions.AMF, 50, 68), new(Positions.CF, 38, 86), new(Positions.CF, 62, 86)]),
        new("3-5-2", [new(Positions.GK, 50, 6), new(Positions.CB, 28, 24), new(Positions.CB, 50, 22), new(Positions.CB, 72, 24),
            new(Positions.LMF, 10, 54), new(Positions.DMF, 50, 42), new(Positions.CMF, 32, 58), new(Positions.CMF, 68, 58), new(Positions.RMF, 90, 54), new(Positions.CF, 38, 84), new(Positions.CF, 62, 84)]),
        new("5-3-2", [new(Positions.GK, 50, 6), new(Positions.LB, 10, 34), new(Positions.CB, 30, 24), new(Positions.CB, 50, 22), new(Positions.CB, 70, 24), new(Positions.RB, 90, 34),
            new(Positions.CMF, 28, 54), new(Positions.CMF, 50, 50), new(Positions.CMF, 72, 54), new(Positions.CF, 38, 82), new(Positions.CF, 62, 82)]),
    ];

    public static Formation ByName(string name) =>
        All.FirstOrDefault(f => f.Name == name) ?? throw new ArgumentException($"no formation '{name}'");
}
