namespace FootballLifeModing.Domain.Model;

/// <summary>
/// Whether a league has enough in it to be played: enough clubs, and clubs with enough players
/// for a matchday squad, and no reserve side playing with a team of its own club above it. A
/// league with problems is shown red in the database, to fix or delete.
/// </summary>
public static class LeagueCheck
{
    public const int MinClubs = 8;
    public const int MinSquad = 16;

    /// <summary>
    /// Why the league can't be played as it is: too few clubs, any club short of a squad, or a
    /// reserve side playing in it with a team above it (<paramref name="sameClub"/>).
    /// </summary>
    public static List<string> Problems(long clubs, long shortSquads, IEnumerable<string>? sameClub = null)
    {
        var problems = new List<string>(sameClub ?? []);
        if (clubs < MinClubs) problems.Add(clubs == 0 ? "no clubs" : $"only {clubs} club{Plural(clubs)} (needs {MinClubs})");
        if (shortSquads > 0) problems.Add(ShortSquads(shortSquads));
        return problems;
    }

    static string ShortSquads(long n) => $"{n} club{Plural(n)} with fewer than {MinSquad} players";
    static string Plural(long n) => n == 1 ? "" : "s";
}
