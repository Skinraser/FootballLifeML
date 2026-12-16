using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Who stops playing this summer (docs/youth.md, part 6). It used to be a roll of the dice from 34
// and certain at 38, so every man of 38 in the world retired the same summer — 7,535 of them in the
// first year of a run, while the world file holds 1,359 men of 38 or more, 232 of them still 75 or
// better. Now it is each man's own answer (Ageing.Retires): his age, how far he has fallen from his
// best and whether he still plays, his drive, how good he still is, and an injury late on.
public sealed partial class CareerGame
{
    /// <summary>
    /// The men among these who retire this summer, and why. Their clubs lose them and they are kept
    /// in player_growth as retired, as before.
    /// </summary>
    /// <param name="playing">Each man's share of the minutes, as growth reads it.</param>
    List<(string Name, long Club, int Level, string Why, long Id, int Age, int Position)> RetireAmong(IReadOnlyList<SquadPlayer> men, Func<SquadPlayer, double> playing,
                                                                      DateOnly d)
    {
        var old = men.Where(p => p.Age >= Ageing.ThinksFrom).ToList();
        if (old.Count == 0) return [];
        var c = Require();
        // the world's men of 32 and over, tens of thousands of them, as one parameter (SqlExtensions.IdList)
        var ids = SqlExtensions.IdList(old.Select(p => p.Id));
        var peaks = _conn.Rows<(long Id, long Peak)>(
                "SELECT player_id, peak FROM player_peak WHERE player_id IN (SELECT value FROM json_each(@ids))", new { ids })
            .ToDictionary(x => x.Id, x => (int)x.Peak);
        var hurt = _conn.Rows<(long Id, string Until)>(
                "SELECT player_id, injured_until FROM player_state WHERE injured_until IS NOT NULL AND player_id IN (SELECT value FROM json_each(@ids))",
                new { ids })
            .ToDictionary(x => x.Id, x => DateOnly.TryParse(x.Until, out var u) ? Math.Max(0, (u.DayNumber - d.DayNumber) / 30.4) : 0);
        var gone = new List<(string Name, long Club, int Level, string Why, long Id, int Age, int Position)>();
        var stopped = new List<(SquadPlayer Man, int Peak)>();
        using var tx = _conn.BeginTransaction();
        foreach (var p in old)
        {
            var who = Personality.Of(c.Seed, p.Id);
            var drive = (who.DeterminationShare + who.AmbitionShare) / 2;
            var (retires, why) = Ageing.Retires(p.Age, p.Level, Math.Max(p.Level, peaks.GetValueOrDefault(p.Id, p.Level)),
                playing(p), drive, hurt.GetValueOrDefault(p.Id), p.Position == Positions.GK);
            // a man who said in the spring that this season is his last keeps his word (CareerGame.Stories)
            if (!retires && Retiring(p.Id)) (retires, why) = (true, "he said in the spring it would be his last");
            if (!retires) continue;
            // a man in local football (club 0) has no club to leave, and no club's intake replaces
            // him: his country's does (CareerGame.NationIntake)
            if (p.ClubId != 0) LeaveClub(p.Id, p.ClubId, d, tx);
            MarkRetired(p.Id, p.Level, p.ClubId == 0 ? null : p.ClubId, d, tx);
            gone.Add((p.Name, p.ClubId, p.Level, why, p.Id, p.Age, p.Position));
            stopped.Add((p, Math.Max(p.Level, peaks.GetValueOrDefault(p.Id, p.Level))));
        }
        // the notable ones with the drive for it come back as managers (CareerGame.ManagerPeople)
        PlayersIntoManagement(stopped, d, tx);
        tx.Commit();
        return gone;
    }

    void MarkRetired(long id, int level, long? club, DateOnly d, Microsoft.Data.Sqlite.SqliteTransaction tx)
    {
        _conn.Execute("""
            INSERT INTO player_growth (player_id, potential, season_start_level, retired) VALUES (@id, @level, @level, 1)
            ON CONFLICT(player_id) DO UPDATE SET retired = 1
            """, new { id, level }, tx);
        // and when, and for whom he last played, which is what next summer's intake replaces
        _conn.Execute("INSERT OR REPLACE INTO player_retired (player_id, club_id, on_date) VALUES (@id, @club, @on)",
            new { id, club, on = Iso(d) }, tx);
    }

    /// <summary>
    /// Men nobody wants (Ageing.UnsignedRetires): out of contract or let go during the career, and
    /// still without a club a window and more later at 30 or over, or two years later when younger.
    /// The world file's own free agents are left alone — when they last had a club is not known, and
    /// they are the pool the world's clubs sign from.
    /// </summary>
    /// <returns>How many stopped.</returns>
    internal int UnsignedRetirements(DateOnly d)
    {
        // from the releases, not from the players: the world has a quarter of a million men without
        // a club and only the ones released during the career are asked about. Each man's last
        // release, the day and the club that let him go, in one pass over them.
        var men = _conn.Rows<(long Id, long Level, string? Birth, string Left, long? Club)>("""
            WITH released AS (
                SELECT player_id, date, from_club_id,
                       row_number() OVER (PARTITION BY player_id ORDER BY date DESC, id DESC) AS n
                FROM transfer WHERE to_club_id IS NULL)
            SELECT p.id, p.level, p.birth_date, r.date, r.from_club_id
            FROM released r
            JOIN player p ON p.id = r.player_id
            LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE r.n = 1 AND p.club_id IS NULL AND coalesce(g.retired, 0) = 0
            """);
        var stop = men.Where(m => DateOnly.TryParse(m.Birth, out var born) && DateOnly.TryParse(m.Left, out var left)
                                  && Ageing.UnsignedRetires((int)((d.DayNumber - born.DayNumber) / 365.25),
                                                            (d.DayNumber - left.DayNumber) / 30.4))
            .ToList();
        if (stop.Count == 0) return 0;
        using var tx = _conn.BeginTransaction();
        foreach (var m in stop) MarkRetired(m.Id, (int)m.Level, m.Club, d, tx);
        tx.Commit();
        return stop.Count;
    }
}
