using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// Any club's past (docs/club-and-money-plan.md, item 6): its honours, its seasons and its records,
// and its transfers window by window. Nothing is worked out for it: it reads what the career already
// keeps — the final tables (career_league_final), the cup and continental winners (career_cup_won,
// career_cont_won), the real past written in at the start (CareerGame.RealPast), the managers'
// spells and every move in `transfer` — keyed by club rather than by your spells, the way Trophies is.
public sealed partial class CareerGame
{
    /// <summary>A club's honours, its seasons and its records, for the club page's popup.</summary>
    public ClubPastView ClubPast(long clubId)
    {
        var c = Require();
        var first = (int)(_conn.ExecuteScalar<long?>("SELECT min(season) FROM career_season") ?? c.Season);
        var cupNames = AllCups().GroupBy(w => w.Cup.Id).ToDictionary(g => g.Key, g => g.First().Cup.Name);
        var contNames = Bodies().SelectMany(b => b.Competitions).GroupBy(d => d.Id).ToDictionary(g => g.Key, g => g.First().Name);

        var won = new List<(string Competition, string Kind, string Season, int SortSeason, bool Before)>();
        foreach (var (season, competition, name) in _conn.Rows<(long Season, long Competition, string Name)>("""
                     SELECT f.season, f.competition_id, co.name FROM career_league_final f JOIN competition co ON co.id = f.competition_id
                     WHERE f.club_id = @clubId AND f.position = 1
                     """, new { clubId }))
            won.Add((name, "league", LeagueSeasonLabel(competition, (int)season), (int)season, season < first));
        foreach (var (season, cup) in _conn.Rows<(long Season, string Cup)>(
                     "SELECT season, cup FROM career_cup_won WHERE club_id = @clubId", new { clubId }))
            won.Add((cupNames.GetValueOrDefault(cup, cup), "cup", SeasonLabel((int)season), (int)season, season < first));
        foreach (var (edition, competition) in _conn.Rows<(long Edition, string Competition)>(
                     "SELECT edition, competition FROM career_cont_won WHERE club_id = @clubId", new { clubId }))
            won.Add((contNames.GetValueOrDefault(competition, competition), "continental", $"{edition}", (int)edition, edition < first));

        var honours = won.GroupBy(w => (w.Competition, w.Kind))
            .Select(g => new HonourLineView(g.Key.Competition, g.Key.Kind, g.Count(),
                g.OrderByDescending(x => x.SortSeason).Select(x => new HonourSeasonView(x.Season, x.Before)).ToList()))
            .OrderBy(h => h.Kind switch { "league" => 0, "cup" => 1, _ => 2 }).ThenByDescending(h => h.Count).ToList();

        // a line a season: where it finished, up or down, and who managed it at the end
        var moves = _conn.Rows<(long Season, long Up)>("SELECT season, up FROM career_division_move WHERE club_id = @clubId", new { clubId })
            .ToDictionary(m => m.Season, m => m.Up != 0);
        var seasons = new List<ClubSeasonLineView>();
        foreach (var (season, competition, league, position) in _conn.Rows<(long Season, long Competition, string League, long Position)>("""
                     SELECT f.season, f.competition_id, co.name, f.position FROM career_league_final f JOIN competition co ON co.id = f.competition_id
                     WHERE f.club_id = @clubId ORDER BY f.season DESC
                     """, new { clubId }))
        {
            var of = (int)_conn.ExecuteScalar<long>("SELECT count(*) FROM career_league_final WHERE season = @season AND competition_id = @competition",
                new { season, competition });
            var label = LeagueSeasonLabel(competition, (int)season);
            var trophies = won.Where(w => w.Kind != "league" && w.SortSeason == season).Select(w => w.Competition).ToList();
            // the man in charge when the season closed: the spell running on the 30th of June after it
            var end = $"{season + 1}-06-30";
            var manager = _conn.ExecuteScalar<string?>("""
                SELECT m.name FROM career_manager_spell s JOIN career_manager m ON m.id = s.manager_id
                WHERE s.club_id = @clubId AND s.started <= @end AND (s.ended IS NULL OR s.ended >= @end) ORDER BY s.started DESC LIMIT 1
                """, new { clubId, end })
                // or you, in one of your spells: yours are kept with your jobs rather than with the world's managers
                ?? (_conn.ExecuteScalar<long>("""
                    SELECT count(*) FROM career_job WHERE club_id = @clubId AND started <= @end AND (ended IS NULL OR ended >= @end)
                    """, new { clubId, end }) > 0 ? c.ManagerName : null);
            seasons.Add(new ClubSeasonLineView(label, league, (int)position, of,
                moves.TryGetValue(season, out var up) ? up ? "Promoted" : "Relegated" : null, trophies, manager, season < first));
        }

        var records = ClubRecords(clubId);
        return new ClubPastView(clubId, ClubName(clubId), records.Since, honours, seasons, records.Records, OwnerWords(clubId),
            ClubFacilities(clubId));
    }

    /// <summary>A club's transfers, window by window, newest first, with the totals and the record deals.</summary>
    public ClubTransfersView ClubTransfers(long clubId)
    {
        Require();
        var moves = _conn.Rows<(string Date, long Player, string? Name, long? From, long? To, long Fee, long? Level)>("""
            SELECT t.date, t.player_id, p.name, t.from_club_id, t.to_club_id, t.fee, t.level FROM transfer t
            LEFT JOIN player p ON p.id = t.player_id
            WHERE t.from_club_id = @clubId OR t.to_club_id = @clubId ORDER BY t.date DESC, t.id DESC
            """, new { clubId }).ToList();
        ClubMoveView View((string Date, long Player, string? Name, long? From, long? To, long Fee, long? Level) m)
        {
            var incoming = m.To == clubId;
            var other = incoming ? m.From : m.To;
            return new ClubMoveView(m.Date, m.Player, m.Name ?? "Unknown", incoming, other, other is { } o ? ClubName(o) : null, m.Fee, (int?)m.Level);
        }
        var windows = moves.GroupBy(m => WindowOf(m.Date))
            .Select(g =>
            {
                var list = g.Select(View).ToList();
                return new ClubWindowView(g.Key, list.Where(x => x.In).Sum(x => x.Fee), list.Where(x => !x.In).Sum(x => x.Fee),
                    list.Where(x => x.In).ToList(), list.Where(x => !x.In).ToList());
            }).ToList();
        var all = moves.Select(View).ToList();
        var spent = all.Where(x => x.In).Sum(x => x.Fee);
        var received = all.Where(x => !x.In).Sum(x => x.Fee);
        return new ClubTransfersView(clubId, ClubName(clubId), spent, received,
            all.Where(x => x.In && x.Fee > 0).MaxBy(x => x.Fee), all.Where(x => !x.In && x.Fee > 0).MaxBy(x => x.Fee), windows);
    }

    /// <summary>Which window a move's day belongs to: the summer one of its year, or January's.</summary>
    static string WindowOf(string date)
    {
        var year = int.Parse(date[..4]);
        var month = int.Parse(date[5..7]);
        return month is >= 1 and <= 3 ? $"January {year}" : month >= 10 ? $"January {year + 1}" : $"Summer {year}";
    }
}

/// <param name="Kind">league, cup or continental.</param>
public sealed record HonourLineView(string Competition, string Kind, int Count, IReadOnlyList<HonourSeasonView> Seasons);

/// <param name="Before">Won before the career began: the real past.</param>
public sealed record HonourSeasonView(string Season, bool Before);

/// <param name="Move">Promoted or Relegated, where the season ended in one.</param>
/// <param name="Trophies">The cups it won that season.</param>
public sealed record ClubSeasonLineView(string Season, string League, int Position, int Of, string? Move,
                                        IReadOnlyList<string> Trophies, string? Manager, bool Before);

public sealed record ClubPastView(long ClubId, string Club, string Since, IReadOnlyList<HonourLineView> Honours,
                                  IReadOnlyList<ClubSeasonLineView> Seasons, IReadOnlyList<CareerGame.ClubRecordView> Records,
                                  string? Owner = null, IReadOnlyList<ClubFacilityView>? Facilities = null);

/// <param name="In">Coming to the club; false for one leaving it.</param>
/// <param name="Level">His level at the time of the move.</param>
public sealed record ClubMoveView(string Date, long PlayerId, string Player, bool In, long? OtherId, string? Other, long Fee, int? Level);

public sealed record ClubWindowView(string Window, long Spent, long Received, IReadOnlyList<ClubMoveView> Ins, IReadOnlyList<ClubMoveView> Outs);

public sealed record ClubTransfersView(long ClubId, string Club, long Spent, long Received, ClubMoveView? RecordSigning,
                                       ClubMoveView? RecordSale, IReadOnlyList<ClubWindowView> Windows);
