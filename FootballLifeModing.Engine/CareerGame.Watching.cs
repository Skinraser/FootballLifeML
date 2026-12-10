using System.Globalization;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// Clubs watching you (docs/manager-market.md).
//
// A board does not start thinking about managers the day it sacks one. On the first of every month
// the clubs whose case for you would carry the day if their job came open — the same case a board
// makes for a vacancy (CareerGame.JobCase), read as if it had opened that morning — are the ones
// watching you. You can let one know you would be interested: when its job comes open, it calls you
// before anybody else, and it needs less convincing to.
public sealed partial class CareerGame
{
    /// <summary>A club keeping an eye on you, and why.</summary>
    /// <param name="Told">You have let them know you would be interested.</param>
    public sealed record WatchView(long ClubId, string Club, string? League, string Country, int? Place, string Since,
                                   string Hook, IReadOnlyList<SeenItem> Seen, string NeedTitle, string Wants,
                                   ClubRead Read, string Manager, bool Told, bool Open);

    /// <summary>Clubs that watch you at once: past this, the next best is not news.</summary>
    const int MostWatching = 6;

    /// <summary>The clubs watching you, and whether you told each you were interested.</summary>
    internal Dictionary<long, bool> WatchList() =>
        _conn.Rows<(long Club, long Interest)>("SELECT club_id, interest FROM career_watch")
            .ToDictionary(x => x.Club, x => x.Interest == 1);

    /// <summary>
    /// The first of the month: every club near the size of the jobs you have held, in a country
    /// that has at least heard of you, weighed as if its job opened today. Those that would have
    /// you are watching you; one that no longer would stops.
    /// </summary>
    internal void UpdateWatchList(DateOnly day, bool tell = true)
    {
        if (_beforeYouArrived) return;
        var c = Require();
        var me = CaseFor(c);
        var standings = ClubStandings();
        var floor = me.Biggest - 15;
        var roof = me.Biggest + 15;
        var clubs = _conn.Rows<(long Id, long Competition)>("""
            SELECT id, competition_id FROM club
            WHERE kind = 0 AND parent_club_id IS NULL AND competition_id IS NOT NULL
            """).Where(x => (!Managing(c) || x.Id != c.ClubId) && standings.GetValueOrDefault(x.Id, 40) is var s && s >= floor && s <= roof)
            .ToList();
        // the cheap reading first, a country that has heard of you; then the full case for the nearest few dozen
        var heard = clubs.Where(x => FameIn(me.Fame, NationOfClub(x.Id).Nation) >= 0.4)
            .OrderBy(x => Math.Abs(standings.GetValueOrDefault(x.Id, 40) - me.Biggest)).ThenBy(x => x.Id).Take(40).ToList();
        var watching = new List<(long Club, string Need, int Margin)>();
        foreach (var (id, competition) in heard)
        {
            var v = new VacancyRow(id, competition, Iso(day), Iso(day.AddDays(VacancyDays)), "", standings.GetValueOrDefault(id, 40), "club");
            var j = Weigh(c, me, v with { Need = NeedOf(c, v) }, day);
            var margin = j.Score + j.Taste - j.Bar;
            // watching is considering, not hiring: a club that would take you once its search had run a while
            if (margin >= UrgencyAtClosing + 2) watching.Add((id, j.Need, margin));
        }
        // no more than two from one country: a manager is watched around a continent, not by one league
        var keep = watching.OrderByDescending(x => x.Margin)
            .GroupBy(x => NationOfClub(x.Club).Nation).SelectMany(g => g.Take(2))
            .OrderByDescending(x => x.Margin).Take(MostWatching).ToList();
        // a club that turned you down when you offered yourself is not watching you; one that said
        // it would keep you in mind is, for as long as it remembers you asked
        var refused = _conn.Rows<long>("SELECT club_id FROM career_pitch WHERE outcome = 'no' AND date >= @from",
            new { from = Iso(day.AddDays(-PitchMemoryDays)) }).ToHashSet();
        keep = keep.Where(x => !refused.Contains(x.Club)).ToList();
        var before = WatchList();
        _conn.Execute("DELETE FROM career_watch WHERE club_id NOT IN @keep",
            new { keep = keep.Select(x => x.Club).Concat(PushedClubs(day)).ToList() });
        foreach (var (club, need, _) in keep)
            _conn.Execute("""
                INSERT INTO career_watch (club_id, since, need, interest) VALUES (@club, @since, @need, 0)
                ON CONFLICT (club_id) DO UPDATE SET need = excluded.need
                """, new { club, since = Iso(day), need });
        var fresh = keep.Where(x => !before.ContainsKey(x.Club)).Select(x => ClubName(x.Club)).ToList();
        if (fresh.Count > 0 && tell)
            Send(day, "job", fresh.Count == 1 ? $"{fresh[0]} are keeping an eye on you" : "Clubs are keeping an eye on you",
                $"Word is that {JoinNames(fresh)} {(fresh.Count == 1 ? "has" : "have")} been asking about you. " +
                "If their job comes open, they will think of you first. You can let them know you would be interested.",
                "watching", importance: Importance.Normal);
    }

    static string JoinNames(List<string> names) =>
        names.Count == 1 ? names[0] : string.Join(", ", names[..^1]) + " and " + names[^1];

    /// <summary>A career from before clubs watched anybody gets its list the first time it is opened, not next month.</summary>
    public void FirstWatchList()
    {
        if (Current is not { } c || _conn.ExecuteScalar<long>("SELECT count(*) FROM career_watch") > 0) return;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_job") == 0) return;
        UpdateWatchList(c.Date, tell: false);
    }

    /// <summary>A watching club whose job has come open today: it is the one to talk to first.</summary>
    internal void WatchedJobsOpened(DateOnly day)
    {
        var watching = WatchList();
        if (watching.Count == 0) return;
        foreach (var v in Vacancies().Where(v => v.Opened == Iso(day) && watching.ContainsKey(v.ClubId)))
            Send(day, "job", $"{ClubName(v.ClubId)} need a manager",
                $"{ClubName(v.ClubId)}, who have been watching you, are looking for a manager — {v.Reason}. " +
                (watching[v.ClubId] ? "They know you are interested." : "They have not heard from you yet."),
                "job", null, Importance.Alert);
    }

    /// <summary>The clubs watching you, best placed to want you first.</summary>
    public List<WatchView> Watching()
    {
        var c = Require();
        var rows = _conn.Rows<(long Club, string Since, string? Need, long Interest)>(
            "SELECT club_id, since, need, interest FROM career_watch ORDER BY since");
        if (rows.Count == 0) return [];
        var me = CaseFor(c);
        var standings = ClubStandings();
        var open = Vacancies().Select(v => v.ClubId).ToHashSet();
        var list = new List<WatchView>();
        foreach (var w in rows)
        {
            var competition = _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @id", new { id = w.Club });
            var v = new VacancyRow(w.Club, competition, Iso(c.Date), Iso(c.Date.AddDays(VacancyDays)), "",
                standings.GetValueOrDefault(w.Club, 40), "club", w.Need);
            var j = Weigh(c, me, v, c.Date);
            var league = competition is { } id ? _conn.ExecuteScalar<string?>("SELECT name FROM competition WHERE id = @id", new { id }) : null;
            var need = j.Need;
            var seen = SeenBy(c, me, w.Club, need);
            list.Add(new WatchView(w.Club, ClubName(w.Club), league, NationOfClub(w.Club).Country,
                competition != null ? LeaguePlaceOf(w.Club, c.SeasonYear) : null, w.Since,
                seen.FirstOrDefault()?.Title ?? $"Since {OnDay(w.Since).ToString("MMMM", CultureInfo.InvariantCulture)}", seen,
                NeedWords(need).Title, WantsOf(c, w.Club, need), ReadFor(c, me, v, j), TheirManager(c, w.Club),
                w.Interest == 1, open.Contains(w.Club)));
        }
        return list.OrderByDescending(x => x.Open).ThenByDescending(x => x.Told).ToList();
    }

    /// <summary>Lets a watching club know you would be interested, or takes it back.</summary>
    public string LetKnow(long clubId, bool interested = true)
    {
        var changed = _conn.Execute("UPDATE career_watch SET interest = @i WHERE club_id = @clubId", new { clubId, i = interested ? 1 : 0 });
        if (changed == 0) throw new InvalidOperationException("that club is not watching you");
        var name = ClubName(clubId).TrimEnd('.');
        return interested
            ? $"Your agent has let {name} know you would be interested. If their job comes open, they will call you first."
            : $"Your agent has told {name} you are not looking after all.";
    }
}
