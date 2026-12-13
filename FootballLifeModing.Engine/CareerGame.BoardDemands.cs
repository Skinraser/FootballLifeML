using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What a board insists on, and the halfway review (docs/board.md, part 4).
//
// A demand is lighter than an objective: not met or missed at the end, but watched all season and
// broken the day it is broken — a fee paid before anybody was sold, a contract over the cap, the
// favourite sold, a month without the club's own young players. Which demands a board makes comes
// from what it is like, as every ask does.
//
// At the halfway point the board looks at the league again. Well ahead of its ask, it may raise it;
// well behind, a board that is not hungry lowers it. A raise is put to you for a week first, and you
// can push back; a hungry board pushes harder. The old row is kept, superseded, with the reason.
public sealed partial class CareerGame
{
    public static class DemandKinds
    {
        public const string Youth = "youth", SellFirst = "sellfirst", WageCap = "wagecap", Keep = "keep";
    }

    internal sealed record DemandRow(long Id, long Season, string Kind, long? Target, long? PlayerId, string Text, string Detail,
                                     string SetOn, string Status, string? ClosedOn, string? Note);

    const string DemandColumns = """
        SELECT id AS Id, season AS Season, kind AS Kind, target AS Target, player_id AS PlayerId, text AS Text, detail AS Detail,
               set_on AS SetOn, status AS Status, closed_on AS ClosedOn, note AS Note FROM career_demand
        """;

    /// <summary>Writes what this season's board insists on, with its asks. Nothing without a character.</summary>
    void SetDemands(Row c, DateOnly on, int season)
    {
        if (BoardCharacterOf(c.ClubId, season) is not { } b) return;
        var club = c.ClubId;
        var f = Finance(club);
        void Demand(string kind, long? target, long? player, string text, string detail) =>
            _conn.Execute("""
                INSERT INTO career_demand (club_id, season, kind, target, player_id, text, detail, set_on)
                VALUES (@club, @season, @kind, @target, @player, @text, @detail, @on)
                """, new { club, season, kind, target, player, text, detail, on = Iso(on) });

        var opens = YourSeasonOpens(c, season);
        if (b.Develops >= 0.6
            && _conn.ExecuteScalar<long>($"SELECT count(*) FROM player p WHERE p.club_id = @club AND {YoungAndOurs}",
                   new { club, cutoff = Cutoff(opens) }) >= 2)
            Demand(DemandKinds.Youth, null, null, "Not a month without our young players on the pitch",
                "The board wants to see the academy every month, not at the end of the season. A month with three league "
                + "matches or more and none of the club's own young players on the pitch breaks it.");

        if (f.Balance < 0 || b.Careful >= 0.85)
            Demand(DemandKinds.SellFirst, null, null, "Sell before you buy",
                f.Balance < 0
                    ? $"The club is €{Money(-f.Balance)} overdrawn. No fee is to be paid for a player until one has been sold for a fee."
                    : "The bank is thin. No fee is to be paid for a player until one has been sold for a fee.");

        if (b.Careful >= 0.6
            && _conn.ExecuteScalar<long?>("SELECT max(wage) FROM contract WHERE club_id = @club", new { club }) is > 0 and var top)
        {
            var cap = Economy.Round(top * 1.1);
            Demand(DemandKinds.WageCap, cap, null, $"Nobody on more than €{Money(cap)} a week",
                $"The best paid man here is on €{Money(top)} a week. The board will not have the scale broken.");
        }

        if (b.Local >= 0.5 || b.Develops >= 0.5)
        {
            // the club's own best player: the best of the senior squad who was not bought
            var favourite = _conn.Rows<(long Id, string Name)>("""
                SELECT p.id, p.name FROM player p
                WHERE p.club_id = @club AND p.youth = 0
                  AND NOT EXISTS (SELECT 1 FROM transfer t WHERE t.player_id = p.id AND t.to_club_id = @club AND t.fee > 0)
                  AND p.level >= coalesce((SELECT level FROM player WHERE club_id = @club AND youth = 0 ORDER BY level DESC LIMIT 1 OFFSET 10), 0)
                ORDER BY p.level DESC, p.id LIMIT 1
                """, new { club }).FirstOrDefault();
            if (favourite.Id != 0)
                Demand(DemandKinds.Keep, null, favourite.Id, $"Don't sell {favourite.Name}",
                    $"{favourite.Name} is one of the club's own, and the best of them. The board will not see him sold or let go this season.");
        }
    }

    List<DemandRow> OpenDemands(long club, int season) =>
        _conn.Rows<DemandRow>($"{DemandColumns} WHERE club_id = @club AND season = @season AND status = 'open'", new { club, season }).ToList();

    /// <summary>
    /// Monday: the demands that can be broken any day — a fee paid before a sale, a contract over the
    /// cap, the favourite gone. Each is broken once, the week it happens.
    /// </summary>
    internal void WatchDemands(DateOnly day)
    {
        var c = Current;
        if (c == null || !Managing(c)) return;
        var club = c.ClubId;
        foreach (var d in OpenDemands(club, YourSeason(c)))
        {
            string? broken = null;
            switch (d.Kind)
            {
                case DemandKinds.SellFirst:
                {
                    var buy = _conn.Rows<(long Id, string Name)>("""
                        SELECT t.id, p.name FROM transfer t JOIN player p ON p.id = t.player_id
                        WHERE t.to_club_id = @club AND t.fee > 0 AND t.date >= @since ORDER BY t.id LIMIT 1
                        """, new { club, since = d.SetOn }).FirstOrDefault();
                    if (buy.Id == 0) break;
                    var sale = _conn.ExecuteScalar<long?>(
                        "SELECT min(id) FROM transfer WHERE from_club_id = @club AND fee > 0 AND date >= @since", new { club, since = d.SetOn });
                    if (sale == null || sale > buy.Id) broken = $"you paid a fee for {buy.Name} before anybody was sold";
                    break;
                }
                case DemandKinds.WageCap:
                {
                    var over = _conn.Rows<(string Name, long Wage)>("""
                        SELECT p.name, k.wage FROM contract k JOIN player p ON p.id = k.player_id
                        WHERE k.club_id = @club AND k.wage > @cap ORDER BY k.wage DESC LIMIT 1
                        """, new { club, cap = d.Target ?? long.MaxValue }).FirstOrDefault();
                    if (over.Name != null) broken = $"{over.Name} is on €{Money(over.Wage)} a week";
                    break;
                }
                case DemandKinds.Keep:
                {
                    var at = _conn.Rows<(long? Club, string Name)>("SELECT club_id, name FROM player WHERE id = @id", new { id = d.PlayerId })
                        .FirstOrDefault();
                    if (at.Name == null)
                        // retired or gone from the world: nothing anybody did
                        _conn.Execute("UPDATE career_demand SET status = 'dropped', closed_on = @day WHERE id = @id", new { id = d.Id, day = Iso(day) });
                    else if (at.Club != club)
                        broken = $"{at.Name} has gone";
                    break;
                }
            }
            if (broken != null) BreakDemand(day, d, broken);
        }
    }

    /// <summary>
    /// The first of a month: the month before, for the youth demand. Three league matches or more
    /// and not one minute for the club's own young players breaks it.
    /// </summary>
    internal void WatchYouthMonth(DateOnly day)
    {
        var c = Current;
        if (c == null || !Managing(c)) return;
        var season = YourSeason(c);
        var d = OpenDemands(c.ClubId, season).FirstOrDefault(x => x.Kind == DemandKinds.Youth);
        if (d == null) return;
        var from = day.AddMonths(-1);
        if (string.CompareOrdinal(Iso(from), d.SetOn) < 0) return;
        var args = new { club = c.ClubId, from = Iso(from), to = Iso(day), competition = c.CompetitionId,
                         cutoff = Cutoff(YourSeasonOpens(c, season)) };
        var played = _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE competition_id = @competition AND date >= @from AND date < @to
              AND home_goals IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
            """, args);
        if (played < 3) return;
        var minutes = _conn.ExecuteScalar<long>($"""
            SELECT coalesce(sum(m.minute_off - m.minute_on), 0) FROM player_match m
            JOIN fixture x ON x.id = m.fixture_id JOIN player p ON p.id = m.player_id
            WHERE m.club_id = @club AND x.competition_id = @competition AND x.date >= @from AND x.date < @to AND {YoungAndOurs}
            """, args);
        if (minutes > 0) return;
        BreakDemand(day, d, $"{played} league matches in {from.ToString("MMMM", CultureInfo.InvariantCulture)} and none of the young players on the pitch");
    }

    void BreakDemand(DateOnly day, DemandRow d, string why)
    {
        _conn.Execute("UPDATE career_demand SET status = 'broken', closed_on = @day, note = @why WHERE id = @id",
            new { id = d.Id, day = Iso(day), why });
        BoardBy(day, -3, $"You broke the board's word: {LowerFirst(d.Text)}", why);
        Send(day, "board", $"The board is unhappy: {LowerFirst(d.Text)}",
            $"The board asked one thing of you there — {LowerFirst(d.Text)} — and {why}. It will not forget it this season.",
            importance: Importance.Stop);
    }

    /// <summary>At the season's write-up: what was never broken was kept.</summary>
    void KeepDemands(Row c, DateOnly day, int season) =>
        _conn.Execute("UPDATE career_demand SET status = 'kept', closed_on = @day WHERE club_id = @club AND season = @season AND status = 'open'",
            new { club = c.ClubId, season, day = Iso(day) });

    // ---- the halfway review ----

    internal sealed record ReviewRow(long Id, long Season, long ObjectiveId, long Target, string Text, string Detail, string Date,
                                     string Decides, string Status, string? Said);

    const string ReviewColumns = """
        SELECT id AS Id, season AS Season, objective_id AS ObjectiveId, target AS Target, text AS Text, detail AS Detail,
               date AS Date, decides AS Decides, status AS Status, said AS Said FROM career_review
        """;

    /// <summary>
    /// Monday: once half the league season is played, the board looks at its league ask again, once.
    /// A raise put to you last week and not answered is made today.
    /// </summary>
    internal void HalfwayReview(DateOnly day)
    {
        var c = Current;
        if (c == null || !Managing(c)) return;
        var season = YourSeason(c);
        var club = c.ClubId;
        foreach (var due in _conn.Rows<ReviewRow>($"{ReviewColumns} WHERE club_id = @club AND status = 'proposed' AND decides < @day",
                     new { club, day = Iso(day) }))
            ApplyReview(c, due, day, "The board took your silence as a yes.");
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_review WHERE club_id = @club AND season = @season",
                new { club, season }) > 0) return;
        if (LeagueAsk(c, season) is not { } league) return;
        // a split league has already asked again, for the group (CareerGame.Objectives)
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_phase_carry WHERE season = @season AND competition_id = @id",
                new { season, id = c.CompetitionId }) > 0) return;
        var total = LeagueMatches(c, season);
        var played = MatchesPlayed(club, season);
        if (played < 8 || played * 2 < total) return;
        if (Table(c.CompetitionId).FirstOrDefault(r => r.Yours) is not { } mine) return;
        var clubs = LeagueClubs(c);
        var margin = Math.Max(3, clubs / 5);
        var gap = league.Target - mine.Position;
        var b = BoardCharacterOf(club, season);
        void Mark(long target, string text, string detail, string status, string? said = null) =>
            _conn.Execute("""
                INSERT INTO career_review (club_id, season, objective_id, target, text, detail, date, decides, status, said)
                VALUES (@club, @season, @id, @target, @text, @detail, @day, @decides, @status, @said)
                """, new { club, season, id = league.Id, target, text, detail, day = Iso(day), decides = Iso(day.AddDays(7)), status, said });

        if (gap >= margin && league.Target > 1)
        {
            var raise = Math.Max(1, (int)Math.Round(gap * (b is { Hungry: >= 0.6 } ? 0.66 : 0.5)));
            var to = Math.Max(1, league.Target - raise);
            var text = LeagueTextFor(c, league, to);
            var detail = $"{league.Detail} Raised at the halfway point: you were {Ordinal(mine.Position)} with half the season played.";
            Mark(to, text, detail, "proposed");
            Send(day, "board", $"The board has raised its sights: {LowerFirst(text)}",
                $"Half the season is played and you are {Ordinal(mine.Position)}, well ahead of what was asked. The board would now like you to "
                + $"{LowerFirst(text)}. You can take it or push back; if you say nothing, it stands in a week.",
                importance: Importance.Stop, data: new { card = "review" });
            return;
        }
        if (-gap >= margin && b is not { Hungry: >= 0.6 })
        {
            var drop = DropFrom(c.CompetitionId);
            var last = drop > 1 ? drop - 1 : clubs - 1;
            var to = Math.Min(league.Target + Math.Max(1, (int)Math.Round(-gap * 0.5)), last);
            if (to > league.Target)
            {
                var text = LeagueTextFor(c, league, to);
                Mark(to, text, $"{league.Detail} Lowered at the halfway point: you were {Ordinal(mine.Position)} with half the season played.",
                     "proposed");
                var made = _conn.Rows<ReviewRow>($"{ReviewColumns} WHERE club_id = @club AND season = @season", new { club, season }).First();
                ApplyReview(c, made, day, Leans(b) switch
                {
                    "develops" => "The board would rather you kept building than chased a place.",
                    "local" => "The town would rather a calm spring than a panic.",
                    _ => "The board has looked at the table and been realistic.",
                }, lowered: true);
                return;
            }
        }
        Mark(league.Target, league.Text, league.Detail, "none");
    }

    void ApplyReview(Row c, ReviewRow r, DateOnly day, string said, bool lowered = false)
    {
        var league = _conn.Rows<ObjectiveRow>($"SELECT {ObjectiveColumns} FROM career_objective WHERE id = @id AND outcome IS NULL",
            new { id = r.ObjectiveId }).FirstOrDefault();
        if (league == null)
        {
            _conn.Execute("UPDATE career_review SET status = 'withdrawn', said = 'The ask had already changed.' WHERE id = @id", new { id = r.Id });
            return;
        }
        ReplaceAsk(c, league, day, r.Target, r.Text, r.Detail, ObjectiveWeights.Must,
            lowered ? "Lowered at the halfway review." : "Raised at the halfway review.");
        _conn.Execute("UPDATE career_review SET status = 'applied', said = @said WHERE id = @id", new { id = r.Id, said });
        if (lowered)
            Send(day, "board", $"The board has lowered its sights: {LowerFirst(r.Text)}",
                $"Half the season is played, and the board has looked at the table. {said} Your league ask is now: {r.Text}.",
                importance: Importance.Stop);
    }

    /// <summary>Answers a raise put to you at the halfway review: take it, or push back.</summary>
    public string AnswerReview(bool take)
    {
        var c = Require();
        if (!Managing(c)) throw new InvalidOperationException("you have no club");
        var r = _conn.Rows<ReviewRow>($"{ReviewColumns} WHERE club_id = @club AND season = @season AND status = 'proposed'",
                    new { club = c.ClubId, season = YourSeason(c) }).FirstOrDefault()
                ?? throw new InvalidOperationException("the board has nothing on the table");
        var day = c.Date;
        var b = BoardCharacterOf(c.ClubId, YourSeason(c));
        if (take)
        {
            ApplyReview(c, r, day, "You took it on.");
            BoardBy(day, 1, $"You took on {LowerFirst(r.Text)}", "at the halfway review");
            return $"Done: {LowerFirst(r.Text)}.";
        }
        // a board that is not hungry, and trusts you, lets the old ask stand; a hungry one pushes harder
        if (b is not { Hungry: >= 0.5 } && c.BoardConfidence >= 55)
        {
            _conn.Execute("UPDATE career_review SET status = 'withdrawn', said = @said WHERE id = @id",
                new { id = r.Id, said = "Keep it as it is, then. But we will be watching." });
            return "The board lets the old ask stand.";
        }
        var said = b is { Hungry: >= 0.5 } ? "No. A club like this does not stand still when it is winning." : "No. The board has made up its mind.";
        ApplyReview(c, r, day, said);
        BoardBy(day, -1, "You pushed back at the halfway review", "the board raised its ask anyway");
        return said;
    }

    // ---- what the screen reads ----

    /// <summary>What the board insists on this season, and the halfway review as it stands.</summary>
    public BoardWatchView? BoardWatch()
    {
        var c = Require();
        if (!Managing(c)) return null;
        var season = YourSeason(c);
        var demands = _conn.Rows<DemandRow>($"{DemandColumns} WHERE club_id = @club AND season = @season ORDER BY id",
                new { club = c.ClubId, season })
            .Select(d => new DemandView(d.Kind, d.Text, d.Detail, d.Status, d.ClosedOn, d.Note)).ToList();
        var r = _conn.Rows<ReviewRow>($"{ReviewColumns} WHERE club_id = @club AND season = @season AND status <> 'none' ORDER BY id DESC",
            new { club = c.ClubId, season }).FirstOrDefault();
        var promises = _conn.Rows<(string Text, string Status, string? Note)>("""
                SELECT text, status, note FROM career_board_promise
                WHERE club_id = @club AND status IN ('agreed', 'set', 'kept', 'broken') ORDER BY id DESC
                """, new { club = c.ClubId })
            .Select(p => new BoardPromiseView(p.Text, p.Status, p.Note)).ToList();
        return new BoardWatchView(demands,
            r == null ? null : new ReviewView(r.Text, r.Detail, r.Status, r.Decides, r.Said), promises);
    }
}

/// <summary>What the board insists on this season and how it stands (open, kept, broken, dropped), the review, and promises.</summary>
public sealed record BoardWatchView(IReadOnlyList<DemandView> Demands, ReviewView? Review, IReadOnlyList<BoardPromiseView> Promises);

public sealed record DemandView(string Kind, string Text, string Detail, string Status, string? Closed, string? Note);

/// <summary>The halfway review: the league ask it would make, and whether it is proposed, applied or withdrawn.</summary>
public sealed record ReviewView(string Text, string Detail, string Status, string Decides, string? Said);

/// <summary>Something the board and you promised each other, and whether it was kept.</summary>
public sealed record BoardPromiseView(string Text, string Status, string? Note);
