using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// What stands behind the team besides its staff (docs/facilities.md): a training ground, medical
// and sports science, and the ground itself.
//
// The two facilities are ratings that move each summer like the academy (Sim.Facilities.Move), from
// what you put into them, and do something only where they stand above or below a club of yours'
// standing. The world's clubs are not kept: theirs are where their standing puts them, which does
// nothing. The ground grows with the club as it always has; what you can do is ask the board to
// build on it, and new seats are worth money only to a club that fills the ones it has.
public sealed partial class CareerGame
{
    // ---- the two facilities ----

    /// <summary>A facility's rating at a club, and the standing it is measured from.</summary>
    (double Rating, int Standing) FacilityOf(long club, string kind, SqliteTransaction? tx = null)
    {
        var standing = AcademyOf(club);
        var rating = _conn.ExecuteScalar<double?>("SELECT rating FROM career_facility WHERE club_id = @club AND kind = @kind",
            new { club, kind }, tx) ?? standing;
        return (rating, standing);
    }

    /// <summary>How far one of your club's facilities stands above (+1) or below (−1) its standing; 0 at any other club.</summary>
    internal double FacilityLift(long club, string kind, SqliteTransaction? tx = null)
    {
        if (Current is not { } c || MyClub(c) != club) return 0;
        var (rating, standing) = FacilityOf(club, kind, tx);
        return Sim.Facilities.Lift(rating, standing);
    }

    /// <summary>
    /// The summer, beside the academy: your two facilities a season on, towards your standing plus
    /// what you put in, and what you put in paid now for the season ahead.
    /// </summary>
    internal void MoveFacilities(DateOnly d)
    {
        var c = Require();
        if (MyClub(c) is not { } club || !Turning(club)) return;
        var f = _conn.Rows<(long Balance, long Running)>(
            "SELECT balance, (running_cost + operating_cost) * 52 FROM career_club WHERE club_id = @club", new { club }).FirstOrDefault();
        var paid = 0L;
        foreach (var kind in Sim.Facilities.Kinds)
        {
            var (rating, standing) = FacilityOf(club, kind);
            var spend = _conn.ExecuteScalar<long?>("SELECT spend FROM career_facility WHERE club_id = @club AND kind = @kind",
                new { club, kind }) ?? 0;
            // nothing spent is an ordinary year's upkeep, which keeps it where a club of this size keeps it
            var lift = spend > 0 ? Intake.MoneyLift(spend, f.Running, f.Balance < 0) : f.Balance < 0 ? -5 : 0;
            _conn.Execute("""
                INSERT INTO career_facility (club_id, kind, rating, spend) VALUES (@club, @kind, @rating, 0)
                ON CONFLICT(club_id, kind) DO UPDATE SET rating = excluded.rating
                """, new { club, kind, rating = Sim.Facilities.Move(rating, standing, lift) });
            paid += spend;
        }
        if (paid > 0)
            _conn.Execute("UPDATE career_club SET balance = balance - @paid, out_running = out_running + @paid WHERE club_id = @club",
                new { club, paid });
    }

    /// <summary>What you put into a facility each season, paid in the summer.</summary>
    public FacilitiesView SetFacilitySpend(string kind, long spend)
    {
        var c = Require();
        var club = AtWork(c);
        if (!Sim.Facilities.Kinds.Contains(kind)) throw new InvalidOperationException("no such facility");
        if (spend < 0) throw new InvalidOperationException("a facility cannot be paid less than nothing");
        var (rating, _) = FacilityOf(club, kind);
        _conn.Execute("""
            INSERT INTO career_facility (club_id, kind, rating, spend) VALUES (@club, @kind, @rating, @spend)
            ON CONFLICT(club_id, kind) DO UPDATE SET spend = excluded.spend
            """, new { club, kind, rating, spend });
        return FacilitiesOf();
    }

    // ---- the ground ----

    internal sealed record GroundRow(long Built, long Building, string? Starts, string? Opens, long Cost, long Paid, long Monthly,
                                     string? Refused, string? Size);

    GroundRow? GroundOf(long club, SqliteTransaction? tx = null) => _conn.Rows<GroundRow>("""
        SELECT built AS Built, building AS Building, starts AS Starts, opens AS Opens, cost AS Cost, paid AS Paid, monthly AS Monthly,
               refused AS Refused, size AS Size FROM career_ground WHERE club_id = @club
        """, new { club }, tx).FirstOrDefault();

    /// <summary>
    /// What building has done to the seats today: the stands put up, less the tenth of the ground
    /// that is shut while works are on. Nothing at a club that never built.
    /// </summary>
    internal int ExtraSeats(long club, int demand, DateOnly today, SqliteTransaction? tx = null)
    {
        if (GroundOf(club, tx) is not { } g) return 0;
        var closed = g.Building > 0 && g.Starts != null && string.CompareOrdinal(Iso(today), g.Starts) >= 0 ? demand / 10 : 0;
        return (int)g.Built - closed;
    }

    /// <summary>The crowd and the share of the old ground it comes to, where the ground has been built on.</summary>
    internal (int Crowd, double Fill) CrowdAtBuiltGround(long club, int demand, int extra, double confidence, int yours, int visitors,
                                                         long ticket, long going, bool derby)
    {
        // the same four things as Fans.Fill, without the cap at a full ground: the cap is the seats
        var moodFill = Fans.Ordinary * Fans.Mood(confidence) * (1 + Math.Clamp((visitors - yours) / 120.0, -0.06, 0.22)) * (derby ? 1.25 : 1);
        var crowd = Sim.Facilities.CrowdWithStands(demand, demand + extra, moodFill, Fans.Price(ticket, going));
        return (crowd, demand <= 0 ? 0 : crowd / (double)demand);
    }

    /// <summary>How many of last season's home league matches were sold out, of how many — or this season's, before there are any.</summary>
    (int SoldOut, int Of) SellOuts(long club)
    {
        var rows = _conn.Rows<(long Crowd, long Capacity)>($"""
            SELECT a.crowd, a.capacity FROM career_attendance a JOIN fixture f ON f.id = a.fixture_id
            WHERE f.home_club_id = @club AND f.cup IS NULL AND f.cont_match_id IS NULL AND f.international_id IS NULL
            ORDER BY f.date DESC LIMIT {ClubFinance.HomeMatches}
            """, new { club }).ToList();
        return (rows.Count(r => r.Capacity > 0 && r.Crowd >= r.Capacity * 0.98), rows.Count);
    }

    /// <summary>The stands the board can be asked for, with their cost, how long they take and what they should bring.</summary>
    List<StandView> Stands(long club, DateOnly today)
    {
        var demand = (int)(_conn.ExecuteScalar<long?>("SELECT stadium FROM career_club WHERE club_id = @club", new { club }) ?? 0);
        var built = (int)(GroundOf(club)?.Built ?? 0);
        var going = GoingRate(club);
        var (soldOut, of) = SellOuts(club);
        var starts = NextJune(today);
        var list = new List<StandView>();
        foreach (var (size, share, name) in Sim.Facilities.Stands)
        {
            var seats = Math.Min((int)Math.Round((demand + built) * share / 100.0) * 100, Sim.Facilities.MostSeats - demand - built);
            if (seats <= 0) continue;
            var opens = new DateOnly(starts.Year + (size == "small" ? 0 : 1), 7, 1);
            // what the seats would take in a season: only the matches that sold out would have filled any of them
            var season = of == 0 ? 0 : Economy.Round(seats * (double)going * ClubFinance.HomeMatches * soldOut / of * 0.6);
            list.Add(new StandView(size, name, seats, Sim.Facilities.StandCost(seats, going), Iso(starts), Iso(opens), season));
        }
        return list;
    }

    static DateOnly NextJune(DateOnly today) => today < new DateOnly(today.Year, 6, 1) ? new DateOnly(today.Year, 6, 1) : new DateOnly(today.Year + 1, 6, 1);

    /// <summary>
    /// Asks the board to build. It answers from the facts: whether the ground is ever full, whether
    /// the bank can bear it, what it thinks of you, and what kind of board it is — told only in what
    /// it says. A no is remembered for six weeks.
    /// </summary>
    public GroundAnswer AskToExpand(string size)
    {
        var c = Require();
        var club = AtWork(c);
        var g = GroundOf(club);
        if (g is { Building: > 0 }) return new GroundAnswer(false, "The works already agreed come first. Ask again once they are finished.", FacilitiesOf());
        if (g?.Refused is { } r && c.Date < DateOnly.ParseExact(r, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(42))
            return new GroundAnswer(false, "The board gave you its answer on this not long ago. Leave it a few weeks.", FacilitiesOf());
        var stand = Stands(club, c.Date).FirstOrDefault(s => s.Size == size) ?? throw new InvalidOperationException("no such stand");
        var (soldOut, of) = SellOuts(club);
        var case_ = of == 0 ? 0 : soldOut / (double)of;
        var money = Finance(club);
        var cushion = money.WageBill * 52 / 6;
        var b = BoardCharacterOf(club, YourSeason(c)) ?? BoardCharacterToday(c, club, c.Date);
        var income = SeasonIncome(club, money);

        string? no = null;
        if (of < 5) no = "There is not a season of crowds to go on yet. Come back when the ground has been tested.";
        else if (case_ < 1.0 / 3) no = $"The ground was full {soldOut} times in {of}. Nobody builds seats for people who are not coming.";
        else if (c.BoardConfidence < Board.WarningBelow) no = "This is not the time for you to be asking the board to build anything.";
        else if (b.Careful >= 0.6 && (size != "small" || case_ < 0.6))
            no = size == "small" ? "The board want the ground full far more often before they put money into it."
                : "The board will not take on anything that size. A corner, perhaps, if the ground keeps filling.";
        else if (money.Balance - stand.Cost < cushion && !(b.Backed >= 0.5 && money.Balance + income - stand.Cost >= cushion))
            no = $"€{Money(stand.Cost)} would leave the club with less than two months of wages in the bank. Not now.";
        else if (b.Develops >= 0.5 && b.Careful >= 0.4 && size == "large")
            no = "The board ask which matters more to this club, a new ground or the academy. They will not do both, and they lean to the boys.";

        if (no != null)
        {
            _conn.Execute("""
                INSERT INTO career_ground (club_id, refused) VALUES (@club, @day) ON CONFLICT(club_id) DO UPDATE SET refused = excluded.refused
                """, new { club, day = Iso(c.Date) });
            return new GroundAnswer(false, no, FacilitiesOf());
        }
        var starts = DateOnly.ParseExact(stand.Starts, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var opens = DateOnly.ParseExact(stand.Opens, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var months = Math.Max(1, (opens.Year - starts.Year) * 12 + opens.Month - starts.Month);
        _conn.Execute("""
            INSERT INTO career_ground (club_id, building, starts, opens, cost, paid, monthly, size)
            VALUES (@club, @seats, @starts, @opens, @cost, 0, @monthly, @size)
            ON CONFLICT(club_id) DO UPDATE SET building = excluded.building, starts = excluded.starts, opens = excluded.opens,
                cost = excluded.cost, paid = 0, monthly = excluded.monthly, size = excluded.size, refused = NULL
            """, new { club, seats = stand.Seats, starts = stand.Starts, opens = stand.Opens, cost = stand.Cost,
                       monthly = Economy.Round(stand.Cost / (double)months), size });
        var said = b.Backed >= 0.5 ? "The board have found the money. They want it full."
            : $"The board agree. Works start on {starts.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)} and are paid month by month.";
        Send(c.Date, "board", $"The board agree to build: {stand.Name.ToLowerInvariant()}",
            $"{stand.Seats:N0} new seats for €{Money(stand.Cost)}, paid monthly while the works are on. "
            + $"Works start on {starts.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}, and a tenth of the ground is shut while they are; "
            + $"the new seats open on {opens.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}.");
        return new GroundAnswer(true, said, FacilitiesOf());
    }

    /// <summary>The 1st of the month: the works paid for, and a stand opened on its day.</summary>
    internal void GroundMonth(DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club || GroundOf(club) is not { Building: > 0 } g) return;
        var today = Iso(d);
        if (g.Starts != null && string.CompareOrdinal(today, g.Starts) >= 0 && g.Paid < g.Cost)
        {
            var pay = Math.Min(g.Monthly, g.Cost - g.Paid);
            _conn.Execute("UPDATE career_club SET balance = balance - @pay, out_running = out_running + @pay WHERE club_id = @club", new { club, pay });
            _conn.Execute("UPDATE career_ground SET paid = paid + @pay WHERE club_id = @club", new { club, pay });
        }
        g = GroundOf(club)!;
        if (g.Opens != null && string.CompareOrdinal(today, g.Opens) >= 0)
        {
            // what is left of the bill is settled with the keys
            var rest = g.Cost - g.Paid;
            if (rest > 0)
                _conn.Execute("UPDATE career_club SET balance = balance - @rest, out_running = out_running + @rest WHERE club_id = @club", new { club, rest });
            _conn.Execute("UPDATE career_ground SET built = built + building, building = 0, starts = NULL, opens = NULL, paid = cost WHERE club_id = @club",
                new { club });
            Send(d, "news", "The new seats are open", $"{g.Building:N0} more seats from today. They are worth something only when the ground fills.",
                importance: Importance.Stop);
        }
    }

    // ---- the screen ----

    /// <summary>The two facilities and the ground, for Club → Supporters → The club behind the team.</summary>
    public FacilitiesView FacilitiesOf()
    {
        var c = Require();
        var club = AtWork(c);
        var rows = Sim.Facilities.Kinds.Select(kind =>
        {
            var (rating, standing) = FacilityOf(club, kind);
            var spend = _conn.ExecuteScalar<long?>("SELECT spend FROM career_facility WHERE club_id = @club AND kind = @kind", new { club, kind }) ?? 0;
            var d = Sim.Facilities.Lift(rating, standing);
            var what = kind == Sim.Facilities.Training
                ? Effect(Sim.Facilities.Growth(d), "players develop", "faster", "slower")
                : Effect(1 / Sim.Facilities.InjuryChance(d) , "training injuries are", "rarer", "more common")
                  + "; " + Effect(1 / (Sim.Facilities.Treated(1000, d) / 1000.0), "injuries heal", "faster", "slower");
            return new FacilityView(kind, kind == Sim.Facilities.Training ? "Training ground" : "Medical and sports science",
                (int)Math.Round(rating), standing, spend, UpperFirst(what));
        }).ToList();
        var demand = (int)(_conn.ExecuteScalar<long?>("SELECT stadium FROM career_club WHERE club_id = @club", new { club }) ?? 0);
        var g = GroundOf(club);
        var running = _conn.ExecuteScalar<long?>("SELECT (running_cost + operating_cost) * 52 FROM career_club WHERE club_id = @club", new { club }) ?? 0;
        var (soldOut, of) = SellOuts(club);
        return new FacilitiesView(rows, Intake.AiSpend(running, 1), demand + ExtraSeats(club, demand, c.Date), (int)(g?.Built ?? 0), soldOut, of,
            g is { Building: > 0 } ? new WorksView(g.Size ?? "", (int)g.Building, g.Starts!, g.Opens!, g.Cost, g.Paid) : null,
            g is { Building: > 0 } ? [] : Stands(club, c.Date));
    }

    /// <summary>"players develop 3% faster than at a club your size", or that it is the same.</summary>
    static string Effect(double factor, string what, string better, string worse)
    {
        var pc = (int)Math.Round((factor - 1) * 100);
        return pc == 0 ? $"{what} as at any club your size" : $"{what} {Math.Abs(pc)}% {(pc > 0 ? better : worse)} than at a club your size";
    }
}

/// <param name="Rating">0-100.</param>
/// <param name="Standing">Where a club of your size keeps it.</param>
/// <param name="Spend">What you put in each summer.</param>
/// <param name="What">What it does, in words.</param>
public sealed record FacilityView(string Kind, string Name, int Rating, int Standing, long Spend, string What);

public sealed record StandView(string Size, string Name, int Seats, long Cost, string Starts, string Opens, long Season);

public sealed record WorksView(string Size, int Seats, string Starts, string Opens, long Cost, long Paid);

/// <param name="Ordinary">An ordinary year's spending on a facility: a tenth of the running costs.</param>
/// <param name="Seats">The seats today, with what has been built and less what the works have shut.</param>
/// <param name="Built">Seats the club has added itself.</param>
public sealed record FacilitiesView(IReadOnlyList<FacilityView> Facilities, long Ordinary, int Seats, int Built, int SoldOut, int Of,
                                    WorksView? Works, IReadOnlyList<StandView> Stands);

public sealed record GroundAnswer(bool Yes, string Said, FacilitiesView Facilities);
