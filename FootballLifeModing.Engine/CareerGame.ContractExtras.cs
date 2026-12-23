using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// The role and the release clause in a contract (docs/transfer-deals-plan.md, 1.4, 1.5 and 5).
//
// You promise a player a place in the side and may write him a fee any club can have him for; both
// change what he asks (Sim/ContractAsk.cs). The place, when it is better than his level gives him, is
// a promise judged at the half-way points of the season on his recent run of matches. The clause works
// both ways: a club that wants your man and has the money pays it, you cannot say no, and he decides
// the next day. And when a man of yours who is better than the side has a year or less left, the
// bigger clubs that could take him are named to you, once.

/// <summary>What a man asks with the role and clause you have set, for the popup as you change them.</summary>
/// <param name="Ask">What he asks a week with both.</param>
/// <param name="Plain">What he asks for the place his level gives him, and no clause.</param>
/// <param name="Place">The place he sees himself in.</param>
/// <param name="RoleBy">What the role changes, below nothing when he asks less.</param>
/// <param name="ClauseBy">What the clause changes.</param>
/// <param name="Promise">Whether the role is better than his place, and so a promise he will hold you to.</param>
/// <param name="Room">What your wage budget has left a week, without what he is on now.</param>
/// <param name="RoomAll">Your whole wage budget.</param>
public sealed record ContractAskView(long Ask, long Plain, string Place, long RoleBy, long ClauseBy, bool Promise, long Room, long RoomAll);

public sealed partial class CareerGame
{
    // ---- what he asks ----

    /// <summary>What the role and the clause do to what he asks: 1 where they change nothing.</summary>
    double AskFactor(PlayerCard p, ContractExtras? extras, DateOnly d)
    {
        var (role, clause) = AskMoves(p, extras, d);
        return 1 + role + clause;
    }

    (double Role, double Clause) AskMoves(PlayerCard p, ContractExtras? extras, DateOnly d)
    {
        if (extras == null || p.Terms is not { } terms || MyClub(Require()) is not { } mine) return (0, 0);
        var who = PersonOf(p.Id);
        var role = extras.Role == null ? 0 : ContractAsk.ForRole(who, terms.Status, extras.Role);
        var clause = extras.Clause == null ? 0
            : ContractAsk.ForClause(who, p.Value, extras.Clause, p.Level - (ElevenOf(mine, d) ?? ClubStrength(mine)));
        return (role, clause);
    }

    public ContractAskView CountContract(long playerId, ContractExtras extras)
    {
        extras.Check();
        var c = Require();
        var mine = AtWork(c);
        var p = Player(playerId);
        var terms = p.Terms ?? throw new InvalidOperationException($"{p.Name} has retired");
        var plain = TalkOn(TalkKinds.Contract, playerId) is { } t ? t.Wants ?? t.Asking : terms.Wage;
        var (role, clause) = AskMoves(p, extras, c.Date);
        var ask = role == 0 && clause == 0 ? plain : Economy.Round(plain * (1 + role + clause));
        // nobody joins beneath the least your club pays, whatever else is in his contract
        if (!p.Yours) ask = Math.Max(ask, PayScale(mine).Floor(p.Value));
        var money = Finance(mine);
        var room = money.WageBudget - money.WageBill - (p.Yours ? -(p.Contract?.Wage ?? 0) : Pending(mine).Wages);
        return new ContractAskView(ask, plain, terms.Status, (long)Math.Round(plain * role), (long)Math.Round(plain * clause),
            extras.Role != null && ContractAsk.Steps(terms.Status, extras.Role) > 0, room, money.WageBudget);
    }

    /// <summary>A talk about wages, said in what he asks with the role and clause beside it.</summary>
    static NegotiationView WithTerms(NegotiationView v, double factor) => factor == 1 ? v : v with
    {
        Wants = Economy.Round(v.Wants * factor), Opening = Economy.Round(v.Opening * factor),
        Offered = v.Offered is { } o ? Economy.Round(o * factor) : null,
    };

    void KeepExtras(string of, long id, ContractExtras? x, SqliteTransaction? tx = null)
    {
        _conn.Execute("DELETE FROM career_deal_terms WHERE of = @of AND ref_id = @id", new { of, id }, tx);
        if (x != null)
            _conn.Execute("INSERT INTO career_deal_terms (of, ref_id, terms) VALUES (@of, @id, @terms)",
                new { of, id, terms = JsonSerializer.Serialize(x, TermsJson) }, tx);
    }

    ContractExtras? ExtrasKept(string of, long id) =>
        _conn.ExecuteScalar<string?>("SELECT terms FROM career_deal_terms WHERE of = @of AND ref_id = @id", new { of, id }) is { } json
            ? JsonSerializer.Deserialize<ContractExtras>(json, TermsJson) : null;

    /// <summary>A club's best side with everybody fit and in ordinary form, as its players see it; null without eleven men.</summary>
    double? ElevenOf(long club, DateOnly d)
    {
        var squad = Squad(club, d);
        return squad.Count < 11 ? null : Selection.BestEleven(Formations.ByName(ShapeOf(club)),
            squad.Select(x => x with { Available = true, Fitness = 100, Form = 6.5, Morale = Sim.Morale.Settled }).ToList()).Strength;
    }

    // ---- the role as a promise ----

    /// <summary>How long a promised place has to be there before anybody judges it.</summary>
    const int RoleLeast = 90;

    /// <summary>
    /// He has signed for a place better than his level gives him: written down, to be judged at the
    /// next half-way point of a season he has had time to play in. The same place as before leaves
    /// the promise he already has; a lesser one ends it.
    /// </summary>
    void PromiseRole(long playerId, string natural, string? promised, DateOnly d)
    {
        if (promised == null) return;
        var steps = ContractAsk.Steps(natural, promised);
        if (steps == 0) return;
        _conn.Execute("DELETE FROM career_promise WHERE player_id = @playerId AND kind = @kind AND status = @open",
            new { playerId, kind = PromiseKinds.Role, open = PromiseStatus.Open });
        if (steps < 0) return;
        _conn.Execute("INSERT INTO career_promise (player_id, kind, made, due, status, detail) VALUES (@playerId, @kind, @made, @due, @open, @detail)",
            new { playerId, kind = PromiseKinds.Role, made = Iso(d), due = Iso(RoleJudged(d)), open = PromiseStatus.Open,
                  detail = promised switch
                  {
                      SquadStatus.Key => "a key player's place", SquadStatus.Regular => "a first-team place", _ => "a place in the rotation",
                  } });
    }

    /// <summary>The first half-way point or season's end that leaves him <see cref="RoleLeast"/> days to play.</summary>
    DateOnly RoleJudged(DateOnly d)
    {
        var from = d.AddDays(RoleLeast);
        var calendar = MyClub(Require()) is { } mine && OnCalendarYear(mine);
        var points = Enumerable.Range(d.Year, 3).SelectMany(y => calendar
            ? new[] { new DateOnly(y, 7, 1), new DateOnly(y, 11, 15) } : [new DateOnly(y, 1, 1), new DateOnly(y, 5, 15)]);
        return points.First(x => x >= from);
    }

    /// <summary>
    /// The share of the matches he goes by when he weighs staying: what he has played, and, promised a
    /// better place, most of the way to it — less from a manager who has broken more promises than he kept.
    /// </summary>
    double Believed(long playerId, string? role, double played)
    {
        if (role == null || Player(playerId).Terms is not { } terms || ContractAsk.Steps(terms.Status, role) <= 0) return played;
        var (kept, broken) = _conn.Rows<(long, long)>("""
            SELECT coalesce(sum(status = 'kept'), 0), coalesce(sum(status = 'broken'), 0) FROM career_promise
            """).First();
        var share = Morale.Expected(role);
        return share <= played ? played : played + (share - played) * (broken > kept ? 0.3 : 0.75);
    }

    // ---- bigger clubs circling ----

    /// <summary>A club is bigger than yours when its side is this much better.</summary>
    const double BiggerBy = 2;

    /// <summary>
    /// The clubs bigger than yours that could take one of yours as it is: his level is one they play,
    /// they have a place for him and the money for his fee. The biggest first.
    /// </summary>
    /// <param name="free">He comes at the end of his contract, and nobody has to pay for him.</param>
    internal List<(long Club, bool Starts)> Interest(long playerId, DateOnly d, int most = 1, bool free = false)
    {
        if (MyClub(Require()) is not { } mine) return [];
        var level = LevelOf(playerId);
        var fee = free ? 0 : FeeValue(Economy.Value(level, AgeOf(playerId, d)), ContractOf(playerId)?.Ends, d);
        var position = PositionOf(playerId);
        var able = _conn.Rows<long>("""
            SELECT s.club_id FROM career_strength s JOIN career_club k ON k.club_id = s.club_id JOIN club cl ON cl.id = s.club_id
            WHERE s.strength >= @least AND s.strength BETWEEN @level - 5 AND @level + 3 AND s.club_id <> @mine AND k.transfer_budget >= @fee
              AND cl.kind = 0 AND cl.parent_club_id IS NULL AND cl.competition_id IS NOT NULL
            ORDER BY s.strength DESC, s.club_id LIMIT @look
            """, new { level, mine, fee, least = ClubStrength(mine) + BiggerBy, look = RivalsLookedAt });
        var found = new List<(long, bool)>();
        foreach (var club in able)
        {
            var squad = Squad(club, d).Select(x => (x.Position, x.Level)).ToList();
            var shape = Formations.ByName(ShapeOf(club));
            if (!ListedPlace(squad, shape, position, level)) continue;
            found.Add((club, LineCover.WouldStart(squad, shape, position, level)));
            if (found.Count >= most) break;
        }
        return found;
    }

    /// <summary>How far above your side he has to be before a bigger club is a question.</summary>
    const double CirclesAbove = 2;

    /// <summary>
    /// A Monday: a man of yours with a year or less left, better than the side and ambitious, whom
    /// bigger clubs could take, is put in front of you — once for each contract. A loyal man, or one
    /// you have already talked to about this deal, never is.
    /// </summary>
    internal void ClubsCircling(DateOnly d)
    {
        var c = Require();
        if (MyClub(c) is not { } mine) return;
        var due = _conn.Rows<(long Id, string Ends)>("""
            SELECT p.id, k.ends FROM contract k JOIN player p ON p.id = k.player_id
            WHERE k.club_id = @mine AND p.club_id = @mine AND p.youth = 0 AND k.ends > @today AND k.ends <= @far
              AND NOT EXISTS (SELECT 1 FROM career_circled x WHERE x.player_id = p.id AND x.contract_ends = k.ends)
              AND NOT EXISTS (SELECT 1 FROM career_renewal r WHERE r.player_id = p.id AND r.club_id = @mine AND r.contract_ends = k.ends)
              AND p.id NOT IN (SELECT player_id FROM transfer_agreed) AND p.id NOT IN (SELECT player_id FROM loan)
              AND p.id NOT IN (SELECT player_id FROM career_sent WHERE status IN ('waiting', 'answered'))
              AND p.id NOT IN (SELECT player_id FROM career_suitor)
            ORDER BY p.level DESC
            """, new { mine, today = Iso(d), far = Iso(d.AddMonths(RenewalMonths)) });
        if (due.Count == 0 || ElevenOf(mine, d) is not { } eleven) return;
        foreach (var (id, ends) in due)
        {
            var who = PersonOf(id);
            if (LevelOf(id) - eleven < CirclesAbove || who.Ambition <= 10 || who.Loyalty >= 14 || Retiring(id)) continue;
            var clubs = Interest(id, d, most: 3);
            if (clubs.Count == 0) continue;
            _conn.Execute("INSERT OR IGNORE INTO career_circled (player_id, contract_ends, told) VALUES (@id, @ends, @told)", new { id, ends, told = Iso(d) });
            var p = Player(id);
            var share = PlayedShare(id, d);
            var expects = Renewal.Expects(p.Level, eleven, p.Age);
            var talk = new RenewalTalk(share, expects, p.Level - eleven, 1, 1, p.Age, Wanted: true, LastWindow: false);
            var plays = expects - share > 0.15 ? "He is not playing as much as he thinks he should" : "He is happy with his minutes";
            var says = Renewal.Answer(who, talk).Answer == RenewalAnswer.Signs
                ? $"{plays}, and he would still sign for you if the money is right. He knows who is watching, though."
                : Renewal.Answer(who, talk with { AboveClub = 0 }).Answer == RenewalAnswer.Signs
                ? $"{plays}, but he thinks he is good enough for a bigger club. He won't sign a new contract unless it lets him leave for one."
                : $"{plays}, and he thinks he is good enough for a bigger club. As things are he won't sign a new contract.";
            var league = clubs.Select(x => new
            {
                club = CardClubOf(x.Club), starts = x.Starts,
                league = _conn.ExecuteScalar<string?>("SELECT co.name FROM club c JOIN competition co ON co.id = c.competition_id WHERE c.id = @k", new { k = x.Club }),
            }).ToList();
            Send(d, "contract", $"Bigger clubs are watching {p.Name}",
                $"{string.Join(", ", clubs.Select(x => ClubName(x.Club)))} could take {p.Name}, whose contract runs out on {ends}. {says}",
                "player", id, Importance.Alert,
                data: new { card = "circling", player = CardPlayerOf(id, d), clubs = league, says, ends, now = FeeValue(p.Value, ends, d),
                            months = Math.Max(1, (int)Math.Round((OnDay(ends).DayNumber - d.DayNumber) / 30.4)) });
        }
    }

    // ---- a clause paid ----

    /// <summary>Whether a club has a reason to buy a man: he would start for it, in a line it is short of or as a clear step up.</summary>
    bool HasReason(long club, int position, int level, DateOnly d)
    {
        var shape = Formations.ByName(ShapeOf(club));
        var lines = Squad(club, d).Select(p => (p.Position, p.Level)).ToList();
        return LineCover.WouldStart(lines, shape, position, level)
            && (LineCover.Short(lines, shape).Contains(LineCover.Of(position)) || StepUp(lines, shape, position, level) >= UpgradeGain);
    }

    /// <summary>
    /// The clubs that pay a release clause of one of yours: it has a reason to buy him, the clause is
    /// no more than it would go to for him, and it has the money for the fee and his wages. You are
    /// told, and cannot say no; he answers the next day (<see cref="ClauseAnswers"/>).
    /// </summary>
    void PayClauses(DateOnly d)
    {
        if (MyClub(Require()) is not { } mine) return;
        var men = _conn.Rows<(long Id, long Clause, string Ends)>("""
            SELECT p.id, k.release_clause, k.ends FROM contract k JOIN player p ON p.id = k.player_id
            WHERE k.club_id = @mine AND p.club_id = @mine AND k.release_clause IS NOT NULL AND p.youth = 0
              AND p.id NOT IN (SELECT player_id FROM loan) AND p.id NOT IN (SELECT player_id FROM transfer_agreed)
              AND p.id NOT IN (SELECT player_id FROM career_clause_paid WHERE status = 'open')
              AND p.id NOT IN (SELECT player_id FROM transfer WHERE date >= @since)
            ORDER BY p.level DESC
            """, new { mine, since = SettlingSince(d) });
        var left = SeasonCalendar.ShutsNext(d).DayNumber - d.DayNumber;
        foreach (var (id, clause, ends) in men)
        {
            var p = Player(id);
            var position = PositionOf(id);
            var worth = FeeValue(p.Value, ends, d);
            var able = _conn.Rows<(long Club, double Strength, long Budget)>("""
                SELECT s.club_id, s.strength, k.transfer_budget FROM career_strength s JOIN career_club k ON k.club_id = s.club_id
                JOIN club cl ON cl.id = s.club_id
                WHERE s.strength BETWEEN @level - 5 AND @level + 3 AND k.transfer_budget >= @clause AND s.club_id <> @mine
                  AND cl.kind = 0 AND cl.parent_club_id IS NULL AND cl.competition_id IS NOT NULL
                  AND NOT EXISTS (SELECT 1 FROM career_clause_paid x WHERE x.player_id = @id AND x.buyer_club_id = s.club_id AND x.paid >= @since)
                ORDER BY s.strength DESC, s.club_id LIMIT @look
                """, new { level = p.Level, clause, mine, id, since = SettlingSince(d), look = Suitors * 3 });
            foreach (var x in able)
            {
                if (TransferRules.Ceiling(worth, x.Budget, p.Level, (int)Math.Round(x.Strength), p.Age, left) < clause) continue;
                if (!HasReason(x.Club, position, p.Level, d)) continue;
                var wage = Asks(id, p.Value, p.Level, p.Age, p.Contract?.Wage ?? 0, staying: false, 0, x.Club, d);
                var money = Budgets(x.Club);
                if (money.Wage > 0 && WageBill(x.Club, Squad(x.Club, d)) + wage > money.Wage) continue;
                var due = LastDayOf(d) ? d : d.AddDays(1);
                _conn.Execute("""
                    INSERT INTO career_clause_paid (player_id, club_id, buyer_club_id, clause, wage, paid, due, status)
                    VALUES (@id, @mine, @buyer, @clause, @wage, @paid, @due, 'open')
                    """, new { id, mine, buyer = x.Club, clause, wage, paid = Iso(d), due = Iso(due) });
                var starts = $"The clause is in his contract, so you can't turn this down. He is choosing between "
                           + $"{(x.Strength >= ClubStrength(mine) + BiggerBy ? "a bigger club that would start him" : "a club that would start him")} "
                           + $"and staying {(p.Contract?.Status == SquadStatus.Key ? "a key player " : "")}here.";
                Send(d, "transfer", $"{ClubName(x.Club)} have met {p.Name}'s release clause",
                    $"{ClubName(x.Club)}{Whereabouts(x.Club)} pay €{Money(clause)} for {p.Name}. {starts} He answers {(due == d ? "today" : "tomorrow")}.",
                    "player", id, Importance.Alert,
                    data: new { card = "clause", buyer = CardClubOf(x.Club), seller = CardClubOf(mine), player = CardPlayerOf(id, d), fee = clause,
                                value = p.Value, due = Iso(due), says = starts });
                break;
            }
        }
    }

    /// <summary>The men whose clause was paid answer: each goes if he would go to that club for that wage (<see cref="Goes"/>), or stays.</summary>
    internal void ClauseAnswers(DateOnly d)
    {
        var due = _conn.Rows<(long Id, long Player, long Club, long Buyer, long Clause, long Wage)>(
            "SELECT id, player_id, club_id, buyer_club_id, clause, wage FROM career_clause_paid WHERE status = 'open' AND due <= @d ORDER BY id", new { d = Iso(d) });
        foreach (var x in due)
        {
            void End(string status) => _conn.Execute("UPDATE career_clause_paid SET status = @status WHERE id = @Id", new { status, x.Id });
            var at = _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @Player", new { x.Player });
            // sold, let go or agreed elsewhere in the meantime, or no longer your club's business
            if (at != x.Club || MyClub(Require()) != x.Club || AgreedOf(x.Player) != null || LoanOf(x.Player) != null) { End("off"); continue; }
            var p = Player(x.Player);
            var buyer = ClubName(x.Buyer);
            var (goes, why) = Goes(x.Player, p.Level, p.Age, ClubStrength(x.Buyer), x.Wage, x.Club, x.Buyer);
            if (!goes)
            {
                End("stayed");
                Send(d, "transfer", $"{p.Name} stays", $"{buyer} paid €{Money(x.Clause)}, but {p.Name} {why}. He has said no to them, and he stays with you.",
                    "player", x.Player, Importance.Stop);
                continue;
            }
            End("gone");
            var status = StatusIn(Squad(x.Buyer, d), x.Player, p.Level, p.Age);
            var years = Contracts.Years(p.Age, status);
            string text;
            if (WindowShut(d))
            {
                var moves = Agree(x.Player, x.Club, x.Buyer, AgreedKinds.Transfer, x.Clause, x.Wage, years, status,
                    Contracts.ReleaseClause(p.Value, status), null, null, false, d);
                text = $"{p.Name} has said yes to {buyer}. He joins them for his release clause of €{Money(x.Clause)} on {JoinsOn(moves)}, when the window opens.";
            }
            else
            {
                Move(x.Player, x.Club, x.Buyer, x.Clause, x.Wage, years, status, Contracts.ReleaseClause(p.Value, status), d);
                text = $"{p.Name} has said yes to {buyer}, and has joined them for his release clause of €{Money(x.Clause)}.";
            }
            Send(d, "transfer", $"{p.Name} leaves for {buyer}", text, "player", x.Player, Importance.Alert,
                data: MoveCard("sold", x.Player, x.Club, x.Buyer, d, fee: x.Clause));
        }
    }

    /// <summary>
    /// What a buying club pays where a clause is less than his club would ask: nobody argues over a man
    /// they can have for the figure in his contract. Null when he has none, or it is no help.
    /// </summary>
    long? AtHisClause(long playerId, long asking, long budget) =>
        ContractOf(playerId)?.ReleaseClause is { } clause && clause <= asking && clause <= budget ? clause : null;
}
