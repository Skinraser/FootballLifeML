using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What the board asks of you this season, in every competition you are in.
//
// The rule this file exists for: an objective is WRITTEN DOWN, once, on the day it becomes known,
// and is never worked out again. Before this the board's demand was recomputed from the squad's
// strength every time a screen asked for it, so signing a player in January could make your own
// objective harder, and the target you were shown all season was not the one you were judged
// against at the end of it. A board that changes its mind every time you look at it is not a
// board; it is a number.
//
// So: one row per competition, written when the competition becomes yours — the league and the
// cups when the season is laid out, a European campaign the day you are entered into one — and
// read back as it was written. The one thing that may change an objective is the league itself
// changing shape: a split into championship and relegation groups makes the old whole-league
// place meaningless. That supersedes the row rather than editing it, and says why in a message,
// so the change is history you can read instead of a number that moved while you were not
// looking (docs/objectives.md).
public sealed partial class CareerGame
{
    public static class ObjectiveKinds
    {
        public const string League = "league";
        public const string Cup = "cup";
        public const string Continental = "continental";

        /// <summary>The books: what the board wants the season to do to the bank balance.</summary>
        public const string Finance = "finance";

        // what a board asks for because of what it is like (docs/board.md, CareerGame.BoardAsks)

        /// <summary>Minutes for the club's own young players.</summary>
        public const string Youth = "youth";
        /// <summary>Money from selling players.</summary>
        public const string Sales = "sales";
        /// <summary>A share of the season's minutes for players from the club's own country.</summary>
        public const string HomeGrown = "homegrown";
        /// <summary>Finishing above the club's derby rival.</summary>
        public const string Rival = "rival";
        /// <summary>The weekly wage bill kept under a figure.</summary>
        public const string Wages = "wages";
        /// <summary>The B team kept in its league (docs/b-team-plan.md).</summary>
        public const string Reserves = "reserves";
    }

    /// <summary>How hard a board presses an ask, and what meeting or missing it is worth (docs/board.md).</summary>
    public static class ObjectiveWeights
    {
        public const string Must = "must";
        public const string Should = "should";
        public const string Like = "like";

        /// <summary>
        /// A row's weight, and for a row written before weights the one it was worth then: the
        /// league the most, everything else two either way.
        /// </summary>
        public static string Of(string kind, string? weight) =>
            weight ?? (kind == ObjectiveKinds.League ? Must : Should);

        /// <summary>What meeting it adds to the board's confidence, and missing it takes off.</summary>
        public static int Worth(string weight) => weight switch { Must => 4, Like => 1, _ => 2 };
    }

    public static class ObjectiveOutcomes
    {
        public const string Met = "met";
        public const string Missed = "missed";

        /// <summary>Replaced while the season ran, because the competition changed shape under it.</summary>
        public const string Superseded = "superseded";
    }

    internal sealed record ObjectiveRow(long Id, long Season, long ClubId, string Kind, string Competition, string Name,
                                        long Target, string Text, string Detail, string SetOn, string? Reason,
                                        string? Outcome, long? Result, string? ResultText, string? ClosedOn,
                                        string? Weight = null);

    const string ObjectiveColumns =
        "id AS Id, season AS Season, club_id AS ClubId, kind AS Kind, competition AS Competition, name AS Name, " +
        "target AS Target, text AS Text, detail AS Detail, set_on AS SetOn, reason AS Reason, " +
        "outcome AS Outcome, result AS Result, result_text AS ResultText, closed_on AS ClosedOn, weight AS Weight";

    // ---- reading them ----

    /// <summary>
    /// What the board has asked of you, this season or one already played. Superseded rows come
    /// with the rest, last, so a season that changed shape can show what was asked before.
    /// </summary>
    public List<ObjectiveView> Objectives(int? of = null)
    {
        var c = Current;
        if (c?.ClubId is not { } clubId) return [];
        var season = of ?? YourSeason(c);
        if (of == null && Managing(c)) EnsureObjectives(c, c.Date);
        return _conn.Rows<ObjectiveRow>($"""
            SELECT {ObjectiveColumns} FROM career_objective WHERE season = @season AND club_id = @clubId
            ORDER BY outcome IS '{ObjectiveOutcomes.Superseded}', id
            """, new { season, clubId }).Select(ToView).ToList();
    }

    static ObjectiveView ToView(ObjectiveRow o) => new(
        o.Id, o.Kind, o.Competition, o.Name, o.Target, o.Text, o.Detail, o.SetOn, o.Reason,
        o.Outcome, o.Result, o.ResultText, ObjectiveWeights.Of(o.Kind, o.Weight));

    // ---- writing them ----

    /// <summary>
    /// Writes any objective of yours that is now known and has not been written yet, and revises
    /// the league one where the league has split under it. Idempotent and cheap: it leaves at
    /// once unless something is actually missing, so the day loop can call it every day. That is
    /// also what gives a career begun before this file its objectives, without a repair pass.
    /// </summary>
    internal void EnsureObjectives(Row c, DateOnly on)
    {
        if (!Managing(c)) return;
        var season = YourSeason(c, on);
        var have = _conn.Rows<ObjectiveRow>($"""
            SELECT {ObjectiveColumns} FROM career_objective
            WHERE season = @season AND club_id = @club AND outcome IS NOT '{ObjectiveOutcomes.Superseded}'
            """, new { season, club = c.ClubId });

        if (have.FirstOrDefault(o => o.Kind == ObjectiveKinds.League) is { } league)
        {
            // A split is the only thing that can change a league objective, and most leagues never
            // split. Asking the carry table first costs one indexed count; working out the whole
            // table to find out costs every fixture of the league, every day of the career.
            var split = _conn.ExecuteScalar<long>("""
                SELECT count(*) FROM career_phase_carry WHERE season = @season AND competition_id = @id
                """, new { season, id = c.CompetitionId }) > 0;
            if (split) ReviseLeagueObjective(c, on, league);
        }
        var opened = false;
        if (have.All(o => o.Kind != ObjectiveKinds.League))
            opened = SetLeagueObjective(c, on, season);

        SetCupObjectives(c, on, season, have);
        SetContinentalObjectives(c, on, season, have);
        SetFinanceObjective(c, on, season, have);
        // what this board asks for because of what it is like: written with the league, on the day
        // the season is laid out or you walk in, so a season already running when boards got a
        // character is left as it was asked and the next one has them (CareerGame.BoardAsks)
        if (opened)
        {
            SetBoardAsks(c, on, season);
            // and what it insists on through the season, and the sitting where you can talk the
            // asks over before a ball is kicked (CareerGame.BoardDemands, CareerGame.BoardMeeting)
            SetDemands(c, on, season);
            OpenMeeting(c, on, season);
        }

        // A competition becomes yours in the middle of a season — the day the draw puts you in
        // Europe — and an objective that arrives unannounced is the thing this file exists to
        // stop. The season's opening message already lists what was set on day one, so only what
        // came later is told here.
        if (on <= YourSeasonOpens(c, season)) return;
        var added = _conn.Rows<ObjectiveRow>($"""
            SELECT {ObjectiveColumns} FROM career_objective
            WHERE season = @season AND club_id = @club AND set_on = @on AND outcome IS NULL
              AND kind <> '{ObjectiveKinds.League}' AND id NOT IN @had
            """, new { season, club = c.ClubId, on = Iso(on), had = have.Select(o => o.Id).DefaultIfEmpty(0).ToList() });
        foreach (var o in added)
            // "The books" is a name with its article: "your objective for the books", not "your The books objective"
            Send(on, "board", o.Name.StartsWith("The ", StringComparison.Ordinal)
                    ? $"Your objective for {LowerFirst(o.Name)}: {o.Text}"
                    : $"Your {o.Name} objective: {o.Text}",
                 (o.Kind == ObjectiveKinds.Finance
                     ? "The board has said what it expects of the books this season: "
                     : $"You are in the {o.Name} this season, and the board has said what it expects of you there: ")
                 + $"{o.Text}. {o.Detail} It will be judged with the rest when the season is written up.",
                 importance: Importance.Stop,
                 data: new { card = "objectives", stage = "added", label = o.Name, transferBudget = (long?)null,
                             items = new[] { new { name = o.Name, kind = o.Kind, text = o.Text, detail = o.Detail } } });
    }

    /// <summary>Where each of these clubs stands by the strength of its side, 1 = strongest.</summary>
    Dictionary<long, int> RankByStrength(IReadOnlyCollection<long> clubs)
    {
        if (clubs.Count == 0) return [];
        var rows = _conn.Rows<(long Club, double Strength)>(
            "SELECT club_id, strength FROM career_strength WHERE club_id IN @clubs ORDER BY strength DESC",
            new { clubs });
        var ranks = rows.Select((r, i) => (r.Club, Rank: i + 1)).ToDictionary(x => x.Club, x => x.Rank);
        // a club the season has not weighed yet is read as the weakest of the field rather than
        // left out, so an objective is always written
        foreach (var club in clubs) ranks.TryAdd(club, clubs.Count);
        return ranks;
    }

    long Objective(Row c, DateOnly on, int season, string kind, string competition, string name,
                   long target, string text, string detail, string? reason = null, string? weight = null) =>
        _conn.ExecuteScalar<long>("""
            INSERT INTO career_objective (season, club_id, kind, competition, name, target, text, detail, set_on, reason, weight)
            VALUES (@season, @club, @kind, @competition, @name, @target, @text, @detail, @on, @reason, @weight)
            RETURNING id
            """, new
        {
            season, club = c.ClubId, kind, competition, name, target, text, detail, on = Iso(on), reason,
            weight = weight ?? WeightFor(kind, BoardCharacterOf(c.ClubId, season)),
        });

    /// <summary>
    /// How hard this board presses an ask of the four every club has. The league is always a Must;
    /// the books are a Must to a careful board and Would like to a backed one; the cups and Europe
    /// weigh more with a hungry one. A season with no character keeps what every ask was worth
    /// before (docs/board.md).
    /// </summary>
    static string? WeightFor(string kind, BoardCharacter? b) => kind switch
    {
        ObjectiveKinds.League => ObjectiveWeights.Must,
        _ when b == null => null,
        ObjectiveKinds.Finance => b.Careful >= 0.5 ? ObjectiveWeights.Must
                                : b.Backed >= 0.6 ? ObjectiveWeights.Like : ObjectiveWeights.Should,
        ObjectiveKinds.Cup => b.Hungry >= 0.6 ? ObjectiveWeights.Should : ObjectiveWeights.Like,
        ObjectiveKinds.Continental => b.Hungry >= 0.7 && b.Backed >= 0.4 ? ObjectiveWeights.Must : ObjectiveWeights.Should,
        _ => null,
    };

    // ---- the league ----

    /// <summary>
    /// The place the board wants, and the two sentences that say so. The place itself is still
    /// <see cref="Board.Expectation"/>'s, so a vacancy and an objective read the same club the
    /// same way; what is added here is the number, and the league's own relegation places, so a
    /// club told to stay up is told what staying up actually means in its division.
    /// <para>
    /// One thing is read on top of it: the day. A manager who takes the job part-way through a
    /// season is asked for what the club's own position and the matches left can still deliver,
    /// not for the season the board opened with (CareerGame.MidSeason). Nothing is re-based on 1
    /// July, when nothing has been played.
    /// </para>
    /// </summary>
    bool SetLeagueObjective(Row c, DateOnly on, int season)
    {
        var squads = Squads(c.CompetitionId, on);
        if (squads.Count < 2) return false;
        var clubs = squads.Count;
        var ranks = StrengthRanks(squads);
        var rank = ranks.GetValueOrDefault(c.ClubId, clubs);
        // what the board is like this season, read the day it first asks for anything, so every
        // ask written after it — the cups, the books, Europe when it comes — is weighted by it
        KeepBoardCharacter(c, c.ClubId, season, on, rank, clubs);
        _askRanks = ranks;
        var (name, target, text, why) = LeagueTarget(c.CompetitionId, rank, clubs);
        long place = target;
        string? reason = null;
        if (ArrivingMidSeason(c, on, rank, clubs, name, target, DropFrom(c.CompetitionId)) is { } here)
            (place, text, why, reason) = here;
        // a better place promised at last season's meeting for an easier one then: the board asks
        // for at least that, whatever the squad says now (CareerGame.BoardMeeting)
        else if (PromisedPlace(c.ClubId, season) is { } promised)
        {
            if (promised.Place < place)
            {
                place = promised.Place;
                text = LeagueWords((int)place, rank, clubs, name, DropFrom(c.CompetitionId)).Text;
            }
            why = $"{why} {promised.Note}";
            reason = "Promised at last season's meeting.";
            _conn.Execute("UPDATE career_board_promise SET status = 'set', closed_on = @on WHERE club_id = @club AND season = @season AND kind = 'league' AND status = 'agreed'",
                new { club = c.ClubId, season, on = Iso(on) });
        }
        Objective(c, on, season, ObjectiveKinds.League, c.CompetitionId.ToString(CultureInfo.InvariantCulture),
                  name, place, text, why, reason);
        return true;
    }

    /// <summary>The league's strength ranks as the league objective read them, for the asks written beside it.</summary>
    Dictionary<long, int>? _askRanks;

    /// <summary>
    /// The first place that goes down in a league, from its own file; 0 where the file names none
    /// and the band's own last safe place has to do.
    /// </summary>
    int DropFrom(long competitionId) =>
        WorldLeagues().FirstOrDefault(l => l.CompetitionId == competitionId)?.League
            .Relegation.SelectMany(m => m.Places).DefaultIfEmpty(0).Min() ?? 0;

    /// <summary>
    /// The place the board will ask for in a league, and how it words it, for a squad of this
    /// rank. The club chooser asks the same question, so what it promises before a career starts
    /// is word for word what the board then sets.
    /// </summary>
    internal (string League, int Target, string Text, string Why) LeagueTarget(long competitionId, int rank, int clubs)
    {
        var (target, _) = Board.Expectation(rank, clubs);
        var name = _conn.ExecuteScalar<string>("SELECT name FROM competition WHERE id = @id", new { id = competitionId })
                   ?? "your league";
        // the last safe place, where the file says how many go down; otherwise the band's own
        var drop = DropFrom(competitionId);
        if (drop > 1 && target >= drop) target = drop - 1;
        var (text, why) = LeagueWords(target, rank, clubs, name, drop);
        return (name, target, text, why);
    }

    static (string Text, string Detail) LeagueWords(int target, int rank, int clubs, string league, int drop)
    {
        var squad = $"The board reads your squad as the {Ordinal(rank)} strongest of {clubs} in the {league}.";
        if (target <= 1)
            return ("Win the league", $"{squad} Nothing else will do: they expect the title.");
        if (drop > 1 && target == drop - 1)
            return ($"Stay up — finish {Ordinal(target)} or better",
                    $"{squad} {Ordinal(drop)} and below go down, so {Ordinal(target)} is the last safe place.");
        if (target <= Math.Max(2, clubs / 5))
            return ($"Finish in the top {target}",
                    $"{squad} A side this strong is expected among the leading {target}, and the board will judge the season on it.");
        if (target <= clubs / 2)
            return ($"Finish in the top half — {Ordinal(target)} or better",
                    $"{squad} The board wants the right half of the table and no anxious spring.");
        // close enough to the drop that calling it mid-table would be flattering it
        if (drop > 1 && target >= drop - 3)
            return ($"Finish {Ordinal(target)} or better",
                    $"{squad} {Ordinal(drop)} and below go down. {Ordinal(target)} keeps you clear of it, and clear is all "
                    + "the board is asking for.");
        return ($"Finish {Ordinal(target)} or better",
                $"{squad} A quiet mid-table season is what is being asked for, well clear of trouble.");
    }

    /// <summary>
    /// A league that has split into groups has made its old objective unanswerable: a place in a
    /// table nobody plays any more. The board asks again, for the group you are actually in, and
    /// says so. The old row is kept, superseded, so the season's history still shows what was
    /// asked in August.
    /// </summary>
    void ReviseLeagueObjective(Row c, DateOnly on, ObjectiveRow league)
    {
        var table = Table(c.CompetitionId);
        var mine = table.FirstOrDefault(r => r.ClubId == c.ClubId);
        if (mine?.Group is not { Length: > 0 } group) return;
        var inGroup = table.Where(r => r.Group == group).ToList();
        if (inGroup.Count < 2 || inGroup.Count >= table.Count) return;
        // already asked for this group
        if (league.Reason != null && league.Reason.Contains(group, StringComparison.Ordinal)) return;

        var rank = RankByStrength(inGroup.Select(r => r.ClubId).ToList()).GetValueOrDefault(c.ClubId, inGroup.Count);
        var (target, _) = Board.Expectation(rank, inGroup.Count);
        var squad = $"Of the {inGroup.Count} in the {group} the board reads yours as the {Ordinal(rank)} strongest.";
        var text = target <= 1 ? $"Win the {group}" : $"Finish {Ordinal(target)} or better in the {group}";
        var reason = $"The league has split, and the {group} is where your season is now decided.";
        _conn.Execute($"UPDATE career_objective SET outcome = '{ObjectiveOutcomes.Superseded}', closed_on = @on WHERE id = @id",
            new { id = league.Id, on = Iso(on) });
        Objective(c, on, (int)league.Season, ObjectiveKinds.League, league.Competition, league.Name, target, text,
                  $"{squad} {reason}", reason);
        Send(on, "board", $"The board has asked again: {LowerFirst(text)}",
             $"{reason} Your old objective — {LowerFirst(league.Text)} — was a place in a table that is no longer "
             + $"played, so the board has put a new one to you: {text}. {squad}", importance: Importance.Stop,
             data: new { card = "objectives", stage = "revised", label = league.Name, transferBudget = (long?)null, was = league.Text,
                         items = new[] { new { name = league.Name, kind = ObjectiveKinds.League, text, detail = $"{squad} {reason}" } } });
    }

    // ---- the books ----

    /// <summary>
    /// What the board wants the season to do to the bank balance. A club has one of these
    /// whatever else it is doing, and what is asked for comes from where the club actually
    /// stands: one that cannot pay its wages is told to put money back, one with a season's
    /// income in the bank is told what it may lose, and everybody in between is told to break
    /// even. It is judged on the season's own ledger — what came in against what went out —
    /// rather than on the balance, so a club that began the year in the red is not asked to
    /// climb out of it in one go (docs/objectives.md).
    /// </summary>
    /// <summary>
    /// How far out of pocket still counts as breaking even. A gate that moves with the crowd makes
    /// an exact zero a knife edge: a club can do everything right and finish a few hundred euros
    /// down because it rained in March (docs/fans.md).
    /// </summary>
    const double BooksTolerance = 0.015;

    void SetFinanceObjective(Row c, DateOnly on, int season, List<ObjectiveRow> have)
    {
        if (have.Any(o => o.Kind == ObjectiveKinds.Finance)) return;
        var f = Finance(c.ClubId);
        // the reckoning the board sets its number against was built on a flat gate. It is a crowd
        // now, so the board reckons on the one it is actually going to get (docs/fans.md)
        var gate = ExpectedGate(c.ClubId, f.Income.Gate);
        var income = f.Income.Total - f.Income.Gate + gate;
        if (income <= 0) return;
        // three months of wages is the mark: a club that could not pay them out of the bank is a
        // club whose board is thinking about money rather than about football
        var thin = f.Balance < 0 || f.Balance < f.WageBill * 13;
        var rich = f.Balance > income;
        var (target, text, detail) = thin
            ? (Economy.Round(income * 0.05),
               $"Put €{Money(Economy.Round(income * 0.05))} back in the bank",
               $"There is €{Money(f.Balance)} in the bank against a wage bill of €{Money(f.WageBill)} a week. "
               + "The board wants the season to end better off than it began, and has put a number on it.")
            : rich
                ? (-Economy.Round(income * 0.10),
                   $"Lose no more than €{Money(Economy.Round(income * 0.10))} over the season",
                   $"There is €{Money(f.Balance)} in the bank and the board is not afraid to spend it. "
                   + "It is not willing to see all of it go in one season, though, and has said how much it will wear.")
                : (-Economy.Round(income * BooksTolerance), "Break even",
                   $"The board wants the season's income — about €{Money(income)} — to cover the season's spending. "
                   + $"A season is never to the euro, so anything inside €{Money(Economy.Round(income * BooksTolerance))} "
                   + "counts as level; finish further out of pocket and they will want to know why.");
        Objective(c, on, season, ObjectiveKinds.Finance, "books", "The books", target, text, detail);
    }

    /// <summary>What the season has done to the books so far: everything in, less everything out.</summary>
    (long? Reached, string What) FinanceReached(long club)
    {
        var ledger = Finance(club).Season;
        var profit = ledger.Profit;
        return (profit, profit >= 0
            ? $"finished the season €{Money(profit)} up"
            : $"finished the season €{Money(-profit)} down");
    }

    // ---- the cups ----

    void SetCupObjectives(Row c, DateOnly on, int season, List<ObjectiveRow> have)
    {
        var entered = _conn.Rows<string>(
            "SELECT DISTINCT cup FROM career_cup_entry WHERE season = @season AND club_id = @club",
            new { season, club = c.ClubId });
        if (entered.Count == 0) return;
        var cups = AllCups();
        foreach (var id in entered)
        {
            if (have.Any(o => o.Kind == ObjectiveKinds.Cup && o.Competition == id)) continue;
            if (cups.FirstOrDefault(w => w.Cup.Id == id)?.Cup is not { Rounds.Count: > 0 } cup) continue;
            var field = CupFields(season, cup);
            var clubs = _conn.Rows<long>("SELECT club_id FROM career_cup_entry WHERE season = @season AND cup = @cup",
                new { season, cup = id });
            if (clubs.Count < 2) continue;
            var rank = RankByStrength(clubs).GetValueOrDefault(c.ClubId, clubs.Count);
            // the round you come in at: a club with a bye into a later round has those behind it
            var entry = _conn.ExecuteScalar<string?>(
                "SELECT round FROM career_cup_entry WHERE season = @season AND cup = @cup AND club_id = @club",
                new { season, cup = id, club = c.ClubId });
            var firstPlayed = Math.Max(0, cup.Rounds.FindIndex(r => r.Id == entry));
            // a super cup is one match, so there is no round to aim for: the only thing that can
            // be asked is the trophy, and the only thing worth saying is who you are playing
            var (index, text, detail) = cup.Rounds.Count == 1
                ? (1, $"Win the {cup.Name}",
                   $"One match, against {ClubName(clubs.First(x => x != c.ClubId))}, for a trophy the board would "
                   + $"like in the cabinet. {(rank == 1 ? "You are the stronger side." : "You are the underdog.")}")
                : RoundWanted(cup.Rounds.Select(r => r.Name).ToList(), field, rank, clubs.Count, cup.Name, firstPlayed);
            Objective(c, on, season, ObjectiveKinds.Cup, id, cup.Name, index, text, detail);
        }
    }

    /// <summary>
    /// How many clubs each round of a cup holds: the winners of the round before, plus whoever
    /// enters at this one. The files say who enters where, so this is the real shape of the cup
    /// rather than a power of two guessed from its length.
    /// </summary>
    List<int> CupFields(int season, CupStructure cup)
    {
        var entrants = _conn.Rows<(string Round, long Count)>(
            "SELECT round, count(*) FROM career_cup_entry WHERE season = @season AND cup = @cup GROUP BY round",
            new { season, cup = cup.Id }).ToDictionary(r => r.Round, r => (int)r.Count, StringComparer.OrdinalIgnoreCase);
        var fields = new List<int>();
        var through = 0;
        foreach (var round in cup.Rounds)
        {
            var field = through + entrants.GetValueOrDefault(round.Id, 0);
            fields.Add(field);
            through = field / 2;
        }
        return fields;
    }

    // ---- Europe ----

    void SetContinentalObjectives(Row c, DateOnly on, int season, List<ObjectiveRow> have)
    {
        // an edition is the calendar year its first stage falls in, so a season meets this year's
        // and next year's: both are read, and each is only written once
        var editions = _conn.Rows<(long Edition, string Competition, string Stage)>("""
            SELECT edition, competition, stage FROM career_cont_entry WHERE club_id = @club AND edition IN @years
            """, new { club = c.ClubId, years = new[] { season, season + 1 } });
        if (editions.Count == 0) return;
        var all = ContinentalCompetitions().ToList();
        // one row a competition, not one a stage or a year. A club collects an entry row for every
        // stage it reaches, and the same competition can show up under this season's edition and
        // next season's at once, so both are folded down to the earliest stage of the first edition.
        var written = have.Where(o => o.Kind == ObjectiveKinds.Continental).Select(o => o.Competition).ToHashSet();
        foreach (var group in editions.GroupBy(e => e.Competition).OrderBy(g => g.Min(e => e.Edition)))
        {
            var competitionId = group.Key;
            var found = all.FirstOrDefault(x => x.Competition.Id == competitionId);
            if (found.Competition is not { Stages.Count: > 0 } competition) continue;
            var key = $"{found.Body.Id}/{competitionId}";
            if (!written.Add(key)) continue;
            var edition = group.Min(e => e.Edition);
            // where you came in, which is the first of the stages you have a place in
            var from = group.Where(e => e.Edition == edition)
                .Select(e => competition.Stages.FindIndex(s => s.Id == e.Stage))
                .Where(i => i >= 0).DefaultIfEmpty(0).Min();
            var clubs = _conn.Rows<long>(
                "SELECT DISTINCT club_id FROM career_cont_entry WHERE edition = @edition AND competition = @competition",
                new { edition, competition = competitionId });
            if (clubs.Count < 2) continue;
            var rank = RankByStrength(clubs).GetValueOrDefault(c.ClubId, clubs.Count);
            // the stages from where you come in, sized as the file sizes them
            var names = competition.Stages.Skip(from).Select(s => s.Name).ToList();
            var fields = competition.Stages.Skip(from).Select(s => s.Clubs ?? 0).ToList();
            var (index, text, detail) = RoundWanted(names, fields, rank, clubs.Count, competition.Name);
            Objective(c, on, season, ObjectiveKinds.Continental, key, competition.Name, from + index, text, detail);
        }
    }

    // ---- how far a knockout expects you to go ----

    /// <summary>
    /// The round a club of this standing is expected to reach: the last one whose field still
    /// holds twice its rank, which is what seeding really says — the strongest of the field is
    /// expected in the final, the second and third in the semis, and so on down. A round whose
    /// size the file does not give is passed over as a target rather than guessed at.
    /// </summary>
    /// <param name="firstPlayed">The round the club comes in at. The target is always past it: a
    /// board asking you to reach the round you have already been put in asks for nothing.</param>
    static (int Index, string Text, string Detail) RoundWanted(List<string> rounds, List<int> fields, int rank, int entrants,
                                                               string competition, int firstPlayed = 0)
    {
        var want = 0;
        for (var i = 0; i < rounds.Count; i++)
            if (i < fields.Count && fields[i] > 0 && fields[i] >= rank * 2)
                want = i;
        // nothing sized, or a field that never holds you: survive the first round you play
        if (want == 0 && (fields.All(f => f <= 0) || rank * 2 > fields.DefaultIfEmpty(0).Max()))
            want = Math.Min(1, rounds.Count - 1);
        // past the round you come in at; a European draw lists each round once a path (the
        // champions' and the league's), so the next round is the next one with another name
        var next = Enumerable.Range(firstPlayed + 1, Math.Max(0, rounds.Count - firstPlayed - 1))
            .FirstOrDefault(i => rounds[i] != rounds[firstPlayed], rounds.Count - 1);
        want = Math.Max(want, next);
        var name = rounds[want];
        var standing = $"You are the {Ordinal(rank)} strongest of the {entrants} in the {competition}.";
        // winning is ONE PAST the last round, not the last round itself: a club that loses the
        // final has played every round there is, so "reached the last round" cannot mean the
        // trophy. CupReached and ContinentalReached count a win the same way.
        return want == rounds.Count - 1
            ? (want + 1, $"Win the {competition}", $"{standing} The board expects the trophy.")
            : (want, $"Reach the {name.ToLowerInvariant()}", $"{standing} The board expects you to go at least that far.");
    }

    // ---- judging them ----

    /// <summary>
    /// Marks every open objective met or missed, on the day the season is written up. The league
    /// one is judged on the place it actually asked for — the whole league's, or the group's where
    /// the league split and the board asked again — so the answer is to the question that was put.
    /// </summary>
    internal HashSet<long> JudgeObjectives(Row c, DateOnly day, int season, int leaguePlace)
    {
        var closed = new HashSet<long>();
        var open = _conn.Rows<ObjectiveRow>($"""
            SELECT {ObjectiveColumns} FROM career_objective
            WHERE season = @season AND club_id = @club AND outcome IS NULL
            """, new { season, club = c.ClubId });
        // what the board insisted on and was never broken was kept (CareerGame.BoardDemands)
        KeepDemands(c, day, season);
        // and the time promised when you took the job has run (CareerGame.JobPromises)
        KeepTimePromises(c, day, season);
        if (open.Count == 0) return closed;
        foreach (var o in open)
        {
            var (answer, what) = o.Kind switch
            {
                ObjectiveKinds.League => ((long?)leaguePlace, $"finished {Ordinal(leaguePlace)}"),
                ObjectiveKinds.Cup => CupReached(season, o.Competition, c.ClubId),
                ObjectiveKinds.Finance => FinanceReached(c.ClubId),
                ObjectiveKinds.Continental => ContinentalReached(season, o.Competition, c.ClubId),
                _ => AskReached(c, season, o),
            };
            // null is "nothing to judge on" — a cup whose file has gone, or a competition the
            // club never played a match in. A number is always a real answer, and it has to be
            // able to be zero (out in the first round) or below it (a season spent losing money).
            if (answer is not { } reached) continue;
            // a European run is not over because your league's season is: a calendar-year league
            // writes its season up in December, with the league phase still being played and the
            // knockouts in February. It is judged when the run ends (JudgeLateObjectives)
            if (o.Kind == ObjectiveKinds.Continental && StillInContinental(season, o.Competition, c.ClubId)) continue;
            // a league is met by finishing at or above the place; a knockout by reaching the round;
            // the asks a board's character makes each say which way they are met (AskMet)
            var met = o.Kind switch
            {
                ObjectiveKinds.League => reached <= o.Target,
                ObjectiveKinds.Cup or ObjectiveKinds.Continental or ObjectiveKinds.Finance => reached >= o.Target,
                _ => AskMet(o, reached),
            };
            _conn.Execute("""
                UPDATE career_objective SET outcome = @outcome, result = @result, result_text = @text, closed_on = @day
                WHERE id = @id
                """, new
            {
                id = o.Id, outcome = met ? ObjectiveOutcomes.Met : ObjectiveOutcomes.Missed,
                result = reached, text = what, day = Iso(day),
            });
            closed.Add(o.Id);
        }
        return closed;
    }

    /// <summary>
    /// Whether a club's run in a domestic cup is still going: it has a tie not yet decided, or it
    /// won its last tie and that was not the final. Out of it, or holding the trophy, it is over.
    /// A club with no tie yet (it comes in at a later round) has not started, so it is still going.
    /// </summary>
    internal bool StillInCup(int season, string cup, long club)
    {
        var def = AllCups().FirstOrDefault(w => w.Cup.Id == cup)?.Cup;
        if (def is not { Rounds.Count: > 0 }) return false;
        var ties = _conn.Rows<(long Round, long? Winner)>("""
            SELECT round_no, winner_club_id FROM career_cup_tie
            WHERE season = @season AND cup = @cup AND (home_club_id = @club OR away_club_id = @club)
            ORDER BY round_no DESC
            """, new { season, cup, club });
        if (ties.Count == 0) return true;
        if (ties.Any(t => t.Winner == null)) return true;
        var last = ties[0];
        return last.Winner == club && last.Round < def.Rounds.Count - 1;
    }

    /// <summary>
    /// The round of a cup a club got to, as an ordinal, and what to call it; −1 for nothing.
    /// Winning it is one past the last round, because a club that LOSES the final has reached
    /// the last round too and the two must not read the same.
    /// </summary>
    internal (long? Reached, string What) CupReached(int season, string cup, long club)
    {
        var def = AllCups().FirstOrDefault(w => w.Cup.Id == cup)?.Cup;
        if (def is not { Rounds.Count: > 0 }) return (null, "");
        var won = _conn.ExecuteScalar<long?>(
            "SELECT club_id FROM career_cup_won WHERE season = @season AND cup = @cup", new { season, cup });
        if (won == club) return (def.Rounds.Count, $"won the {def.Name}");
        // The furthest tie you actually played, and what became of it. career_cup_won is not
        // enough on its own: it is written when the SEASON is recorded, which happens after the
        // season has been judged, so on the day a "win it" objective is marked the table is still
        // empty and the final itself is the only thing that knows who lifted the cup.
        var last = _conn.Rows<(long Round, long? Winner)>("""
            SELECT round_no, winner_club_id FROM career_cup_tie
            WHERE season = @season AND cup = @cup AND (home_club_id = @club OR away_club_id = @club)
              AND (home_goals IS NOT NULL OR away_club_id IS NULL)
            ORDER BY round_no DESC LIMIT 1
            """, new { season, cup, club });
        if (last.Count == 0) return (null, "");
        var index = Math.Clamp((int)last[0].Round, 0, def.Rounds.Count - 1);
        if (index == def.Rounds.Count - 1 && last[0].Winner == club) return (def.Rounds.Count, $"won the {def.Name}");
        // a one-match cup (a super cup) has no round to go out in: you lost it
        if (def.Rounds.Count == 1) return (index, $"lost the {def.Name}");
        // the round you went out in is the round you reached; going through the last one is the win
        return (index, $"went out in the {InSentence(def.Rounds[index].Name)}");
    }

    /// <summary>"Win the Ukrainian Super Cup" → "win the Ukrainian Super Cup": only the opening capital goes.</summary>
    static string LowerFirst(string s) => s.Length == 0 ? s : char.ToLowerInvariant(s[0]) + s[1..];
    static string UpperFirst(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>The same for a European campaign, over the stages its file names.</summary>
    internal (long? Reached, string What) ContinentalReached(int season, string key, long club)
    {
        var competitionId = key.Contains('/') ? key[(key.IndexOf('/') + 1)..] : key;
        var found = ContinentalCompetitions().FirstOrDefault(x => x.Competition.Id == competitionId);
        if (found.Competition is not { Stages.Count: > 0 } competition) return (null, "");
        var editions = new[] { season, season + 1 };
        var won = _conn.ExecuteScalar<long?>(
            "SELECT club_id FROM career_cont_won WHERE competition = @competition AND edition IN @editions",
            new { competition = competitionId, editions });
        if (won == club) return (competition.Stages.Count, $"won the {competition.Name}");
        var stages = _conn.Rows<string>("""
            SELECT DISTINCT stage FROM career_cont_match
            WHERE competition = @competition AND edition IN @editions
              AND (home_club_id = @club OR away_club_id = @club) AND home_goals IS NOT NULL
            """, new { competition = competitionId, editions, club });
        if (stages.Count == 0) return (null, "");
        var index = stages.Select(s => competition.Stages.FindIndex(x => x.Id == s)).DefaultIfEmpty(-1).Max();
        if (index < 0) return (null, "");
        return (index, $"went out in the {InSentence(competition.Stages[index].Name)}");
    }

    /// <summary>
    /// Whether a club's run in a European competition is still going: it has a match to play, or a
    /// stage it has been entered into and not yet played, or it has played the last stage it reached
    /// and the next one has not been drawn yet. It is over once the edition has a winner, or a stage
    /// after the furthest it reached has been drawn without it — never on a guess in between, so a
    /// run waiting for a draw is never called finished.
    /// </summary>
    internal bool StillInContinental(int season, string key, long club)
    {
        var competitionId = key.Contains('/') ? key[(key.IndexOf('/') + 1)..] : key;
        var found = ContinentalCompetitions().FirstOrDefault(x => x.Competition.Id == competitionId);
        if (found.Competition is not { Stages.Count: > 0 } competition) return false;
        var editions = new[] { season, season + 1 };
        var args = new { competition = competitionId, editions, club };
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_cont_won WHERE competition = @competition AND edition IN @editions", args) > 0)
            return false;
        if (_conn.ExecuteScalar<long>("""
                SELECT count(*) FROM career_cont_match
                WHERE competition = @competition AND edition IN @editions AND (home_club_id = @club OR away_club_id = @club)
                  AND home_goals IS NULL
                """, args) > 0) return true;
        var reached = _conn.Rows<string>("""
                SELECT stage FROM career_cont_match
                WHERE competition = @competition AND edition IN @editions AND (home_club_id = @club OR away_club_id = @club)
                UNION SELECT stage FROM career_cont_entry WHERE competition = @competition AND edition IN @editions AND club_id = @club
                """, args)
            .Select(st => competition.Stages.FindIndex(x => x.Id == st)).Where(i => i >= 0).ToList();
        if (reached.Count == 0) return false;
        // entered into a stage that has not been drawn yet
        var drawn = _conn.Rows<string>("SELECT stage FROM career_cont_drawn WHERE competition = @competition AND edition IN @editions", args)
            .ToHashSet(StringComparer.Ordinal);
        var furthest = reached.Max();
        if (!drawn.Contains(competition.Stages[furthest].Id)) return true;
        if (furthest == competition.Stages.Count - 1) return false;
        // a later stage drawn without you is the end of the run; none drawn yet, and you wait for it
        return !Enumerable.Range(furthest + 1, competition.Stages.Count - furthest - 1).Any(i => drawn.Contains(competition.Stages[i].Id));
    }

    /// <summary>
    /// Judges a cup or European objective the day the run ends — knocked out, or the trophy lifted —
    /// rather than waiting for the season's write-up, and tells you what the board made of it. The
    /// write-up then lists it without moving the board for it again (ObjectiveVerdict). A European
    /// run that outlived its season's write-up is judged the same way; one that somehow never ends is
    /// judged as it stands once its season is two behind.
    /// </summary>
    internal void JudgeLateObjectives(DateOnly day)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return;
        var now = YourSeason(c);
        // a run marked missed at a write-up while it was still going (before the write-up waited for
        // it): opened again, and what the miss cost with the board given back, to be judged properly
        foreach (var early in _conn.Rows<ObjectiveRow>($"""
                     SELECT {ObjectiveColumns} FROM career_objective
                     WHERE club_id = @club AND kind = '{ObjectiveKinds.Continental}' AND outcome = '{ObjectiveOutcomes.Missed}'
                       AND season >= @since
                     """, new { club, since = now - 1 }))
        {
            if (!StillInContinental((int)early.Season, early.Competition, club)) continue;
            _conn.Execute("UPDATE career_objective SET outcome = NULL, result = NULL, result_text = NULL, closed_on = NULL WHERE id = @id",
                new { id = early.Id });
            BoardBy(day, ObjectiveWeights.Worth(ObjectiveWeights.Of(early.Kind, early.Weight)), $"The {early.Name} run is still going",
                "judged too early; the board will judge it when the run ends");
        }
        // between jobs there is no board to answer to; the open rows of a club you left stay as they are
        if (!Managing(c)) return;
        var open = _conn.Rows<ObjectiveRow>($"""
            SELECT {ObjectiveColumns} FROM career_objective
            WHERE club_id = @club AND kind IN ('{ObjectiveKinds.Cup}', '{ObjectiveKinds.Continental}') AND outcome IS NULL
              AND (season >= @since OR season IN (SELECT season FROM career_season WHERE club_id = @club))
            """, new { club, since = now - 1 });
        if (open.Count == 0) return;
        foreach (var o in open)
        {
            var cup = o.Kind == ObjectiveKinds.Cup;
            var going = cup ? StillInCup((int)o.Season, o.Competition, club) : StillInContinental((int)o.Season, o.Competition, club);
            // a run still going waits; a European one a season behind waits too, a cup one is the write-up's
            if (going && (cup || o.Season >= now - 1)) continue;
            var (answer, what) = cup ? CupReached((int)o.Season, o.Competition, club) : ContinentalReached((int)o.Season, o.Competition, club);
            if (answer is not { } reached) continue;
            var met = reached >= o.Target;
            _conn.Execute("""
                UPDATE career_objective SET outcome = @outcome, result = @reached, result_text = @what, closed_on = @day WHERE id = @id
                """, new { id = o.Id, outcome = met ? ObjectiveOutcomes.Met : ObjectiveOutcomes.Missed, reached, what, day = Iso(day) });
            // the weight it was asked with, as the season's write-up gives each objective beyond the league
            var worth = ObjectiveWeights.Worth(ObjectiveWeights.Of(o.Kind, o.Weight));
            BoardBy(day, met ? worth : -worth, $"{o.Text}: {(met ? "met" : "missed")}", $"{o.Name}: you {what}");
            Send(day, "board", $"The board on the {o.Name}",
                $"{o.Text}: {(met ? "met" : "missed")} — you {what}. "
                + (met ? "The board is pleased with the run." : "The board had hoped for more from the run."),
                importance: Importance.Normal);
        }
    }

    /// <summary>What the board makes of a season's objectives beyond the league: a line, and a nudge.</summary>
    /// <paramref name="judgedNow"/> are the ones the write-up itself closed: only they move the board
    /// here, since a run judged the day it ended (JudgeLateObjectives) already moved it then.
    internal (string Line, int Confidence) ObjectiveVerdict(Row c, int season, int confidence, IReadOnlySet<long> judgedNow)
    {
        var judged = _conn.Rows<ObjectiveRow>($"""
            SELECT {ObjectiveColumns} FROM career_objective
            WHERE season = @season AND club_id = @club AND kind <> '{ObjectiveKinds.League}'
              AND outcome IN ('{ObjectiveOutcomes.Met}', '{ObjectiveOutcomes.Missed}')
            ORDER BY id
            """, new { season, club = c.ClubId });
        // a European run still going is left for the day it ends, and the write-up says so
        var waiting = _conn.Rows<string>($"""
            SELECT name FROM career_objective
            WHERE season = @season AND club_id = @club AND kind = '{ObjectiveKinds.Continental}' AND outcome IS NULL
            ORDER BY id
            """, new { season, club = c.ClubId });
        var still = waiting.Count == 0 ? ""
            : $" The {string.Join(" and the ", waiting)} {(waiting.Count == 1 ? "is" : "are")} still being played: the board will judge {(waiting.Count == 1 ? "it" : "them")} when your run ends.";
        if (judged.Count == 0) return (still, confidence);
        // each moves the board by the weight it was asked with: a Must four, a Should two, a Would
        // like one. The league is judged on its own, bigger scale: a season is still its table
        var moved = Math.Clamp(confidence + judged.Where(o => judgedNow.Contains(o.Id)).Sum(o =>
            (o.Outcome == ObjectiveOutcomes.Met ? 1 : -1) * ObjectiveWeights.Worth(ObjectiveWeights.Of(o.Kind, o.Weight))), 0, 100);
        var parts = judged.Select(o =>
            $"{o.Name}: {LowerFirst(o.Text)} — {(o.Outcome == ObjectiveOutcomes.Met ? "met" : "missed")}, you {o.ResultText}");
        return ($" Beyond the league — {string.Join("; ", parts)}.{still}", moved);
    }
}

/// <summary>
/// One thing the board asked of you this season, as it was asked. <paramref name="Outcome"/> is
/// null while the season runs, then met, missed, or superseded where the competition changed
/// shape under it and the board asked again.
/// </summary>
/// <paramref name="Weight"/> is how hard the board presses it — must, should or like — and decides what
/// meeting or missing it is worth (docs/board.md).
public sealed record ObjectiveView(long Id, string Kind, string Competition, string Name, long Target, string Text,
                                   string Detail, string SetOn, string? Reason, string? Outcome, long? Result,
                                   string? ResultText, string Weight);
