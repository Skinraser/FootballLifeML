using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What an international costs a club (docs/national-teams.md). Until now a country's matches
// happened entirely to one side: they were played, they moved the ranking, they decided trophies,
// and the players came back exactly as they left. They do not any more.
//
// A cap is kept for everyone who played — minutes, goals, assists, the rating — and the match
// tires him and can hurt him, the same way a league match does. What it does not do is book him
// into a club ban: a card for your country is served in your country's competition, not in your
// league, so yellows and reds stay out of player_state here.

public sealed partial class CareerGame
{
    /// <summary>One international, as the players who played it leave it.</summary>
    internal sealed record PlayedInternational(long Home, long Away, SimResult Result, string Kind, string? Competition);

    /// <summary>
    /// Keeps a day's internationals against the players: a cap each, the fitness a match takes,
    /// the form it moves and the injuries it leaves. Clubs are not paid for them and nobody is
    /// banned from club football by them.
    /// </summary>
    internal void SaveInternationals(IReadOnlyList<PlayedInternational> matches, Dictionary<long, List<SquadPlayer>> squads,
                                     DateOnly day, long seed)
    {
        if (matches.Count == 0) return;
        var stamina = new Dictionary<long, (int Stamina, int Position)>();
        foreach (var m in matches)
            foreach (var team in new[] { m.Home, m.Away })
                foreach (var p in squads.GetValueOrDefault(team) ?? []) stamina[p.Id] = (p.Stamina, p.Position);

        var caps = new List<object>();
        var changes = new List<object>();
        foreach (var (m, index) in matches.Select((m, i) => (m, i)))
        {
            var injuryRng = Seeded.Rng(seed, 12, day.DayNumber * 1000 + index);
            foreach (var p in m.Result.Players.Where(p => p.PlayerId > 0))
            {
                var team = p.Home ? m.Home : m.Away;
                caps.Add(new
                {
                    club = team, player = p.PlayerId, date = Iso(day), kind = m.Kind, competition = m.Competition,
                    minutes = p.Minutes, p.Goals, p.Assists, p.Rating,
                });
                var injury = p.InjuryDays > 0
                    ? InjuryNames[p.InjuryDays <= 10 ? 0 : p.InjuryDays <= 30 ? 1 : 2][injuryRng.Next(4)]
                    : null;
                changes.Add(new
                {
                    id = p.PlayerId, drain = MatchSim.Drain(p.Minutes, stamina.GetValueOrDefault(p.PlayerId, (Stamina: 70, Position: -1)).Stamina, stamina.GetValueOrDefault(p.PlayerId, (Stamina: 70, Position: -1)).Position),
                    rating = p.Rating, injury, until = injury == null ? null : Iso(day.AddDays(p.InjuryDays)),
                });
            }
        }
        if (changes.Count == 0) return;

        using var tx = _conn.BeginTransaction();
        _conn.Execute("""
            INSERT INTO career_national_cap (club_id, player_id, date, kind, competition, minutes, goals, assists, rating)
            VALUES (@club, @player, @date, @kind, @competition, @minutes, @Goals, @Assists, @Rating)
            ON CONFLICT(player_id, date) DO NOTHING
            """, caps, tx);
        _conn.Execute("INSERT INTO player_state (player_id) VALUES (@id) ON CONFLICT(player_id) DO NOTHING", changes, tx);
        _conn.Execute("""
            UPDATE player_state SET
                fitness = max(20, fitness - @drain),
                form = round(0.75 * form + 0.25 * @rating, 2),
                injury = coalesce(@injury, injury),
                injured_until = coalesce(@until, injured_until)
            WHERE player_id = @id
            """, changes, tx);
        tx.Commit();

        TellTheManagerAboutInjuries(matches, day);
        MoraleAfterInternationals(matches, squads);
    }

    /// <summary>How much a friendly moves a man's mood, against a qualifier or a tournament match.</summary>
    const double FriendlyMoraleWeight = 0.5;

    /// <summary>
    /// What a country's result does to its men's moods, which are their own and go back to their
    /// clubs with them (docs/dressing-room.md): the whole squad of the country you manage, and
    /// your club's men wherever they played. A win lifts more than a draw, the men on the pitch
    /// feel it more than the bench, and a friendly half as much as a match that counted. The rest
    /// of the world's players are nobody's dressing room the career reads, so they are left alone.
    /// </summary>
    void MoraleAfterInternationals(IReadOnlyList<PlayedInternational> matches, Dictionary<long, List<SquadPlayer>> squads)
    {
        var c = Current;
        if (c == null) return;
        var club = MyClub(c);
        var nation = c.NationClubId;
        // your club's men among everyone who played today, read once for the day
        var atClub = club is { } mine
            ? squads.Values.SelectMany(x => x).Select(p => p.Id).Distinct().Chunk(2000)
                .SelectMany(ids => _conn.Rows<long>("SELECT id FROM player WHERE club_id = @mine AND id IN @ids", new { mine, ids }))
                .ToHashSet()
            : [];
        var felt = new List<(long Player, bool Played, int Points, double Weight)>();
        foreach (var m in matches)
            foreach (var (team, home) in new[] { (m.Home, true), (m.Away, false) })
            {
                var squad = squads.GetValueOrDefault(team) ?? [];
                if (squad.Count == 0) continue;
                var ours = home ? m.Result.HomeGoals : m.Result.AwayGoals;
                var theirs = home ? m.Result.AwayGoals : m.Result.HomeGoals;
                var points = ours > theirs ? 3 : ours == theirs ? 1 : 0;
                var played = m.Result.Players.Where(p => p.Home == home && p.Minutes > 0).Select(p => p.PlayerId).ToHashSet();
                var weight = m.Kind == Friendly ? FriendlyMoraleWeight : 1.0;
                IEnumerable<SquadPlayer> who = squad;
                if (team != nation) who = squad.Where(p => atClub.Contains(p.Id));
                felt.AddRange(who.Select(p => (p.Id, played.Contains(p.Id), points, weight)));
            }
        if (felt.Count == 0) return;
        var now = _conn.Rows<(long Id, double Morale)>("SELECT player_id, morale FROM player_state WHERE player_id IN @ids",
                new { ids = felt.Select(f => f.Player).Distinct().ToList() })
            .ToDictionary(r => r.Id, r => r.Morale);
        var next = new Dictionary<long, double>();
        foreach (var f in felt)
        {
            var was = next.GetValueOrDefault(f.Player, now.GetValueOrDefault(f.Player, Morale.Settled));
            var after = Morale.AfterMatch(was, PersonOf(f.Player), f.Played, f.Points);
            next[f.Player] = was + (after - was) * f.Weight;
        }
        WriteMorale(next);
    }

    /// <summary>A player of yours hurt playing for his country is news you hear at once.</summary>
    void TellTheManagerAboutInjuries(IReadOnlyList<PlayedInternational> matches, DateOnly day)
    {
        var hurt = matches
            .SelectMany(m => m.Result.Players.Where(p => p.PlayerId > 0 && p.InjuryDays > 0)
                .Select(p => (p.PlayerId, p.InjuryDays, Team: p.Home ? m.Home : m.Away)))
            .ToList();
        if (hurt.Count == 0 || Current is not { } c) return;
        var ids = hurt.Select(h => h.PlayerId).ToList();
        var yours = _conn.Rows<(long Id, string Name)>(
            "SELECT id, name FROM player WHERE id IN @ids AND club_id = @club", new { ids, club = MyClub(c) });
        foreach (var (id, name) in yours)
        {
            var days = hurt.First(h => h.PlayerId == id).InjuryDays;
            var country = ClubName(hurt.First(h => h.PlayerId == id).Team);
            Send(day, "injury", $"{name} hurt on international duty",
                $"{name} came off injured playing for {country} and is out for about {days} days.", "player", id, Importance.Alert,
                data: new { card = "medical", players = new[] { new { player = CardPlayerOf(id, day), what = (string?)$"Hurt playing for {country}",
                    days, until = (string?)Iso(day.AddDays(days)), banned = 0 } } });
        }
    }

    // ---- telling you who has been called up ----

    /// <summary>
    /// Says who of your club a country has taken for a window, once per window. Called when the
    /// squads are picked, which is the first day of the window — before anything is played.
    /// </summary>
    /// <param name="label">The window as the subject says it: "the June 2027 internationals", "the Gold Cup".</param>
    internal void TellTheManagerAboutCallUps(string window, string label, DateOnly day)
    {
        if (Current is not { } c) return;
        // once per window: the subject names it, so a second day of the same window finds it
        if (_conn.ExecuteScalar<long>(
                "SELECT count(*) FROM message WHERE kind = 'call-up' AND (subject LIKE @like OR subject LIKE @old)",
                new { like = $"% for {label}", old = $"%({window})" }) > 0) return;
        var called = _conn.Rows<(string Player, string Country, long Id, long Team)>("""
            SELECT p.name, t.name, p.id, t.id FROM career_national_squad s
            JOIN player p ON p.id = s.player_id JOIN club t ON t.id = s.club_id
            WHERE s.window = @window AND p.club_id = @club ORDER BY t.name, p.name
            """, new { window, club = MyClub(c) });
        if (called.Count == 0) return;
        var lines = called.Select(x => $"{x.Player} — {x.Country}");
        Send(day, "call-up", $"{(called.Count == 1 ? "1 of your players" : $"{called.Count} of your players")} called up for {label}",
            $"Away with their countries for this window:\n{string.Join("\n", lines)}", null, null, Importance.Stop,
            data: PeopleCard("neutral", called.Select(x => (x.Id, (long?)x.Team, (string?)null, (int?)null)), day));
    }

    /// <summary>"2027-06" as a subject says it: the June 2027 internationals.</summary>
    static string WindowLabel(string window) =>
        DateOnly.TryParseExact(window + "-01", "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var month)
            ? $"the {month.ToString("MMMM yyyy", CultureInfo.InvariantCulture)} internationals"
            : $"the {window} internationals";

    // ---- reading them ----

    public sealed record CapView(long PlayerId, string Player, string Country, int Caps, int Goals, double? Rating);

    /// <summary>What your players have done for their countries, most capped first.</summary>
    public List<CapView> Caps(long? clubId = null)
    {
        var club = clubId ?? (Current is { } c ? MyClub(c) : null);
        if (club == null) return [];
        return _conn.Rows<(long Id, string Player, string Country, long Caps, long Goals, double? Rating)>("""
            SELECT p.id, p.name, t.name, count(*), sum(c.goals), avg(c.rating)
            FROM career_national_cap c JOIN player p ON p.id = c.player_id JOIN club t ON t.id = c.club_id
            WHERE p.club_id = @club
            GROUP BY p.id, p.name, t.name ORDER BY count(*) DESC, p.name
            """, new { club })
            .Select(r => new CapView(r.Id, r.Player, r.Country, (int)r.Caps, (int)r.Goals,
                r.Rating == null ? null : Math.Round(r.Rating.Value, 2)))
            .ToList();
    }
}
