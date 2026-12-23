using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The supporters, month by month (docs/fans.md, "The month's report"). Everything the crowd does is
// kept — the mood and what moved it, every home gate, the favourites, the ones they are on, what
// they want — and Club → Supporters shows it as it stands. Once a month your assistant reads it
// back to you in the inbox: where the mood went and why, how the ground filled, who they love and
// who they are on. In words, as he says everything; never a ± mark.
public sealed partial class CareerGame
{
    /// <summary>How far the mood has to move in a month without a home match for the month to be worth a report.</summary>
    const double CrowdReportMoved = 3;

    /// <summary>
    /// The 1st of the month: last month's crowd, for your club. Sent only for a month with a home
    /// match in it or one in which the mood moved, so the summer goes by without one.
    /// </summary>
    internal void CrowdReport(DateOnly d)
    {
        var c = Current;
        if (c == null || !Managing(c) || MyClub(c) is not { } club) return;
        var from = new DateOnly(d.Year, d.Month, 1).AddMonths(-1);
        var month = from.ToString("MMMM", CultureInfo.InvariantCulture);

        var now = Confidence(club);
        var log = _conn.Rows<(string Date, double Confidence, string Cause, string? Detail)>("""
            SELECT date, confidence, cause, detail FROM career_fans_log WHERE club_id = @club ORDER BY id
            """, new { club }).ToList();
        var before = log.LastOrDefault(l => string.CompareOrdinal(l.Date, Iso(from)) < 0);
        var then = before.Date != null ? before.Confidence : log.Count > 0 ? log[0].Confidence : Fans.Settled;

        // what moved it: each entry of the month against the one before it, the biggest moves first
        var moves = new List<(double By, string Cause, string? Detail)>();
        var last = then;
        foreach (var l in log.Where(l => string.CompareOrdinal(l.Date, Iso(from)) >= 0 && string.CompareOrdinal(l.Date, Iso(d)) < 0))
        {
            moves.Add((l.Confidence - last, l.Cause, l.Detail));
            last = l.Confidence;
        }
        var biggest = moves.Where(m => Math.Abs(m.By) >= 0.5).OrderByDescending(m => Math.Abs(m.By)).Take(3)
            .Select(m => new CrowdMoveView(m.By > 0, MoveWords(m.Cause, m.Detail))).ToList();

        var gates = _conn.Rows<(long Fixture, string Date, long Away, long Crowd, long Capacity, long Gate)>("""
            SELECT f.id, f.date, f.away_club_id, a.crowd, a.capacity, a.gate FROM career_attendance a JOIN fixture f ON f.id = a.fixture_id
            WHERE f.home_club_id = @club AND f.date >= @from AND f.date < @to ORDER BY f.date
            """, new { club, from = Iso(from), to = Iso(d) }).ToList();
        if (gates.Count == 0 && Math.Abs(now - then) < CrowdReportMoved) return;

        var flat = _conn.ExecuteScalar<long?>("SELECT gate_match FROM career_club WHERE club_id = @club", new { club }) ?? 0;
        var crowds = gates.Select(g => new CrowdGateView(g.Fixture, g.Date, ClubName(g.Away), (int)g.Crowd,
            g.Capacity == 0 ? 0 : (int)Math.Round(g.Crowd * 100.0 / g.Capacity), g.Gate)).ToList();
        var soldOut = gates.Count(g => g.Capacity > 0 && g.Crowd >= g.Capacity);
        var taken = gates.Sum(g => g.Gate);
        var planned = flat * gates.Count;

        var favourites = FavouritesOf(club, d).Select(f => f.Name).ToList();
        var onHim = JeeredAt(club).Select(j => j.Name).ToList();
        var wants = Wants(club);

        var text = new List<string>
        {
            Math.Abs(now - then) < 1 ? $"The mood is where it was a month ago: {Fans.Word(now)}."
                : $"They were {Fans.Word(then)} at the start of {month} and are {Fans.Word(now)} now.",
        };
        if (biggest.Count > 0) text.Add("What moved them most: " + string.Join("; ", biggest.Select(b => b.What)) + ".");
        if (gates.Count > 0)
            text.Add($"{gates.Count} home {(gates.Count == 1 ? "match" : "matches")}, {crowds.Average(g => g.Crowd):N0} on average"
                     + (soldOut > 0 ? $", {soldOut} sold out" : "")
                     + (planned <= 0 ? "." : taken >= planned * 1.05 ? ", and the gate came in above what the club planned on."
                         : taken <= planned * 0.95 ? ", and the gate came in under what the club planned on." : ", and the gate came in as planned."));
        if (onHim.Count > 0) text.Add($"They are on {string.Join(" and ", onHim)}.");
        if (favourites.Count > 0) text.Add($"The ones they would not swap: {string.Join(", ", favourites)}.");
        Send(d, "news", $"The supporters in {month}", string.Join(" ", text),
            data: new
            {
                card = "crowd", month, mood = Fans.Word(now), was = Fans.Word(then), up = now > then + 0.5, down = now < then - 0.5,
                moves = biggest, crowds, soldOut, taken, planned, favourites, onHim,
                wants = wants.Select(w => new { text = w.Text, done = w.Done }).ToList(),
            });
    }

    /// <summary>What moved the crowd, as the assistant would put it.</summary>
    static string MoveWords(string cause, string? detail) => cause switch
    {
        "match" => detail ?? "a result",
        "week" => "where the table has you",
        "price" => "what you are charging them",
        "leak" => detail is { Length: > 0 } ? detail : "a favourite offered around",
        "departure" => detail is { Length: > 0 } ? detail : "a favourite leaving",
        "signing" => detail is { Length: > 0 } ? detail : "a signing",
        "word" => detail is { Length: > 0 } ? detail : "something you said",
        "friendly" => "a friendly at home",
        _ => detail ?? cause,
    };
}

/// <param name="Up">Whether it lifted them.</param>
public sealed record CrowdMoveView(bool Up, string What);

/// <param name="Fill">How full the ground was, 0–100.</param>
public sealed record CrowdGateView(long FixtureId, string Date, string Opponent, int Crowd, int Fill, long Gate);
