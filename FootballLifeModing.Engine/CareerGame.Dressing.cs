using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The dressing room (docs/dressing-room.md): what your players feel about being here, and what it
// costs you when they stop feeling much.
//
// Two halves. A personality is derived — a pure function of the career's seed and the player's id
// (Sim/Dressing.cs) — so every player in the world has one for nothing. Morale is written down,
// but only for the club you manage: it starts at the settled point, which changes nothing on the
// pitch, so the rest of the world plays exactly as it did before any of this existed. It is the
// same bargain the staff struck — a man is made real where somebody will look at him.
public sealed partial class CareerGame
{
    /// <summary>Who a player is, under the abilities. The same answer every time it is asked.</summary>
    internal Personality PersonOf(long playerId) => Personality.Of(Current?.Seed ?? 0, playerId);

    /// <summary>What his squad standing is today, read the way the squad list reads it.</summary>
    internal string StatusOf(long clubId, long playerId, DateOnly at)
    {
        var squad = Squad(clubId, at);
        var player = squad.FirstOrDefault(p => p.Id == playerId);
        if (player == null) return SquadStatus.Backup;
        var rank = squad.Count(p => p.Level > player.Level);
        return ContractOf(playerId)?.Status ?? SquadStatus.Of(rank, player.Age);
    }

    /// <summary>How many matches a club has played this season, which is what being left out is counted against.</summary>
    internal int MatchesPlayed(long clubId, long season) =>
        (int)_conn.ExecuteScalar<long>($"""
            SELECT count(*) FROM fixture f WHERE season = @season AND home_goals IS NOT NULL
              AND (home_club_id = @clubId OR away_club_id = @clubId) AND {NotFriendly("f")}
            """, new { season, clubId });

    /// <summary>
    /// Before this many matches, how much a man has played says nothing: in July nobody has played
    /// at all, and reading that as having been dropped had the whole squad unhappy by August.
    /// Playing time is only weighed once there is some to weigh.
    /// </summary>
    internal const int MatchesBeforeItCounts = 3;

    /// <summary>
    /// The minutes one player could have played this season: the club's matches, ninety minutes
    /// each. It is his own ceiling, not the club's — a man who starts every match has had all of
    /// them, which is what <see cref="Morale.Expected"/> is a share of. Counting the eleven places
    /// instead put an ever-present on 9% of them and had the entire first team furious by
    /// Christmas. Zero until a season has actually begun.
    /// </summary>
    int MinutesOnOffer(long clubId, long season) => MatchesPlayed(clubId, season) * 90;

    /// <summary>How many of the club's latest matches tell whether a man is in the side now.</summary>
    internal const int RecentMatches = 5;

    /// <summary>
    /// The share of the minutes each player is getting, as he would judge it: the better of his
    /// season and his last <see cref="RecentMatches"/> matches. The season alone never forgave a
    /// bad autumn — a key man left out until November and in every side since was still on 60% in
    /// March, still below the 80% his standing expects, and asked to leave while starting every
    /// week. A man who is playing now knows it. The season still counts the other way: a regular
    /// dropped for a fortnight is not furious at once, because he has had his games.
    /// </summary>
    internal Dictionary<long, double> PlayingShares(long clubId, long season, IReadOnlyCollection<long> players)
    {
        if (players.Count == 0) return [];
        var offered = Math.Max(1, MinutesOnOffer(clubId, season));
        var stats = SeasonStats(season, players);
        var recent = _conn.Rows<long>($"""
            SELECT id FROM fixture f WHERE season = @season AND home_goals IS NOT NULL
              AND (home_club_id = @clubId OR away_club_id = @clubId) AND {NotFriendly("f")}
            ORDER BY date DESC, id DESC LIMIT @n
            """, new { season, clubId, n = RecentMatches }).ToList();
        var lately = recent.Count == 0 ? new Dictionary<long, long>()
            : _conn.Rows<(long Id, long Minutes)>("""
                SELECT player_id, sum(minute_off - minute_on) FROM player_match
                WHERE fixture_id IN @recent AND player_id IN @players GROUP BY player_id
                """, new { recent, players }).ToDictionary(r => r.Id, r => r.Minutes);
        return players.ToDictionary(id => id, id =>
        {
            var whole = (stats.GetValueOrDefault(id)?.Minutes ?? 0) / (double)offered;
            var now = recent.Count == 0 ? 0 : lately.GetValueOrDefault(id) / (recent.Count * 90.0);
            return Math.Min(1, Math.Max(whole, now));
        });
    }

    /// <summary>Morale for a club's players, settled for anyone who has never had a row written.</summary>
    internal Dictionary<long, double> MoraleAt(long clubId) =>
        _conn.Rows<(long Id, double Morale)>(
                "SELECT s.player_id, s.morale FROM player_state s JOIN player p ON p.id = s.player_id WHERE p.club_id = @clubId",
                new { clubId })
            .ToDictionary(r => r.Id, r => r.Morale);

    void WriteMorale(IReadOnlyDictionary<long, double> moods)
    {
        if (moods.Count == 0) return;
        using var tx = _conn.BeginTransaction();
        _conn.Execute("INSERT INTO player_state (player_id) VALUES (@id) ON CONFLICT(player_id) DO NOTHING",
            moods.Keys.Select(id => new { id }), tx);
        _conn.Execute("UPDATE player_state SET morale = @morale WHERE player_id = @id",
            moods.Select(m => new { id = m.Key, morale = Morale.Clamp(m.Value) }), tx);
        tx.Commit();
    }

    /// <summary>
    /// A week in the dressing room. Every player of yours is weighed against what a man of his
    /// standing expects to play, and moves a little toward or away from settled. It is slow on
    /// purpose: a fortnight out of the side is a grumble, half a season of it is a problem.
    /// </summary>
    void SettleMorale(DateOnly d)
    {
        var c = Require();
        if (MyClub(c) is not { } club) return;
        var squad = Squad(club, d);
        if (squad.Count == 0) return;
        // nothing has been played yet, so there is nothing for anybody to feel left out of
        if (MatchesPlayed(club, YourSeason(c)) < MatchesBeforeItCounts) return;
        var shares = PlayingShares(club, YourSeason(c), squad.Select(p => p.Id).ToList());
        var now = MoraleAt(club);
        var next = new Dictionary<long, double>();
        var playingHisPart = new HashSet<long>();
        foreach (var p in squad)
        {
            var rank = squad.Count(q => q.Level > p.Level);
            var status = ContractOf(p.Id)?.Status ?? SquadStatus.Of(rank, p.Age);
            var share = shares.GetValueOrDefault(p.Id);
            if (share >= Morale.Expected(status)) playingHisPart.Add(p.Id);
            next[p.Id] = Morale.AfterWeek(now.GetValueOrDefault(p.Id, Morale.Settled), PersonOf(p.Id), share, status);
        }
        WriteMorale(next);
        TellAboutUnrest(c, d, club, next, now);
        // and what the week did to the men who had asked to leave, or been promised something
        // (CareerGame.Promises)
        AskForMoves(c, d, club, next, playingHisPart);
        JudgePromises(c, d, club);
    }

    /// <summary>
    /// What a result does to the squad that took it — more to the men who were on the pitch than
    /// to the ones watching, and a beating hurts a faint-hearted player more than a determined one.
    /// </summary>
    void MoraleAfterMatch(long club, DateOnly at, int points, IReadOnlyCollection<long> played)
    {
        var squad = Squad(club, at);
        if (squad.Count == 0) return;
        var now = MoraleAt(club);
        var next = squad.ToDictionary(p => p.Id,
            p => Morale.AfterMatch(now.GetValueOrDefault(p.Id, Morale.Settled), PersonOf(p.Id), played.Contains(p.Id), points));
        WriteMorale(next);
    }

    /// <summary>
    /// Something you said to him that came true, or did not. These are the hard knocks — a
    /// promise kept or broken, a transfer request granted or refused — and they are felt at once
    /// rather than over a week.
    /// </summary>
    internal void MoraleWord(long playerId, double move)
    {
        var was = _conn.ExecuteScalar<double?>("SELECT morale FROM player_state WHERE player_id = @playerId", new { playerId });
        WriteMorale(new Dictionary<long, double>
        {
            [playerId] = Morale.AfterWord(was ?? Morale.Settled, PersonOf(playerId), move),
        });
    }

    /// <summary>
    /// The men who have just become unhappy enough to say so. Only the crossing is reported: a
    /// player who was already furious last week is not news again, and a squad of twenty would
    /// otherwise fill the inbox every Monday.
    /// </summary>
    /// <summary>How long after saying a player is unhappy the career keeps quiet about him.</summary>
    const int UnrestQuietDays = 28;

    void TellAboutUnrest(Row c, DateOnly d, long club, IReadOnlyDictionary<long, double> next, IReadOnlyDictionary<long, double> before)
    {
        // and a man hovering on the line crosses it most weeks — up after one game, down after
        // the next — so once said, it is not said again for a month. Jaidon Anthony was
        // "unhappy" five Mondays running and stopped the career every time.
        var told = _conn.Rows<long>("""
            SELECT link_id FROM message
            WHERE kind = 'dressing-room' AND link_kind = 'player' AND subject LIKE '% is unhappy' AND date > @since
            """, new { since = Iso(d.AddDays(-UnrestQuietDays)) }).ToHashSet();
        var crossed = next
            .Where(m => m.Value < Morale.Unrest && before.GetValueOrDefault(m.Key, Morale.Settled) >= Morale.Unrest)
            .Select(m => m.Key)
            .Where(id => !told.Contains(id))
            .ToList();
        if (crossed.Count == 0) return;
        var names = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM player WHERE id IN @ids", new { ids = crossed })
            .ToDictionary(r => r.Id, r => r.Name);
        var who = string.Join(", ", crossed.Select(id => names.GetValueOrDefault(id, "A player")));
        var subject = crossed.Count == 1 ? $"{who} is unhappy" : $"{crossed.Count} of your players are unhappy";
        Send(d, "dressing-room", subject,
            crossed.Count == 1
                ? $"{who} has had enough of watching. He wants to play, and he is not quiet about it in the dressing room."
                : $"These players have had enough of watching: {who}. A squad in this mood plays below itself.",
            crossed.Count == 1 ? "player" : null, crossed.Count == 1 ? crossed[0] : null,
            Importance.Alert, data: DressingCard("unhappy", crossed, d));
    }

    // ---- what the screen reads ----

    /// <param name="Mood">His morale in the words the squad uses: settled, restless, furious.</param>
    /// <param name="Person">What the staff say about him: "ambitious", "a model professional".</param>
    /// <param name="Share">The share of the minutes he could have played, season or lately, whichever is more (PlayingShares).</param>
    /// <param name="Unhappy">Unhappy enough to say so, which is not the same as having said it.</param>
    /// <param name="Asked">He has asked for a move and is waiting on your answer.</param>
    public sealed record DressingRoomPlayer(long Id, string Name, string Position, int Age, int Level, string Status,
                                            int Morale, string Mood, string Person, double Share, double Expected,
                                            bool Unhappy, bool Asked);

    /// <param name="Mood">The room as a whole, which is the mean of it.</param>
    public sealed record DressingRoomView(int Morale, string Mood, IReadOnlyList<DressingRoomPlayer> Players);

    /// <summary>
    /// The dressing room as you would read it: every player, what he feels, what the staff make of
    /// him, and whether he is playing as much as a man of his standing expects to. Between jobs
    /// there is no dressing room to read (CareerGame.Jobs, MyClub).
    /// </summary>
    public DressingRoomView? DressingRoom()
    {
        var c = Require();
        if (MyClub(c) is not { } club) return null;
        var squad = Squad(club, c.Date);
        var shares = PlayingShares(club, YourSeason(c), squad.Select(p => p.Id).ToList());
        var moods = MoraleAt(club);
        // the men waiting on an answer, so the screen can offer one (CareerGame.Promises)
        var asked = OpenRequests().Select(r => r.PlayerId).ToHashSet();
        var players = squad
            .Select(p =>
            {
                var rank = squad.Count(q => q.Level > p.Level);
                var status = ContractOf(p.Id)?.Status ?? SquadStatus.Of(rank, p.Age);
                var morale = moods.GetValueOrDefault(p.Id, Morale.Settled);
                return new DressingRoomPlayer(p.Id, p.Name, Positions.Names[p.Position], p.Age, p.Level, status,
                    (int)Math.Round(morale), Morale.Word(morale), PersonOf(p.Id).Read(),
                    Math.Round(shares.GetValueOrDefault(p.Id), 3),
                    Morale.Expected(status), morale < Morale.Unrest, asked.Contains(p.Id));
            })
            .OrderByDescending(p => p.Asked)
            .ThenBy(p => p.Morale)
            .ThenByDescending(p => p.Level)
            .ToList();
        var mean = players.Count == 0 ? Morale.Settled : players.Average(p => (double)p.Morale);
        return new DressingRoomView((int)Math.Round(mean), Morale.Word(mean), players);
    }
}
