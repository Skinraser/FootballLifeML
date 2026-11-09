using Dapper;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// Contracts (wages, length, renewals, expiry) and how players grow, decline and retire.
public sealed partial class CareerGame
{
    internal sealed record ContractRow(long PlayerId, long ClubId, long Wage, string Starts, string Ends, long? ReleaseClause, string Status);

    const string ContractColumns = "player_id AS PlayerId, club_id AS ClubId, wage AS Wage, starts AS Starts, ends AS Ends, release_clause AS ReleaseClause, status AS Status";

    static readonly string[] OutfieldColumns = Schemas.OutfieldAbilities.Select(Schemas.ColumnOf).ToArray();
    static readonly string[] KeeperColumns = Schemas.Abilities.Skip(20).Select(Schemas.ColumnOf).ToArray();
    /// <summary>What goes first with age.</summary>
    static readonly HashSet<string> Physical = ["speed", "acceleration", "stamina"];

    /// <summary>His contract, if it's with the club he's at now (a move made in the database leaves the old one behind until the next season).</summary>
    /// <summary>
    /// The club a contract has to belong to for it to count: the club the player is at, or, while
    /// he is out on loan, the club that still owns him (CareerGame.Loans).
    /// </summary>
    const string ContractClub = """
        coalesce((SELECT owner_club_id FROM loan WHERE player_id = c.player_id),
                 (SELECT club_id FROM player WHERE id = c.player_id))
        """;

    internal ContractRow? ContractOf(long playerId) => _conn.Rows<ContractRow>($"""
        SELECT {ContractColumns} FROM contract c WHERE player_id = @playerId AND club_id = {ContractClub}
        """, new { playerId }).FirstOrDefault();

    /// <summary>The contracts of the players turning out for a club, the ones in on loan among them.</summary>
    Dictionary<long, ContractRow> ContractsAt(long clubId) => _conn.Rows<ContractRow>($"""
        SELECT {ContractColumns} FROM contract c WHERE club_id = {ContractClub}
          AND (SELECT club_id FROM player WHERE id = c.player_id) = @clubId
        """, new { clubId }).ToDictionary(c => c.PlayerId);

    /// <summary>A club's weekly wages: his contract's wage, or what a contract would pay him.</summary>
    long WageBill(long clubId, IReadOnlyList<SquadPlayer> squad)
    {
        var contracts = ContractsAt(clubId);
        var loans = LoanShares();
        long Wage(long id, int level, int age) =>
            contracts.TryGetValue(id, out var k) ? k.Wage : Economy.Wage(Economy.Value(level, age));
        // a player in on loan costs the club its share of his wages
        var bill = squad.Sum(p => loans.FirstOrDefault(l => l.PlayerId == p.Id) is { Club: var at } l && at == clubId
            ? Economy.Round(Wage(p.Id, p.Level, p.Age) * l.Share)
            : Wage(p.Id, p.Level, p.Age));
        // and one it has sent out still costs it the rest of his
        foreach (var l in loans.Where(l => l.Owner == clubId && l.Club != clubId))
        {
            var wage = ContractOf(l.PlayerId)?.Wage ?? 0;
            bill += Economy.Round(wage * (1 - l.Share));
        }
        // and the people who coach them are on the payroll too (docs/training-and-staff.md)
        return bill + StaffWages(clubId);
    }

    /// <summary>
    /// Gives every player at the league's clubs a contract and a potential if he has none, and
    /// notes his level as the season starts. Generated contracts follow his place in the squad.
    /// </summary>
    void EnsurePeople(Dictionary<long, List<SquadPlayer>> squads, int season, DateOnly at)
    {
        var c = Require();
        var contracts = _conn.Rows<(long Player, long Club)>("SELECT player_id, club_id FROM contract").ToDictionary(x => x.Player, x => x.Club);
        var growth = _conn.Rows<long>("SELECT player_id FROM player_growth").ToHashSet();
        using var tx = _conn.BeginTransaction();
        foreach (var (club, squad) in squads)
        {
            var ranked = squad.OrderByDescending(p => p.Level).ToList();
            for (var i = 0; i < ranked.Count; i++)
            {
                var p = ranked[i];
                if (!contracts.TryGetValue(p.Id, out var at_) || at_ != club)
                {
                    var rng = Seeded.Rng(c.Seed, 3, p.Id);
                    var status = SquadStatus.Of(i, p.Age);
                    var value = Economy.Value(p.Level, p.Age);
                    SignContract(p.Id, club, Contracts.Wage(value, status), Contracts.Years(p.Age, rng), status, season,
                        at.AddYears(-rng.Next(0, 3)), Contracts.ReleaseClause(value, rng), tx);
                }
                if (growth.Contains(p.Id))
                    _conn.Execute("UPDATE player_growth SET season_start_level = @level WHERE player_id = @id", new { level = p.Level, id = p.Id }, tx);
                else
                    _conn.Execute("INSERT INTO player_growth (player_id, potential, season_start_level) VALUES (@id, @potential, @level)",
                        new { id = p.Id, potential = Growth.Potential(p.Level, p.Age, Seeded.Rng(c.Seed, 5, p.Id)), level = p.Level }, tx);
            }
        }
        tx.Commit();
    }

    /// <summary>A contract from <paramref name="season"/> for <paramref name="years"/> seasons (to 30 June of the last).</summary>
    /// <param name="after">
    /// The season the years are counted from, when they are being added to a deal he already has:
    /// the season his present contract runs to. Left out, they are counted from the season given,
    /// which is what a player joining signs — his first season is the one being played.
    /// </param>
    void SignContract(long playerId, long clubId, long wage, int years, string status, int season, DateOnly starts, long? releaseClause,
                      SqliteTransaction tx, int? after = null) =>
        _conn.Execute("""
            INSERT INTO contract (player_id, club_id, wage, starts, ends, release_clause, status)
            VALUES (@playerId, @clubId, @wage, @starts, @ends, @releaseClause, @status)
            ON CONFLICT(player_id) DO UPDATE SET club_id = excluded.club_id, wage = excluded.wage, starts = excluded.starts,
                ends = excluded.ends, release_clause = excluded.release_clause, status = excluded.status
            """, new { playerId, clubId, wage, starts = Iso(starts),
                      ends = Iso(SeasonCalendar.End((after ?? season - 1) + Math.Max(1, years))), releaseClause, status }, tx);

    /// <summary>The season a contract's end date falls in: 30 June 2027 is the end of 2026/27.</summary>
    static int? SeasonEnding(string? ends) =>
        ParseDate(ends) is { } d ? (d.Month >= 7 ? d.Year : d.Year - 1) : null;

    /// <summary>The place a player would have in a squad, by level.</summary>
    static string StatusIn(IReadOnlyList<SquadPlayer> squad, long playerId, int level, int age) =>
        SquadStatus.Of(squad.Count(p => p.Id != playerId && p.Level > level), age);

    /// <summary>
    /// Extends one of your players. The seasons you offer are <b>added</b> to the deal he has: one
    /// season on a contract running to the end of 2026/27 takes it to the end of 2027/28.
    /// <para>
    /// It used to be read as the length of a whole new contract starting this season, which made
    /// anybody who would only sign for one more year — every player of 33 and over — impossible to
    /// keep: the single season he would give you ended on the day his contract already ended, and
    /// the offer was refused for not being longer than what he had.
    /// </para>
    /// </summary>
    public PlayerCard Renew(long playerId, long wage, int years)
    {
        var c = Require();
        AtWork(c);
        var p = Player(playerId);
        if (!p.Yours) throw new InvalidOperationException($"{p.Name} isn't your player");
        var terms = p.Terms!;
        if (years < 1 || years > terms.MaxYears)
            throw new ArgumentException(
                $"{p.Name} will add 1 to {terms.MaxYears} season{(terms.MaxYears == 1 ? "" : "s")} to his contract");
        // counted from the season his present deal runs to, or from this one when it has already
        // run out or he has no contract at all
        var after = Math.Max(SeasonEnding(p.Contract?.Ends) ?? c.SeasonYear - 1, c.SeasonYear - 1);
        var ends = Iso(SeasonCalendar.End(after + years));
        if (wage < terms.Wage) throw new InvalidOperationException($"{p.Name} wants €{Money(terms.Wage)} a week to sign");
        var money = Finance(c.ClubId);
        if (money.WageBill - (p.Contract?.Wage ?? 0) + wage > money.WageBudget)
            throw new InvalidOperationException("that wage would take you over your wage budget");
        using (var tx = _conn.BeginTransaction())
        {
            SignContract(playerId, c.ClubId, wage, years, terms.Status, c.SeasonYear, c.Date, p.Contract?.ReleaseClause, tx, after);
            tx.Commit();
        }
        Send(c.Date, "contract", $"{p.Name} signs a new contract", $"{p.Name} has signed until {ends} for €{Money(wage)} a week.", "player", playerId);
        return Player(playerId);
    }

    // ---- the year's turning points ----

    /// <summary>1 January: half a season of growth, and a reminder of the contracts that end in the summer.</summary>
    void NewYear(DateOnly d)
    {
        GrowthStep(d);
        var c = Require();
        var ending = _conn.Rows<(string Name, string Ends)>("""
            SELECT p.name, k.ends FROM contract k JOIN player p ON p.id = k.player_id
            WHERE k.club_id = @club AND p.club_id = @club AND k.ends <= @end ORDER BY p.level DESC
            """, new { club = MyClub(c), end = Iso(SeasonCalendar.End(c.SeasonYear)) });
        if (ending.Count > 0)
            Send(d, "contract", $"{ending.Count} contract{(ending.Count == 1 ? "" : "s")} end this summer",
                $"These players leave on a free on 30 June unless they sign again: {string.Join(", ", ending.Select(e => e.Name))}. Offer new contracts from their cards.",
                importance: Importance.Stop);
    }

    /// <summary>
    /// How long before a contract runs out the warnings start, and how often they come: four
    /// weeks out, then every week, then on the eve of the day he is free to go. A player leaving
    /// should never be a surprise found out after he has gone.
    /// </summary>
    static readonly int[] ContractWarningDays = [28, 21, 14, 7, 1];

    /// <summary>
    /// The players of yours whose contract runs out on one of the warning beats from this day.
    /// Nothing is written; <see cref="WarnAboutContracts"/> is what tells you.
    /// </summary>
    List<(long Id, string Name, string Ends, int In)> ContractsRunningOut(DateOnly day)
    {
        var c = Current;
        if (c == null) return [];
        var beats = ContractWarningDays.ToDictionary(n => Iso(day.AddDays(n)), n => n);
        return _conn.Rows<(long Id, string Name, string Ends)>(
            """
            SELECT p.id, p.name, k.ends FROM contract k JOIN player p ON p.id = k.player_id
            WHERE k.club_id = @club AND p.club_id = @club AND k.ends IN @ends
            ORDER BY p.level DESC, p.name
            """, new { club = c.ClubId, ends = beats.Keys.ToList() })
            .Select(x => (x.Id, x.Name, x.Ends, beats[x.Ends]))
            .ToList();
    }

    /// <summary>
    /// Tells you about a contract about to run out, and says so plainly enough to act on. Returns
    /// the line the career stops on, or null when there is nothing to say today.
    /// </summary>
    internal string? WarnAboutContracts(DateOnly day)
    {
        var going = ContractsRunningOut(day);
        if (going.Count == 0) return null;
        var soonest = going.Min(g => g.In);
        var when = soonest == 1 ? "tomorrow" : $"in {soonest} days";
        var who = string.Join(", ", going.Select(g => g.Name));
        var subject = going.Count == 1
            ? $"{going[0].Name}'s contract runs out {when}"
            : $"{going.Count} contracts run out soon";
        var body = going.Count == 1
            ? $"{going[0].Name} is out of contract on {going[0].Ends} and leaves on a free unless he signs again. Offer him a new deal from his card."
            : $"These players are out of contract within the month and leave on a free unless they sign again: {who}. Offer new deals from their cards.";
        Send(day, "contract", subject, body, going.Count == 1 ? "player" : null, going.Count == 1 ? going[0].Id : null, Importance.Alert);
        return going.Count == 1
            ? $"{going[0].Name}'s contract runs out {when} — offer him a new deal or he leaves on a free"
            : $"{going.Count} contracts run out within the month: {who}";
    }

    /// <summary>30 June: the second half of the season's growth, retirements, and contracts that run out.</summary>
    void Summer(DateOnly d)
    {
        GrowthStep(d);
        Retirements(d);
        Expiries(d);
        // every loan runs to the end of the season, so they all end here and the players go back
        // to the clubs that own them before anything counts a squad
        ReturnLoans(d);
        // whoever retired or ran out of contract leaves a gap; a club too thin to field a side
        // brings youth through to fill it
        FillThinSquads(d);
        // and, with the squads as they will start the season, every club of the world is given
        // next season's money out of what it earned over the one just gone (docs/economy.md)
        PlanFinances(d, d.Year - 1);
        // men leave the game over a summer and others come back into it
        FillStaffMarket(d);
    }

    /// <summary>Half a season of growth or decline for every player at the league's clubs.</summary>
    void GrowthStep(DateOnly d)
    {
        var c = Require();
        var squads = Squads(c.CompetitionId, d);
        var growth = _conn.Rows<(long Id, long Potential, double Fraction)>("SELECT player_id, potential, fraction FROM player_growth")
            .ToDictionary(g => g.Id, g => (g.Potential, g.Fraction));
        var statuses = _conn.Rows<(long Id, string Status)>("SELECT player_id, status FROM contract").ToDictionary(x => x.Id, x => x.Status);
        var playing = PlayingTime(d);
        var report = new List<(string Name, int Change)>();
        // who coaches each club, what your own squad is working on, and what each of your players
        // works on of his own (docs/training-and-staff.md)
        var (emphasis, intensity) = Plan();
        var focuses = Focuses();
        var myClub = MyClub(c) ?? 0;
        WarmStaff();
        using (var tx = _conn.BeginTransaction())
        {
            foreach (var (club, squad) in squads)
            foreach (var p in squad)
            {
                var staff = StaffAt(club);
                var mine = club == myClub;
                var factor = TrainingRules.GrowthFactor(staff, p.Position == Positions.GK,
                    mine ? emphasis : Emphasis.Balanced, mine ? intensity : Intensity.Normal, p.Position, p.Age);
                var rng = Seeded.Rng(c.Seed, 4, p.Id * 100_000 + d.DayNumber);
                if (!growth.TryGetValue(p.Id, out var g))
                {
                    g = (Growth.Potential(p.Level, p.Age, Seeded.Rng(c.Seed, 5, p.Id)), 0);
                    _conn.Execute("INSERT INTO player_growth (player_id, potential, season_start_level) VALUES (@id, @potential, @level)",
                        new { id = p.Id, potential = g.Potential, level = p.Level }, tx);
                }
                var step = Growth.Step(p.Level, (int)g.Potential, p.Age, playing(p, statuses.GetValueOrDefault(p.Id, SquadStatus.Rotation)), rng);
                // coaching brings a player on faster and lets him go more slowly; it never turns
                // one into the other
                var total = g.Fraction + (step > 0 ? step * factor : step / factor);
                var change = (int)Math.Truncate(total);
                var fraction = total - change;
                if (change > 0 && p.Level + change > g.Potential)
                {
                    change = Math.Max(0, (int)g.Potential - p.Level);
                    fraction = 0;
                }
                if (change != 0) ChangeAbilities(p, change, tx, BiasFor(p.Id, club, myClub, emphasis, focuses));
                _conn.Execute("UPDATE player_growth SET fraction = @fraction WHERE player_id = @id", new { fraction, id = p.Id }, tx);
                if (club == c.ClubId && change != 0) report.Add((p.Name, change));
            }
            tx.Commit();
        }
        if (report.Count == 0) return;
        var up = report.Where(r => r.Change > 0).OrderByDescending(r => r.Change).Take(8).Select(r => $"{r.Name} +{r.Change}").ToList();
        var down = report.Where(r => r.Change < 0).OrderBy(r => r.Change).Take(8).Select(r => $"{r.Name} {r.Change}").ToList();
        Send(d, "development", "Development report",
            (up.Count > 0 ? $"Improved: {string.Join(", ", up)}. " : "") + (down.Count > 0 ? $"Declined: {string.Join(", ", down)}." : ""));
    }

    /// <summary>
    /// How much each player played since the last growth step (1 January or the season's start):
    /// his share of his club's minutes. A youngster who plays every week grows fastest; one who
    /// never plays grows a quarter as fast. Before any match is played, his squad status stands in.
    /// </summary>
    Func<SquadPlayer, string, double> PlayingTime(DateOnly d)
    {
        var from = d.Month == 1 ? SeasonCalendar.Start(d.Year - 1) : new DateOnly(d.Year, 1, 1);
        var range = new { from = Iso(from), to = Iso(d), competition = Require().CompetitionId };
        var minutes = _conn.Rows<(long Player, long Minutes)>("""
            SELECT m.player_id, sum(m.minute_off - m.minute_on) FROM player_match m JOIN fixture f ON f.id = m.fixture_id
            WHERE f.date >= @from AND f.date <= @to GROUP BY m.player_id
            """, range).ToDictionary(x => x.Player, x => x.Minutes);
        var matches = _conn.Rows<(long Club, long Matches)>("""
            SELECT club, count(*) FROM (
                SELECT home_club_id AS club FROM fixture
                WHERE home_goals IS NOT NULL AND competition_id = @competition AND date >= @from AND date <= @to
                UNION ALL SELECT away_club_id FROM fixture
                WHERE home_goals IS NOT NULL AND competition_id = @competition AND date >= @from AND date <= @to)
            GROUP BY club
            """, range).ToDictionary(x => x.Club, x => x.Matches);
        return (p, status) => matches.TryGetValue(p.ClubId, out var n) && n > 0
            ? 0.25 + 0.75 * Math.Min(1, minutes.GetValueOrDefault(p.Id) / (n * 90.0) * 1.25)
            : SquadStatus.Playing(status);
    }

    /// <summary>Moves a player's level by <paramref name="change"/>: every ability he's judged by, and with age his pace and stamina a little more.</summary>
    /// <param name="bias">
    /// Abilities his training puts an extra point into when he improves (CareerGame.Training).
    /// </param>
    void ChangeAbilities(SquadPlayer p, int change, SqliteTransaction tx, IReadOnlyList<string>? bias = null)
    {
        var row = db.Row(Schemas.Player, p.Id, tx);
        var columns = p.Position == Positions.GK ? KeeperColumns : OutfieldColumns;
        var changes = new Dictionary<string, object?>();
        foreach (var col in columns)
        {
            var extra = change < 0 && Physical.Contains(col) ? -1 : 0;
            if (change > 0 && bias != null && bias.Contains(col)) extra += 1;
            changes[col] = (long)Math.Clamp(Convert.ToInt32(row[col]) + change + extra, 40, 99);
        }
        db.Update(Schemas.Player, p.Id, changes, "career", tx);
    }

    void Retirements(DateOnly d)
    {
        var c = Require();
        var gone = new List<(string Name, long Club, int Level)>();
        var squads = Squads(c.CompetitionId, d);
        using (var tx = _conn.BeginTransaction())
        {
            foreach (var (club, squad) in squads)
            foreach (var p in squad.Where(p => p.Age >= 34))
            {
                if (!Growth.Retires(p.Age, p.Level, Seeded.Rng(c.Seed, 6, p.Id * 10_000 + d.Year))) continue;
                LeaveClub(p.Id, club, d, tx);
                _conn.Execute("""
                    INSERT INTO player_growth (player_id, potential, season_start_level, retired) VALUES (@id, @level, @level, 1)
                    ON CONFLICT(player_id) DO UPDATE SET retired = 1
                    """, new { id = p.Id, level = p.Level }, tx);
                gone.Add((p.Name, club, p.Level));
            }
            tx.Commit();
        }
        var yours = gone.Where(g => g.Club == c.ClubId).Select(g => g.Name).ToList();
        if (yours.Count > 0)
            Send(d, "development", "Retirements", $"Retiring from your squad: {string.Join(", ", yours)}.", importance: Importance.Stop);
        var known = gone.Where(g => g.Club != c.ClubId).OrderByDescending(g => g.Level).Take(10).Select(g => $"{g.Name} ({ClubName(g.Club)})").ToList();
        if (known.Count > 0) Send(d, "news", "Players retiring this summer", string.Join(", ", known) + ".");
    }

    /// <summary>
    /// Contracts that end this summer: your players leave on a free; other clubs keep most of
    /// the players they rely on and let the rest go.
    /// </summary>
    void Expiries(DateOnly d)
    {
        var c = Require();
        var ending = _conn.Rows<(long Player, string Name, long Club, string Status, long Level, string BirthDate)>("""
            SELECT k.player_id, p.name, k.club_id, k.status, p.level, p.birth_date FROM contract k JOIN player p ON p.id = k.player_id
            WHERE p.club_id = k.club_id AND k.ends <= @end AND k.club_id IN (SELECT club_id FROM career_club)
            """, new { end = Iso(d) });
        var left = new List<string>();
        using (var tx = _conn.BeginTransaction())
        {
            foreach (var e in ending)
            {
                var age = Domain.Model.PlayerItem.AgeAt(e.BirthDate, d);
                var rng = Seeded.Rng(c.Seed, 7, e.Player * 10_000 + d.Year);
                var keep = e.Status switch { SquadStatus.Key or SquadStatus.Regular => 0.85, SquadStatus.Rotation or SquadStatus.Youth => 0.5, _ => 0.25 };
                if (age >= 33) keep /= 2;
                if (e.Club != c.ClubId && rng.NextDouble() < keep)
                {
                    var value = Economy.Value((int)e.Level, age);
                    SignContract(e.Player, e.Club, Contracts.Wage(value, e.Status), Contracts.Years(age, rng), e.Status, c.SeasonYear + 1, d, Contracts.ReleaseClause(value, rng), tx);
                    continue;
                }
                LeaveClub(e.Player, e.Club, d, tx);
                if (e.Club == c.ClubId) left.Add(e.Name);
            }
            tx.Commit();
        }
        if (left.Count > 0)
            Send(d, "contract", "Contracts ended", $"These players have left on a free: {string.Join(", ", left)}.", importance: Importance.Stop);
    }

    /// <summary>He leaves his club with no new one: no contract, out of your XI and off offers.</summary>
    void LeaveClub(long playerId, long clubId, DateOnly d, SqliteTransaction tx)
    {
        db.Update(Schemas.Player, playerId, new Dictionary<string, object?> { ["club_id"] = null }, "career", tx);
        _conn.Execute("DELETE FROM contract WHERE player_id = @playerId", new { playerId }, tx);
        _conn.Execute("DELETE FROM career_lineup WHERE player_id = @playerId", new { playerId }, tx);
        _conn.Execute("UPDATE transfer_offer SET status = 'gone' WHERE player_id = @playerId AND status = 'pending'", new { playerId }, tx);
        _conn.Execute("INSERT INTO transfer (date, player_id, from_club_id, to_club_id, fee) VALUES (@date, @playerId, @clubId, NULL, 0)",
            new { date = Iso(d), playerId, clubId }, tx);
    }
}
