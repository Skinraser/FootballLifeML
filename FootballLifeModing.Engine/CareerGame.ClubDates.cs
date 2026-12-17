using System.Globalization;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// The club's own dates on the calendar (docs/club-and-money-plan.md, item 7): days the club already
// keeps somewhere — a sponsor's offer closing, the friendlies to answer, the board's look at the
// season half way, a stand opening, the academy's new boys — read from where they are kept, so the
// calendar shows them beside the matches. Nothing is stored for the calendar's sake.
public sealed partial class CareerGame
{
    /// <summary>Your club's dates from today on, in date order.</summary>
    public List<ClubDateView> ClubDates()
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return [];
        var today = Iso(c.Date);
        var dates = new List<ClubDateView>();

        // a sponsor's offers close on one day for every slot they are for
        foreach (var (closes, slots) in _conn.Rows<(string Closes, long Slots)>("""
                     SELECT closes, count(DISTINCT slot) FROM career_sponsor_offer WHERE club_id = @club AND closes >= @today GROUP BY closes
                     """, new { club, today }))
            dates.Add(new ClubDateView(closes, slots == 1 ? "Sponsor offers close" : $"Sponsor offers close · {slots} slots", "sponsor"));

        // the friendlies not yet answered: the assistant picks the day before the first of them
        if (_conn.ExecuteScalar<string?>("""
                SELECT min(o.date) FROM career_friendlies f JOIN career_friendly_offer o ON o.season = f.season AND o.club_id_for = f.club_id
                WHERE f.club_id = @club AND f.answered IS NULL
                """, new { club }) is { } first)
        {
            var by = Iso(DateOnly.ParseExact(first, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(-1));
            if (string.CompareOrdinal(by, today) >= 0) dates.Add(new ClubDateView(by, "Answer the friendly invitations", "friendlies"));
        }

        // the board's halfway look at the league ask: the Monday after the match that makes it half a season
        if (Managing(c) && HalfwayDay(c, club) is { } halfway && string.CompareOrdinal(halfway, today) >= 0)
            dates.Add(new ClubDateView(halfway, "The board's halfway review", "board"));

        // a review the board put to you, decided on its day
        foreach (var decides in _conn.Rows<string>(
                     "SELECT decides FROM career_review WHERE club_id = @club AND status = 'proposed' AND decides >= @today", new { club, today }))
            dates.Add(new ClubDateView(decides, "The board decides on its review", "board"));

        // the ground growing (CareerGame.Facilities)
        foreach (var (opens, seats) in _conn.Rows<(string Opens, long Seats)>(
                     "SELECT opens, building FROM career_ground WHERE club_id = @club AND building > 0 AND opens >= @today", new { club, today }))
            dates.Add(new ClubDateView(opens, $"The new stand opens · {seats:N0} seats", "ground"));

        // a facility's new level (CareerGame.Facilities)
        foreach (var (kind, opens, to) in _conn.Rows<(string Kind, string Opens, long To)>(
                     "SELECT kind, opens, building_to FROM club_facility WHERE club_id = @club AND building_to IS NOT NULL AND opens >= @today", new { club, today }))
            dates.Add(new ClubDateView(opens, $"The {Sim.Facilities.Name(kind).ToLowerInvariant()} reaches level {to}", "ground"));

        // the summer: the academy's new boys come in with the season's turn
        var intake = new DateOnly(c.Date.Month > 6 ? c.Date.Year + 1 : c.Date.Year, 6, 30);
        dates.Add(new ClubDateView(Iso(intake), "Academy intake", "academy"));

        return dates.OrderBy(d => d.Date, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// The day the board will look at the league ask again (CareerGame.HalfwayReview), reckoned from
    /// the fixtures: the first Monday after the match that makes it half the league season and eight
    /// matches at least. Null once it has looked, or where it never will.
    /// </summary>
    string? HalfwayDay(Row c, long club)
    {
        var season = YourSeason(c);
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_review WHERE club_id = @club AND season = @season",
                new { club, season }) > 0) return null;
        if (LeagueAsk(c, season) is null) return null;
        var total = LeagueMatches(c, season);
        if (total <= 0) return null;
        var nth = Math.Max(8, (total + 1) / 2);
        var on = _conn.Rows<string>($"""
            SELECT f.date FROM fixture f WHERE f.season = @season AND (f.home_club_id = @club OR f.away_club_id = @club) AND {NotFriendly("f")}
            ORDER BY f.date LIMIT 1 OFFSET @skip
            """, new { season, club, skip = nth - 1 }).FirstOrDefault();
        if (on == null) return null;
        var day = DateOnly.ParseExact(on, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(1);
        while (day.DayOfWeek != DayOfWeek.Monday) day = day.AddDays(1);
        return Iso(day);
    }
}

/// <param name="Kind">sponsor, friendlies, board, ground or academy.</param>
public sealed record ClubDateView(string Date, string Label, string Kind);
