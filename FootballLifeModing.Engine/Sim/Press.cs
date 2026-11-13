namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// The questions a reporter asks, and what each one is really about (docs/press.md).
/// <para>
/// A press conference is not a quiz. Every question has an obvious answer and a costly one, and
/// which is which depends on who is listening: the supporters, the dressing room and the board
/// want different things out of the same sentence, and you cannot say one thing that pleases all
/// three. That tension is the whole feature — without it there would be a right answer and the
/// screen would be a formality.
/// </para>
/// </summary>
public enum Ask
{
    /// <summary>After a defeat: whose fault was it?</summary>
    Blame,

    /// <summary>Before the derby: what do you make of them?</summary>
    Derby,

    /// <summary>The table: are you where you should be?</summary>
    Standing,

    /// <summary>A man who has not been playing, or who has been playing badly.</summary>
    Player,

    /// <summary>The crowd has been getting at you.</summary>
    Crowd,
}

/// <summary>What you can say to any of them. The same four tones, read differently each time.</summary>
public static class Lines
{
    /// <summary>Say nothing anybody can use. Costs nothing, buys nothing.</summary>
    public const string Straight = "straight";

    /// <summary>Take it on yourself. The room likes it; the board hears a man under pressure.</summary>
    public const string Shoulder = "shoulder";

    /// <summary>Point at somebody else — the players, the officials, the fixture list.</summary>
    public const string Deflect = "deflect";

    /// <summary>Promise them something. Supporters love it until the day it is not true.</summary>
    public const string Promise = "promise";

    public static readonly string[] All = [Straight, Shoulder, Deflect, Promise];

    public static string Title(string line) => line switch
    {
        Shoulder => "Take it on yourself",
        Deflect => "Put it on somebody else",
        Promise => "Promise them better",
        _ => "Give them nothing",
    };
}

/// <summary>What one answer did, in the three places that were listening.</summary>
/// <param name="Fans">Points of fan confidence.</param>
/// <param name="Squad">Points of morale, across the squad.</param>
/// <param name="Board">Points of board confidence.</param>
public readonly record struct Reaction(double Fans, double Squad, double Board)
{
    public static Reaction operator +(Reaction a, Reaction b) =>
        new(a.Fans + b.Fans, a.Squad + b.Squad, a.Board + b.Board);
}

public static class Press
{
    /// <summary>What a reporter wants to know, given how the week has gone.</summary>
    /// <param name="lost">The last result was a defeat.</param>
    /// <param name="derby">The next match is the derby.</param>
    /// <param name="below">You are below where the board asked you to be.</param>
    /// <param name="unhappy">Somebody in the squad has had enough.</param>
    /// <param name="restless">The supporters have turned.</param>
    public static Ask? Question(bool lost, bool derby, bool below, bool unhappy, bool restless) =>
        derby ? Ask.Derby
        : lost ? Ask.Blame
        : restless ? Ask.Crowd
        : below ? Ask.Standing
        : unhappy ? Ask.Player
        : null;

    public static string Asked(Ask ask, string? club, string? player) => ask switch
    {
        Ask.Blame => "That is three points you will feel at the end of the season. What went wrong out there?",
        Ask.Derby => $"{club ?? "They"} on Saturday. How much does this one matter?",
        Ask.Standing => "You are not where the board said you would be. Is this squad good enough?",
        Ask.Player => $"{player ?? "He"} does not look happy. Is there a problem?",
        _ => "There were a few of them singing about you at the weekend. Does that get to you?",
    };

    /// <summary>
    /// What an answer costs and buys. Nothing here is free and nothing is uniformly good: the
    /// line that calms the dressing room is the one that tells the board you are rattled, and the
    /// one the supporters cheer is the one you have to make true.
    /// </summary>
    public static Reaction Answer(Ask ask, string line) => (ask, line) switch
    {
        // taking it on yourself: the players back a manager who does, the board sees a man drowning
        (_, Lines.Shoulder) => new Reaction(1.5, 3.0, -2.5),
        // blaming the players is the one that actually costs you something
        (Ask.Blame, Lines.Deflect) => new Reaction(1.0, -5.0, 0.5),
        (Ask.Player, Lines.Deflect) => new Reaction(0.0, -6.0, 0.0),
        (_, Lines.Deflect) => new Reaction(-1.0, -2.5, -0.5),
        // a promise is a loan against a result you have not had yet
        (Ask.Derby, Lines.Promise) => new Reaction(7.0, 1.0, -1.0),
        (Ask.Crowd, Lines.Promise) => new Reaction(6.0, 0.0, -1.5),
        (_, Lines.Promise) => new Reaction(4.0, 0.5, -1.0),
        // and saying nothing is exactly as useful as it sounds
        (Ask.Derby, Lines.Straight) => new Reaction(-2.0, 0.0, 0.5),
        (Ask.Crowd, Lines.Straight) => new Reaction(-2.5, 0.0, 0.5),
        _ => new Reaction(0.0, 0.0, 0.5),
    };

    /// <summary>What the papers make of it, which is the only part you see at the time.</summary>
    public static string Printed(Ask ask, string line, string manager) => (ask, line) switch
    {
        (Ask.Blame, Lines.Shoulder) => $"“That one is on me,” says {manager}",
        (Ask.Blame, Lines.Deflect) => $"{manager} questions his players after defeat",
        (Ask.Derby, Lines.Promise) => $"“We will win it,” {manager} tells supporters",
        (Ask.Derby, Lines.Straight) => $"{manager} plays down derby talk",
        (Ask.Crowd, Lines.Promise) => $"{manager} promises the fans better",
        (Ask.Crowd, Lines.Straight) => $"{manager} has nothing to say to the supporters",
        (Ask.Standing, Lines.Shoulder) => $"{manager} takes responsibility for the table",
        (Ask.Player, Lines.Deflect) => $"{manager} points the finger in the dressing room",
        (_, Lines.Promise) => $"{manager} promises better",
        (_, Lines.Shoulder) => $"{manager} takes the blame",
        (_, Lines.Deflect) => $"{manager} looks elsewhere for answers",
        _ => $"{manager} gives little away",
    };
}
