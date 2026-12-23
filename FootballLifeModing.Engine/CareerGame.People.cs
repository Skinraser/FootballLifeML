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
        // a man without a contract is on what his place in the squad would pay him here (Uncontracted)
        var rank = squad.OrderByDescending(p => p.Level).Select((p, i) => (p.Id, i)).ToDictionary(x => x.Id, x => x.i);
        long Wage(long id, int level, int age) =>
            contracts.TryGetValue(id, out var k) ? k.Wage
                : Contracts.Wage(Economy.Value(level, age), SquadStatus.Of(rank.GetValueOrDefault(id), age), PayScale(clubId));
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
        // a club's B team is the same club (docs/b-team-plan.md): its men are under contract to it
        // as the first team's are, wherever its own league is
        squads = new Dictionary<long, List<SquadPlayer>>(squads);
        foreach (var club in squads.Keys.ToList())
            foreach (var side in LowerSides(club).Where(s => !squads.ContainsKey(s)))
                squads[side] = Squad(side, at);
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
                    SignContract(p.Id, club, Contracts.Wage(value, status, PayScale(club)), Contracts.Years(p.Age, status), status, season,
                        at.AddYears(-rng.Next(0, 3)), Contracts.ReleaseClause(value, status), tx);
                }
                if (growth.Contains(p.Id))
                    _conn.Execute("UPDATE player_growth SET season_start_level = @level WHERE player_id = @id", new { level = p.Level, id = p.Id }, tx);
                else
                    _conn.Execute("INSERT INTO player_growth (player_id, potential, season_start_level) VALUES (@id, @potential, @level)",
                        new { id = p.Id, potential = PotentialOf(p.Id, p.Level, p.Age, club), level = p.Level }, tx);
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
                      ends = Iso(ClubSeasonEnd(clubId, SeasonCalendar.End((after ?? season - 1) + Math.Max(1, years)))), releaseClause, status }, tx);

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
        var r = Talk(playerId, wage, years);
        if (r.Answer != "accepted") throw new InvalidOperationException(r.Message);
        return Player(playerId);
    }

    /// <summary>
    /// Offers one of your players a new deal, and gives back what he says: he signs, he names a
    /// number of his own, or he walks away from the talks for a while (docs/negotiation.md).
    /// <para>
    /// What he asks for is no longer a wall. Behind it is the least he would actually take, and
    /// how far the two are apart is how much he wants to stay — a man who loves the place and is
    /// playing every week comes down; an ambitious one with a year left and bigger clubs watching
    /// names his figure and holds it however often you go back.
    /// </para>
    /// </summary>
    /// <param name="extras">The role and the clause beside the wage; left out, both stay as they are.</param>
    public OfferResult Talk(long playerId, long wage, int years, ContractExtras? extras = null) => Talk(playerId, wage, years, OfferStep.Man, extras);

    OfferResult Talk(long playerId, long wage, int years, OfferStep step, ContractExtras? extras = null)
    {
        extras?.Check();
        var c = Require();
        AtWork(c);
        var p = Player(playerId);
        if (!p.Yours) throw new InvalidOperationException($"{p.Name} isn't your player");
        if (Retiring(playerId)) throw new InvalidOperationException($"{p.Name} has said this season is his last");
        NotAgreedYet(playerId, p.Name);
        var terms = p.Terms!;
        if (years < 1 || years > terms.MaxYears)
            throw new ArgumentException(
                $"{p.Name} will add 1 to {terms.MaxYears} season{(terms.MaxYears == 1 ? "" : "s")} to his contract");
        // counted from the season his present deal runs to, or from this one when it has already
        // run out or he has no contract at all
        var after = Math.Max(SeasonEnding(p.Contract?.Ends) ?? c.SeasonYear - 1, c.SeasonYear - 1);
        var ends = Iso(SeasonCalendar.End(after + years));
        var money = Finance(c.ClubId);
        if (money.WageBill - (p.Contract?.Wage ?? 0) + wage > money.WageBudget)
            throw new InvalidOperationException("that wage would take you over your wage budget");

        // first whether he wants to stay at all, as every other club's players decide
        // (CareerGame.Renewals, Sim/Renewal.cs); then the money
        var factor = AskFactor(p, extras, c.Date);
        if (YourRenewal(playerId, p, factor == 1 ? wage : (long)(wage / factor), c.Date, sending: step == OfferStep.Send, extras) is { } no) return no;
        if (step == OfferStep.Send)
        {
            if (Frozen(TalkKinds.Contract, playerId, c.Date) == null)
            {
                var due = Post(SentKinds.Renew, playerId, null, 0, wage, years, null, null, "man", 1, c.Date, extras: extras);
                return new OfferResult("sent", terms.Wage, "He has your offer and wants the night to think it over.", terms, null, Iso(due));
            }
        }

        if (WageTalk(playerId, p, wage, staying: true, out var answer, out var wants, out var talk, factor) is { } said)
        {
            if (answer == Haggle.Countered)
                Send(c.Date, "contract", $"{p.Name} wants more to stay", said, "player", playerId,
                    data: MoveCard("renewWants", playerId, null, c.ClubId, c.Date, wage: wage, asking: wants, until: ends));
            return new OfferResult(answer == Haggle.BrokenOff ? "broken" : "terms", wants, said,
                terms with { Wage = wants }, talk);
        }

        using (var tx = _conn.BeginTransaction())
        {
            SignContract(playerId, c.ClubId, wage, years, extras?.Role ?? terms.Status, c.SeasonYear, c.Date,
                extras == null ? p.Contract?.ReleaseClause : extras.Clause, tx, after);
            CloseTalks(playerId, tx);
            tx.Commit();
        }
        PromiseRole(playerId, terms.Status, extras?.Role, c.Date);
        var done = $"{p.Name} has signed until {ends} for €{Money(wage)} a week"
                 + (extras?.Clause is { } fee ? $", with a release clause of €{Money(fee)}." : ".");
        Send(c.Date, "contract", $"{p.Name} signs a new contract", done, "player", playerId,
            data: MoveCard("renewed", playerId, null, c.ClubId, c.Date, wage: wage, until: ends));
        return new OfferResult("accepted", wage, done, terms, talk);
    }

    // ---- the year's turning points ----

    /// <summary>1 January: half a season of growth, and a reminder of the contracts that end in the summer.</summary>
    void NewYear(DateOnly d)
    {
        // the calendar-year countries begin their season with the year
        CalendarYearSeasonBegins();
        GrowthStep(d);
        // and the rest of the world, which used to stand still (CareerGame.WorldGrowth)
        WorldGrowthStep(d);
        // and the skills the world's players pick up at their clubs' grounds (CareerGame.Learning)
        WorldSkills(d);
        var c = Require();
        if (MyClub(c) is not { } mine) return;
        // the end of your club's season: 30 June, or 31 December in a calendar-year country
        var end = ClubSeasonEnd(mine, SeasonCalendar.End(OnCalendarYear(mine) ? d.Year : c.SeasonYear));
        var ending = _conn.Rows<(long Id, string Name, string Ends)>("""
            SELECT p.id, p.name, k.ends FROM contract k JOIN player p ON p.id = k.player_id
            WHERE k.club_id = @club AND p.club_id = @club AND k.ends <= @end AND p.id NOT IN (SELECT player_id FROM transfer_agreed) ORDER BY p.level DESC
            """, new { club = mine, end = Iso(end) });
        var when = end.ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture);
        if (ending.Count > 0)
            Send(d, "contract", $"{ending.Count} contract{(ending.Count == 1 ? "" : "s")} end " + (end.Month == 12 ? "in December" : "this summer"),
                $"These players leave on a free on {when} unless they sign again: {string.Join(", ", ending.Select(e => e.Name))}. Offer new contracts from their cards.",
                importance: Importance.Stop,
                data: PeopleCard("warn", ending.Select(e => (e.Id, (long?)null, (string?)$"ends {e.Ends}", (int?)null)), d));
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
            WHERE k.club_id = @club AND p.club_id = @club AND k.ends IN @ends AND p.id NOT IN (SELECT player_id FROM transfer_agreed)
            ORDER BY p.level DESC, p.name
            """, new { club = MyClub(c) ?? 0, ends = beats.Keys.ToList() })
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
        // the newest warning is the one to read: the earlier ones stay in the inbox but no longer
        // count as unread, so a month of weekly reminders does not pile up
        _conn.Execute("UPDATE message SET read = 1 WHERE kind = 'contract' AND read = 0");
        Send(day, "contract", subject, body, going.Count == 1 ? "player" : null, going.Count == 1 ? going[0].Id : null, Importance.Alert,
            data: PeopleCard("warn", going.Select(g => (g.Id, (long?)null, (string?)(g.In == 1 ? "runs out tomorrow" : $"runs out in {g.In} days"), (int?)null)), day));
        return going.Count == 1
            ? $"{going[0].Name}'s contract runs out {when} — offer him a new deal or he leaves on a free"
            : $"{going.Count} contracts run out within the month: {who}";
    }

    /// <summary>
    /// 30 June: the second half of the season's growth, and the end of the season for every club
    /// of the July-to-June world — retirements, contracts that run out, loans home, the academy
    /// intake, next season's money. The calendar-year countries' clubs have theirs on 31 December
    /// (<see cref="ClubsSeasonEnd"/>).
    /// </summary>
    internal void Summer(DateOnly d)
    {
        GrowthStep(d);
        WorldGrowthStep(d);
        WorldSkills(d);
        ClubsSeasonEnd(d, calendarYear: false, world: true);
        // the managers' summer: standing earned or lost, and the old and the unwanted stopping
        // (CareerGame.ManagerPeople)
        ManagersSummer(d, (int)Require().Season);
        // men leave the game over a summer and others come back into it
        FillStaffMarket(d);
        // and the world's collapsed deals of two seasons ago are let go (CareerGame.Collapses)
        PruneCollapses(d);
    }

    /// <summary>
    /// How good an academy a club has, on the 0-100 the rest of the career uses for standing. A
    /// club the career keeps no strength for — most of the world, most of the time — is treated
    /// as an ordinary one rather than a bad one, so a player is never punished for the career
    /// simply not having looked at where he came from.
    /// </summary>
    internal int AcademyOf(long? club) =>
        club is { } id && ClubStandings().TryGetValue(id, out var standing) ? standing : OrdinaryAcademy;

    const int OrdinaryAcademy = 40;

    /// <summary>
    /// The one place a player's ceiling is decided, so that his card, his price and the growth
    /// that actually happens to him all read the same number. It is a pure function of the
    /// career's seed, his id and the club that raised him, so it can be worked out for any of the
    /// 428,000 players in a world file without a row having been written for him.
    /// </summary>
    /// <summary>
    /// The career's seed, read once. It is written by <see cref="Start"/> and never again — there
    /// is no statement anywhere that updates it, because everything deterministic in the career
    /// hangs off it — while <see cref="Current"/> around it is a query, and the row it reads
    /// changes every day. Reading the whole row to take this one number cost the world's transfer
    /// market fifty seconds of a window Monday: <see cref="PotentialOf"/> is asked twice about
    /// every player a club looks at, and the world looks at millions.
    /// </summary>
    long? _seed;

    long Seed => _seed ??= Require().Seed;

    internal int PotentialOf(long id, int level, int age, long? raisedAt) =>
        Growth.Potential(level, age, AcademyOf(raisedAt), Seeded.Rng(Seed, 5, id));

    /// <summary>Half a season of growth or decline for every player at the league's clubs.</summary>
    internal void GrowthStep(DateOnly d)
    {
        var c = Require();
        var squads = Squads(c.CompetitionId, d);
        // the academy comes on too, or a boy would be the same player at twenty-three as at
        // sixteen and promoting anybody would be pointless (docs/youth-and-potential.md)
        var academies = Academies(c.CompetitionId, d);
        var inAcademy = academies.SelectMany(a => a.Value).Select(p => p.Id).ToHashSet();
        var growth = _conn.Rows<(long Id, long Potential, double Fraction)>("SELECT player_id, potential, fraction FROM player_growth")
            .ToDictionary(g => g.Id, g => (g.Potential, g.Fraction));
        var statuses = _conn.Rows<(long Id, string Status)>("SELECT player_id, status FROM contract").ToDictionary(x => x.Id, x => x.Status);
        var playing = PlayingTime(d);
        var report = new List<(string Name, int Change, long Id)>();
        // who coaches each club, what your own squad is working on, and what each of your players
        // works on of his own (docs/training-and-staff.md)
        var (emphasis, intensity) = Plan();
        var focuses = Focuses();
        var myClub = MyClub(c) ?? 0;
        // and every club's training ground: how fast its players improve, and how much of its coaches'
        // quality counts (CareerGame.Facilities)
        WarmStaff();
        WarmFacilities();
        using (var tx = _conn.BeginTransaction())
        {
            foreach (var (club, squad) in squads.Concat(academies))
            foreach (var p in squad)
            {
                var staff = StaffAt(club);
                var mine = club == myClub;
                var factor = TrainingRules.GrowthFactor(staff, p.Position == Positions.GK,
                    mine ? emphasis : Emphasis.Balanced, mine ? intensity : Intensity.Normal, p.Position, p.Age);
                // the ground makes a player better faster, never slower to age (docs/facilities-plan.md)
                var grows = TrainingRules.GrowthFactor(staff, p.Position == Positions.GK,
                    mine ? emphasis : Emphasis.Balanced, mine ? intensity : Intensity.Normal, p.Position, p.Age,
                    StaffShareAt(club, Sim.Facilities.Training)) * GroundGrowth(club);
                var rng = Seeded.Rng(c.Seed, 4, p.Id * 100_000 + d.DayNumber);
                if (!growth.TryGetValue(p.Id, out var g))
                {
                    g = (PotentialOf(p.Id, p.Level, p.Age, club), 0);
                    _conn.Execute("INSERT INTO player_growth (player_id, potential, season_start_level) VALUES (@id, @potential, @level)",
                        new { id = p.Id, potential = g.Potential, level = p.Level }, tx);
                }
                // a boy in the academy plays — for the youth team, which this career does not play
                // out. He is credited with exactly the share a young player needs to lose none of
                // his ceiling (Growth.Enough): youth football keeps him, first-team football makes
                // him, which is the whole reason promoting a man is worth doing.
                var minutes = inAcademy.Contains(p.Id)
                    ? Growth.Enough
                    : playing(p, statuses.GetValueOrDefault(p.Id, SquadStatus.Rotation));
                // a young man who is not playing is not standing still, he is losing the years he
                // had to climb in; what he could have reached comes down to meet him (Growth.Wasted)
                var lost = Growth.Wasted(p.Level, (int)g.Potential, p.Age, minutes);
                var was = g.Potential;
                if (lost >= 0.5) g.Potential = Math.Max(p.Level, g.Potential - (long)Math.Round(lost));
                // and nobody could become more than his age still allows (Growth.Reachable)
                g.Potential = Math.Min(g.Potential, Growth.Reachable((int)g.Potential, p.Level, p.Age));
                if (g.Potential != was)
                {
                    _conn.Execute("UPDATE player_growth SET potential = @potential WHERE player_id = @id",
                        new { potential = g.Potential, id = p.Id }, tx);
                }
                var who = Personality.Of(c.Seed, p.Id);
                var step = Growth.Step(p.Level, (int)g.Potential, p.Age, minutes, rng,
                    (who.ProfessionalismShare + who.DeterminationShare) / 2);
                // coaching brings a player on faster and lets him go more slowly; it never turns
                // one into the other
                var total = g.Fraction + (step > 0 ? step * grows : step / factor);
                var change = (int)Math.Truncate(total);
                var fraction = total - change;
                if (change > 0 && p.Level + change > g.Potential)
                {
                    change = Math.Max(0, (int)g.Potential - p.Level);
                    fraction = 0;
                }
                // and from 28 his abilities age, each on its own clock (Sim/Ageing.cs)
                var ageing = p.Age >= 28
                    ? Ageing.Pace(minutes, who.ProfessionalismShare) / factor
                    : 0;
                if (change != 0 || ageing > 0)
                    ChangeAbilities(p, change, tx, BiasFor(p.Id, club, myClub, emphasis, focuses), ageing,
                        Seeded.Rng(c.Seed, 9, p.Id * 100_000 + d.DayNumber));
                _conn.Execute("UPDATE player_growth SET fraction = @fraction WHERE player_id = @id", new { fraction, id = p.Id }, tx);
                // what your report shows is what happened to his level, climb and age together
                if (club == c.ClubId && (change != 0 || ageing > 0))
                {
                    var moved = (int)_conn.ExecuteScalar<long>("SELECT level FROM player WHERE id = @id", new { id = p.Id }, tx) - p.Level;
                    if (moved != 0) report.Add((p.Name, moved, p.Id));
                }
            }
            NotePeaks(tx);
            tx.Commit();
        }
        if (report.Count == 0) return;
        var up = report.Where(r => r.Change > 0).OrderByDescending(r => r.Change).Take(8).Select(r => $"{r.Name} +{r.Change}").ToList();
        var down = report.Where(r => r.Change < 0).OrderBy(r => r.Change).Take(8).Select(r => $"{r.Name} {r.Change}").ToList();
        Send(d, "development", "Development report",
            (up.Count > 0 ? $"Improved: {string.Join(", ", up)}. " : "") + (down.Count > 0 ? $"Declined: {string.Join(", ", down)}." : ""),
            data: PeopleCard("dev", report.OrderByDescending(r => r.Change).Select(r => (r.Id, (long?)null, (string?)null, (int?)r.Change)), d));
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
    /// <param name="ageing">
    /// How fast his abilities age, against an ordinary man's (Ageing.Pace, over his coaching); 0
    /// before 28. Each ability then loses what its own clock takes (Ageing.Loss).
    /// </param>
    /// <param name="rolls">Where the part of a point each ability loses is decided.</param>
    void ChangeAbilities(SquadPlayer p, int change, SqliteTransaction tx, IReadOnlyList<string>? bias = null,
                         double ageing = 0, Random? rolls = null)
    {
        var row = db.Row(Schemas.Player, p.Id, tx);
        var columns = p.Position == Positions.GK ? KeeperColumns : OutfieldColumns;
        var changes = new Dictionary<string, object?>();
        foreach (var col in GrowthColumns)
        {
            var extra = change > 0 && bias != null && bias.Contains(col) ? 1 : 0;
            var lost = ageing > 0 && rolls != null ? Ageing.Loss(col, p.Age, ageing, rolls.NextDouble()) : 0;
            var climbs = columns.Contains(col);
            if (!climbs && lost == 0) continue;
            changes[col] = (long)Math.Clamp(Convert.ToInt32(row[col]) + (climbs ? change + extra : 0) - lost, 40, 99);
        }
        if (changes.Count > 0) db.Update(Schemas.Player, p.Id, changes, "career", tx);
    }

    void Retirements(DateOnly d)
    {
        var c = Require();
        var squads = Squads(c.CompetitionId, d).Where(s => Turning(s.Key)).ToDictionary(s => s.Key, s => s.Value);
        if (squads.Count == 0) return;
        var statuses = _conn.Rows<(long Id, string Status)>("SELECT player_id, status FROM contract").ToDictionary(x => x.Id, x => x.Status);
        var played = PlayingTime(d);
        var gone = RetireAmong(squads.SelectMany(s => s.Value).ToList(),
            p => played(p, statuses.GetValueOrDefault(p.Id, SquadStatus.Rotation)), d);
        var yours = gone.Where(g => g.Club == c.ClubId).Select(g => g.Name).ToList();
        if (yours.Count > 0)
            Send(d, "development", "Retirements", $"Retiring from your squad: {string.Join(", ", yours)}.", importance: Importance.Stop,
                data: PeopleCardOf("neutral", gone.Where(g => g.Club == c.ClubId).Select(g => (Retired(g), (long?)null, (string?)g.Why))));
        var known = gone.Where(g => g.Club != c.ClubId).OrderByDescending(g => g.Level).Take(10).Select(g => $"{g.Name} ({ClubName(g.Club)})").ToList();
        if (known.Count > 0) Send(d, "news", "Players retiring this summer", string.Join(", ", known) + ".",
            data: PeopleCardOf("neutral", gone.Where(g => g.Club != c.ClubId).OrderByDescending(g => g.Level).Take(10)
                .Select(g => (Retired(g), (long?)g.Club, (string?)g.Why))));
    }

    /// <summary>
    /// Contracts that end this summer, and the men who leave on a free. At another club that is
    /// whoever did not sign again in the talks through the year (CareerGame.Renewals): a man it did
    /// not need, or one who would not stay. It used to be a roll of the dice on the day — 85% of key
    /// players kept, 25% of backups — and Kudus, Caicedo and Isak walked out that way. Your own
    /// players are yours to renew, from their cards; one you have not renewed leaves.
    /// </summary>
    void Expiries(DateOnly d)
    {
        var c = Require();
        var ending = _conn.Rows<(long Player, string Name, long Club, string Status, long Level, string Ends)>("""
            SELECT k.player_id, p.name, k.club_id, k.status, p.level, k.ends FROM contract k JOIN player p ON p.id = k.player_id
            WHERE p.club_id = k.club_id AND k.ends <= @end AND k.club_id IN (SELECT club_id FROM career_club)
            """, new { end = Iso(d) }).Where(e => Turning(e.Club)).ToList();
        var left = new List<string>();
        // between jobs your old club is one of the world's: its players leaving are news, not yours to hear about
        var mine = MyClub(c);
        var famous = ending.Where(e => e.Club != mine && e.Level >= 80).OrderByDescending(e => e.Level).Take(10)
            .Select(e => (e.Player, e.Name, e.Club, Why: WhyNotRenewed(e.Player, e.Club, e.Ends))).ToList();
        var known = famous.Select(e => $"{e.Name} ({ClubName(e.Club)}, {e.Why})").ToList();
        var leftIds = new List<long>();
        // a favourite of your supporters going on a free, read before he goes (docs/fans.md)
        var favourites = mine is { } yours
            ? ending.Where(e => e.Club == yours).Select(e => FavouriteLeaving(e.Player, yours, d)).OfType<Departing>().ToList()
            : [];
        using (var tx = _conn.BeginTransaction())
        {
            foreach (var e in ending)
            {
                LeaveClub(e.Player, e.Club, d, tx);
                if (e.Club == mine) { left.Add(e.Name); leftIds.Add(e.Player); }
            }
            tx.Commit();
        }
        foreach (var gone in favourites) FansAfterDeparture(gone, 0, free: true, d);
        // the men who had agreed where they go next join it (CareerGame.PreContracts)
        JoinAgreed(ending.Select(e => (e.Player, e.Club)), d);
        // and a man whose club turned down the move he wanted goes to the club that wanted him
        JoinSuitors(ending.Select(e => (e.Player, e.Club)), d);
        if (left.Count > 0)
            Send(d, "contract", "Contracts ended", $"These players have left on a free: {string.Join(", ", left)}.", importance: Importance.Stop,
                data: PeopleCard("bad", leftIds.Select(id => (id, (long?)null, (string?)"left on a free", (int?)null)), d));
        if (known.Count > 0)
            Send(d, "news", "Leaving on a free", string.Join("; ", known) + ".",
                data: PeopleCard("neutral", famous.Select(e => (e.Player, (long?)e.Club, (string?)e.Why, (int?)null)), d));
    }

    /// <summary>He leaves his club with no new one: no contract, out of your XI and off offers.</summary>
    void LeaveClub(long playerId, long clubId, DateOnly d, SqliteTransaction tx)
    {
        db.Update(Schemas.Player, playerId, new Dictionary<string, object?> { ["club_id"] = null }, "career", tx);
        _conn.Execute("DELETE FROM contract WHERE player_id = @playerId", new { playerId }, tx);
        _conn.Execute("DELETE FROM career_lineup WHERE player_id = @playerId", new { playerId }, tx);
        _conn.Execute("UPDATE transfer_offer SET status = 'gone' WHERE player_id = @playerId AND status = 'pending'", new { playerId }, tx);
        // a player who has left is nobody's to sell or lend any more (docs/selling.md, docs/loans.md)
        Unlisted(playerId, tx);
        NotLoanable(playerId, tx);
        CloseTalks(playerId, tx);
        // and what he did on the ball is nobody's to look at now (docs/match-detail.md)
        DropMatchDetail(playerId, tx);
        _conn.Execute("UPDATE career_loan_request SET status = 'gone' WHERE player_id = @playerId AND status = 'open'",
            new { playerId }, tx);
        _conn.Execute("""
            INSERT INTO transfer (date, player_id, from_club_id, to_club_id, fee, level)
            VALUES (@date, @playerId, @clubId, NULL, 0, (SELECT level FROM player WHERE id = @playerId))
            """, new { date = Iso(d), playerId, clubId }, tx);
    }
}
