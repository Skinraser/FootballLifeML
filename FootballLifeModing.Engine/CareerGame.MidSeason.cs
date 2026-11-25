using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Walking into a season somebody else began.
//
// A board that appoints a manager in January does not hand him the ambitions it had in August.
// The season it opened with — a European place, a title — was written for a club that was
// somewhere else at the time, and the fixtures that were going to deliver it have been played.
// Asking the new man for it anyway is asking for something the calendar cannot give: a side 18th
// in midwinter with sixteen matches left is not going to finish 6th, and sacking him for not
// doing it is sacking him for arithmetic.
//
// So two things here, and they are the same thing seen from either end:
//
//  - **The ask is re-based the day you take the job.** It starts from the place the club is
//    actually in, moves towards what its squad deserves — the board still reads its own side, so
//    a strong club that has underperformed is asked for more than a weak one that has not — and
//    moves only as far as the run-in can carry it. A place is worth about two matches of a run-in,
//    so the closer to May you arrive, the narrower what can still be asked for; and no place is
//    asked for that the points left on the table cannot reach at all.
//  - **The sacking weighs the climb, not the number.** Where the club stood on the day you walked
//    in is the baseline. A man who has lifted it above that has done the job he was given,
//    whatever the season opened by asking for, and the board does not sack him for it.
//
// The objective a manager is given at the START of a season is untouched by any of this: there is
// nothing to re-base when nothing has been played (docs/objectives.md).
public sealed partial class CareerGame
{
    /// <summary>
    /// What a place of the table is worth in matches. A long unbeaten run climbs about a place
    /// for every two matches of it in a tight table, which is the generous end of what a run-in
    /// can do; a board asking for more than that is asking for a season, not a run-in.
    /// </summary>
    const int MatchesAPlace = 2;

    /// <summary>One club's line of a table: what it has played and what it has taken.</summary>
    internal sealed record TableLine(long ClubId, int Points, int Played, int GoalDifference, int GoalsFor);

    /// <summary>
    /// The league's table as the matches played up to and including a day left it — the table on
    /// the morning after, which is the one a man walking in that day inherits. It is read straight
    /// off the fixtures, with no carry and no groups, because its only use is to be compared with
    /// itself: where the club stood then against where it stands now. Both ends counted the same
    /// way is what makes the comparison mean anything in a league that splits.
    /// </summary>
    internal List<TableLine> StandingOn(long competitionId, int season, DateOnly upTo)
    {
        var fixtures = _conn.Rows<(long Home, long Away, long? Hg, long? Ag, string Date)>("""
            SELECT home_club_id, away_club_id, home_goals, away_goals, date FROM fixture
            WHERE season = @season AND competition_id = @competition
            """, new { season, competition = competitionId });
        var rows = new Dictionary<long, (int Points, int Played, int For, int Against)>();
        var day = Iso(upTo);
        foreach (var f in fixtures)
        {
            rows.TryAdd(f.Home, (0, 0, 0, 0));
            rows.TryAdd(f.Away, (0, 0, 0, 0));
            if (f.Hg is not { } hg || f.Ag is not { } ag) continue;
            if (string.CompareOrdinal(f.Date, day) > 0) continue;
            Count(f.Home, (int)hg, (int)ag);
            Count(f.Away, (int)ag, (int)hg);
        }
        return rows.Select(r => new TableLine(r.Key, r.Value.Points, r.Value.Played,
                                             r.Value.For - r.Value.Against, r.Value.For))
            .OrderByDescending(r => r.Points).ThenByDescending(r => r.GoalDifference)
            .ThenByDescending(r => r.GoalsFor).ThenBy(r => r.ClubId).ToList();

        void Count(long club, int scored, int conceded)
        {
            var (points, played, forGoals, against) = rows[club];
            rows[club] = (points + (scored > conceded ? 3 : scored == conceded ? 1 : 0), played + 1,
                          forGoals + scored, against + conceded);
        }
    }

    /// <summary>Where a club stands on such a table, 1 = top; 0 when it is not on it at all.</summary>
    static int PlaceOf(List<TableLine> table, long club) => table.FindIndex(r => r.ClubId == club) + 1;

    /// <summary>League matches the club still has to play this season.</summary>
    int MatchesLeft(long competitionId, int season, long club) => (int)_conn.ExecuteScalar<long>("""
        SELECT count(*) FROM fixture
        WHERE season = @season AND competition_id = @competition AND home_goals IS NULL
          AND (home_club_id = @club OR away_club_id = @club)
        """, new { season, competition = competitionId, club });

    /// <summary>
    /// The place a board asks for from a manager it appoints part-way through a season. It is the
    /// place the club is in, moved towards what the squad deserves by as much as the matches left
    /// will carry it — in either direction, so a side flattering itself in 3rd is not asked to
    /// hold a place it has no business in either.
    /// </summary>
    /// <param name="deserved">The place the squad's own strength would ask for over a whole season.</param>
    /// <param name="points">What the club in each place has taken so far, best first.</param>
    internal static int TargetFromHere(int position, int deserved, int clubs, int remaining, IReadOnlyList<int> points)
    {
        var reach = remaining / MatchesAPlace;
        var target = Math.Clamp(deserved, position - reach, position + reach);
        // and nothing beyond the arithmetic: a club further ahead than every point still on the
        // table can bring back cannot be caught even by winning the lot, so the board does not
        // name its place. The clubs above play on too, which makes this a ceiling rather than a
        // promise — but a ceiling is what was missing.
        while (target < position && target >= 1 && target <= points.Count
               && points[target - 1] - points[position - 1] > remaining * 3) target++;
        return Math.Clamp(target, 1, clubs);
    }

    /// <summary>The day your spell at your present club began, if the career has one written.</summary>
    DateOnly? WalkedInOn() => ParseDate(_conn.ExecuteScalar<string?>("""
        SELECT started FROM career_job WHERE ended IS NULL AND kind = 'club' ORDER BY id DESC LIMIT 1
        """));

    /// <summary>
    /// The ask for a manager who has just walked in, or null when there is nothing to re-base.
    /// Two things make it null, and they are the same thing: a club that had played no league
    /// match on the day his spell began is a club he was given whole, whether the season had not
    /// started or the career simply has no spell written down. Then the board asks for the season
    /// it opened with, exactly as before.
    /// </summary>
    (long Target, string Text, string Detail, string Reason)? ArrivingMidSeason(
        Row c, DateOnly on, int rank, int league, string name, int deserved, int drop)
    {
        if (WalkedInOn() is not { } began || began > on) return null;
        var season = YourSeason(c, on);
        var found = StandingOn(c.CompetitionId, season, began);
        var cameIn = PlaceOf(found, c.ClubId);
        if (cameIn == 0 || found[cameIn - 1].Played == 0) return null;
        var table = StandingOn(c.CompetitionId, season, on);
        var position = PlaceOf(table, c.ClubId);
        if (table.Count < 2 || position == 0 || table[position - 1].Played == 0) return null;
        var remaining = MatchesLeft(c.CompetitionId, season, c.ClubId);
        var clubs = Math.Max(table.Count, league);
        var target = TargetFromHere(position, deserved, clubs, remaining, table.Select(r => r.Points).ToList());
        var (text, detail) = MidSeasonWords(target, position, clubs, remaining, name, drop, rank);
        return (target, text, detail,
                $"Asked on the day you took the job, with the club {Ordinal(position)} of {clubs} "
                + $"and {Matches(remaining)} left.");
    }

    static string Matches(int n) => n == 1 ? "one match" : $"{n} matches";

    /// <summary>
    /// How the board puts it to a man who has just walked in. Every one of them opens with the
    /// same two facts, because they are the two the ask is made of: where the club is, and how
    /// much football is left to move it.
    /// </summary>
    static (string Text, string Detail) MidSeasonWords(int target, int position, int clubs, int remaining,
                                                       string league, int drop, int rank)
    {
        var found = $"You took the job with the club {Ordinal(position)} of {clubs} in the {league} and "
                    + $"{Matches(remaining)} left, and the board reads your squad as the {Ordinal(rank)} strongest of them.";
        if (target <= 1)
            return ("Win the league", $"{found} You are close enough that nothing else will do.");
        if (drop > 1 && target == drop - 1)
            return ($"Stay up — finish {Ordinal(target)} or better",
                    $"{found} {Ordinal(drop)} and below go down, so {Ordinal(target)} is the last safe place and the "
                    + "whole of what is being asked.");
        if (drop > 1 && target >= drop)
            return ($"Finish {Ordinal(target)} or better",
                    $"{found} {Ordinal(drop)} and below go down, and the board knows what is left: it is asking for the "
                    + "most the run-in can give rather than for a rescue the fixtures cannot deliver.");
        if (target < position)
            return ($"Climb to {Ordinal(target)} or better",
                    $"{found} That is as far up the table as the matches left can carry a side of this strength, and it "
                    + "is what you will be judged on.");
        if (target > position)
            return ($"Finish {Ordinal(target)} or better",
                    $"{found} The board is not asking you to hold a place the season has been flattering; "
                    + $"{Ordinal(target)} is what it reads as the club's own level over what is left.");
        return ($"Finish no lower than {Ordinal(position)}",
                $"{found} There is not enough football left to ask for more than the place you were handed — holding "
                + "it is the job.");
    }

    /// <summary>
    /// Whether the club stands higher than it did on the day you walked into it. This is the
    /// baseline a mid-season appointment is judged against: not the number the board named in
    /// August, which was written for a club that was somewhere else at the time, but the side he
    /// was actually given. A man who has lifted it is doing the job, however low the board's
    /// patience has fallen, and is not sacked for a run he inherited.
    /// <para>
    /// A manager who was there from the first match day has inherited nothing, so there is no
    /// baseline and nothing here protects him: the club had played nothing on the day his spell
    /// began, and the answer is no.
    /// </para>
    /// </summary>
    internal bool AboveWhereYouFoundThem(Row c)
    {
        if (!Managing(c)) return false;
        if (WalkedInOn() is not { } day || day > c.Date) return false;
        var season = YourSeason(c);
        var found = StandingOn(c.CompetitionId, season, day);
        var was = PlaceOf(found, c.ClubId);
        if (was == 0 || found[was - 1].Played == 0) return false;
        var now = PlaceOf(StandingOn(c.CompetitionId, season, c.Date), c.ClubId);
        return now > 0 && now < was;
    }
}
