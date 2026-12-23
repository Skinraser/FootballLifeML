using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// The supporters and the men in front of them (docs/fans.md).
//
// A crowd does not only have a view of the manager. It has players it would not swap for anybody —
// the one who has been here for years, the one who came up through the club's own youth side, the
// one they come to watch — and players it has run out of patience with. Neither is drawn: a
// favourite is read off what he has given the club, and a man is turned on for what his last six
// matches were next to the others in his line. Selling a favourite costs the manager goodwill; a
// player who is turned on hears it at home, in his morale, and nobody else pays for it.
public sealed partial class CareerGame
{
    /// <param name="Love">How much they think of him, 0–100 (Fans.Love).</param>
    /// <param name="Why">What makes him theirs, in words.</param>
    public sealed record FavouriteView(long PlayerId, string Name, int Love, string Why);

    /// <param name="Since">The day they turned on him.</param>
    /// <param name="Form">His average over his last six for the club, against the others in his line.</param>
    public sealed record JeeredView(long PlayerId, string Name, string Since, double Form, double Line);

    /// <summary>How much the crowd thinks of one of your players, and what goes into it.</summary>
    internal sealed record Loved(long PlayerId, string Name, double Love, string Why, int Age, int Rank);

    // ---- the ones they care about ----

    /// <summary>
    /// What the supporters think of each man in the squad. Seasons are counted from what the
    /// career has seen him play — the source data has no date a player joined, so a man's years
    /// before the career began are not his to count — and the academy is a player the club made
    /// itself, who has never been bought by it and was a teenager when he first played for it.
    /// </summary>
    internal Dictionary<long, Loved> LoveAt(long club, DateOnly d)
    {
        var squad = Squad(club, d);
        if (squad.Count == 0) return [];
        var ranks = squad.OrderByDescending(p => p.Level).ThenBy(p => p.Id).Select((p, i) => (p.Id, Rank: i + 1))
            .ToDictionary(x => x.Id, x => x.Rank);
        var seasons = _conn.Rows<(long Player, long Seasons)>("""
            SELECT player_id, count(DISTINCT season) FROM player_season WHERE club_id = @club AND apps > 0 GROUP BY player_id
            """, new { club }).ToDictionary(x => x.Player, x => (int)x.Seasons);
        var season = Current is { } c ? YourSeason(c) : d.Year;
        var involved = _conn.Rows<(long Player, long Count)>("""
            SELECT player_id, sum(goals + assists) FROM player_season WHERE club_id = @club AND season >= @from GROUP BY player_id
            """, new { club, from = season - 1 }).ToDictionary(x => x.Player, x => (int)x.Count);
        var made = _conn.Rows<long>("""
            SELECT p.id FROM player p WHERE p.club_id = @club AND p.generated = 1
              AND NOT EXISTS (SELECT 1 FROM transfer t WHERE t.player_id = p.id AND t.to_club_id = @club AND t.from_club_id IS NOT NULL)
            """, new { club }).ToHashSet();

        var loved = new Dictionary<long, Loved>();
        foreach (var p in squad)
        {
            var years = seasons.GetValueOrDefault(p.Id);
            // one of their own: made here, never bought, and a teenager when he started
            var academy = made.Contains(p.Id) && p.Age - Math.Max(0, years - 1) <= 19;
            var rank = ranks[p.Id];
            var goals = involved.GetValueOrDefault(p.Id);
            var why = new List<string>();
            if (academy) why.Add("one of their own");
            if (years >= 3) why.Add($"{years} seasons at the club");
            if (rank == 1) why.Add("the best player they have");
            else if (rank <= 3) why.Add("one of the best they have");
            if (goals >= 10) why.Add($"{goals} goals and assists in two seasons");
            loved[p.Id] = new Loved(p.Id, p.Name, Fans.Love(years, academy, rank, goals),
                why.Count == 0 ? "" : char.ToUpperInvariant(why[0][0]) + string.Join(", ", why)[1..], p.Age, rank);
        }
        return loved;
    }

    /// <summary>The few they would not swap for anybody: the best-loved, above the line, at most three.</summary>
    internal List<Loved> FavouriteRows(long club, DateOnly d) => LoveAt(club, d).Values
        .Where(l => l.Love >= Fans.Favourite).OrderByDescending(l => l.Love).ThenBy(l => l.Rank)
        .Take(Fans.MostFavourites).ToList();

    List<FavouriteView> FavouritesOf(long club, DateOnly d) =>
        FavouriteRows(club, d).Select(l => new FavouriteView(l.PlayerId, l.Name, (int)Math.Round(l.Love), l.Why)).ToList();

    /// <summary>A favourite on his way out, read before he goes: once he has gone he is not in the squad to be weighed.</summary>
    internal sealed record Departing(long PlayerId, string Name, long Club, double Love, bool AskedToGo, int Age, long Value);

    /// <summary>Whether a man leaving your club is one of the crowd's favourites; null when he is not, or it is not your club.</summary>
    internal Departing? FavouriteLeaving(long playerId, long club, DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) != club) return null;
        var fav = FavouriteRows(club, d).FirstOrDefault(l => l.PlayerId == playerId);
        if (fav == null) return null;
        var level = _conn.ExecuteScalar<long>("SELECT level FROM player WHERE id = @playerId", new { playerId });
        return new Departing(playerId, fav.Name, club, fav.Love, AskedToGo(playerId), fav.Age, Economy.Value((int)level, fav.Age));
    }

    /// <summary>Whether he has asked to leave in the last year, answered or not: the supporters know.</summary>
    bool AskedToGo(long playerId) => _conn.ExecuteScalar<long>(
        "SELECT count(*) FROM career_request WHERE player_id = @playerId", new { playerId }) > 0;

    /// <summary>
    /// What a favourite going does to them, on the day (Fans.AfterDeparture). A sale is somebody's
    /// decision and they know whose; a contract running out is nobody's, and costs half.
    /// </summary>
    /// <param name="to">Where he went, when he was sold: to the derby rival it costs more (Fans.RivalSale).</param>
    internal void FansAfterDeparture(Departing gone, long fee, bool free, DateOnly d, long? to = null)
    {
        var was = Confidence(gone.Club);
        var rival = !free && to is { } buyer && RivalOf(gone.Club) == buyer ? ClubName(buyer) : null;
        var after = Fans.AfterDeparture(was, gone.Love, gone.AskedToGo, gone.Age, fee, gone.Value, free, toRival: rival != null);
        if (after >= was) return;
        // a clause is not a sale you agreed to, but it is one you signed
        var sold = !free && _conn.ExecuteScalar<long>("SELECT count(*) FROM career_clause_paid WHERE player_id = @id AND club_id = @club AND status = 'gone' AND due >= @since",
            new { id = gone.PlayerId, club = gone.Club, since = Iso(d.AddDays(-60)) }) > 0 ? "his contract let him go" : "you sold him";
        SetConfidence(gone.Club, after, d, "departure",
            free ? $"{gone.Name} left on a free" : rival != null ? $"Sold {gone.Name} to {rival}" : $"Sold {gone.Name}");
        Send(d, "news",
            free ? $"The supporters are sorry to see {gone.Name} go"
                 : rival != null ? $"The supporters are furious: {gone.Name} to {rival}" : $"The supporters are angry about {gone.Name}",
            (free ? $"{gone.Name} has gone at the end of his contract, and the ground will miss him. "
                  : rival != null ? $"{gone.Name} was one of theirs, and {sold} to {rival}. "
                  : $"{gone.Name} was one of theirs, and {sold}. ")
            + (rival != null ? "Of all the clubs in the world, that is the one they will hold against you." :
               gone.AskedToGo ? "They know he wanted to go, which takes the edge off it." :
               was - after >= 8 ? "It will be a while before they forgive it." : "They will get over it, but not this week."),
            linkKind: "player", linkId: gone.PlayerId);
    }

    /// <summary>What the crowd would make of selling him, for the bid in front of you; null if he is nobody's favourite.</summary>
    /// <param name="buyer">Who wants him: the derby rival is read differently.</param>
    internal string? FansOnSelling(long playerId, long club, DateOnly d, long? buyer = null) =>
        FavouriteRows(club, d).FirstOrDefault(l => l.PlayerId == playerId) is { } fav
            ? Fans.DepartureRead(fav.Love, AskedToGo(playerId),
                buyer is { } b && RivalOf(club) == b ? ClubName(b) : null) : null;

    /// <summary>What the supporters can see of a man about to join your club, read before he does.</summary>
    internal sealed record Arriving(long PlayerId, string Name, long? From, Fans.Signing Seen);

    /// <summary>
    /// A man coming to your club, as the supporters see him: read before the move, while the squad
    /// he joins is still the squad without him. Null when it is not your club.
    /// </summary>
    internal Arriving? SigningSeen(long playerId, long? from, long to, long fee, long wage, DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) != to || from == to) return null;
        var me = _conn.Rows<(string Name, long Level, string Birth)>(
            "SELECT name, level, birth_date FROM player WHERE id = @playerId", new { playerId }).FirstOrDefault();
        if (me.Name == null) return null;
        var age = Domain.Model.PlayerItem.AgeAt(me.Birth, d);
        var squad = Squad(to, d).Where(p => p.Id != playerId).ToList();
        if (squad.Count == 0) return null;
        var levels = squad.Select(p => p.Level).OrderByDescending(l => l).ToList();
        var usualValue = squad.Average(p => (double)Economy.Value(p.Level, p.Age));
        var value = Economy.Value((int)me.Level, age);

        // the most the club has paid since the career began; a record also has to be a lot by the
        // club's own standards, or the first €50,000 signing of a career would be one
        var record = _conn.ExecuteScalar<long?>("SELECT max(fee) FROM transfer WHERE to_club_id = @to", new { to }) ?? 0;
        var clubRecord = fee > record && fee >= usualValue * 2;
        var seasonsHere = _conn.ExecuteScalar<long>(
            "SELECT count(DISTINCT season) FROM player_season WHERE player_id = @playerId AND club_id = @to AND apps > 0", new { playerId, to });
        var returning = seasonsHere >= 3;
        var homecoming = !returning && Homecoming(playerId, to) == Wishes.HisClub;
        var fromRival = from is { } seller && RivalOf(to) == seller;
        var wages = _conn.Rows<long>("SELECT wage FROM contract WHERE club_id = @to AND player_id <> @playerId", new { to, playerId }).ToList();
        var usualWage = wages.Count == 0 ? 0 : wages.Average();
        var median = levels[levels.Count / 2];

        var seen = new Fans.Signing(
            BestInSquad: me.Level > levels[0],
            ClubRecord: clubRecord,
            Returning: returning,
            Homecoming: homecoming,
            FromRival: fromRival,
            Good: levels.Count < 3 || me.Level >= levels[2],
            OldOnBigWage: age >= 32 && usualWage > 0 && wage >= usualWage * 1.5,
            Overpaid: fee > 0 && value > 0 && fee > value * 1.8,
            BelowSquad: me.Level < median - 3);
        return new Arriving(playerId, me.Name, from, seen);
    }

    /// <summary>
    /// What a signing does to the supporters, on the day he joins (Fans.OnSigning). Most do nothing;
    /// the ones they notice are told in words, and logged with what moved them.
    /// </summary>
    internal void FansOnSigning(Arriving a, DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return;
        var was = Confidence(club);
        var rival = a.Seen.FromRival && a.From is { } f ? ClubName(f) : null;
        var (after, read) = Fans.OnSigning(was, a.Seen, rival);
        if (read == null) return;
        if (Math.Abs(after - was) >= 0.05) SetConfidence(club, after, d, "signing", $"Signed {a.Name}");
        Send(d, "news", after > was ? $"The supporters like the look of {a.Name}"
                        : after < was ? $"The supporters are not sure about {a.Name}" : $"The supporters are split on {a.Name}",
            read, linkKind: "player", linkId: a.PlayerId,
            // the signing as a card: the man, what was paid, and the crowd's read in words (docs/fans.md)
            data: new
            {
                card = "signing", player = CardPlayerOf(a.PlayerId, d), from = a.From is { } seller ? CardClubOf(seller) : null,
                fee = SigningFee(a.PlayerId, club, d), mood = after > was ? "Pleased" : after < was ? "Doubtful" : "Split", read,
            });
    }

    long SigningFee(long player, long club, DateOnly d) =>
        _conn.ExecuteScalar<long?>("SELECT fee FROM transfer WHERE player_id = @player AND to_club_id = @club AND date = @day ORDER BY id DESC LIMIT 1",
            new { player, club, day = Iso(d) }) ?? 0;

    // ---- the ones they turn on ----

    /// <summary>The men your crowd is on, with their last six against their line's.</summary>
    List<JeeredView> JeeredAt(long club)
    {
        var c = Current;
        if (c == null) return [];
        var form = FormAgainstLine(club, YourSeason(c));
        return _conn.Rows<(long Player, string Name, string Since)>("""
                SELECT j.player_id, p.name, j.since FROM career_fan_player j JOIN player p ON p.id = j.player_id
                WHERE j.club_id = @club AND p.club_id = @club ORDER BY j.since
                """, new { club })
            .Select(j => form.TryGetValue(j.Player, out var f)
                ? new JeeredView(j.Player, j.Name, j.Since, Math.Round(f.His, 2), Math.Round(f.Line, 2))
                : new JeeredView(j.Player, j.Name, j.Since, 0, 0))
            .ToList();
    }

    /// <summary>
    /// Every man's last six rated matches for the club this season against the average of his line
    /// — keepers against keepers, forwards against forwards — so a defender is not measured against
    /// the man scoring the goals.
    /// </summary>
    Dictionary<long, (double His, double Line, int Seen)> FormAgainstLine(long club, int season)
    {
        var rows = _conn.Rows<(long Player, long Position, double Rating, string Date)>($"""
            SELECT m.player_id, m.position, m.rating, f.date FROM player_match m JOIN fixture f ON f.id = m.fixture_id
            WHERE m.club_id = @club AND f.season = @season AND m.rating IS NOT NULL AND {NotFriendly("f")}
            """, new { club, season });
        var lines = rows.GroupBy(r => Positions.Line((int)r.Position)).ToDictionary(g => g.Key, g => g.Average(r => r.Rating));
        return rows.GroupBy(r => r.Player).ToDictionary(g => g.Key, g =>
        {
            var last = g.OrderByDescending(r => r.Date).Take(Fans.FormWindow).ToList();
            var line = last.GroupBy(r => Positions.Line((int)r.Position)).OrderByDescending(x => x.Count()).First().Key;
            return (last.Average(r => r.Rating), lines[line], last.Count);
        });
    }

    /// <summary>
    /// Whether any man signed in the last year cost the club well over what its squad is worth a
    /// head: the supporters know what was paid, and expect it back.
    /// </summary>
    HashSet<long> BigSignings(long club, DateOnly d)
    {
        var squad = Squad(club, d);
        if (squad.Count == 0) return [];
        var usual = squad.Average(p => (double)Economy.Value(p.Level, p.Age));
        return _conn.Rows<long>("""
            SELECT t.player_id FROM transfer t JOIN player p ON p.id = t.player_id
            WHERE t.to_club_id = @club AND p.club_id = @club AND t.date >= @from AND t.fee >= @big
            """, new { club, from = Iso(d.AddDays(-365)), big = (long)(usual * 2) }).ToHashSet();
    }

    /// <summary>
    /// After one of your matches: who the crowd has turned on or come round to, and — at your own
    /// ground — how it sent the side home. Away from home your travelling supporters are a corner
    /// of somebody else's ground, and nobody on the pitch can hear them.
    /// </summary>
    internal void FansOnThePlayers(Row c, long fixtureId, bool atHome, IReadOnlyCollection<long> played)
    {
        if (MyClub(c) is not { } club || played.Count == 0) return;
        var d = c.Date;
        _conn.Execute("DELETE FROM career_fan_player WHERE club_id = @club AND player_id NOT IN (SELECT id FROM player WHERE club_id = @club)",
            new { club });
        var already = _conn.Rows<long>("SELECT player_id FROM career_fan_player WHERE club_id = @club", new { club }).ToHashSet();
        var form = FormAgainstLine(club, YourSeason(c));
        var favourites = FavouriteRows(club, d).Select(l => l.PlayerId).ToHashSet();
        var big = BigSignings(club, d);
        var names = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM player WHERE id IN @played", new { played })
            .ToDictionary(x => x.Id, x => x.Name);
        var on = new HashSet<long>(already);
        // the worst first, so when the crowd can only be on so many it is on the ones who deserve it most
        foreach (var p in played.Where(form.ContainsKey).OrderBy(p => form[p].His - form[p].Line))
        {
            var f = form[p];
            var was = already.Contains(p);
            var now = Fans.OnHim(f.His - f.Line, f.Seen, favourites.Contains(p), big.Contains(p), was);
            if (now == was || (now && on.Count >= Fans.MostOnHim)) continue;
            var name = names.GetValueOrDefault(p, "He");
            var six = f.His.ToString("0.0", CultureInfo.InvariantCulture);
            var line = f.Line.ToString("0.0", CultureInfo.InvariantCulture);
            if (now)
            {
                on.Add(p);
                _conn.Execute("INSERT OR REPLACE INTO career_fan_player (player_id, club_id, since) VALUES (@p, @club, @day)",
                    new { p, club, day = Iso(d) });
                Send(d, "dressing-room", $"The crowd is on {name}",
                    $"{six} a match over his last {f.Seen}, where the rest of his line are averaging {line}. "
                    + (big.Contains(p) ? "They know what was paid for him, and " : "")
                    + "they have started letting him know. He will hear it every time he plays at home.",
                    linkKind: "player", linkId: p);
            }
            else
            {
                on.Remove(p);
                _conn.Execute("DELETE FROM career_fan_player WHERE player_id = @p", new { p });
                Send(d, "dressing-room", $"The crowd has come round to {name}",
                    $"{six} a match over his last {f.Seen}, near enough the {line} of the rest of his line. They have stopped getting on at him.",
                    linkKind: "player", linkId: p);
            }
        }
        if (!atHome) return;
        // the reception: a little for everybody who played, and the jeers on top for the men they are on
        var reception = Fans.Reception(Confidence(club));
        var morale = MoraleAt(club);
        WriteMorale(played.Where(morale.ContainsKey).ToDictionary(p => p,
            p => Morale.AfterWord(morale[p], PersonOf(p), reception + (on.Contains(p) ? Fans.Jeered : 0))));
    }
}
