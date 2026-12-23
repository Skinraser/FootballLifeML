using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Negotiations: the rows behind a haggle, and how keen each side is (docs/negotiation.md).
//
// Every number the world named used to be its last word. A club wanted 1.1x a player's value and
// would take not one euro less; a player wanted a wage and an offer a euro under it was refused
// out of hand; a club lending you a youngster wanted 60% of his wages and 59% was a flat no.
// Nothing anywhere asked whether the other side wanted the deal at all, so a club about to lose a
// man on a free in June held out for exactly the price of one that had just turned down three
// bids.
//
// A talk is the memory that makes an argument possible: what they ask, the least they would take,
// how hard they hold out between the two, and how many times you have been back. The floor and
// the resolve are never shown to you. What you see is what they want today, and whether it has
// moved since you last asked.
/// <summary>A negotiation as you see it: what they want today, and how much road is left.</summary>
/// <param name="Wants">What they are asking today, which is not always what they asked first.</param>
/// <param name="Opening">What they asked when the talks began.</param>
/// <param name="Left">How many more times they will listen before they walk away.</param>
/// <param name="Mood">How keen they are, in words. The number behind it is never shown.</param>
/// <param name="Moved">Whether their number has come down since they first named one.</param>
/// <param name="Rival">Somebody else in for the same player, who can simply sign him while you argue.</param>
/// <param name="Clock">What the closing window is doing to this, in words, when it is doing anything.</param>
public sealed record NegotiationView(string Kind, long PlayerId, string Player, string? With, long Wants, long Opening,
                              int Round, int Left, long? Offered, string Mood, string? Why, bool Firm, bool Moved,
                              string Opened, string? Rival = null, string? Clock = null);

public sealed partial class CareerGame
{
    /// <summary>How long a side that has walked away will not talk to you about him again.</summary>
    const int TalkCoolOff = 21;

    /// <summary>What a side remembers of having walked away once: they start harder the second time.</summary>
    const double Remembered = 0.7;

    internal static class TalkKinds
    {
        public const string Transfer = "transfer", Contract = "contract", Loan = "loan", LoanOut = "loanout",
            LoanOption = "loanoption";
    }

    internal sealed record TalkRow(long Id, string Kind, long PlayerId, long? ClubId, long? RefId, string Opened,
                                   string Touched, long Asking, long Floor, long Resolve, long Round, long? Offered,
                                   long? Wants, long? Keen, long? Roll, long? RivalClubId, string Status, string? Why);

    const string TalkColumns = """
        id AS Id, kind AS Kind, player_id AS PlayerId, club_id AS ClubId, ref_id AS RefId, opened AS Opened,
        touched AS Touched, asking AS Asking, floor AS Floor, resolve AS Resolve, round AS Round, offered AS Offered,
        wants AS Wants, keen AS Keen, roll AS Roll, rival_club_id AS RivalClubId, status AS Status, why AS Why
        """;

    // ---- the row ----

    internal TalkRow? TalkOn(string kind, long playerId) => _conn.Rows<TalkRow>(
            $"SELECT {TalkColumns} FROM career_bargain WHERE kind = @kind AND player_id = @playerId AND status = 'open'",
            new { kind, playerId })
        .FirstOrDefault();

    /// <summary>A side that walked away and has not cooled off yet, or null when there is nothing in the way.</summary>
    internal TalkRow? Frozen(string kind, long playerId, DateOnly d) => _conn.Rows<TalkRow>($"""
            SELECT {TalkColumns} FROM career_bargain
            WHERE kind = @kind AND player_id = @playerId AND status = 'broken' AND touched > @since
            ORDER BY touched DESC LIMIT 1
            """, new { kind, playerId, since = Iso(d.AddDays(-TalkCoolOff)) })
        .FirstOrDefault();

    /// <summary>Whether they have walked away from this before, which hardens them when you come back.</summary>
    bool WalkedBefore(string kind, long playerId) => _conn.ExecuteScalar<long>(
        "SELECT count(*) FROM career_bargain WHERE kind = @kind AND player_id = @playerId AND status = 'broken'",
        new { kind, playerId }) > 0;

    /// <summary>
    /// Opens a talk, or picks up the one already going.
    /// <para>
    /// How keen they are and their own temper are settled once, when it opens, and kept: going
    /// back to a club cannot reroll how badly it wants to sell. The <em>stance</em> those two make
    /// is worked out afresh on every answer, because the clock moves — a club you rang in July and
    /// go back to on the last day of August is not the club you rang.
    /// </para>
    /// </summary>
    /// <param name="why">Why they are keen, or why they are not, which is all of it you ever see.</param>
    /// <param name="alreadySaid">
    /// Rounds already spent before you say a word, for a side that has <em>come to you</em> with a
    /// number: a club asking for one of your players has made its offer before you open your mouth,
    /// so the first push has to move it. A side you approached has said nothing yet, and its first
    /// answer is its opening price.
    /// </param>
    /// <param name="rival">Somebody else in for the same player, who can simply sign him.</param>
    internal TalkRow BeginTalk(string kind, long playerId, long? club, long? refId, long asking, double keenness,
                               double mostGivenAway, long salt, string why, DateOnly d, int alreadySaid = 0,
                               long? rival = null)
    {
        if (TalkOn(kind, playerId) is { } open) return open;
        var c = Require();
        // a side that has walked away from this once before does not come back as fresh as it was,
        // and a side with another buyer in the room does not have to come down at all
        var keen = keenness
                 * (WalkedBefore(kind, playerId) ? Remembered : 1)
                 * (rival != null ? Haggling.RivalHardens : 1);
        var s = Haggling.From(asking, Haggling.Pressed(keen, DaysLeft(kind, playerId, d)), mostGivenAway);
        var id = _conn.ExecuteScalar<long>("""
            INSERT INTO career_bargain (kind, player_id, club_id, ref_id, opened, touched, asking, floor, resolve,
                                        round, wants, keen, roll, rival_club_id, status, why)
            VALUES (@kind, @playerId, @club, @refId, @day, @day, @asking, @floor, @resolve, @round, @asking,
                    @keen, @rollAt, @rival, 'open', @why)
            RETURNING id
            """, new
        {
            kind, playerId, club, refId, day = Iso(d), asking = s.Asking, floor = s.Floor, round = alreadySaid,
            resolve = (long)Math.Round(s.Resolve * 100), rival,
            keen = (long)Math.Round(keen * 100), rollAt = 0L,
            why = $"{why} — {Haggling.Read(keen, kind == TalkKinds.Contract)}",
        });
        return TalkOn(kind, playerId) ?? throw new InvalidOperationException($"talk {id} did not open");
    }

    /// <summary>The furthest under its asking price this kind of deal ever goes.</summary>
    static double GiveawayOf(string kind) => kind switch
    {
        TalkKinds.Transfer or TalkKinds.LoanOption => SellGiveaway,
        TalkKinds.Contract => WageGiveaway,
        _ => LoanGiveaway,
    };

    /// <summary>
    /// The clock that is running on this deal. For anything that needs a transfer window it is the
    /// days left of the window; for a contract it is the days until his present one runs out,
    /// because that is the thing that actually presses a player.
    /// </summary>
    internal int DaysLeft(string kind, long playerId, DateOnly d)
    {
        if (kind == TalkKinds.Contract)
        {
            var ends = ParseDate(ContractOf(playerId)?.Ends);
            return ends is { } e ? Math.Max(0, e.DayNumber - d.DayNumber) : 999;
        }
        // out of a window, the window the deal would move in: a talk in March is not on deadline day
        return Math.Max(0, SeasonCalendar.ShutsNext(d).DayNumber - d.DayNumber);
    }

    /// <summary>
    /// Where they stand today: how keen they were when this began, pressed by whatever clock is
    /// running on it now. Their own temper is the number drawn when the talk opened, so the stance
    /// moves with the calendar and with nothing else.
    /// </summary>
    Stance StanceOf(TalkRow t, DateOnly d)
    {
        if (t.Keen is not { } keen) return new Stance(t.Asking, t.Floor, t.Resolve / 100.0);
        return Haggling.From(t.Asking, Haggling.Pressed(keen / 100.0, DaysLeft(t.Kind, t.PlayerId, d)), GiveawayOf(t.Kind));
    }

    /// <summary>
    /// Puts an offer to them and gives their answer. A counter costs you a round, so the number
    /// they name next time has moved a little further — and their patience a little less.
    /// </summary>
    internal (Haggle Answer, long Wants) Push(TalkRow t, long offered, DateOnly d)
    {
        var (answer, wants) = Haggling.Weigh(StanceOf(t, d), offered, (int)t.Round, InsultLine(t, d));
        // a round is spent only when they say no. Meeting what they want costs you nothing, which
        // matters when a club has agreed a fee and the player then turns the wage down: you do not
        // have to argue the fee again, and you have not quietly worn them down by not arguing it
        _conn.Execute("""
            UPDATE career_bargain SET round = round + @spent, offered = @offered, touched = @day, wants = @wants,
                                   status = CASE WHEN @broken = 1 THEN 'broken' ELSE status END
            WHERE id = @id
            """, new
        {
            id = t.Id, offered, day = Iso(d), wants,
            spent = Haggling.Spends(answer),
            broken = answer == Haggle.BrokenOff ? 1 : 0,
        });
        return (answer, wants);
    }

    /// <summary>
    /// The figure under which this side ends the talks at the first go: half the fee they would take,
    /// or seven tenths of the wage he is on. A share of wages has none: nobody walks out over a loan.
    /// </summary>
    long InsultLine(TalkRow t, DateOnly d) => t.Kind switch
    {
        TalkKinds.Transfer => (long)(StanceOf(t, d).Floor * Haggling.FeeInsult),
        // an older man may ask for a good deal less than he is on: nothing he would take is an insult
        TalkKinds.Contract => Math.Min(StanceOf(t, d).Floor, (long)((ContractOf(t.PlayerId)?.Wage ?? 0) * Haggling.WageInsult)),
        _ => 0,
    };

    bool Insulted(TalkRow t, long offered, DateOnly d) => Haggling.Insulted(StanceOf(t, d), offered, InsultLine(t, d));

    /// <summary>Closes a talk by hand: the deal was made, or abandoned, some other way.</summary>
    internal void CloseTalk(string kind, long playerId, string status = "agreed") =>
        _conn.Execute("UPDATE career_bargain SET status = @status WHERE kind = @kind AND player_id = @playerId AND status = 'open'",
            new { kind, playerId, status });

    /// <summary>Every talk about a player is over when he moves, retires or is let go.</summary>
    internal void CloseTalks(long playerId, Microsoft.Data.Sqlite.SqliteTransaction? tx = null) =>
        _conn.Execute("UPDATE career_bargain SET status = 'closed' WHERE player_id = @playerId AND status = 'open'",
            new { playerId }, tx);

    internal NegotiationView ViewOf(TalkRow t) => ViewOf(t, Current?.Date ?? DateOnly.FromDateTime(DateTime.Today));

    internal NegotiationView ViewOf(TalkRow t, DateOnly d)
    {
        var stance = StanceOf(t, d);
        var person = t.Kind == TalkKinds.Contract;
        var keen = 1 - stance.Resolve;
        // what they LAST SAID, not what they would say if you pushed again: a negotiation that
        // showed you its own next concession would not be one
        var wants = t.Wants ?? Haggling.AskAt(stance, (int)t.Round);
        return new NegotiationView(t.Kind, t.PlayerId, PlayerName(t.PlayerId), t.ClubId is { } k ? ClubName(k) : null,
            wants, t.Asking, (int)t.Round, Math.Max(0, Haggling.Patience(stance.Resolve) - (int)t.Round), t.Offered,
            Haggling.Read(keen, person), t.Why, stance.Firm, wants < t.Asking, t.Opened,
            t.RivalClubId is { } r ? ClubName(r) : null,
            Haggling.Clock(DaysLeft(t.Kind, t.PlayerId, d), keen >= Haggling.Middling, person));
    }

    /// <summary>Everything you have on the table: a fee, a wage, a share of wages.</summary>
    public IReadOnlyList<NegotiationView> Talking()
    {
        if (Current == null) return [];
        return _conn.Rows<TalkRow>($"SELECT {TalkColumns} FROM career_bargain WHERE status = 'open' ORDER BY touched DESC")
            .Select(ViewOf).ToList();
    }

    /// <summary>Walks away from a talk yourself. They remember, so going back costs you.</summary>
    public string EndTalk(string kind, long playerId)
    {
        var c = Require();
        var t = TalkOn(kind, playerId) ?? throw new InvalidOperationException("there is nothing on the table for him");
        _conn.Execute("UPDATE career_bargain SET status = 'broken', touched = @day WHERE id = @id", new { id = t.Id, day = Iso(c.Date) });
        return $"You have broken off talks over {PlayerName(playerId)}.";
    }

    // ---- how keen each side is ----

    double MoraleOf(long playerId) =>
        _conn.ExecuteScalar<double?>("SELECT morale FROM player_state WHERE player_id = @playerId", new { playerId })
        ?? Morale.Settled;

    /// <summary>
    /// How much a club wants to sell a player, which is the whole of what it will take for him.
    /// A side about to lose him on a free, or one that cannot pay its bills, has a price it would
    /// come down to; a side built around him does not, and will say so however often you ask.
    /// </summary>
    internal (double Keenness, string Why) SellKeenness(long club, long playerId, int level, int age, DateOnly d)
    {
        var squad = Squad(club, d);
        var keen = 0.3;
        var why = "they can take him or leave him";
        var best = squad.OrderByDescending(p => p.Level).ToList();
        var rank = best.FindIndex(p => p.Id == playerId);

        // the one thing that makes any club sell: a contract running out, and a free transfer at
        // the end of it. A player with a year left is money now or nothing in June
        var left = (SeasonEnding(ContractOf(playerId)?.Ends) ?? Require().SeasonYear + 9) - Require().SeasonYear;
        switch (left)
        {
            case <= 0: keen += 0.4; why = "his contract is up this summer and they would get nothing for him"; break;
            case 1: keen += 0.25; why = "he has a year left, and after that he leaves on a free"; break;
            case >= 4: keen -= 0.1; break;
        }

        // a man they are built around, against one they would not miss
        if (rank is >= 0 and < 3)
        {
            keen -= 0.3;
            if (left > 1) why = "he is one of their best players and they do not want to sell";
        }
        else if (rank >= 11) { keen += 0.2; if (left > 1) why = "he is not in their side and they would take an offer"; }

        // age: a club cashes in on a man on the way down and holds on to one on the way up
        keen += age switch { >= 32 => 0.2, >= 30 => 0.1, <= 21 => -0.12, _ => 0 };

        // and a club that cannot pay its bills sells whoever it has to
        var money = Budgets(club);
        if (money.Balance < 0)
        {
            keen += 0.2;
            if (rank >= 3) why = "they are losing money and need to sell somebody";
        }

        // a player who has stopped wanting to be there is one his club stops holding on to
        var mood = MoraleOf(playerId);
        if (mood < 40) { keen += 0.15; why = "he is unhappy there, and they know it"; }
        else if (mood > 85) keen -= 0.05;

        // a club that would be left unable to field a side is not selling at any price
        if (squad.Count <= MinSquad + 2) { keen = 0; why = "they are too short of players to sell anyone"; }
        return (Math.Clamp(keen, 0, 1), why);
    }

    /// <summary>
    /// How keen a player is on the wage he is being offered — to stay, or to come. A man who
    /// loves the place and is playing every week will take less than he asked for; an ambitious
    /// one with a year left and a bigger club watching will not move a euro.
    /// </summary>
    internal (double Keenness, string Why) WageKeenness(long playerId, int age, int level, bool staying, DateOnly d)
    {
        var c = Require();
        var who = PersonOf(playerId);
        var keen = 0.35;
        var why = staying ? "he is happy enough to listen" : "he likes the sound of it";

        // what the club itself is worth to him, against the money
        keen += (who.LoyaltyShare - 0.5) * (staying ? 0.5 : 0.25);
        if (who.Loyalty >= 16 && staying) why = "he wants to stay, and the money is not the whole of it";
        // and how much he wants more than this
        keen -= (who.AmbitionShare - 0.5) * 0.3;
        if (who.Ambition >= 17 && who.Loyalty <= 10) why = "he is ambitious and will not take less than he asked";

        if (staying)
        {
            var mood = MoraleOf(playerId);
            keen += mood switch { >= 80 => 0.2, >= 60 => 0.05, >= 40 => -0.1, _ => -0.3 };
            if (mood < 40) why = "he is unhappy here, and money is the least of it";
            // a man whose deal has run down has fewer places to go than he thinks, unless he is
            // good enough that somebody will take him
            if (SeasonEnding(ContractOf(playerId)?.Ends) <= c.SeasonYear && level < 72) { keen += 0.2; why = "his deal is up and nobody has come in for him"; }
        }
        else
        {
            // a player with no club takes what he is offered; one being prised away does not
            if (_conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @playerId", new { playerId }) == null)
            {
                keen += 0.3;
                why = "he has no club and wants to be playing";
            }
        }

        // the oldest players have run out of places to go
        keen += age switch { >= 34 => 0.2, >= 32 => 0.1, <= 20 => 0.12, _ => 0 };
        return (Math.Clamp(keen, 0, 1), why);
    }

    /// <summary>
    /// How keen a club is to let a player go out on loan. Most clubs want their youngsters
    /// playing somewhere, which is why a loan is easier to argue than a transfer — but a club
    /// that counts on him wants his wages covered and will not be talked down.
    /// </summary>
    internal (double Keenness, string Why) LendKeenness(long owner, long playerId, int level, int age, DateOnly d)
    {
        var squad = Squad(owner, d);
        var keen = 0.45;
        var why = "they would like him playing somewhere";
        var xi = squad.OrderByDescending(p => p.Level).Take(11).ToList();
        var below = xi.Count == 0 ? 0 : xi.Min(p => p.Level) - level;

        keen += age switch { <= 19 => 0.25, <= 21 => 0.12, _ => -0.1 };
        if (age <= 19) why = "he is young and they want him getting a game";
        keen += below switch { >= 10 => 0.2, >= 6 => 0.1, _ => -0.15 };
        if (below < 6) why = "he is close to their side and they want his wages covered";
        if (squad.Count >= BorrowFull + 6) keen += 0.1;
        if (MoraleOf(playerId) < 45) { keen += 0.1; why = "he is not happy sitting there"; }
        return (Math.Clamp(keen, 0, 1), why);
    }

    // ---- how far each kind of number ever moves ----

    /// <summary>
    /// The furthest under its asking price a club will ever sell. A fee has a lot of air in it:
    /// what a club "wants" for a player it would rather be rid of and what it would take are not
    /// close, which is why the first bid in football is almost never the one that is paid.
    /// </summary>
    const double SellGiveaway = 0.4;

    /// <summary>
    /// And for a wage, which has much less. A player who has named a figure has usually worked it
    /// out with somebody whose job it is to work it out, so there is far less to argue over.
    /// </summary>
    const double WageGiveaway = 0.18;

    /// <summary>And for a share of wages on a loan, where what a club wants covered is softer still.</summary>
    const double LoanGiveaway = 0.45;

    static string Capital(string? s) =>
        string.IsNullOrEmpty(s) ? "" : char.ToUpperInvariant(s[0]) + s[1..];

    /// <summary>
    /// Puts a wage to a player and gives back what he says, or null when he signs. He is the
    /// second half of every transfer and the whole of every renewal, and he argues like anybody
    /// else: what he asked for is not always the least he would take.
    /// </summary>
    /// <param name="factor">What the role and the clause beside it do to what he asks (Sim/ContractAsk.cs): the talk is
    /// kept in his plain wage, so changing them later does not start it again, and said in what he asks with them.</param>
    string? WageTalk(long playerId, PlayerCard p, long offer, bool staying, out Haggle answer, out long wants,
                     out NegotiationView? talk, double factor = 1)
    {
        var c = Require();
        long Said(long plain) => factor == 1 ? plain : Economy.Round(plain * factor);
        var offered = factor == 1 ? offer : (long)Math.Ceiling(offer / factor);
        answer = Haggle.Agreed;
        wants = p.Terms!.Wage;
        talk = null;
        if (Frozen(TalkKinds.Contract, playerId, c.Date) is { } cold)
        {
            answer = Haggle.BrokenOff;
            wants = cold.Asking;
            var days = TalkCoolOff - (c.Date.DayNumber - DateOnly.Parse(cold.Touched).DayNumber);
            return $"{p.Name} walked away from these talks and will not sit down again for "
                 + $"{days} day{(days == 1 ? "" : "s")}.";
        }
        // a man whose move you turned down will not sign again with you (CareerGame.Suitors)
        if (staying && MyClub(c) is { } mine && SuitorOf(playerId, mine) is { } wanted)
        {
            answer = Haggle.Rejected;
            return $"{p.Name} wanted the move to {ClubName(wanted.Suitor)} that you turned down, and will not sign a new contract with you.";
        }
        var (keen, why) = WageKeenness(playerId, p.Age, p.Level, staying, c.Date);
        // a man other clubs would take knows it, and holds his figure. He cannot be signed from
        // under you mid-contract the way a transfer target can, so the rival only hardens him —
        // what it costs you is in June, not today (docs/negotiation.md)
        var t = BeginTalk(TalkKinds.Contract, playerId, staying ? MyClub(c) : p.ClubId, null, p.Terms!.Wage, keen,
            WageGiveaway, playerId * 3 + 1, why, c.Date,
            rival: staying ? RivalFor(playerId, p.Level, 0, MyClub(c) ?? 0, c.Date) : null);
        var insulted = Insulted(t, offered, c.Date);
        // what he asked for with these terms is what he takes, however the sums round
        if (factor != 1 && offer >= Said(t.Wants ?? t.Asking)) offered = Math.Max(offered, t.Wants ?? t.Asking);
        (answer, wants) = Push(t, offered, c.Date);
        wants = Said(wants);
        talk = WithTerms(ViewOf(TalkOn(TalkKinds.Contract, playerId) ?? t, c.Date), factor);
        return answer switch
        {
            Haggle.Agreed => null,
            Haggle.BrokenOff when insulted => $"{p.Name} is paid €{Money(ContractOf(playerId)?.Wage ?? 0)} a week and takes €{Money(offer)} as an insult. "
                             + $"The talks are over, and he will not sit down again for {TalkCoolOff} days.",
            Haggle.BrokenOff => $"{p.Name} has broken off contract talks. He will not sit down again for {TalkCoolOff} days.",
            Haggle.Rejected => $"{p.Name} will not look at €{Money(offer)} a week. He wants €{Money(wants)}, "
                             + $"and another offer like that will end it — {t.Why}.",
            _ => $"{p.Name} wants €{Money(wants)} a week"
                 + (wants < Said(t.Asking) ? $", down from the €{Money(Said(t.Asking))} he opened at. " : ". ")
                 + $"{Capital(t.Why)}"
                 + (talk.Clock is { } clock ? $", {clock}" : "")
                 + (talk.Rival is { } rival ? $". {rival} would take him" : "")
                 + ".",
        };
    }

    // ---- somebody else in for him ----

    /// <summary>How many of the clubs that could take him are looked at when deciding if one is in.</summary>
    const int RivalsLookedAt = 10;

    /// <summary>
    /// Whether somebody else is in for this player, and who.
    ///
    /// <para>
    /// Nothing in a negotiation used to know that another club wanted the same man, which is the
    /// thing that really moves a price in football. A rival is not invented out of nothing: it is
    /// drawn from the clubs that could actually take him — his level against their eleven, and a
    /// transfer budget that covers the fee — which is the same question
    /// <see cref="Buyer"/> asks for a bid out of the blue. A player nobody else could take has no
    /// rival, and a club is in for him only if it has a place for him in its own side
    /// (<see cref="ListedPlace"/>): the biggest of those is the one. There is no roll.
    /// </para>
    ///
    /// <para>
    /// It is settled once, when the talk opens: going back to the club tomorrow cannot conjure a
    /// rival away, or one into being.
    /// </para>
    /// </summary>
    internal long? RivalFor(long playerId, int level, long fee, long seller, DateOnly d)
    {
        var c = Require();
        var able = _conn.Rows<(long Club, double Strength)>("""
            SELECT s.club_id, s.strength FROM career_strength s JOIN career_club k ON k.club_id = s.club_id
            JOIN club cl ON cl.id = s.club_id
            WHERE @level >= s.strength - 3 AND @level <= s.strength + 5
              AND s.club_id <> @mine AND s.club_id <> @seller AND k.transfer_budget >= @fee
              AND cl.kind = 0 AND cl.parent_club_id IS NULL AND cl.competition_id IS NOT NULL
            ORDER BY s.strength DESC LIMIT @look
            """, new { level, mine = MyClub(c) ?? 0, seller, fee, look = RivalsLookedAt });
        var position = PositionOf(playerId);
        foreach (var (club, _) in able)
        {
            var squad = Squad(club, d).Select(x => (x.Position, x.Level)).ToList();
            if (ListedPlace(squad, Formations.ByName(ShapeOf(club)), position, level)) return club;
        }
        return null;
    }

    /// <summary>
    /// The day his club answers you is the day it has heard from both. The club in against you goes to
    /// its own ceiling (TransferRules.Ceiling), and if that beats what you offered, is a price they
    /// would sell at, and he would rather go there than to you, he signs for them. Otherwise they are
    /// out of it, and his club, with nobody else to wait for, is as keen as it was before them.
    /// </summary>
    /// <returns>The news, when he has gone; null when he is still there.</returns>
    /// <param name="said">The fee you named, when what they weigh is more than that: its terms are in <paramref name="offered"/>.</param>
    internal string? RivalTakes(TalkRow t, long offered, long wage, DateOnly d, long? said = null)
    {
        if (t.RivalClubId is not { } rival || t.ClubId is not { } seller) return null;
        var c = Require();
        var level = LevelOf(t.PlayerId);
        var age = AgeOf(t.PlayerId, d);
        var value = Economy.Value(level, age);
        var squad = Squad(rival, d);
        var xi = BestXi(rival, squad).Strength;
        var budget = Budgets(rival).Transfer;
        var ceiling = TransferRules.Ceiling(value, budget, level, (int)Math.Round(xi), age, DaysLeft(t.Kind, t.PlayerId, d));
        // what they would let him go for to them: a step over you, and never under what they ask today
        var fee = Math.Max(Haggling.AskAt(StanceOf(t, d), (int)t.Round), Economy.Round((long)(offered * RivalStep)));
        // whether their squad is full is a question about their FIRST TEAM, not a head count: the
        // source data lists whole clubs, youth and reserves included (the same trap as CareerGame.Market)
        var full = squad.Count(q => q.Level >= xi - FirstTeamBelow) >= FullSquad;
        var status = StatusIn(squad, t.PlayerId, level, age);
        var pays = Asks(t.PlayerId, value, level, age, ContractOf(t.PlayerId)?.Wage ?? 0, staying: false, 0, rival, d);
        var paysMore = ceiling > offered && ceiling >= fee;
        if (full || !paysMore || !Prefers(t.PlayerId, level, age, seller, (rival, xi, pays), (MyClub(c) ?? 0, ClubStrength(MyClub(c) ?? 0), wage)))
        {
            _conn.Execute("UPDATE career_bargain SET rival_club_id = NULL, keen = min(100, round(keen / @hard)) WHERE id = @Id",
                new { t.Id, hard = Haggling.RivalHardens });
            return null;
        }
        var name = PlayerName(t.PlayerId);
        // out of a window the rival agrees the deal, and he moves when one opens (CareerGame.Agreed)
        if (WindowShut(d))
            Agree(t.PlayerId, seller, rival, AgreedKinds.Transfer, fee, pays, Contracts.Years(age, status), status,
                Contracts.ReleaseClause(value, status), null, null, false, d);
        else
            Move(t.PlayerId, seller, rival, fee, pays, Contracts.Years(age, status), status, Contracts.ReleaseClause(value, status), d);
        var text = $"{ClubName(rival)} have " + (WindowShut(d) ? "agreed a deal for" : "signed") + $" {name} from {ClubName(seller)} for €{Money(fee)}. "
                 + $"You offered €{Money(said ?? offered)}: they paid more, and he preferred to go there.";
        Send(d, "transfer", $"{name} joins {ClubName(rival)}", text, "player", t.PlayerId, Importance.Alert,
            data: MoveCard("lost", t.PlayerId, seller, rival, d, fee: fee));
        return text;
    }

    /// <summary>How far over your bid a rival has to go for his club to take theirs.</summary>
    const double RivalStep = 1.05;

    /// <summary>Whether a man would go to the first club, and rather than to the second (Wishes.MoveScore).</summary>
    bool Prefers(long player, int level, int age, long from, (long Club, double Strength, long Wage) first, (long Club, double Strength, long Wage) second)
    {
        var who = Personality.Of(Seed, player);
        var paid = ContractOf(player)?.Wage ?? 0;
        var home = !LetGo(player, from);
        double Score((long Club, double Strength, long Wage) k) => Wishes.MoveScore(who, level, k.Strength, age, k.Wage, paid, home,
            age >= Wishes.VeteranAge ? Homecoming(player, k.Club) : Wishes.Elsewhere, GroundGap(k.Club, from), Away(player, from, k.Club)).Score;
        var there = Score(first);
        if (there < 0) return false;
        var here = Score(second);
        // the same pull either way: he takes the better side
        return there > here || (there == here && first.Strength > second.Strength);
    }
}
