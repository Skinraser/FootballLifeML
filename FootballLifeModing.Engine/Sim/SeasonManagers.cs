namespace FootballLifeModing.Engine.Sim;

/// <summary>
/// The manager of the season: who did most with what he had (docs/news-and-stories-plan.md, item 10).
/// <para>
/// Not points over what was expected, which hands it to the luckiest run of draws and reads a side
/// tipped to go down that finishes ninth like one tipped ninth that wins the league. A season is
/// judged by the lines of the table it crossed from where its club was expected to finish — out of
/// the drop, into the places that lead somewhere, to the title — then by what it won. Places gained
/// inside one band count a little, so a good season that crosses no line still scores something.
/// </para>
/// </summary>
public static class SeasonManagers
{
    /// <summary>The bands of a table, bottom up: the places that go down, the middle, the places that lead up or abroad, the title.</summary>
    public enum Band { Drop = 0, Middle = 1, Up = 2, Title = 3 }

    /// <summary>
    /// One club's season. <paramref name="UpWord"/> says what the band below the title is in this
    /// league, as the case is written: "into Europe", "promoted".
    /// </summary>
    public sealed record Season(long ClubId, int Clubs, int Expected, int Finished, Band ExpectedBand, Band FinishedBand,
                                bool Relegated, int Cups, int Continental, string UpWord = "into Europe");

    public sealed record Judged(Season Club, double Score, string Case);

    /// <summary>What crossing into each band is worth: survival, then the places above the middle, then the title.</summary>
    const double IntoMiddle = 3, IntoUp = 4, IntoTitle = 6;
    /// <summary>Each place gained, or lost, inside the bands.</summary>
    const double Place = 0.4;
    const double Title = 2, Cup = 3, ContinentalTrophy = 5;

    /// <summary>A side that went down, or finished a band below where it was expected to, cannot win it.</summary>
    public static bool Eligible(Season s) => !s.Relegated && s.FinishedBand >= s.ExpectedBand;

    public static double Score(Season s)
    {
        var score = 0.0;
        for (var b = s.ExpectedBand + 1; b <= s.FinishedBand; b++)
            score += b switch { Band.Middle => IntoMiddle, Band.Up => IntoUp, Band.Title => IntoTitle, _ => 0 };
        score += (s.Expected - s.Finished) * Place;
        if (s.Finished == 1) score += Title;
        return score + s.Cups * Cup + s.Continental * ContinentalTrophy;
    }

    /// <summary>
    /// The three on the shortlist, the winner first. The champion is always on it, so a title is
    /// never forgotten, but it does not win by being a title alone: an underdog that crossed two
    /// lines can beat it.
    /// </summary>
    public static List<Judged> Shortlist(IEnumerable<Season> seasons)
    {
        var judged = seasons.Where(Eligible).Select(s => new Judged(s, Score(s), Case(s)))
            .OrderByDescending(j => j.Score).ThenBy(j => j.Club.Finished).ToList();
        var list = judged.Take(3).ToList();
        if (judged.FirstOrDefault(j => j.Club.Finished == 1) is { } champion && !list.Contains(champion))
        {
            if (list.Count == 3) list.RemoveAt(2);
            list.Add(champion);
        }
        return list;
    }

    /// <summary>The case for him in words: where his side was expected to finish, where it did, and what it won.</summary>
    public static string Case(Season s)
    {
        string Of(int place) => $"{Ordinal(place)} of {s.Clubs}";
        var said = (s.ExpectedBand, s.FinishedBand) switch
        {
            (_, Band.Title) when s.Expected == 1 => "Favourites, and champions",
            (_, Band.Title) => $"Expected {Ordinal(s.Expected)}, champions",
            (Band.Drop, Band.Up) => $"Expected to go down ({Of(s.Expected)}), finished {Ordinal(s.Finished)} and {s.UpWord}",
            (Band.Drop, _) => $"Expected to go down ({Of(s.Expected)}), finished {Ordinal(s.Finished)} and safe",
            (Band.Middle, Band.Up) => $"Expected {Ordinal(s.Expected)}, finished {Ordinal(s.Finished)} and {s.UpWord}",
            _ when s.Finished < s.Expected => $"Expected {Ordinal(s.Expected)}, finished {Ordinal(s.Finished)}",
            _ => $"Finished {Ordinal(s.Finished)}, where expected",
        };
        var won = new List<string>();
        if (s.Cups == 1) won.Add("won the cup");
        else if (s.Cups > 1) won.Add($"won {s.Cups} cups");
        if (s.Continental > 0) won.Add("won a continental trophy");
        return won.Count == 0 ? said + "." : $"{said}, and {string.Join(" and ", won)}.";
    }

    public static string Ordinal(int n)
    {
        var tail = (n % 100) is >= 11 and <= 13 ? "th" : (n % 10) switch { 1 => "st", 2 => "nd", 3 => "rd", _ => "th" };
        return $"{n}{tail}";
    }
}
