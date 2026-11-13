using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// The rest of a player's match, kept for your club alone (docs/match-detail.md).
//
// The engine counts shots, passes, key passes, dribbles, tackles, duels and saves for every player
// in every match in the world — it is what a rating is made of — and threw all of it away the
// moment the rating was worked out.
//
// Keeping it for everybody is not on. player_match is already 49 MB of a 232 MB save half a season
// in, and it is one row per player per match across twelve thousand clubs; nine more columns on
// every one of them would be the largest thing in the file by the second season, to show numbers
// nobody will ever open. So the world keeps the headline numbers it always kept — goals, assists,
// cards, minutes, a rating — and the detail is written only where somebody will actually look at
// it: your own squad.
public sealed partial class CareerGame
{
    /// <summary>One player's season in the detail only your own club keeps.</summary>
    /// <param name="PassAccuracy">The share of his passes that found a team-mate, 0–100.</param>
    public sealed record DetailLine(int Matches, int Shots, int Passes, int PassesDone, int KeyPasses,
                                    int Dribbles, int DribblesDone, int Tackles, int DuelsLost, int Saves)
    {
        public double PassAccuracy => Passes == 0 ? 0 : PassesDone * 100.0 / Passes;
        public double DribbleSuccess => Dribbles == 0 ? 0 : DribblesDone * 100.0 / Dribbles;
        /// <summary>Tackles won against times he was beaten: whether he comes out on top.</summary>
        public double DuelsWon => Tackles + DuelsLost == 0 ? 0 : Tackles * 100.0 / (Tackles + DuelsLost);
    }

    /// <summary>
    /// Writes the detail for the players of the club you manage, and for nobody else. Called once
    /// a match day with everything that was played, inside the same transaction as the rest of it.
    /// </summary>
    internal void KeepMatchDetail(IEnumerable<(long FixtureId, long Home, long Away, SimResult Result)> matches,
                                  SqliteTransaction tx)
    {
        if (Current is not { } c || MyClub(c) is not { } mine) return;
        var rows = matches
            .Where(m => m.Home == mine || m.Away == mine)
            .SelectMany(m =>
            {
                var atHome = m.Home == mine;
                return m.Result.Players
                    .Where(p => p.Home == atHome && p.Detail != null)
                    .Select(p => new
                    {
                        fixtureId = m.FixtureId, playerId = p.PlayerId, p.Detail!.Shots, p.Detail.Passes,
                        passesDone = p.Detail.PassesDone, keyPasses = p.Detail.KeyPasses, p.Detail.Dribbles,
                        dribblesDone = p.Detail.DribblesDone, p.Detail.Tackles, duelsLost = p.Detail.DuelsLost,
                        p.Detail.Saves,
                    });
            })
            .ToList();
        if (rows.Count == 0) return;
        _conn.Execute("""
            INSERT INTO player_match_detail (fixture_id, player_id, shots, passes, passes_done, key_passes,
                                             dribbles, dribbles_done, tackles, duels_lost, saves)
            VALUES (@fixtureId, @playerId, @Shots, @Passes, @passesDone, @keyPasses, @Dribbles, @dribblesDone,
                    @Tackles, @duelsLost, @Saves)
            ON CONFLICT(fixture_id, player_id) DO UPDATE SET shots = excluded.shots, passes = excluded.passes,
                passes_done = excluded.passes_done, key_passes = excluded.key_passes, dribbles = excluded.dribbles,
                dribbles_done = excluded.dribbles_done, tackles = excluded.tackles, duels_lost = excluded.duels_lost,
                saves = excluded.saves
            """, rows, tx);
    }

    /// <summary>
    /// A season's detail for the players asked for. Empty for anybody outside your own club,
    /// which is the whole point: it is not kept for them.
    /// </summary>
    internal Dictionary<long, DetailLine> DetailStats(int season, IReadOnlyCollection<long>? players = null)
    {
        var where = players == null ? "" : " AND d.player_id IN @players";
        return _conn.Rows<(long Player, long Matches, long Shots, long Passes, long PassesDone, long KeyPasses,
                           long Dribbles, long DribblesDone, long Tackles, long DuelsLost, long Saves)>($"""
                SELECT d.player_id, count(*), sum(d.shots), sum(d.passes), sum(d.passes_done), sum(d.key_passes),
                       sum(d.dribbles), sum(d.dribbles_done), sum(d.tackles), sum(d.duels_lost), sum(d.saves)
                FROM player_match_detail d JOIN fixture f ON f.id = d.fixture_id
                WHERE f.season = @season{where}
                GROUP BY d.player_id
                """, new { season, players })
            .ToDictionary(r => r.Player, r => new DetailLine((int)r.Matches, (int)r.Shots, (int)r.Passes,
                (int)r.PassesDone, (int)r.KeyPasses, (int)r.Dribbles, (int)r.DribblesDone, (int)r.Tackles,
                (int)r.DuelsLost, (int)r.Saves));
    }

    /// <summary>A player who has left is no longer anybody's to keep numbers on.</summary>
    internal void DropMatchDetail(long playerId, SqliteTransaction? tx = null) =>
        _conn.Execute("DELETE FROM player_match_detail WHERE player_id = @playerId", new { playerId }, tx);

    /// <param name="Minutes">His minutes this season, so a number can be read against the football behind it.</param>
    /// <param name="PassAccuracy">The share of his passes that found a team-mate.</param>
    /// <param name="DuelsWon">Tackles won against times he was beaten.</param>
    public sealed record SquadDetailRow(long PlayerId, string Name, string Position, int Matches, int Minutes,
                                        int Shots, double ShotsPer90, int Passes, double PassesPer90,
                                        double PassAccuracy, int KeyPasses, int Dribbles, double DribbleSuccess,
                                        int Tackles, double DuelsWon, int Saves);

    /// <summary>
    /// What your squad has actually been doing, which is only knowable for your own club because
    /// it is only kept for your own club (docs/match-detail.md).
    /// <para>
    /// Everything is given per 90 minutes as well as in total, because a total is mostly a
    /// statement about who has been picked: a substitute with four shots in 200 minutes is doing
    /// something a starter with nine in 900 is not.
    /// </para>
    /// </summary>
    public IReadOnlyList<SquadDetailRow> SquadDetail()
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return [];
        var squad = SquadList(club);
        var detail = DetailStats(c.SeasonYear, squad.Select(p => p.Id).ToList());
        return squad
            .Select(p => (Player: p, Line: detail.GetValueOrDefault(p.Id)))
            .Where(x => x.Line != null)
            .Select(x =>
            {
                var d = x.Line!;
                var minutes = Math.Max(1, x.Player.Minutes);
                double Per90(int n) => n * 90.0 / minutes;
                return new SquadDetailRow(x.Player.Id, x.Player.Name, x.Player.Position, d.Matches,
                    x.Player.Minutes, d.Shots, Per90(d.Shots), d.Passes, Per90(d.Passes),
                    d.PassAccuracy, d.KeyPasses, d.Dribbles, d.DribbleSuccess, d.Tackles, d.DuelsWon, d.Saves);
            })
            .OrderByDescending(r => r.Minutes)
            .ToList();
    }

    // ---- which of the world's rows are worth keeping ----

    long[]? _recorded;

    /// <summary>
    /// The clubs whose every appearance is written down: your own, and everybody in the
    /// competition you manage in.
    /// <para>
    /// Those are the clubs whose numbers you actually read — the league table's top scorers, a
    /// squad screen, the side your next opponent put out. Sixteen clubs of twelve thousand, so
    /// keeping all of them costs almost nothing: measured on a real save, cutting at your club
    /// instead of your league saved 0.1 MB and broke the leaders table of your own division.
    /// </para>
    /// </summary>
    internal bool FullyRecorded(long clubId) => (_recorded ??= RecordedClubs()).Contains(clubId);

    long[] RecordedClubs()
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } mine) return [];
        return _conn.Rows<long>("""
            SELECT id FROM club WHERE id = @mine
               OR (competition_id IS NOT NULL AND competition_id = (SELECT competition_id FROM club WHERE id = @mine))
            """, new { mine }).ToArray();
    }

    /// <summary>The clubs you record in full are no longer what they were (a new job, a new league).</summary>
    internal void ForgetRecorded() => _recorded = null;

    /// <summary>
    /// Whether this player's part in this match is written down at all.
    ///
    /// <para>
    /// For your own league, always: that is the football you read numbers about. Everywhere else
    /// only if something actually happened — a goal, an assist, a booking, a sending off, an
    /// injury. Seventy per cent of all rows record none of those, and the world writes 222,000 of
    /// them a month (docs/match-detail.md).
    /// </para>
    /// </summary>
    internal bool Worth(long clubId, SimPlayer p) =>
        p.Goals > 0 || p.Assists > 0 || p.Yellow > 0 || p.Red > 0 || p.InjuryDays > 0 || FullyRecorded(clubId);
}
