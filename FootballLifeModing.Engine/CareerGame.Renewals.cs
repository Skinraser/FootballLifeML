using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Talks about new contracts at every club but yours (docs/contracts.md, part 2). A club offers a
// new deal to the players it still needs (Sim/SquadPlan.cs) as their contracts run down, once a
// window, and each of them answers for himself (Sim/Renewal.cs): he signs, he waits, or he will
// not sign and leaves when his deal ends. Nothing is rolled: what happens follows from the club's
// squad and money and from the player. Your own players are yours to talk to, from their cards.
public sealed partial class CareerGame
{
    /// <summary>How far ahead of the end of his deal a club talks to a man it needs.</summary>
    const int RenewalMonths = 12;

    /// <summary>And to one in its eleven, whom it cannot afford to let run down.</summary>
    const int StarterRenewalMonths = 18;

    /// <summary>How many clubs' squads are read at a time.</summary>
    const int RenewalClubBatch = 400;

    /// <summary>The answers as they are kept.</summary>
    internal static class RenewalAnswers
    {
        public const string Signed = "signed", Waits = "waits", Refused = "refused";
    }

    /// <summary>How long into the next window a deal must still run for that window to be a chance to decide it in.</summary>
    const int LastChanceMonths = 3;

    /// <summary>
    /// A Monday of a window: every club talks to the men it needs whose deals are running down and
    /// that it has not talked to yet this window — a man who said he would wait is asked again, a
    /// man who said no is not.
    /// </summary>
    internal void RenewalTalks(DateOnly d)
    {
        var c = Require();
        if (SeasonCalendar.WindowOpened(d) is not { } opened) return;
        var yours = MyClub(c) ?? 0;
        var due = _conn.Rows<(long Player, long Club, string Ends, long Wage)>("""
            SELECT k.player_id, k.club_id, k.ends, k.wage FROM contract k JOIN player p ON p.id = k.player_id
            LEFT JOIN career_renewal r ON r.player_id = k.player_id
            WHERE p.club_id = k.club_id AND p.youth = 0 AND k.club_id <> @yours
              AND k.ends > @today AND k.ends <= @far
              -- once a window, whatever he said; and a man who has turned this deal down for good
              -- is not asked about it again
              AND (r.player_id IS NULL OR r.talked_on < @opened)
              AND NOT coalesce(r.club_id = k.club_id AND r.contract_ends = k.ends AND r.answer = @refused, 0)
              AND k.player_id NOT IN (SELECT player_id FROM loan) AND k.player_id NOT IN (SELECT player_id FROM transfer_agreed)
            """, new { yours, today = Iso(d), far = Iso(d.AddMonths(StarterRenewalMonths)), refused = RenewalAnswers.Refused, opened = Iso(opened) });
        if (due.Count == 0) return;

        // the men whose clubs would not let them go when they asked: none of them signs again there
        var held = _conn.Rows<(long Player, long Club)>("SELECT player_id, club_id FROM career_world_request WHERE granted = 0").ToHashSet();
        // and the men whose clubs turned down a move they wanted: none of them signs again there either
        var turned = _conn.Rows<(long Player, long Club)>("SELECT player_id, club_id FROM career_suitor").ToHashSet();

        // the window after this one, which decides whether this is a man's last chance to sign
        var next = d.Month == 1 ? new DateOnly(d.Year, 6, 1) : new DateOnly(d.Year + 1, 1, 1);
        var near = Iso(d.AddMonths(RenewalMonths));
        // the best each man has been, as far as the career knows: a star past thirty is paid as one
        var peaks = Peaks();
        var talked = new List<object>();
        var renewed = new List<(long Player, long Club, long Wage, long Old, int Years, string Status, string Ends, long? Clause)>();
        var refused = new List<(long Player, long Club, string Reason)>();
        var forSale = new List<(long Player, long Club, int Level, int Age, int Potential, string Ends)>();

        foreach (var batch in due.GroupBy(x => x.Club).Chunk(RenewalClubBatch))
        {
            var ids = batch.Select(g => g.Key).ToList();
            var squads = Players("p.club_id IN @ids", new { ids }, d).GroupBy(p => p.ClubId).ToDictionary(g => g.Key, g => g.ToList());
            var ceilings = _conn.Rows<(long Id, long Potential)>(
                    "SELECT g.player_id, g.potential FROM player_growth g JOIN player p ON p.id = g.player_id WHERE p.club_id IN @ids", new { ids })
                .ToDictionary(x => x.Id, x => (int)x.Potential);
            // the best each man past thirty has been, as far as the career knows: a star is paid as one
            var money = _conn.Rows<(long Club, long WageBudget, long WageBill)>(
                    "SELECT club_id, wage_budget, wage_bill FROM career_club WHERE club_id IN @ids", new { ids })
                .ToDictionary(x => x.Club);
            foreach (var club in batch)
            {
                if (!squads.TryGetValue(club.Key, out var squad) || squad.Count < 11) continue;
                var shape = Formations.ByName(ShapeOf(club.Key));
                int Ceiling(SquadPlayer p) => ceilings.TryGetValue(p.Id, out var x) ? x : PotentialOf(p.Id, p.Level, p.Age, club.Key);
                var plan = SquadPlan.Of(shape, squad, Ceiling);
                var eleven = Selection.BestEleven(shape, squad.Select(p => p with { Available = true, Fitness = 100, Form = 6.5, Morale = Sim.Morale.Settled }).ToList()).Strength;
                var best = squad.OrderByDescending(p => p.Level).Take(3).Select(p => p.Id).ToHashSet();
                var (budget, bill) = money.TryGetValue(club.Key, out var m) ? (m.WageBudget, m.WageBill) : (0L, 0L);
                foreach (var deal in club)
                {
                    var p = squad.FirstOrDefault(x => x.Id == deal.Player);
                    // a man it does not need is not offered anything: he is for sale (part 3) or he goes
                    if (p == null || !plan.TryGetValue(p.Id, out var role) || !SquadPlan.Needed(role)) continue;
                    // talks open a year out, or eighteen months for a man in the side
                    if (role != SquadRole.Starter && string.CompareOrdinal(deal.Ends, near) > 0) continue;
                    var value = Economy.Value(p.Level, p.Age, Ceiling(p));
                    var status = Renewal.StatusOf(role, best.Contains(p.Id));
                    var who = Personality.Of(c.Seed, p.Id);
                    var expects = Renewal.Expects(p.Level, eleven, p.Age);
                    var star = Contracts.Star(p.Level, peaks.GetValueOrDefault(p.Id), p.Age);
                    // what his league pays a man like him, not what the world's richest would (PayScale)
                    var scale = PayScale(club.Key);
                    var demand = Renewal.Demand(who, value, deal.Wage, p.Age, star, scale, MarketOf(p.Id, p.Level), PlayedShare(p.Id, d));
                    // what the club would pay a man in his place, and in his prime never less than he
                    // earns now: a club that wants to keep a man at his best does not open by cutting
                    // his pay; past it, it does (Renewal.Keeps). How far it goes towards what he asks
                    // is how much it needs him and how many good years he has left (Renewal.Offer).
                    // What it is already paying him is in its bill, so only a rise needs room in its
                    // wage budget — a club with none offers him what it would keep him on, and if that
                    // is not enough, that is its own doing
                    var keeps = Renewal.Keeps(deal.Wage, p.Age, role, star);
                    var offer = Renewal.Offer(Math.Max(Contracts.Wage(value, status, scale), keeps), demand, role, p.Age, star);
                    var room = budget - (bill - deal.Wage);
                    if (budget > 0 && offer > room) offer = Math.Max(keeps, room);
                    // the next window is no chance to decide if he is gone, or as good as gone, by the
                    // time it is open long enough to sell him in: a deal ending in June is decided in
                    // January, not in a summer window that opens four weeks before he walks
                    var lastWindow = string.CompareOrdinal(deal.Ends, Iso(next.AddMonths(LastChanceMonths))) < 0;
                    var clause = Contracts.ReleaseClause(value, status);
                    RenewalTalk Terms(double above) => new(Renewal.Plays(role), expects, above, offer, demand,
                        p.Age, Wanted: p.Level >= KnownAbroad || p.Level > eleven, lastWindow);
                    var (answer, reason) = held.Contains((p.Id, club.Key))
                        ? (RenewalAnswer.Refuses, Wishes.Reason)
                        : turned.Contains((p.Id, club.Key))
                        ? (RenewalAnswer.Refuses, Wishes.Turned)
                        : Renewal.Answer(who, Terms(p.Level - eleven));
                    // a man only a bigger club keeps from signing does it for a clause that lets him go to
                    // one, and his club would rather have that fee than nothing (as yours: YourRenewal)
                    if (answer != RenewalAnswer.Signs && !held.Contains((p.Id, club.Key)) && !turned.Contains((p.Id, club.Key))
                        && Renewal.Answer(who, Terms(0)).Answer == RenewalAnswer.Signs)
                    {
                        (answer, reason) = (RenewalAnswer.Signs, RenewalReason.Happy);
                        clause = ContractAsk.HisClause(who, value);
                    }
                    var kept = answer switch
                    {
                        RenewalAnswer.Signs => RenewalAnswers.Signed,
                        RenewalAnswer.Waits => RenewalAnswers.Waits,
                        _ => RenewalAnswers.Refused,
                    };
                    talked.Add(new { player = p.Id, club = club.Key, ends = deal.Ends, talked = Iso(d), answer = kept, reason, offer });
                    if (answer == RenewalAnswer.Signs)
                    {
                        var rng = Seeded.Rng(c.Seed, 8, p.Id * 10_000 + d.DayNumber);
                        renewed.Add((p.Id, club.Key, offer, deal.Wage, Contracts.Years(p.Age, status), status, deal.Ends, clause));
                        bill += offer - deal.Wage;
                    }
                    else if (answer == RenewalAnswer.Refuses)
                    {
                        refused.Add((p.Id, club.Key, reason));
                        forSale.Add((p.Id, club.Key, p.Level, p.Age, Ceiling(p), deal.Ends));
                    }
                }
            }
        }

        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("""
                INSERT INTO career_renewal (player_id, club_id, contract_ends, talked_on, answer, reason, offer)
                VALUES (@player, @club, @ends, @talked, @answer, @reason, @offer)
                ON CONFLICT(player_id) DO UPDATE SET club_id = excluded.club_id, contract_ends = excluded.contract_ends,
                    talked_on = excluded.talked_on, answer = excluded.answer, reason = excluded.reason, offer = excluded.offer
                """, talked, tx);
            foreach (var r in renewed)
            {
                // the years he signs for are added to the deal he has, as they are for yours
                SignContract(r.Player, r.Club, r.Wage, r.Years, r.Status, c.SeasonYear, d, r.Clause, tx, after: SeasonEnding(r.Ends));
                _conn.Execute("""
                    UPDATE career_club SET wage_bill = max(0, wage_bill + @diff), running_cost = max(0, wage_bill + @diff) * @running / 100
                    WHERE club_id = @club
                    """, new { diff = r.Wage - r.Old, club = r.Club, running = (long)Math.Round(ClubFinance.RunningOfWages * 100) }, tx);
            }
            tx.Commit();
        }

        // a man who will not sign is put up for sale: his club would rather have a fee than nothing
        // (CareerGame.Listing)
        ListRefusers(forSale, d);

        // the famous ones who will not sign make the news
        var known = refused.Select(r => (r.Reason, r.Club, r.Player, P: _conn.Rows<(string Name, long Level)>(
                "SELECT name, level FROM player WHERE id = @id", new { id = r.Player }).First()))
            .Where(x => x.P.Level >= 80).OrderByDescending(x => x.P.Level).Take(8).ToList();
        if (known.Count > 0)
            Send(d, "news", "Turning down new contracts",
                string.Join("; ", known.Select(x => $"{x.P.Name} ({ClubName(x.Club)}) {x.Reason}")) + ".",
                data: new { card = "refusals", players = known.Select(x => new { player = CardPlayerOf(x.Player, d), club = CardClubOf(x.Club),
                    reason = x.Reason }).ToList() });
    }

    /// <summary>
    /// Whether one of your players will put his name to a new deal at all, before a word is said
    /// about the money: the same answer every other club's players give theirs (<see cref="Renewal.Answer"/>),
    /// from the minutes he has had against what his level here expects, whether he is better than
    /// your side and ambitious enough to mind, what the club means to him when others would have
    /// him, and his age. The money is argued afterwards (<c>WageTalk</c>), so a wage short of what
    /// he asks is not held against you here; more than he asks still helps.
    /// <para>
    /// Your players used to sign whatever the rest of their situation was, so long as the wage
    /// was right: only a move you had turned down stopped one (docs/contracts.md, part 2, "Not yet").
    /// </para>
    /// </summary>
    /// <returns>His no, or that he is waiting; null when he is willing to talk terms.</returns>
    internal OfferResult? YourRenewal(long playerId, PlayerCard p, long wage, DateOnly d, bool sending = false,
                                      ContractExtras? extras = null)
    {
        var c = Require();
        if (MyClub(c) is not { } mine || p.Contract is not { } deal || p.Terms is not { } terms) return null;
        var name = p.Name;
        var said = _conn.Rows<(long Club, string Ends, string Talked, string Answer, string Reason)>(
                "SELECT club_id, contract_ends, talked_on, answer, reason FROM career_renewal WHERE player_id = @playerId",
                new { playerId })
            .FirstOrDefault();
        // the answer he gave about this deal stands: a no is a no, and a man who said he would wait
        // is asked again when the next window opens, as every other club asks its men
        if (said.Answer != null && said.Club == mine && said.Ends == deal.Ends)
        {
            if (said.Answer == RenewalAnswers.Refused)
                return new OfferResult("declined", terms.Wage,
                    $"{name} has already turned down a new contract: he {said.Reason}. He will see his deal out and leave when it ends, unless you sell him first.",
                    terms);
            if (said.Answer == RenewalAnswers.Waits && string.CompareOrdinal(said.Talked, Iso(TermStarted(d))) >= 0)
                return new OfferResult("declined", terms.Wage,
                    $"{name} told you he wants to wait and see ({said.Reason}). Ask him again from {NextWindowOpens(d).ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)}.",
                    terms);
        }

        // an offer on its way to him: only an answer he has already given comes back at once
        if (sending) return null;

        var who = Personality.Of(c.Seed, playerId);
        if (ElevenOf(mine, d) is not { } eleven) return null;
        // a man you would not let go when he asked will not sign again, as at any club
        var held = _conn.ExecuteScalar<long>("SELECT count(*) FROM career_request WHERE player_id = @playerId AND status = @refused",
            new { playerId, refused = RequestStatus.Refused }) > 0;
        // the last window before his deal ends, or as good as: waiting is no longer an answer
        var lastWindow = string.CompareOrdinal(deal.Ends, Iso(NextWindowOpens(d).AddMonths(LastChanceMonths))) < 0;
        // who would have him: a man of his standing always has somewhere to go, any other when bigger clubs
        // could take him as it is (Interest)
        var talk = new RenewalTalk(Believed(playerId, extras?.Role, PlayedShare(playerId, d)), Renewal.Expects(p.Level, eleven, p.Age),
            p.Level - eleven, Math.Max(wage, terms.Wage), terms.Wage, p.Age,
            Wanted: p.Level >= KnownAbroad || p.Level > eleven || Interest(playerId, d).Count > 0, lastWindow);
        // a clause no higher than he would settle for lets him go to the bigger club he wants, so being
        // better than the side is no longer a reason not to sign
        var his = ContractAsk.HisClause(who, p.Value);
        var clause = extras == null ? deal.ReleaseClause : extras.Clause;
        if (clause <= his) talk = talk with { AboveClub = 0 };
        var (answer, reason) = held ? (RenewalAnswer.Refuses, Wishes.Reason) : Renewal.Answer(who, talk);
        if (answer == RenewalAnswer.Signs) return null;
        // where it is only the bigger club that stops him, he names the clause he would sign with
        // instead of a flat no, and nothing is settled yet
        if (!held && Renewal.Answer(who, talk with { AboveClub = 0 }).Answer == RenewalAnswer.Signs)
        {
            if (Frozen(TalkKinds.Contract, playerId, d) is not null) return null;
            var open = BeginTalk(TalkKinds.Contract, playerId, mine, null, terms.Wage, WageKeenness(playerId, p.Age, p.Level, true, d).Keenness,
                WageGiveaway, playerId * 3 + 1, "he wants a bigger club", d);
            // the wage stays where the talks have it: his terms move with the squad from one day to the next
            var factor = AskFactor(p, extras, d);
            var wants = Economy.Round((open.Wants ?? open.Asking) * factor);
            var asks = $"{name} likes it here, but he wants to know he can go if a bigger club comes. Put in a release clause of €{Money(his)} "
                     + "or less and he will sign. Without one he will not, whatever you pay.";
            Send(d, "contract", $"{name} asks for a release clause", asks, "player", playerId,
                data: MoveCard("renewClause", playerId, null, mine, d, wage: wage, asking: his, until: deal.Ends));
            return new OfferResult("clause", wants, asks, terms with { Wage = wants }, WithTerms(ViewOf(open, d), factor), Clause: his);
        }

        var kept = answer == RenewalAnswer.Refuses ? RenewalAnswers.Refused : RenewalAnswers.Waits;
        _conn.Execute("""
            INSERT INTO career_renewal (player_id, club_id, contract_ends, talked_on, answer, reason, offer)
            VALUES (@playerId, @mine, @ends, @talked, @kept, @reason, @wage)
            ON CONFLICT(player_id) DO UPDATE SET club_id = excluded.club_id, contract_ends = excluded.contract_ends,
                talked_on = excluded.talked_on, answer = excluded.answer, reason = excluded.reason, offer = excluded.offer
            """, new { playerId, mine, ends = deal.Ends, talked = Iso(d), kept, reason, wage });
        var text = answer == RenewalAnswer.Refuses
            ? $"{name} will not sign a new contract: he {reason}. He will see his deal out and leave when it ends on {deal.Ends}, unless you sell him first."
            : $"{name} is not ready to commit: he {reason}. He wants to wait and see — ask him again from {NextWindowOpens(d).ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)}.";
        Send(d, "contract", answer == RenewalAnswer.Refuses ? $"{name} turns down a new contract" : $"{name} wants to wait",
            text, "player", playerId, importance: answer == RenewalAnswer.Refuses ? Importance.Stop : Importance.Normal,
            data: MoveCard("declined", playerId, null, mine, d, wage: wage, until: deal.Ends));
        return new OfferResult("declined", terms.Wage, text, terms);
    }

    /// <summary>The first day of the half-year a date is in: 1 January or 1 June, when a window opens.</summary>
    static DateOnly TermStarted(DateOnly d) => d.Month >= 6 ? new DateOnly(d.Year, 6, 1) : new DateOnly(d.Year, 1, 1);

    /// <summary>The day the next window opens after this one.</summary>
    static DateOnly NextWindowOpens(DateOnly d) => d.Month >= 6 ? new DateOnly(d.Year + 1, 1, 1) : new DateOnly(d.Year, 6, 1);

    /// <summary>
    /// The highest level each man has been at, as the career has seen him: at the start of a season
    /// or on the day of a move. Before the career began nothing is known but where he stood on its
    /// first day. Only the men who reached a star's level are read: nobody else's peak changes anything.
    /// </summary>
    internal Dictionary<long, int> Peaks() =>
        _conn.Rows<(long Player, long Peak)>("""
                SELECT player_id, max(level) FROM (
                    SELECT player_id, level FROM transfer WHERE level >= @peak
                    UNION ALL SELECT player_id, season_start_level FROM player_growth WHERE season_start_level >= @peak)
                GROUP BY player_id
                """, new { peak = Contracts.StarPeak })
            .ToDictionary(x => x.Player, x => (int)x.Peak);

    /// <summary>
    /// Why a man whose contract has just ended at another club did not sign again, as the talks left
    /// it: what he said and why, or that he was never offered one.
    /// </summary>
    internal string WhyNotRenewed(long player, long club, string ends) =>
        _conn.Rows<(string Answer, string Reason)>(
                "SELECT answer, reason FROM career_renewal WHERE player_id = @player AND club_id = @club AND contract_ends = @ends",
                new { player, club, ends })
            .FirstOrDefault() is { Answer: not null } r
            ? r.Answer == RenewalAnswers.Refused ? $"turned down a new deal: {r.Reason}" : $"never agreed one: {r.Reason}"
            : "was not offered a new deal";
}
