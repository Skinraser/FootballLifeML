using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// How big a manager you are, and what makes you bigger.
//
// What this file replaced moved your reputation in exactly one place, once a season, by
// `clamp(target - place, -5, +10)` — how far you beat the board's league target by. Three things
// were wrong with that, and the first is the worst:
//
//  - **The better your club, the less you could earn.** A club whose target is to win the league
//    has target 1. Win it and `target - place` is 0; finish second and it is -1. So the reward
//    for the best season a big club can have was nothing, and for the second best a loss. A
//    manager was paid for overshooting an expectation, not for what he actually did.
//  - **Trophies counted for nothing.** Winning a cup, or Europe, moved it by zero.
//  - **Being sacked counted for nothing.** Nor did a season spent out of work.
//
// The rule now: a season is worth a STANDING — the reputation of a manager who had exactly that
// season — and your own reputation moves a share of the way toward it. Winning the league with
// the best squad in it is a standing of ninety-odd whatever the target said, so it is worth real
// credit to a manager who has not got there yet and costs nothing to one who has. A good season
// in a small league is worth what a small league is worth, which is how the ladder gets climbed
// rather than skipped. Everything that moves it is written down in `career_reputation` with its
// working, so the manager screen can say why rather than showing a number that drifts.
public sealed partial class CareerGame
{
    /// <summary>How much of the gap to this season's standing your reputation closes.</summary>
    const double ReputationPull = 0.4;

    /// <summary>The most a single season can move it, either way.</summary>
    const int ReputationStep = 8;

    internal sealed record ReputationRow(long Id, long Season, string Day, string Tag, long Delta, long After,
                                         string Reason, string Detail);

    /// <summary>One move your reputation has made, and the working behind it.</summary>
    /// <param name="SoFar">The season under way, as it would count if it ended today: shown, not yet counted.</param>
    public sealed record ReputationChange(string Season, string Day, int Delta, int After, string Reason, string Detail,
                                          bool SoFar = false);

    /// <summary>What has moved your reputation, newest first.</summary>
    public List<ReputationChange> ReputationHistory(int limit = 20) => _conn.Rows<ReputationRow>("""
        SELECT id AS Id, season AS Season, day AS Day, tag AS Tag, delta AS Delta, after AS After,
               reason AS Reason, detail AS Detail
        FROM career_reputation ORDER BY day DESC, id DESC LIMIT @limit
        """, new { limit })
        .Select(r =>
        {
            // a season written before each line carried its league's own season said "2026/27" for
            // a Georgian club's 2026; the club's league says how its seasons are called
            var reason = r.Reason;
            var label = SeasonCalendar.Label((int)r.Season);
            if (OldSeasonLine.Match(reason) is { Success: true } m
                && _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE name = @name LIMIT 1",
                       new { name = m.Groups[2].Value }) is { } league)
            {
                label = LeagueSeasonLabel(league, int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture));
                reason = $"The {label} season at {m.Groups[2].Value}";
            }
            return new ReputationChange(label, r.Day, (int)r.Delta, (int)r.After, reason, r.Detail);
        })
        .ToList();

    static readonly System.Text.RegularExpressions.Regex OldSeasonLine = new(@"^The (\d{4})/\d{2} season at (.+)$");

    /// <summary>
    /// The season under way at the club you manage, as it would count if it ended today: where you
    /// stand, what was asked, the cups so far. Nothing is moved by it; it is the line the season's
    /// end will write, read early, so a club you joined in the middle of a season is there too.
    /// Null between jobs, before the season's first match, and once it has been written up.
    /// </summary>
    public ReputationChange? ReputationSoFar()
    {
        var c = Require();
        if (!Managing(c) || c.CompetitionId == 0) return null;
        var league = c.CompetitionId;
        var ys = YourSeason(c);
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_season WHERE season = @ys AND club_id = @club AND left_on IS NULL",
                new { ys, club = c.ClubId }) > 0) return null;
        var table = Table(league, season: ys);
        var mine = table.FirstOrDefault(r => r.ClubId == c.ClubId);
        if (mine == null || mine.Played == 0) return null;
        var group = mine.Group is { Length: > 0 } ? table.Where(r => r.Group == mine.Group).ToList() : table;
        var place = group.FindIndex(r => r.ClubId == c.ClubId) + 1;
        // the board's league objective as it stands; a season with none asked is judged on the table alone
        var target = _conn.ExecuteScalar<long?>(
            $"SELECT target FROM career_objective WHERE season = @ys AND club_id = @club AND kind = '{ObjectiveKinds.League}' " +
            $"AND outcome IS NOT '{ObjectiveOutcomes.Superseded}' ORDER BY id DESC LIMIT 1",
            new { ys, club = c.ClubId }) is { } t ? (int)t : place;
        var worth = WeighSeason(c, ys, table, group, place, target, null);
        var delta = Math.Clamp((int)Math.Round((worth.Standing - (int)c.Reputation) * ReputationPull),
                               -ReputationStep, ReputationStep);
        var label = LeagueSeasonLabel(league, ys);
        var detail = worth.Detail.StartsWith("you finished ", StringComparison.Ordinal)
            ? "you are " + worth.Detail["you finished ".Length..] : worth.Detail;
        return new ReputationChange(label, Iso(c.Date), delta, Math.Clamp((int)c.Reputation + delta, 0, 100),
            $"The {label} season at {ClubName(c.ClubId)}, so far",
            $"{detail} If it ended today, that is a season for a manager of about {worth.Standing}; you are {c.Reputation}. " +
            "It counts when the season is over.", SoFar: true);
    }

    // ---- moving it ----

    /// <summary>
    /// Moves your reputation and writes down why. <paramref name="tag"/> is what keeps a move
    /// from happening twice: one season's write-up, one spell's sacking. A repeat is a no-op
    /// rather than an error, because the day loop and the season's end both run more than once.
    /// </summary>
    internal int MoveReputation(Row c, DateOnly day, int season, int delta, string tag, string reason, string detail)
    {
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_reputation WHERE season = @season AND tag = @tag",
                new { season, tag }) > 0)
            return (int)c.Reputation;
        // what is written down is what actually happened, so a move against the ceiling or the
        // floor is recorded as the nothing it was rather than as the intention behind it
        var after = Math.Clamp((int)c.Reputation + delta, 0, 100);
        _conn.Execute("""
            INSERT INTO career_reputation (season, day, tag, delta, after, reason, detail)
            VALUES (@season, @day, @tag, @delta, @after, @reason, @detail)
            """, new { season, day = Iso(day), tag, delta = after - (int)c.Reputation, after, reason, detail });
        _conn.Execute("UPDATE career SET reputation = @after WHERE id = 1", new { after });
        return after;
    }

    /// <summary>
    /// What a season did to your reputation, written up on the day the season is. The board's
    /// confidence is its own thing and is settled in <see cref="SettleYourSeason"/>; this is the
    /// world's opinion of you rather than your employer's.
    /// </summary>
    /// <param name="season">The league's own season: a calendar-year league's 2029, not the career's year.</param>
    /// <param name="league">The league it was played in, which says how its seasons are called.</param>
    internal (int Delta, int After, string Line) SettleReputation(Row c, DateOnly day, int season, long league,
                                                                  List<StandingRow> table, List<StandingRow> group,
                                                                  int place, int target, DivisionMove? move)
    {
        var worth = WeighSeason(c, season, table, group, place, target, move);
        var delta = Math.Clamp((int)Math.Round((worth.Standing - (int)c.Reputation) * ReputationPull),
                               -ReputationStep, ReputationStep);
        // one line a club's season: a year you change clubs in has a season at each, and the
        // second must not be taken for the first one written again
        var after = MoveReputation(c, day, season, delta, $"season-{c.ClubId}",
            $"The {LeagueSeasonLabel(league, season)} season at {ClubName(c.ClubId)}",
            $"{worth.Detail} That is a season for a manager of about {worth.Standing}; you were {c.Reputation}.");
        var moved = after - (int)c.Reputation;
        var line = moved == 0
            ? $" Your reputation stays at {after}: a season of this size is about what you are already worth."
            : $" Your reputation {(moved > 0 ? "rises" : "falls")} to {after} ({moved:+#;-#;0}): {worth.Detail}";
        return (moved, after, line);
    }

    /// <summary>What a season was worth, as a standing on the one 0-100 scale the market uses.</summary>
    internal sealed record SeasonWorth(int Standing, string Detail);

    /// <summary>
    /// How big a season this was. The anchor is the standing of the club that FINISHES WHERE YOU
    /// FINISHED when nothing surprising happens — the clubs of your league sorted by how big they
    /// are, taken at your place. Winning the Premier League is the standing of the biggest club in
    /// it; winning the Moldovan Super Liga is the standing of the biggest club in that. That is
    /// what makes the thing you did worth what it is worth, rather than how far it was from what
    /// somebody expected. Beating the expectation is then added on top, and so is everything the
    /// league table does not know about: the cups, Europe, and going up or down.
    /// </summary>
    SeasonWorth WeighSeason(Row c, int season, List<StandingRow> table, List<StandingRow> group, int place, int target,
                            DivisionMove? move)
    {
        var standings = ClubStandings();
        // the group where a league splits, the whole league where it does not: the table your
        // place was actually read from is the field you are weighed against
        var field = group.Count > 1 ? group : table;
        var ladder = field.Select(r => standings.GetValueOrDefault(r.ClubId, 40)).OrderByDescending(x => x).ToList();
        var anchor = ladder.Count == 0 ? 40 : ladder[Math.Clamp(place - 1, 0, ladder.Count - 1)];
        var parts = new List<string>
        {
            $"you finished {Ordinal(place)} of {field.Count}, where clubs of about {anchor} finish",
        };

        // beating what was asked is still worth something — it is just no longer the whole of it
        var beat = Math.Clamp((target - place) * 2, -10, 10);
        if (beat > 0) parts.Add($"{Ordinal(target)} was asked for");
        else if (beat < 0) parts.Add($"{Ordinal(target)} was asked for and missed");

        // how big the football around you is, for the things the league table cannot price
        var league = ladder.Count == 0 ? 40 : (int)Math.Round(ladder.Average());
        var beyond = 0;
        foreach (var (line, worth) in Silverware(c, season, league))
        {
            beyond += worth;
            parts.Add(line);
        }

        var moved = 0;
        if (move != null)
        {
            moved = move.Up ? 6 : -10;
            parts.Add(move.Up ? $"you went up to {move.To}" : $"you went down to {move.To}");
        }

        var standing = Math.Clamp(anchor + beat + Math.Min(beyond, 20) + moved, 0, 100);
        return new SeasonWorth(standing, string.Join(", ", parts) + ".");
    }

    /// <summary>
    /// What you won, or nearly won, outside the league, and what each is worth. A trophy is worth
    /// what the football it was won in is worth, so a domestic cup is priced off your own league
    /// and a European one off the clubs that were in it: the Champions League is not the same
    /// trophy as a third-tier continental cup, and the scale has to know that.
    /// </summary>
    IEnumerable<(string Line, int Worth)> Silverware(Row c, int season, int league)
    {
        var mine = _conn.Rows<ObjectiveRow>($"""
            SELECT {ObjectiveColumns} FROM career_objective
            WHERE season = @season AND club_id = @club
              AND kind IN ('{ObjectiveKinds.Cup}', '{ObjectiveKinds.Continental}')
              AND outcome IS NOT '{ObjectiveOutcomes.Superseded}'
            ORDER BY id
            """, new { season, club = c.ClubId });
        foreach (var o in mine)
        {
            var cup = o.Kind == ObjectiveKinds.Cup;
            var rounds = cup
                ? AllCups().FirstOrDefault(w => w.Cup.Id == o.Competition)?.Cup.Rounds.Count ?? 0
                : ContinentalStages(o.Competition);
            if (rounds < 2) continue;
            var (reached, _) = cup
                ? CupReached(season, o.Competition, c.ClubId)
                : ContinentalReached(season, o.Competition, c.ClubId);
            if (reached < 0) continue;
            // winning is one past the last round (CupReached), so a win is 0 from the top, losing
            // the final 1, and a semi-final 2
            var from = rounds - reached;
            var standing = cup ? league : ContinentalStanding(o.Competition, season, league);
            var (what, worth) = from switch
            {
                0 => ($"you won the {o.Name}", 14),
                1 => ($"you reached the {o.Name} final", 8),
                2 => ($"you reached the {o.Name} semi-finals", 4),
                _ => ("", 0),
            };
            if (worth == 0) continue;
            yield return (what, Math.Max(1, (int)Math.Round(worth * (0.4 + standing / 100.0))));
        }
    }

    int ContinentalStages(string key)
    {
        var id = key.Contains('/') ? key[(key.IndexOf('/') + 1)..] : key;
        return ContinentalCompetitions().FirstOrDefault(x => x.Competition.Id == id).Competition?.Stages.Count ?? 0;
    }

    /// <summary>How big a European competition is: the average standing of the clubs that entered it.</summary>
    int ContinentalStanding(string key, int season, int fallback)
    {
        var id = key.Contains('/') ? key[(key.IndexOf('/') + 1)..] : key;
        var clubs = _conn.Rows<long>("""
            SELECT DISTINCT club_id FROM career_cont_entry WHERE competition = @id AND edition IN @years
            """, new { id, years = new[] { season, season + 1 } });
        if (clubs.Count == 0) return fallback;
        var standings = ClubStandings();
        return (int)Math.Round(clubs.Select(x => (double)standings.GetValueOrDefault(x, fallback)).Average());
    }

    // ---- the things that are not a season ----

    /// <summary>Being sacked is a fact about you, and the market hears it the day it happens.</summary>
    void ReputationSacked(Row c, DateOnly day, string club) => MoveReputation(c, day, c.SeasonYear, -6,
        $"sacked-{Iso(day)}", $"Sacked by {club}",
        "A manager the board ran out of patience with is a manager other boards will think twice about.");

    /// <summary>
    /// Walking out costs nothing when it is done from a good position and a little when it is
    /// done from a bad one, because leaving a club that was about to sack you is the same news
    /// to everybody else.
    /// </summary>
    void ReputationResigned(Row c, DateOnly day, string club)
    {
        if (c.BoardConfidence >= Board.WarningBelow) return;
        MoveReputation(c, day, c.SeasonYear, -3, $"quit-{Iso(day)}", $"Walked out of {club}",
            "You left with the board's patience already gone, which everybody could see.");
    }

    /// <summary>
    /// A year out of the game, which is quietly expensive. Only a year in which nothing happened
    /// to you at all: a season you managed has been judged on its own and a season you were
    /// sacked out of has already cost you on the day it happened, so neither is also idle. Nor is a
    /// year spent managing a country, which is judged campaign by campaign.
    /// </summary>
    internal void ReputationIdle(Row c, DateOnly day, int season)
    {
        // a country is a job: a manager with only a national side is not out of work
        if (Managing(c) || c.NationClubId != null) return;
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_reputation WHERE season = @season",
                new { season }) > 0)
            return;
        MoveReputation(c, day, season, -3, "idle", $"{SeasonCalendar.Label(season)}: a season out of work",
            "A year without a job is a year nobody watched you work.");
    }

    // ---- how far a club will look above you ----

    /// <summary>
    /// How far above your own reputation a club will still consider you, today. The base is 20;
    /// a board that is delighted with you and a reputation that has been climbing add to it,
    /// because what a club gambles on is a manager on the way up rather than the number he has
    /// got to so far. It narrows the same way when both are going against you.
    /// </summary>
    internal int ReachFor(Row c)
    {
        var form = Math.Clamp(((int)c.BoardConfidence - Board.StartConfidence) / 4, 0, 8);
        var climb = Math.Clamp((int)_conn.ExecuteScalar<long>(
            "SELECT coalesce(sum(delta), 0) FROM career_reputation WHERE season >= @from",
            new { from = c.SeasonYear - 1 }), -5, 10);
        return Math.Clamp(Reach + form + climb, 10, 40);
    }

    /// <summary>The highest standing of job that will look at you at all.</summary>
    internal int CeilingFor(Row c) => Math.Min(100, (int)c.Reputation + ReachFor(c));
}
