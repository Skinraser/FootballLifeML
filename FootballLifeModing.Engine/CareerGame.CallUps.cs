using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What a national manager reads a player by when picking a squad (docs/mockups/national-call-ups.html):
// not only how good he is, but whether he is playing — his form, his share of his club's minutes,
// his caps — and what taking him changes: where he would play in your XI and whose place it is,
// and whether his club has a match during the window.
public sealed partial class CareerGame
{
    /// <summary>The squad named for the window before this one, and which window that was.</summary>
    (string? Window, List<long> Squad) LastSquadBefore(long team, string? window)
    {
        var last = _conn.ExecuteScalar<string?>("""
            SELECT max(window) FROM career_national_squad WHERE club_id = @team AND (@window IS NULL OR window < @window)
            """, new { team, window });
        return last == null
            ? (null, [])
            : (last, _conn.Rows<long>("SELECT player_id FROM career_national_squad WHERE club_id = @team AND window = @last",
                new { team, last }).ToList());
    }

    List<NationalPlayerView> CallUpRows(long team, IReadOnlyList<SquadPlayer> pool, Lineup xi, MatchWindow? window)
    {
        if (pool.Count == 0) return [];
        var ids = pool.Select(p => p.Id).ToList();
        var clubIds = pool.Select(p => p.ClubId).Where(id => id > 0).Distinct().ToList();
        var clubs = ClubNamesOf(clubIds);

        var caps = _conn.Rows<(long Player, long Caps, long Goals)>("""
            SELECT player_id, count(*), sum(goals) FROM career_national_cap WHERE club_id = @team AND player_id IN @ids GROUP BY player_id
            """, new { team, ids }).ToDictionary(x => x.Player);
        var lastIn = _conn.Rows<(long Player, string Window)>("""
            SELECT player_id, max(window) FROM career_national_squad
            WHERE club_id = @team AND player_id IN @ids AND (@current IS NULL OR window <> @current) GROUP BY player_id
            """, new { team, ids, current = window?.Id }).ToDictionary(x => x.Player, x => x.Window);
        var state = _conn.Rows<StateRow>($"SELECT {StateColumns} FROM player_state s WHERE s.player_id IN @ids", new { ids })
            .ToDictionary(x => x.PlayerId);
        // his latest season at the club he is at now, against the matches that club has played in it
        var seasons = _conn.Rows<(long Player, long Season, long Club, long Apps, long Minutes, long Goals)>("""
                SELECT ps.player_id, ps.season, ps.club_id, ps.apps, ps.minutes, ps.goals FROM player_season ps
                JOIN player p ON p.id = ps.player_id AND p.club_id = ps.club_id
                WHERE ps.player_id IN @ids
                """, new { ids })
            .GroupBy(x => x.Player).ToDictionary(g => g.Key, g => g.MaxBy(x => x.Season));
        var played = clubIds.Count == 0
            ? []
            : _conn.Rows<(long Club, long Season, long Games)>($"""
                SELECT club, season, count(*) FROM (
                    SELECT home_club_id AS club, season FROM fixture f WHERE home_goals IS NOT NULL AND home_club_id IN @clubIds AND {NotFriendly("f")}
                    UNION ALL
                    SELECT away_club_id, season FROM fixture f WHERE home_goals IS NOT NULL AND away_club_id IN @clubIds AND {NotFriendly("f")})
                GROUP BY club, season
                """, new { clubIds }).ToDictionary(x => (x.Club, x.Season), x => x.Games);
        var leagues = clubIds.Count == 0
            ? []
            : _conn.Rows<(long Club, string? League)>("""
                SELECT cl.id, co.name FROM club cl LEFT JOIN competition co ON co.id = cl.competition_id WHERE cl.id IN @clubIds
                """, new { clubIds }).ToDictionary(x => x.Club, x => x.League);
        var busy = window == null || clubIds.Count == 0
            ? []
            : _conn.Rows<long>("""
                SELECT home_club_id FROM fixture WHERE date BETWEEN @from AND @to AND home_club_id IN @clubIds
                UNION SELECT away_club_id FROM fixture WHERE date BETWEEN @from AND @to AND away_club_id IN @clubIds
                """, new { from = window.From, to = window.To, clubIds }).ToHashSet();

        var inXi = xi.Filled.Select(x => x.Player.Id).ToHashSet();
        var slots = xi.Formation.Slots;
        return pool.Select(p =>
        {
            var k = caps.GetValueOrDefault(p.Id);
            var st = state.GetValueOrDefault(p.Id);
            var season = seasons.GetValueOrDefault(p.Id);
            int? share = null;
            if (season.Player != 0 && played.TryGetValue((season.Club, season.Season), out var games) && games > 0)
                share = (int)Math.Clamp(Math.Round(season.Minutes * 100.0 / (games * 90)), 0, 100);
            // the place in your XI he is best at, and who holds it
            var best = Enumerable.Range(0, slots.Count).MaxBy(i => p.LevelAt(slots[i].Position));
            var holder = xi.Players[best];
            return new NationalPlayerView(p.Id, p.Name, Positions.Names[p.Position], Positions.Line(p.Position),
                clubs.GetValueOrDefault(p.ClubId, FreeAgent), p.Level, p.Age, p.Available, p.Out,
                p.ClubId, leagues.GetValueOrDefault(p.ClubId), (int)k.Caps, (int)k.Goals,
                Math.Round(st?.Form ?? 6.5, 1), (int)Math.Round(st?.Fitness ?? 100), share,
                (int)season.Apps, (int)season.Goals, lastIn.GetValueOrDefault(p.Id), inXi.Contains(p.Id),
                slots[best].Name, p.LevelAt(slots[best].Position),
                holder == null || holder.Id == p.Id ? null : holder.Name, holder == null || holder.Id == p.Id ? null : holder.LevelAt(slots[best].Position),
                busy.Contains(p.ClubId));
        }).ToList();
    }
}
