using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// A club and its reserve sides are one club (docs/b-team-plan.md), for every club in the world.
//
// The B team stays a club row of its own, because the pyramid, the fixture list and the table all
// want one: Benfica B plays in Liga 2 under its own name. What changes is everything behind the
// name. Its money is its first team's (one wallet), it never signs or borrows for itself (one
// market), and its men are the first team's men: a man under the age limit can be picked for
// either side, the first team leans on its B team when it is short, and a man who played for the
// first team at the weekend sits out the B team's match of the same round.
public sealed partial class CareerGame
{
    Dictionary<long, long?>? _parentOf;

    /// <summary>Every lower side's link to the side above it, as <see cref="ReserveTeams"/> reads links.</summary>
    Dictionary<long, long?> ParentOf() => _parentOf ??= Parents().ToDictionary(p => p.Key, p => (long?)p.Value);

    /// <summary>Whether the club is somebody's reserve side.</summary>
    internal bool IsLowerSide(long club) => Parents().ContainsKey(club);

    /// <summary>The first team a side belongs to: itself, for a first team.</summary>
    internal long FamilyRoot(long club) => Parents().ContainsKey(club) ? ReserveTeams.Root(club, ParentOf()) : club;

    /// <summary>A first team's reserve sides, the B team first and a C team after it.</summary>
    internal List<long> LowerSides(long club) => Parents().Keys
        .Where(k => FamilyRoot(k) == club)
        .OrderBy(k => ReserveTeams.Depth(k, ParentOf())).ThenBy(k => k).ToList();

    /// <summary>The sides above a lower side, its own first team last.</summary>
    List<long> SidesAbove(long club)
    {
        var above = new List<long>();
        for (var at = Parents().GetValueOrDefault(club); at != 0 && above.Count < 10; at = Parents().GetValueOrDefault(at))
            above.Add(at);
        return above;
    }

    /// <summary>Whether a man born on this day is under the age limit in the season <paramref name="day"/> is in.</summary>
    internal static bool UnderAgeLimit(string birthDate, DateOnly day) =>
        ReserveTeams.UnderLimit(PlayerItem.AgeAt(birthDate, ReserveTeams.AgeDay(day)));

    // ---- one wallet ----

    /// <summary>
    /// What a lower side has taken and spent since yesterday, moved into its first team's books: its
    /// money, its budgets, its wage bill and the season's takings. The season's plan already puts a
    /// lower side's wages and income on its first team (PlanFinances); this picks up everything
    /// else that lands on the side's own row on a day — a prize, a sale, a renewal, a facility bill —
    /// so that nothing is ever kept in a pocket of its own.
    /// </summary>
    internal void SweepFamilies(SqliteTransaction? tx = null)
    {
        if (Parents().Count == 0) return;
        var lower = Parents().Keys.ToList();
        var rows = _conn.Rows<FamilyMoney>($"""
            SELECT club_id AS Club, balance AS Balance, transfer_budget AS Transfer, wage_budget AS Wage, wage_bill AS Bill,
                   running_cost AS Running, in_gate AS InGate, in_tv AS InTv, in_commercial AS InCommercial, in_prize AS InPrize,
                   in_transfers AS InTransfers, out_wages AS OutWages, out_running AS OutRunning, out_transfers AS OutTransfers
            FROM career_club WHERE club_id IN @lower
              AND (balance <> 0 OR transfer_budget <> 0 OR wage_budget <> 0 OR wage_bill <> 0 OR running_cost <> 0
                   OR in_gate <> 0 OR in_tv <> 0 OR in_commercial <> 0 OR in_prize <> 0 OR in_transfers <> 0
                   OR out_wages <> 0 OR out_running <> 0 OR out_transfers <> 0)
            """, new { lower }, tx);
        if (rows.Count == 0) return;
        var into = rows.Select(r => new
        {
            root = FamilyRoot(r.Club), r.Balance, r.Transfer, r.Wage, r.Bill, r.Running, r.InGate, r.InTv, r.InCommercial,
            r.InPrize, r.InTransfers, r.OutWages, r.OutRunning, r.OutTransfers,
        }).ToList();
        _conn.Execute("""
            UPDATE career_club SET balance = balance + @Balance, transfer_budget = transfer_budget + @Transfer,
                                   wage_budget = wage_budget + @Wage, wage_bill = wage_bill + @Bill,
                                   running_cost = running_cost + @Running,
                                   in_gate = in_gate + @InGate, in_tv = in_tv + @InTv, in_commercial = in_commercial + @InCommercial,
                                   in_prize = in_prize + @InPrize, in_transfers = in_transfers + @InTransfers,
                                   out_wages = out_wages + @OutWages, out_running = out_running + @OutRunning,
                                   out_transfers = out_transfers + @OutTransfers
            WHERE club_id = @root
            """, into, tx);
        _conn.Execute("""
            UPDATE career_club SET balance = 0, transfer_budget = 0, wage_budget = 0, wage_bill = 0, running_cost = 0,
                                   in_gate = 0, in_tv = 0, in_commercial = 0, in_prize = 0, in_transfers = 0,
                                   out_wages = 0, out_running = 0, out_transfers = 0
            WHERE club_id IN @clubs
            """, new { clubs = rows.Select(r => r.Club).ToList() }, tx);
    }

    sealed record FamilyMoney(long Club, long Balance, long Transfer, long Wage, long Bill, long Running, long InGate, long InTv,
                              long InCommercial, long InPrize, long InTransfers, long OutWages, long OutRunning, long OutTransfers);

    /// <summary>What your lower sides cost a week in wages, for the one line the finances screen gives them.</summary>
    internal long LowerSidesWages(long club, DateOnly at) =>
        LowerSides(club).Sum(side => WageBill(side, Squad(side, at)));

    // ---- the match: who may play for whom ----

    /// <summary>
    /// A day's squads with the family rule applied (docs/b-team-plan.md, part 2): a lower side
    /// fields at most three over-age men and none who played for a side above it in the same
    /// round; a first team of the world's that cannot name eighteen fit men takes the best men its
    /// B team can spare; and your own first team has the B team's men you named for it.
    /// </summary>
    /// <param name="playing">The clubs that play today; every club in the squads when null.</param>
    internal void WithFamilies(Dictionary<long, List<SquadPlayer>> squads, DateOnly day, IEnumerable<long>? playing = null)
    {
        if (Parents().Count == 0 || squads.Count == 0) return;
        var c = Current;
        var mine = c != null ? MyClub(c) : null;
        var playingToday = (playing ?? squads.Keys).Where(squads.ContainsKey).ToHashSet();
        var lower = playingToday.Where(IsLowerSide).ToList();
        var roots = playingToday.Where(k => !IsLowerSide(k) && Parents().ContainsValue(k)).ToList();
        if (lower.Count == 0 && roots.Count == 0) return;

        // who is under the limit, among every man of the families in play today
        var families = lower.Concat(roots).SelectMany(k => new[] { FamilyRoot(k) }.Concat(LowerSides(FamilyRoot(k)))).Distinct().ToList();
        var births = families.Chunk(500).SelectMany(chunk => _conn.Rows<(long Id, string Birth)>(
                "SELECT id, birth_date FROM player WHERE club_id IN @chunk AND youth = 0", new { chunk }))
            .ToDictionary(x => x.Id, x => x.Birth);
        bool Young(long id) => births.TryGetValue(id, out var b) && UnderAgeLimit(b, day);

        // a lower side: the men who played for a side above it this round sit out, and three over-age men at most
        if (lower.Count > 0)
        {
            var men = lower.SelectMany(k => squads[k].Select(p => p.Id)).Where(id => id > 0).ToList();
            var tired = men.Chunk(900).SelectMany(chunk => _conn.Rows<(long Id, long Started, long Minutes)>("""
                    SELECT player_id, started, minutes FROM career_family_played
                    WHERE player_id IN @chunk AND date >= @from AND date <= @day
                    """, new { chunk, from = Iso(day.AddDays(-ReserveTeams.SameRoundDays)), day = Iso(day) }))
                .Where(x => ReserveTeams.SitsOut(x.Started != 0, (int)x.Minutes)).Select(x => x.Id).ToHashSet();
            foreach (var side in lower)
            {
                var list = squads[side];
                for (var i = 0; i < list.Count; i++)
                    if (list[i].Available && tired.Contains(list[i].Id))
                        list[i] = list[i] with { Available = false, Out = "Played for the first team this round" };
                // the best three over-age men play; the rest of them sit this one out
                var keep = list.Where(p => p.Available && p.Id > 0 && !Young(p.Id))
                    .OrderByDescending(p => p.Level).Take(ReserveTeams.OverAgeMen).Select(p => p.Id).ToHashSet();
                for (var i = 0; i < list.Count; i++)
                    if (list[i].Available && list[i].Id > 0 && !Young(list[i].Id) && !keep.Contains(list[i].Id))
                        list[i] = list[i] with { Available = false, Out = $"Over-age: {ReserveTeams.OverAgeMen} may play" };
            }
        }

        // a first team: the B team's men it may use today, never one whose own side plays today
        foreach (var root in roots)
        {
            var list = squads[root];
            var sides = LowerSides(root).Where(s => !playingToday.Contains(s)).ToList();
            if (sides.Count == 0) continue;
            var have = list.Select(p => p.Id).ToHashSet();
            var spare = Players("p.club_id IN @sides", new { sides }, day)
                .Where(p => p.Available && Young(p.Id) && !have.Contains(p.Id)).ToList();
            if (spare.Count == 0) continue;
            if (root == mine)
            {
                // yours: only the men you named, on the sheet or for today
                var named = NamedForToday();
                list.AddRange(spare.Where(p => named.Contains(p.Id)));
                continue;
            }
            // the world's: up to eighteen fit men, the best of the B team first, and a keeper if there is none
            var fit = list.Count(p => p.Available);
            if (!list.Any(p => p.Available && p.Position == Positions.GK) && spare.FirstOrDefault(p => p.Position == Positions.GK) is { } keeper)
            {
                list.Add(keeper);
                spare.Remove(keeper);
                fit++;
            }
            foreach (var p in spare.OrderByDescending(p => p.Level))
            {
                if (fit >= CoverTo) break;
                list.Add(p);
                fit++;
            }
        }
    }

    /// <summary>How many fit men a first team wants for a match before it reaches into its B team: eleven and a bench.</summary>
    const int CoverTo = 18;

    /// <summary>The men you have named for your club: today's pick if there is one, the sheet's XI and bench otherwise.</summary>
    HashSet<long> NamedForToday()
    {
        var named = new HashSet<long>();
        if (TodaysPick(false) is { } pick)
        {
            foreach (var id in pick.Xi) if (id is { } x) named.Add(x);
            foreach (var id in pick.Bench) named.Add(id);
            return named;
        }
        foreach (var id in _conn.Rows<long>("SELECT player_id FROM career_lineup")) named.Add(id);
        return named;
    }

    /// <summary>
    /// Keeps the lines of men of a lower side who played for a side above it, for the same-round
    /// rule and the count of first-team games. Called with the day's matches as they are saved.
    /// </summary>
    void KeepFamilyLines(IReadOnlyList<Played> matches, Dictionary<long, List<SquadPlayer>> squads, DateOnly day, SqliteTransaction tx)
    {
        if (Parents().Count == 0) return;
        var rows = new List<object>();
        foreach (var m in matches)
            foreach (var p in m.Result.Players)
            {
                var side = p.Home ? m.Home : m.Away;
                if (p.PlayerId <= 0 || !Parents().ContainsValue(side) && !IsLowerSide(side)) continue;
                var registered = squads.GetValueOrDefault(side)?.FirstOrDefault(x => x.Id == p.PlayerId)?.ClubId ?? side;
                if (registered == side || !IsLowerSide(registered) || !SidesAbove(registered).Contains(side)) continue;
                rows.Add(new { id = p.PlayerId, date = Iso(day), club = side, started = p.Started ? 1 : 0, minutes = p.MinuteOff - p.MinuteOn });
            }
        if (rows.Count > 0)
            _conn.Execute("""
                INSERT OR REPLACE INTO career_family_played (player_id, date, club_id, started, minutes)
                VALUES (@id, @date, @club, @started, @minutes)
                """, rows, tx);
    }

    // ---- the world's families move their men ----

    /// <summary>How far below its first team's eleven an over-age man has to be for his club to send him down.</summary>
    const int ExileBelow = 8;

    /// <summary>How many over-age men a club keeps in its B team at most, the three it may field and two to rotate.</summary>
    const int OverAgeKept = ReserveTeams.OverAgeMen + 2;

    /// <summary>
    /// Every Monday the world's clubs put their men where they will play (docs/b-team-plan.md,
    /// part 5): a young man outside the first team's best twenty goes down to the B team, where he
    /// plays, and is still picked for the first team when it is short; a first team below twenty
    /// brings its best men up; and in a window a man past the age limit who is well short of the
    /// first team is sent down, as Bayern and Spartak do with theirs. Your own club is left to you.
    /// </summary>
    internal void FamilyMoves(DateOnly d)
    {
        if (Parents().Count == 0) return;
        var c = Current;
        var mine = c != null ? MyClub(c) : null;
        var roots = Parents().Keys.Select(FamilyRoot).Distinct().Where(r => r != mine).ToList();
        if (roots.Count == 0) return;
        var sides = roots.SelectMany(r => new[] { r }.Concat(LowerSides(r))).ToList();
        var men = sides.Chunk(500).SelectMany(chunk => _conn.Rows<(long Id, long Club, long Level, string Birth)>("""
                SELECT p.id, p.club_id, p.level, p.birth_date FROM player p
                LEFT JOIN player_growth g ON g.player_id = p.id
                WHERE p.club_id IN @chunk AND p.youth = 0 AND coalesce(g.retired, 0) = 0
                  AND p.id NOT IN (SELECT player_id FROM loan) AND p.id NOT IN (SELECT player_id FROM transfer_agreed)
                """, new { chunk }))
            .GroupBy(m => m.Club).ToDictionary(g => g.Key, g => g.ToList());
        var window = SeasonCalendar.Window(d) != null;
        var moves = new List<(long Player, long To)>();
        foreach (var root in roots)
        {
            var below = LowerSides(root);
            if (below.Count == 0) continue;
            var b = below[0];
            var first = men.GetValueOrDefault(root) ?? [];
            var reserve = men.GetValueOrDefault(b) ?? [];
            bool Young((long Id, long Club, long Level, string Birth) m) => UnderAgeLimit(m.Birth, d);
            var ranked = first.OrderByDescending(m => m.Level).ToList();
            // down: the young men outside the best twenty, the weakest first, never below twenty up there
            foreach (var m in ranked.Skip(MinSquad).Where(Young).OrderBy(m => m.Level).ToList())
            {
                if (first.Count <= MinSquad) break;
                moves.Add((m.Id, b));
                first.Remove(m);
                reserve.Add(m);
            }
            // up: a first team short of twenty takes its B team's best, the young any day and the rest in a window
            foreach (var m in reserve.OrderByDescending(m => m.Level).ToList())
            {
                if (first.Count >= MinSquad) break;
                if (!Young(m) && !window) continue;
                moves.Add((m.Id, root));
                reserve.Remove(m);
                first.Add(m);
            }
            // down, in a window: an over-age man well short of the first team, while it has men to spare
            if (!window || first.Count <= MinSquad + 2) continue;
            var eleven = first.OrderByDescending(m => m.Level).Take(11).Average(m => (double)m.Level);
            var overAge = reserve.Count(m => !Young(m));
            foreach (var m in first.Where(m => !Young(m) && m.Level <= eleven - ExileBelow).OrderBy(m => m.Level).ToList())
            {
                if (first.Count <= MinSquad + 2 || overAge >= OverAgeKept) break;
                moves.Add((m.Id, b));
                first.Remove(m);
                reserve.Add(m);
                overAge++;
            }
        }
        if (moves.Count == 0) return;
        using var tx = _conn.BeginTransaction();
        var rows = moves.Select(m => new { player = m.Player, to = m.To }).ToList();
        _conn.Execute("UPDATE player SET club_id = @to WHERE id = @player", rows, tx);
        _conn.Execute("UPDATE contract SET club_id = @to WHERE player_id = @player", rows, tx);
        tx.Commit();
    }

    // ---- your sides ----

    /// <summary>Your reserve sides: the B team first, its coach, its league, and who plays its matches.</summary>
    public List<LowerSideView> MySidesBelow()
    {
        var c = Require();
        if (MyClub(c) is not { } mine) return [];
        var you = _conn.Rows<(long Club, long You)>("SELECT club_id, you_play FROM career_lower_side").ToDictionary(x => x.Club, x => x.You != 0);
        return LowerSides(mine).Select(side =>
        {
            var info = _conn.Rows<(string Name, string? League)>("""
                SELECT c.name, co.name FROM club c LEFT JOIN competition co ON co.id = c.competition_id WHERE c.id = @side
                """, new { side }).First();
            return new LowerSideView(side, info.Name, info.League, ManagerAt(side)?.Name, you.GetValueOrDefault(side),
                ReserveTeams.Depth(side, ParentOf()), Parents()[side]);
        }).ToList();
    }

    /// <summary>Your lower sides whose matches you play yourself (the B team matches setting).</summary>
    List<long> SidesYouPlay(Row c) => MyClub(c) is { } mine
        ? _conn.Rows<long>("SELECT club_id FROM career_lower_side WHERE you_play = 1").Where(s => IsLowerSide(s) && FamilyRoot(s) == mine).ToList()
        : [];

    /// <summary>Your lower sides, for ordering a day's matches: the first team's come first.</summary>
    List<long> YourLowerSides(Row c) => MyClub(c) is { } mine ? LowerSides(mine) : [];

    /// <summary>
    /// Who plays a reserve side's matches: you, as you play your club's, or its coach, with the
    /// world's. On a day both sides play you take the first team and the coach the B team.
    /// </summary>
    public LowerSideView SetYouPlay(long side, bool you)
    {
        var c = Require();
        if (MyClub(c) is not { } mine || !IsLowerSide(side) || FamilyRoot(side) != mine)
            throw new InvalidOperationException("that is not one of your sides");
        _conn.Execute("INSERT INTO career_lower_side (club_id, you_play) VALUES (@side, @you) ON CONFLICT (club_id) DO UPDATE SET you_play = excluded.you_play",
            new { side, you = you ? 1 : 0 });
        return MySidesBelow().First(s => s.Id == side);
    }

    /// <summary>
    /// What moving one of your men between your sides would mean, before you do it: when he goes,
    /// that his contract stays as it is, how many over-age men the side below would then have, and
    /// what the B team's coach makes of it. Down from the first team when <paramref name="to"/> is
    /// null and he is in it, up to the side above when he is below.
    /// </summary>
    public SideMoveView SideMove(long playerId, long? to = null)
    {
        var c = Require();
        var p = _conn.Rows<(long? Club, string Name, string Birth, long Level, long Position, long Youth)>(
            "SELECT club_id, name, birth_date, level, registered_position, youth FROM player WHERE id = @playerId", new { playerId }).FirstOrDefault();
        if (p.Name == null || p.Club is not { } from || MyClub(c) is not { } mine || FamilyRoot(from) != mine)
            throw new InvalidOperationException("he is not one of your players");
        var target = to ?? (IsLowerSide(from) ? Parents()[from] : LowerSides(mine).FirstOrDefault());
        if (target == 0 || target == from || FamilyRoot(target) != mine)
            throw new InvalidOperationException(LowerSides(mine).Count == 0 ? "your club has no B team" : "that is not one of your sides");
        var d = c.Date;
        var age = PlayerItem.AgeAt(p.Birth, d);
        var young = UnderAgeLimit(p.Birth, d);
        var down = ReserveTeams.Depth(target, ParentOf()) > ReserveTeams.Depth(from, ParentOf());
        var now = young || SeasonCalendar.Window(d) != null;
        var when = now ? "Today" : $"When the window opens on {SeasonCalendar.NextWindowOpens(d).ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)}";
        string? blocked = null;
        if (p.Youth != 0) blocked = "He is still in the academy: bring him through first";
        else if (_conn.ExecuteScalar<long>("SELECT count(*) FROM loan WHERE player_id = @playerId", new { playerId }) > 0)
            blocked = "He is on loan: he moves between your sides once he is back";
        else if (_conn.ExecuteScalar<long>("SELECT count(*) FROM transfer_agreed WHERE player_id = @playerId", new { playerId }) > 0)
            blocked = "He has agreed to join another club";
        else if (!now) blocked = $"Over {ReserveTeams.AgeLimit - 1}, he moves only in a window: the next opens on {SeasonCalendar.NextWindowOpens(d).ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)}";

        // the side below as it would be, and what its coach says about him
        var lower = down ? target : from;
        var coach = ManagerAt(lower)?.Name ?? "The B team coach";
        var lowerSquad = Squad(lower, d);
        var overAge = lowerSquad.Count(m => m.Id != playerId && !UnderAgeLimit(BirthOf(m.Id), d)) + (down && !young ? 1 : 0);
        var lowerEleven = Eleven(lowerSquad.Where(m => m.Id != playerId));
        var upperEleven = Eleven(Squad(down ? from : target, d).Where(m => m.Id != playerId));
        var says = down
            ? (p.Level >= lowerEleven + 3 ? "He walks into my side. He will play every week, and you can still have him back when you need him."
               : p.Level >= lowerEleven - 2 ? "He will be in my eleven most weeks. Minutes are what he needs."
               : "He will have to fight for a place here. I will find him minutes where I can.")
              + (!young && overAge > ReserveTeams.OverAgeMen
                  ? $" He would be my {CountWord(overAge)} man over {ReserveTeams.AgeLimit - 1}: one of them sits out every week."
                  : !young ? " He counts as one of my over-age men." : "")
            : p.Level >= upperEleven - 2 ? "He is ready. I would play him."
            : p.Level >= upperEleven - 6 ? "He is close. He will learn more on your bench than playing for me."
            : "Not yet, in my view. Another half season here and he will be.";
        var k = ContractOf(playerId);
        var contract = k == null ? "No change to his terms" : $"Same contract: €{Money(k.Wage)} a week until {DateOnly.Parse(k.Ends).ToString("MMMM yyyy", System.Globalization.CultureInfo.InvariantCulture)}";
        return new SideMoveView(playerId, p.Name, Positions.Names[(int)p.Position], age, (int)p.Level, from, ClubName(from), target, ClubName(target),
            down, young, now, when, contract, overAge, ReserveTeams.OverAgeMen, coach, says, blocked);
    }

    /// <summary>Moves one of your men between your sides: no fee, the same contract.</summary>
    public SideMoveView MoveSide(long playerId, long to)
    {
        var view = SideMove(playerId, to);
        if (view.Blocked != null) throw new InvalidOperationException(view.Blocked);
        using var tx = _conn.BeginTransaction();
        _conn.Execute("UPDATE player SET club_id = @to WHERE id = @playerId", new { to, playerId }, tx);
        _conn.Execute("UPDATE contract SET club_id = @to WHERE player_id = @playerId", new { to, playerId }, tx);
        // a man over the age limit sent down can no longer be named for the first team
        if (view.Down && !view.UnderAge)
        {
            _conn.Execute("DELETE FROM career_lineup WHERE player_id = @playerId", new { playerId }, tx);
            _conn.Execute("DELETE FROM career_match_lineup WHERE player_id = @playerId", new { playerId }, tx);
        }
        tx.Commit();
        return SideMove(playerId, view.FromId) with { Blocked = null };
    }

    static string CountWord(int n) => n switch { 4 => "fourth", 5 => "fifth", 6 => "sixth", 7 => "seventh", _ => $"{n}th" };

    string BirthOf(long playerId) => _conn.ExecuteScalar<string>("SELECT birth_date FROM player WHERE id = @playerId", new { playerId })!;

    static double Eleven(IEnumerable<SquadPlayer> squad)
    {
        var best = squad.OrderByDescending(m => m.Level).Take(11).ToList();
        return best.Count == 0 ? 0 : best.Average(m => m.Level);
    }


    /// <summary>A reserve side of yours as its squad screen shows it (CareerGame.SquadList).</summary>
    List<SquadRow> LowerSideRows(long side, List<SquadRow> rows, DateOnly day)
    {
        var from = Iso(SeasonCalendar.Start(day.Month >= 7 ? day.Year : day.Year - 1));
        var ids = rows.Select(r => r.Id).ToList();
        var games = _conn.Rows<(long Id, long Games)>("""
            SELECT player_id, count(*) FROM career_family_played WHERE player_id IN @ids AND date >= @from GROUP BY player_id
            """, new { ids, from }).ToDictionary(x => x.Id, x => (int)x.Games);
        var births = _conn.Rows<(long Id, string Birth)>("SELECT id, birth_date FROM player WHERE id IN @ids", new { ids })
            .ToDictionary(x => x.Id, x => x.Birth);
        var named = NamedForToday();
        return rows.Select(r =>
        {
            var young = births.TryGetValue(r.Id, out var b) && UnderAgeLimit(b, day);
            return r with { FirstTeam = games.GetValueOrDefault(r.Id), OverAge = !young, Picked = young && named.Contains(r.Id) };
        }).ToList();
    }

    // ---- picked without moving ----

    /// <summary>
    /// The men of your reserve sides who may be named for your first team: under the age limit and
    /// not in the academy (docs/b-team-plan.md, part 3). A man on loan elsewhere is not here at all.
    /// </summary>
    internal List<SquadPlayer> BelowForFirstTeam(long club, DateOnly day)
    {
        var sides = LowerSides(club);
        if (sides.Count == 0) return [];
        var men = Players("p.club_id IN @sides", new { sides }, day);
        var ids = men.Select(m => m.Id).ToList();
        var births = _conn.Rows<(long Id, string Birth)>("SELECT id, birth_date FROM player WHERE id IN @ids", new { ids })
            .ToDictionary(x => x.Id, x => x.Birth);
        return men.Where(m => births.TryGetValue(m.Id, out var b) && UnderAgeLimit(b, day)).ToList();
    }

    /// <summary>Your first team as it plays: its own men, and the reserve sides' men you have named for it.</summary>
    internal List<SquadPlayer> PlayingSquad(long club, DateOnly day)
    {
        var named = NamedForToday();
        return Squad(club, day).Concat(BelowForFirstTeam(club, day).Where(m => named.Contains(m.Id))).ToList();
    }

    /// <summary>A man of a reserve side as a row of your first team's lists: marked with the side he plays for.</summary>
    SquadRow BelowRow(SquadPlayer p, string? slot)
    {
        var row = SquadRowOf(p, ContextFor(p.ClubId, [p.Id]), slot);
        return row with { Club = ClubName(p.ClubId), ClubId = p.ClubId };
    }

    // ---- the B team's coach ----

    /// <summary>
    /// On the 1st the coach of each of your reserve sides writes to you: who he thinks is ready
    /// for the first team, and who is finding it hard. His read, in his words — no marks
    /// (docs/b-team-plan.md, More from real life 1).
    /// </summary>
    void CoachesRead(DateOnly d)
    {
        var c = Require();
        if (MyClub(c) is not { } mine) return;
        var season = d.Month >= 7 ? d.Year : d.Year - 1;
        var firstEleven = Eleven(Squad(mine, d));
        foreach (var side in LowerSides(mine))
        {
            var coach = ManagerAt(side)?.Name ?? "Your B team coach";
            var men = _conn.Rows<(long Id, string Name, string Birth, long Level, long Apps, long Minutes, double RatingSum, long Rated)>("""
                SELECT p.id, p.name, p.birth_date, p.level, coalesce(s.apps, 0), coalesce(s.minutes, 0),
                       CAST(coalesce(s.rating_sum, 0) AS REAL), coalesce(s.rated, 0)
                FROM player p LEFT JOIN player_season s ON s.player_id = p.id AND s.season = @season AND s.club_id = @side
                WHERE p.club_id = @side AND p.youth = 0
                """, new { side, season });
            if (men.Count == 0) continue;
            double Rating((long, string, string, long, long, long, double RatingSum, long Rated) m) => m.Rated > 0 ? m.RatingSum / m.Rated : 0;
            var ready = men.Where(m => UnderAgeLimit(m.Birth, d) && m.Level >= firstEleven - 4 && m.Apps >= 3 && Rating(m) >= 6.7)
                .OrderByDescending(m => m.Level).Take(3).ToList();
            var close = men.Where(m => UnderAgeLimit(m.Birth, d) && m.Level >= firstEleven - 7 && ready.All(r => r.Id != m.Id))
                .OrderByDescending(m => m.Level).Take(2).ToList();
            var hard = men.Where(m => m.Apps >= 4 && Rating(m) is > 0 and < 6.3).OrderBy(Rating).Take(2).ToList();
            var idle = men.Where(m => UnderAgeLimit(m.Birth, d) && m.Apps == 0 && d.Month is not (7 or 8)).Take(2).ToList();
            var lines = new List<string>();
            if (ready.Count > 0)
                lines.Add($"{Join(ready.Select(m => m.Name))} {(ready.Count == 1 ? "is" : "are")} ready, in my view. "
                          + $"{(ready.Count == 1 ? "He has" : "They have")} been the best of us, and I would not be surprised to see {(ready.Count == 1 ? "him" : "them")} hold {(ready.Count == 1 ? "his" : "their")} own with you.");
            else if (close.Count > 0)
                lines.Add($"Nobody is quite ready yet. {Join(close.Select(m => m.Name))} {(close.Count == 1 ? "is" : "are")} the nearest; a few more months of games here.");
            else lines.Add("Nobody here is near your side yet. They are learning, and that is what we are for.");
            if (hard.Count > 0)
                lines.Add($"{Join(hard.Select(m => m.Name))} {(hard.Count == 1 ? "is" : "are")} finding it hard at the moment. I am keeping {(hard.Count == 1 ? "him" : "them")} in the side; that is how it comes.");
            if (idle.Count > 0)
                lines.Add($"{Join(idle.Select(m => m.Name))} {(idle.Count == 1 ? "has" : "have")} not played for us yet this season. If {(idle.Count == 1 ? "he is" : "they are")} not in your plans either, a loan would do {(idle.Count == 1 ? "him" : "them")} more good.");
            Send(d, "development", $"{coach}'s read of {ClubName(side)}", string.Join(" ", lines), linkKind: "side", linkId: side);
        }
    }

    static string Join(IEnumerable<string> names)
    {
        var list = names.ToList();
        return list.Count <= 1 ? list.FirstOrDefault() ?? "" : string.Join(", ", list.Take(list.Count - 1)) + " and " + list[^1];
    }
}
