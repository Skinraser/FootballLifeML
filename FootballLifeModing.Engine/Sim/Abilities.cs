namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// A player's 25 abilities (40–99), the game's own (Schemas.Abilities). The match is played with
/// these: every duel sets some of one player's against some of another's.
/// </summary>
public sealed record PlayerAbilities(
    int OffensiveAwareness, int BallControl, int Dribbling, int TightPossession, int LowPass, int LoftedPass,
    int Finishing, int Heading, int PlaceKicking, int Curl, int Speed, int Acceleration, int KickingPower, int Jump,
    int PhysicalContact, int Balance, int Stamina, int DefensiveAwareness, int BallWinning, int Aggression,
    int GkAwareness, int GkCatching, int GkClearing, int GkReflexes, int GkReach)
{
    /// <summary>From the 25 values in the order of Schemas.Abilities.</summary>
    public static PlayerAbilities From(IReadOnlyList<int> v) => new(
        v[0], v[1], v[2], v[3], v[4], v[5], v[6], v[7], v[8], v[9], v[10], v[11], v[12], v[13], v[14], v[15], v[16],
        v[17], v[18], v[19], v[20], v[21], v[22], v[23], v[24]);

    /// <summary>The 25 values in the order of Schemas.Abilities (the inverse of <see cref="From"/>).</summary>
    public int[] ToArray() =>
    [
        OffensiveAwareness, BallControl, Dribbling, TightPossession, LowPass, LoftedPass, Finishing, Heading, PlaceKicking, Curl,
        Speed, Acceleration, KickingPower, Jump, PhysicalContact, Balance, Stamina, DefensiveAwareness, BallWinning, Aggression,
        GkAwareness, GkCatching, GkClearing, GkReflexes, GkReach,
    ];

    /// <summary>
    /// What a player of this position and level usually looks like, for a player whose abilities
    /// aren't known: strong where his position needs it, weaker elsewhere. The offsets from his
    /// level are what the imported players show on average (keepers' shot-stopping about 6 above
    /// their level, strikers' finishing a little below, defenders' far below).
    /// </summary>
    public static PlayerAbilities Typical(int position, int level)
    {
        int At(int offset) => Math.Clamp(level + offset, 40, 99);
        var gk = position == Positions.GK;
        var finishing = position switch
        {
            Positions.CF => -2, Positions.SS => -4, Positions.LWF or Positions.RWF or Positions.AMF => -7,
            Positions.LMF or Positions.RMF or Positions.CMF => -10, Positions.DMF => -13, Positions.GK => -30, _ => -16,
        };
        var aggression = position switch
        {
            Positions.CB or Positions.LB or Positions.RB or Positions.DMF => 2, Positions.CMF or Positions.LMF or Positions.RMF or Positions.AMF => -4,
            Positions.GK => -10, _ => -12,
        };
        var (att, pass, def, phys, pace) = position switch
        {
            Positions.GK => (-25, -12, -20, -6, -15),
            Positions.CB => (-14, -6, 4, 3, -4),
            Positions.LB or Positions.RB => (-8, -2, 0, -2, 3),
            Positions.DMF => (-8, 1, 2, 1, -3),
            Positions.CMF => (-3, 3, -4, -2, -2),
            Positions.LMF or Positions.RMF => (-1, 1, -10, -5, 3),
            Positions.AMF => (1, 3, -14, -6, 0),
            Positions.LWF or Positions.RWF => (2, -1, -16, -6, 4),
            Positions.SS => (3, 0, -16, -4, 1),
            _ => (4, -4, -18, 2, 0),
        };
        return new PlayerAbilities(
            OffensiveAwareness: At(att), BallControl: At((att + pass) / 2), Dribbling: At(att - 1 + pace / 2), TightPossession: At((att + pass) / 2 - 1),
            LowPass: At(pass), LoftedPass: At(pass - 2), Finishing: At(finishing),
            Heading: At(position is Positions.CB or Positions.CF ? 2 : -8), PlaceKicking: At(pass - 6), Curl: At(pass - 4),
            Speed: At(pace), Acceleration: At(pace), KickingPower: At(phys - 1), Jump: At(phys - 2), PhysicalContact: At(phys),
            Balance: At(-pace / 2 - 2), Stamina: At(-2), DefensiveAwareness: At(def), BallWinning: At(def - 1), Aggression: At(aggression),
            GkAwareness: gk ? At(6) : 40, GkCatching: gk ? At(4) : 40, GkClearing: gk ? At(2) : 40, GkReflexes: gk ? At(7) : 40, GkReach: gk ? At(5) : 40);
    }
}

/// <summary>
/// A player as he plays at this moment: his abilities less what being out of position, tired
/// legs and poor form take off (or good form adds). Duels read these, not the raw numbers.
/// </summary>
/// <param name="Drop">What he plays below his abilities in everything: out of position, form, morale, a tired head.</param>
/// <param name="Legs">What tiredness takes off his speed, acceleration, spring and strength on top (<see cref="FitnessRules.Legs"/>).</param>
public readonly record struct Playing(PlayerAbilities A, double Drop, double Legs = 0)
{
    double V(int ability) => ability - Drop;
    double L(int ability) => ability - Drop - Legs;

    // what each part of the game asks for, as one number on the ability scale
    public double Passing => (V(A.LowPass) * 2 + V(A.OffensiveAwareness) + V(A.BallControl)) / 4;
    public double LongPassing => (V(A.LoftedPass) * 2 + V(A.Curl) + V(A.KickingPower)) / 4;
    public double Carrying => (V(A.Dribbling) * 2 + L(A.Acceleration) + V(A.Balance) + V(A.BallControl)) / 5;
    public double KeepingTheBall => (V(A.TightPossession) * 2 + V(A.BallControl) + L(A.PhysicalContact) + V(A.Balance)) / 5;
    public double Pace => (L(A.Speed) + L(A.Acceleration)) / 2;
    public double Movement => (V(A.OffensiveAwareness) * 2 + L(A.Acceleration)) / 3;
    public double Shooting => (V(A.Finishing) * 3 + V(A.KickingPower) + V(A.BallControl)) / 5;
    public double LongShooting => (V(A.KickingPower) * 2 + V(A.Finishing) + V(A.Curl)) / 4;
    public double Aerial => (V(A.Heading) * 2 + L(A.Jump) + L(A.PhysicalContact)) / 4;
    public double Crossing => (V(A.LoftedPass) * 2 + V(A.Curl)) / 3;
    public double SetPiece => (V(A.PlaceKicking) * 2 + V(A.Curl) + V(A.KickingPower)) / 4;
    public double Marking => (V(A.DefensiveAwareness) * 2 + L(A.Speed) + L(A.PhysicalContact)) / 4;
    public double Tackling => (V(A.BallWinning) * 2 + V(A.DefensiveAwareness) + V(A.Aggression) / 2.0 + L(A.PhysicalContact) / 2.0) / 4;
    public double Pressing => (V(A.DefensiveAwareness) + V(A.BallWinning) + V(A.Stamina) + L(A.Speed)) / 4;
    public double AerialDefending => (L(A.Jump) + V(A.Heading) + L(A.PhysicalContact) + V(A.DefensiveAwareness)) / 4;
    public double Shotstopping => (V(A.GkReflexes) * 2 + V(A.GkReach) + V(A.GkAwareness)) / 4;
    public double Claiming => (V(A.GkCatching) + V(A.GkReach) + V(A.GkAwareness)) / 3;
    public int Aggression => A.Aggression;
}
