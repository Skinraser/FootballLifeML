using Dapper;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Your squad, tactics, players, transfers, the club's money and board, and the manager.
public sealed partial class CareerGame
{
    // ---- squad and tactics ----

    public List<SquadRow> SquadList(long? clubId = null)
    {
        var c = Require();
        // your own squad is the one you are managing: between jobs there is none to list, and the
        // players of the club you were last at are no more yours than any other club's
        if ((clubId ?? MyClub(c)) is not { } club) return [];
        // a country has no players of its own: its squad is the men it calls up (CareerGame.Nations)
        if (clubId != null && NationsAmong([club]).Count > 0)
            return NationRows(club, NationalSquadOn(club, c.Date).OrderBy(p => Order(p.Position)).ThenByDescending(p => p.Level).ToList(),
                new Dictionary<long, string>());
        var squad = Squad(club, c.Date);
        var x = ContextFor(club, squad.Select(p => p.Id).ToList());
        var slots = new Dictionary<long, string>();
        if (club == MyClub(c))
            foreach (var (p, s) in OnSheet(() => LineupOf(club, squad)).Filled) slots[p.Id] = s.Name;
        var rows = squad.OrderBy(p => Order(p.Position)).ThenByDescending(p => p.Level)
            .Select(p => SquadRowOf(p, x, slots.GetValueOrDefault(p.Id))).ToList();
        // a reserve side of yours: each man's games for the sides above, whether he is over the age
        // limit, and whether you have named him for your first team (CareerGame.Family)
        return IsLowerSide(club) && MyClub(c) is { } mine && FamilyRoot(club) == mine ? LowerSideRows(club, rows, c.Date) : rows;
    }

    /// <summary>
    /// A squad as your screens show it. Your own club and the country you manage are yours to know;
    /// anybody else's players are read through your scouting, as the transfer screens read them: a
    /// man nobody has watched has no level (0, read "?"), a watched one your guess at it, and each is
    /// worth what you make of him. The engine's own sums go on reading <see cref="SquadList"/>.
    /// </summary>
    public List<SquadRow> SquadAsSeen(long? clubId = null)
    {
        var c = Require();
        var rows = SquadList(clubId);
        if (clubId is not { } club || club == MyClub(c) || club == c.NationClubId || FamilyRoot(club) == MyClub(c)) return rows;
        return rows.Select(r =>
        {
            var known = KnowledgeOf(r.Id);
            var seen = Seen(r.Id, known);
            var reckon = Reckon(r.Level, r.Id, known);
            return r with
            {
                Level = seen ? reckon : 0,
                LevelRead = ReadLevel(r.Level, r.Id, known),
                Value = ValueAsRead(r.Id, r.Level, reckon, r.Age, r.ClubId ?? club, 0),
                // how he has come on this season would give the level away as surely as the level
                LevelChange = 0,
                Potential = null,
            };
        }).ToList();
    }

    /// <summary>What a club's squad rows need besides the players: season stats, contracts, and (for yours) growth.</summary>
    sealed record RowContext(Dictionary<long, SeasonLine> Stats, Dictionary<long, ContractRow> Contracts,
                             Dictionary<long, (long Potential, long Start)> Growth, Dictionary<long, StateRow> State, string Today, bool Yours,
                             Dictionary<long, string> Loans,
                             /// <summary>How wide a range the club's staff can put a potential in.</summary>
                             int Spread,
                             /// <summary>What the club pays a man it never wrote a contract for, by his level and age (Uncontracted).</summary>
                             Func<int, int, long> Unwritten,
                             /// <summary>The men who have agreed to leave, and where and when they go (CareerGame.Agreed).</summary>
                             Dictionary<long, string> Leaving);

    internal sealed record StateRow(long PlayerId, double Fitness, double Form, string? Injury, string? InjuredUntil, long Banned)
    {
        /// <summary>Why he can't play on <paramref name="today"/>, if he can't.</summary>
        public string? Unavailable(string today) =>
            InjuredUntil != null && string.CompareOrdinal(InjuredUntil, today) > 0 ? $"{Injury}, out until {InjuredUntil}"
            : Banned > 0 ? $"Banned for {(Banned == 1 ? "1 match" : $"{Banned} matches")}"
            : null;
    }

    const string StateColumns = "s.player_id AS PlayerId, s.fitness AS Fitness, s.form AS Form, s.injury AS Injury, s.injured_until AS InjuredUntil, s.banned AS Banned";

    /// <param name="players">
    /// The players whose season is wanted, when they are already known: the squad being drawn.
    /// Without them the whole world's season is added up to read one club's rows.
    /// </param>
    RowContext ContextFor(long clubId, IReadOnlyCollection<long>? players = null)
    {
        var c = Require();
        var growth = _conn.Rows<(long Id, long Potential, long Start)>("""
            SELECT g.player_id, g.potential, g.season_start_level FROM player_growth g JOIN player p ON p.id = g.player_id WHERE p.club_id = @clubId
            """, new { clubId }).ToDictionary(g => g.Id, g => (g.Potential, g.Start));
        var state = _conn.Rows<StateRow>($"SELECT {StateColumns} FROM player_state s JOIN player p ON p.id = s.player_id WHERE p.club_id = @clubId",
            new { clubId }).ToDictionary(x => x.PlayerId);
        // a player in on loan, and one of this club's own who is out at another (CareerGame.Loans)
        var loans = _conn.Rows<(long Player, long Owner, long Club, string OwnerName, string ClubName, string Until)>("""
            SELECT l.player_id, l.owner_club_id, l.club_id, o.name, t.name, l.until FROM loan l
            JOIN club o ON o.id = l.owner_club_id JOIN club t ON t.id = l.club_id
            WHERE l.owner_club_id = @clubId OR l.club_id = @clubId
            """, new { clubId })
            .ToDictionary(l => l.Player, l => l.Club == clubId
                ? $"On loan from {l.OwnerName}"
                : $"On loan at {l.ClubName} until {l.Until}");
        // a man with no contract is on what his place in the squad pays at this club's league, as
        // its wage bill has him (Uncontracted) — not the world's rate for his value
        var levels = _conn.Rows<long>("SELECT level FROM player WHERE club_id = @clubId AND youth = 0", new { clubId });
        var scale = PayScale(clubId);
        long Unwritten(int level, int age) =>
            Contracts.Wage(Economy.Value(level, age), SquadStatus.Of(levels.Count(l => l > level), age), scale);
        // your reserve sides are yours to know as your first team is (CareerGame.Family)
        return new RowContext(SeasonStats(ClubSeason(clubId), players), ContractsAt(clubId), growth, state, c.GameDate,
            MyClub(c) is { } mine && FamilyRoot(clubId) == mine, loans,
            TrainingRules.PotentialSpread(StaffAt(FamilyRoot(clubId))), Unwritten,
            _conn.Rows<(long Player, string Club, string On)>("""
                SELECT a.player_id, t.name, a.moves_on FROM transfer_agreed a JOIN club t ON t.id = a.to_club_id
                WHERE a.from_club_id = @clubId AND a.kind <> 'loan'
                """, new { clubId }).ToDictionary(a => a.Player, a => $"Joins {a.Club} on {JoinsOn(OnDay(a.On))}"));
    }

    static SquadRow SquadRowOf(SquadPlayer p, RowContext x, string? slot)
    {
        var value = Economy.Value(p.Level, p.Age);
        var s = x.Stats.GetValueOrDefault(p.Id) ?? new SeasonLine(0, 0, 0, 0, 0, 0, 0, null);
        var k = x.Contracts.GetValueOrDefault(p.Id);
        var hasGrowth = x.Growth.TryGetValue(p.Id, out var g);
        var st = x.State.GetValueOrDefault(p.Id);
        return new SquadRow(p.Id, p.Name, Positions.Names[p.Position], Positions.Line(p.Position), p.Age, p.Level, value,
            k?.Wage ?? x.Unwritten(p.Level, p.Age), s.Goals, s.Assists, slot, k?.Ends, k?.Status,
            x.Yours && hasGrowth ? Growth.Range(Growth.Reachable((int)g.Potential, p.Level, p.Age), p.Level, x.Spread) : null, hasGrowth ? p.Level - (int)g.Start : 0,
            s.Apps, s.Minutes, s.Rating, s.Yellow, s.Red, (int)Math.Round(st?.Fitness ?? 100), st?.Form ?? 6.5, st?.Unavailable(x.Today),
            x.Loans.GetValueOrDefault(p.Id), Leaving: x.Leaving.GetValueOrDefault(p.Id));
    }

    /// <summary>Keeper first, forwards last, as a squad list reads.</summary>
    static int Order(int position) => position switch
    {
        Positions.GK => 0, Positions.LB => 1, Positions.CB => 2, Positions.RB => 3, Positions.DMF => 4, Positions.CMF => 5,
        Positions.LMF => 6, Positions.RMF => 7, Positions.AMF => 8, Positions.LWF => 9, Positions.RWF => 10, Positions.SS => 11, _ => 12,
    };

    /// <summary>Your side, or none at all while you are between jobs: that XI is somebody else's.</summary>
    public TacticsView? Tactics() => OnSheet(TacticsNow);

    /// <summary>The side as it plays right now: the sheet, or the pick for the match being looked at (CareerGame.TodayXi).</summary>
    TacticsView? TacticsNow()
    {
        var c = Require();
        if (MyClub(c) is not { } club) return null;
        // the first team as it plays, with the B team's men you named; and the rest of the B team's
        // young men after the first team's own, to be named (CareerGame.Family)
        var squad = PlayingSquad(club, c.Date);
        var lineup = LineupOf(club, squad);
        var x = ContextFor(club, squad.Select(p => p.Id).ToList());
        SquadRow RowOf(SquadPlayer p, string? slot) => p.ClubId == club ? SquadRowOf(p, x, slot) : BelowRow(p, slot);
        var below = BelowForFirstTeam(club, c.Date).Where(p => squad.All(m => m.Id != p.Id)).ToList();
        var squads = Squads(c.CompetitionId, c.Date);
        var slots = lineup.Formation.Slots.Select((s, i) =>
        {
            var p = lineup.Players[i];
            return new SlotView(i, s.Name, s.X, s.Y, p == null ? null : RowOf(p, s.Name), p?.LevelAt(s.Position),
                squad.Concat(below).ToDictionary(m => m.Id, m => m.LevelAt(s.Position)));
        }).ToList();
        var inXi = lineup.Filled.Select(f => f.Player.Id).ToHashSet();
        var bench = squad.Where(p => !inXi.Contains(p.Id)).OrderBy(p => Order(p.Position)).ThenByDescending(p => p.Level)
            .Select(p => RowOf(p, null))
            .Concat(below.OrderBy(p => Order(p.Position)).ThenByDescending(p => p.Level).Select(p => BelowRow(p, null))).ToList();
        // your XI against the other clubs' best
        var strength = lineup.Strength;
        var rank = 1 + squads.Where(s => s.Key != club).Count(s => BestXi(s.Key, s.Value).Strength > strength);
        var plan = MyPlan();
        var subs = FillBench(lineup, squad, SavedBench(false)).Select(p => RowOf(p, null)).ToList();
        return new TacticsView(c.Formation, Formations.All.Select(f => f.Name).ToList(), slots, Math.Round(strength, 1), bench, rank,
            squads.Count, Of(plan), Shape(lineup, plan), subs, SetPiecesOf(lineup, NamedFor(false)), Drills(club, c.Date));
    }

    /// <summary>
    /// Sets the formation and the XI (player ids by slot; null leaves a slot to be filled with the
    /// best player left), and the bench when one is given (ids in order, null for a place left to the day).
    /// </summary>
    public TacticsView SetTactics(string formation, IReadOnlyList<long?> players, IReadOnlyList<long?>? bench = null) =>
        OnSheet(() => SetSheet(formation, players, bench));

    TacticsView SetSheet(string formation, IReadOnlyList<long?> players, IReadOnlyList<long?>? bench)
    {
        var c = Require();
        var club = AtWork(c);
        var f = Formations.ByName(formation);
        if (players.Count > f.Slots.Count) throw new ArgumentException($"{formation} has {f.Slots.Count} places");
        // your own men, and the B team's under the age limit (CareerGame.Family)
        var squad = Squad(club, c.Date).Concat(BelowForFirstTeam(club, c.Date)).Select(p => p.Id).ToHashSet();
        var ids = players.OfType<long>().ToList();
        if (ids.Any(id => !squad.Contains(id))) throw new ArgumentException("only your own players can be picked");
        if (ids.Distinct().Count() != ids.Count) throw new ArgumentException("a player can only play in one place");
        if (bench != null) SaveBench(false, bench, squad);
        using var tx = _conn.BeginTransaction();
        _conn.Execute("UPDATE career SET formation = @formation WHERE id = 1", new { formation }, tx);
        _conn.Execute($"DELETE FROM career_lineup WHERE slot < {BenchFrom}", transaction: tx);
        _conn.Execute("INSERT INTO career_lineup (slot, player_id) VALUES (@slot, @player)",
            players.Select((p, i) => (p, i)).Where(x => x.p != null).Select(x => new { slot = x.i, player = x.p }), tx);
        tx.Commit();
        // fill the gaps now, so what's saved is what plays
        var lineup = LineupOf(club, PlayingSquad(club, c.Date));
        SaveLineup(lineup);
        return Tactics()!;
    }

    /// <summary>The best XI for the current formation, picked by the assistant.</summary>
    public TacticsView AutoPick(string? formation = null)
    {
        var c = Require();
        var club = AtWork(c);
        var f = Formations.ByName(formation ?? c.Formation);
        _conn.Execute("UPDATE career SET formation = @name WHERE id = 1", new { name = f.Name });
        SaveLineup(Selection.BestEleven(f, Squad(club, c.Date)));
        // the bench as the staff would pick it, round the XI they have just picked
        ClearBench(false);
        return Tactics()!;
    }

    void SaveLineup(Lineup lineup)
    {
        using var tx = _conn.BeginTransaction();
        _conn.Execute($"DELETE FROM career_lineup WHERE slot < {BenchFrom}", transaction: tx);
        _conn.Execute("INSERT INTO career_lineup (slot, player_id) VALUES (@slot, @player)",
            lineup.Players.Select((p, i) => (p, i)).Where(x => x.p != null).Select(x => new { slot = x.i, player = x.p!.Id }), tx);
        tx.Commit();
        OffTheBenchIfPlaying(false);
    }

    // ---- one player ----

    public PlayerCard Player(long id)
    {
        var c = Require();
        var row = db.Row(Schemas.Player, id);
        long? clubId = row["club_id"] as long?;
        var age = PlayerItem.AgeAt((string)row["birth_date"]!, c.Date);
        var level = Convert.ToInt32(_conn.ExecuteScalar<long>("SELECT level FROM player WHERE id = @id", new { id }));
        var value = Economy.Value(level, age, PotentialOf(id, level, age, clubId));
        var stats = SeasonStats(ClubSeason(clubId), [id]).GetValueOrDefault(id) ?? new SeasonLine(0, 0, 0, 0, 0, 0, 0, null);
        var st = _conn.Rows<StateRow>($"SELECT {StateColumns} FROM player_state s WHERE s.player_id = @id", new { id }).FirstOrDefault();
        // how well you know him decides what you are shown of him, and of nothing else: Level and
        // Value on this record stay TRUE, because the engine reads them to work out what a club
        // would ask and what he would be paid. The screen reads LevelRead and ValueRead
        // (docs/scouting.md).
        // the full lookup, so the card and the search agree: passing no competition here made a man
        // in your own league read as a man in your own country, and the two are not the same floor
        var known = KnowledgeOf(id);
        // a man nobody has watched has no numbers to show: 0 reads as unknown on the screen
        var seen = Seen(id, known);
        var abilities = Schemas.Abilities
            .Select((a, i) => new LabelValue(a, seen ? Scouting.Reckon(Convert.ToInt32(row[Schemas.ColumnOf(a)]), c.Seed, id, known, i + 1) : 0))
            .ToList();
        var positions = Schemas.Positions.Select(p => new LabelValue(p, Convert.ToInt32(row[Schemas.PositionColumn(p)]))).ToList();
        var skills = Schemas.Skills.Where(s => Convert.ToInt64(row[Schemas.SkillColumn(s)]) != 0).ToList();
        var shortlisted = _conn.ExecuteScalar<long>("SELECT count(*) FROM shortlist WHERE player_id = @id", new { id }) > 0;
        var growth = _conn.Rows<(long Potential, long Start, long Retired)>(
            "SELECT potential, season_start_level, retired FROM player_growth WHERE player_id = @id", new { id }).FirstOrDefault();
        var reckon = Reckon(level, id, known);
        var valueRead = ValueAsRead(id, level, reckon, age, clubId, (int)growth.Potential);
        var mine = MyClub(c);
        // a man of your B team is yours as surely as one of the first team (CareerGame.Family)
        var yours = clubId is { } registered && mine is { } managing && FamilyRoot(registered) == managing;
        var k = ContractOf(id);
        var contract = k == null ? null : new ContractView(k.Wage, k.Starts, k.Ends, k.ReleaseClause, k.Status);
        // what he is paid now: his contract, or — for the many men the world never wrote one for —
        // what his place in his squad pays at his club's league, as its wage bill has him. Reading
        // the world's rate for his value instead showed a Georgian reserve on a Bundesliga wage, and
        // told what he asks nothing of what he earns, so a man on a fortune elsewhere asked a small
        // club for a pittance
        var paid = k?.Wage ?? (clubId is { } his ? Uncontracted(id, his, c.Date) : Economy.Wage(value));

        long? asking = null;
        if (clubId is { } other && !yours) asking = AskingFor(id, level, age, other, k?.Ends, c.Date, KeyPlayer(other, id, c.Date));
        else if (clubId == null) asking = 0;
        TermsView? terms = null;
        if (growth.Retired == 0)
        {
            // what he'd ask: to stay with you, or to join you
            // the place he would have with you; between jobs there is no squad to place him in
            List<SquadPlayer> with = mine is { } at ? Squad(at, c.Date) : [];
            var status = yours ? k?.Status ?? StatusIn(with, id, level, age) : StatusIn(with, id, level, age);
            var star = age > 30 && level >= Contracts.StarStill && Contracts.Star(level, Peaks().GetValueOrDefault(id), age);
            var months = clubId == null ? MonthsFree(id, c.Date) : 0;
            // what he is worth, and a little of what your league pays, to stay or to come
            terms = new TermsView(mine is { } paying
                    ? Asks(id, value, level, age, clubId == null ? 0 : paid, staying: yours, months, paying, c.Date, star)
                    : Contracts.Demand(value, clubId == null ? 0 : paid, staying: yours, age, months, star, market: MarketOf(id, level), playing: PlayedShare(id, c.Date)),
                Contracts.MaxYears(age), status, yours);
        }
        return new PlayerCard(id, (string)row["name"]!, Schemas.Positions[Convert.ToInt32(row["registered_position"])], age, (string)row["birth_date"]!, level,
            clubId, db.NameOf("club", clubId), db.NameOf("nation", row["nation_id"] as long?), value, paid,
            Convert.ToInt32(row["height"]), Schemas.Feet[Convert.ToInt32(row["stronger_foot"])], abilities, positions, skills,
            stats.Goals, stats.Assists, yours, shortlisted, asking, contract, terms,
            // what he might become: your own men always, and a man your scouts have watched enough
            // of. Anybody else is a name, and you are told nothing.
            //
            // Only the players a career has actually grown carry a player_growth row — about 900
            // of the 428,000 in a world file — so a scouted foreigner had no potential to show at
            // any amount of watching. It is a pure function of the seed and his id (as People.cs
            // writes it), so it can simply be worked out for a man nobody has grown yet, and the
            // number is the one he will be given the day he does get a row.
            yours || (seen && known >= Scouting.EnoughForPotential)
                ? Growth.Range(
                    growth.Potential > 0
                        ? Growth.Reachable((int)growth.Potential, level, age)
                        : PotentialOf(id, level, age, clubId),
                    level,
                    TrainingRules.PotentialSpread(mine is { } myClub ? StaffAt(myClub) : Coaching.None) + (yours ? 0 : Scouting.Spread(known)))
                : null,
            growth.Potential > 0 ? level - (int)growth.Start : 0, growth.Retired != 0, stats.Apps, stats.Minutes, stats.Rating,
            (int)Math.Round(st?.Fitness ?? 100), st?.Form ?? 6.5, st?.Unavailable(c.GameDate),
            ReadLevel(level, id, known), reckon, known, WordOf(id, known), valueRead, AgreedViewOf(id, c.Date, mine),
            yours || clubId is not { } holder || mine == null || growth.Retired != 0 ? null : SummerOf(id, holder, k?.Ends, c.Date));
    }

    /// <summary>
    /// What he is worth as you see him: your guess at his level, and his ceiling misread by as
    /// much as his level is. The search list and his card both read this, so a player is worth the
    /// same in both places. The card once priced his true level and ceiling while the list priced
    /// your guess without any ceiling, and a prospect read €550K in the list and €6M on his card.
    /// The engine's own sums keep the true value (PlayerCard.Value).
    /// </summary>
    long ValueAsRead(long id, int level, int reckon, int age, long? clubId, int grownPotential)
    {
        var potential = grownPotential > 0 ? Growth.Reachable(grownPotential, level, age) : PotentialOf(id, level, age, clubId);
        return Economy.Value(reckon, age, potential + reckon - level);
    }

    /// <summary>
    /// What a club asks for one of its players before anybody has bid: his true value — the club
    /// knows the man it has, whatever your scouts make of him — for the time left on his deal, with
    /// a tenth on top, or half again for one of its three best (TransferRules.Answer). The profile,
    /// the search and an offer all ask this, so the three never name different prices.
    /// </summary>
    long AskingFor(long id, int level, int age, long clubId, string? ends, DateOnly at, bool keyPlayer) =>
        TransferRules.Answer(0, FeeValue(Economy.Value(level, age, PotentialOf(id, level, age, clubId)), ends, at), keyPlayer).Asking;

    /// <summary>Each of these clubs' three best senior players, read at once (KeyPlayer, for a list).</summary>
    HashSet<long> KeyPlayersAt(IEnumerable<long> clubs)
    {
        var ids = clubs.ToList();
        if (ids.Count == 0) return [];
        // ties go the way KeyPlayer breaks them: the squad's own order, which is the table's
        return _conn.Rows<long>("""
            SELECT id FROM (
                SELECT p.id, row_number() OVER (PARTITION BY p.club_id ORDER BY p.level DESC, p.rowid) AS n
                FROM player p JOIN club c ON c.id = p.club_id WHERE p.youth = 0 AND p.club_id IN @ids)
            WHERE n <= 3
            """, new { ids }).ToHashSet();
    }

    /// <summary>One of the club's three best players.</summary>
    bool KeyPlayer(long clubId, long playerId, DateOnly at) =>
        Squad(clubId, at).OrderByDescending(p => p.Level).Take(3).Any(p => p.Id == playerId);

    // ---- transfers ----

    public List<TransferTarget> Search(string? text, int? position, int? maxAge, int? minLevel, long? maxValue, int limit = 300)
    {
        var c = Require();
        var shortlist = _conn.Rows<long>("SELECT player_id FROM shortlist").ToHashSet();
        return _conn.Rows<(long Id, string Name, long Position, string BirthDate, long Level, long? ClubId, string? Club,
                           string? Nation, long? Competition, long? NationId, long? Continent, long Potential)>("""
            SELECT p.id, p.name, p.registered_position, p.birth_date, p.level, p.club_id, cl.name, n.name,
                   cl.competition_id, p.nation_id, n.confederation, coalesce(g.potential, 0)
            FROM player p LEFT JOIN club cl ON cl.id = p.club_id LEFT JOIN nation n ON n.id = p.nation_id
            LEFT JOIN player_growth g ON g.player_id = p.id
            WHERE (p.club_id IS NULL OR p.club_id <> @club) AND coalesce(g.retired, 0) = 0 AND p.youth = 0
              AND (@text IS NULL OR p.name LIKE '%' || @text || '%')
              AND (@position IS NULL OR p.registered_position = @position)
              AND (@floor IS NULL OR p.level >= @floor)
            ORDER BY p.level DESC LIMIT 5000
            """, new
            {
                club = MyClub(c), text = string.IsNullOrWhiteSpace(text) ? null : text.Trim(), position,
                // a level filter cannot be applied in SQL any more: you would be filtering on the
                // truth, which is the one thing you do not have (docs/scouting.md). The query only
                // keeps the fetch bounded; what you asked for is applied to your GUESS below
                floor = minLevel is { } m ? (int?)(m - LevelGuesswork) : null,
            })
            .Select(p =>
            {
                var age = PlayerItem.AgeAt(p.BirthDate, c.Date);
                var known = KnowledgeOf(p.Id, p.ClubId, p.Competition, p.NationId, p.Continent, (int)p.Level);
                var think = Reckon((int)p.Level, p.Id, known);
                return new TransferTarget(p.Id, p.Name, Schemas.Positions[(int)p.Position], age, think, p.ClubId, p.Club, p.Nation,
                    ValueAsRead(p.Id, (int)p.Level, think, age, p.ClubId, (int)p.Potential), shortlist.Contains(p.Id),
                    ReadLevel((int)p.Level, p.Id, known), known, WordOf(p.Id, known));
            })
            .Where(t => (maxAge == null || t.Age <= maxAge) && (maxValue == null || t.Value <= maxValue)
                     && (minLevel == null || t.Level >= minLevel))
            // and the list is ordered by what you think of them, so the best player you can see is
            // the best player you have SEEN rather than the best player there is
            .OrderByDescending(t => t.Level)
            .Take(limit).ToList();
    }

    public List<TransferTarget> Shortlist()
    {
        var ids = _conn.Rows<long>("SELECT player_id FROM shortlist ORDER BY added");
        return ids.Select(id => Player(id))
            // what you make of him, as the search has it: the true level and value are the engine's
            .Select(p => new TransferTarget(p.Id, p.Name, p.Position, p.Age, p.Reckon, p.ClubId, p.Club, p.Nation, p.ValueRead, true,
                p.LevelRead, p.Known, p.Word)).ToList();
    }

    public void SetShortlisted(long playerId, bool on)
    {
        var c = Require();
        if (on) _conn.Execute("INSERT OR IGNORE INTO shortlist (player_id, added) VALUES (@playerId, @date)", new { playerId, date = c.GameDate });
        else _conn.Execute("DELETE FROM shortlist WHERE player_id = @playerId", new { playerId });
    }

    /// <summary>
    /// A fee for a player, with the contract you offer him. His club answers first: yes, a
    /// counter-offer with its price, or no (a fee at his release clause can't be refused). Then
    /// he answers the contract: he signs if the wage and length suit him.
    /// </summary>
    public OfferResult Offer(long playerId, long fee, long? wage = null, int? years = null, DealTerms? deal = null,
                             ContractExtras? extras = null) =>
        Offer(playerId, fee, wage, years, OfferStep.Now, deal, extras);

    /// <summary>The same, one step of it at a time (CareerGame.Replies): sending it, his club's answer, then his.</summary>
    OfferResult Offer(long playerId, long fee, long? wage, int? years, OfferStep step, DealTerms? deal = null, ContractExtras? extras = null)
    {
        deal ??= DealTerms.None;
        deal.Check();
        extras?.Check();
        var c = Require();
        AtWork(c);
        // a bid is any day; a man under contract moves only in a window (CareerGame.Agreed)
        if (fee < 0) throw new ArgumentException("a fee can't be negative");
        var p = Player(playerId);
        if (p.Yours) throw new InvalidOperationException($"{p.Name} is already your player");
        NotAgreedYet(playerId, p.Name);
        if (p.Retired) throw new InvalidOperationException($"{p.Name} has retired");
        // a club cannot sell a player it does not own, and nobody may sign one mid-loan
        if (LoanOf(playerId) is { } loan)
            throw new InvalidOperationException(
                $"{p.Name} is on loan at {ClubName(loan.ClubId)} from {ClubName(loan.OwnerClubId)}; he can't be signed until it ends");
        var terms = p.Terms!;
        var w = wage ?? terms.Wage;
        var y = years ?? Math.Min(3, terms.MaxYears);
        if (y < 1 || y > terms.MaxYears) throw new ArgumentException($"{p.Name} will sign for 1 to {terms.MaxYears} season{(terms.MaxYears == 1 ? "" : "s")}");
        var money = Finance(c.ClubId);
        // a free agent has no club to pay
        if (p.ClubId == null) deal = DealTerms.None;
        var now = deal.Now(fee);
        if (now > money.TransferBudget) throw new InvalidOperationException($"what you would pay now is more than your transfer budget (€{Money(money.TransferBudget)})");
        if (money.WageBill + Pending(c.ClubId).Wages + w > money.WageBudget)
            throw new InvalidOperationException($"a wage of €{Money(w)} a week would take you over your wage budget");
        // his club first, then him. A release clause is not a negotiation: it is a number his club
        // agreed to in writing, and meeting it ends the argument before it starts
        long asking = 0;
        NegotiationView? talk = null;
        // a clause is met by money on the day, not by promises of it
        var cash = now;
        // a man who moved in this window has only just arrived, and his club keeps him until the
        // next one — unless his release clause is paid, which nobody can refuse
        if (step != OfferStep.Man && p.ClubId is { } settled && MovedThisWindow(playerId, c.Date) && !(p.Contract?.ReleaseClause is { } paid && cash >= paid))
            return new OfferResult("rejected", 0, $"{p.Name} only joined {p.Club} in this window; they will not talk about him until the next one.", terms);
        // a man who walked out of talks about his wages is not asked again through his club
        if (step == OfferStep.Send && Frozen(TalkKinds.Contract, playerId, c.Date) is { } sour)
            return new OfferResult("broken", sour.Asking,
                $"{p.Name} walked away from talks with you and will not sit down again until {DayLong(Iso(DateOnly.Parse(sour.Touched).AddDays(TalkCoolOff)))}.", terms);
        if (step != OfferStep.Man && p.ClubId is { } seller && !(p.Contract?.ReleaseClause is { } clause && cash >= clause)
            && !(step == OfferStep.Send && SaidYes(playerId, seller, fee, deal, y, c.Date)))
        {
            // everything you put to them, in one figure: the fee and what they count the rest at
            var outlook = OutlookFor(playerId, seller, c.ClubId, y, c.Date);
            var count = DealCounting.Count(fee, deal, outlook);
            var offered = deal.Plain ? fee : count.Total;
            if (Frozen(TalkKinds.Transfer, playerId, c.Date) is { } cold)
            {
                var days = TalkCoolOff - (c.Date.DayNumber - DateOnly.Parse(cold.Touched).DayNumber);
                var off = $"{p.Club} broke off talks over {p.Name} and will not listen again for {days} day{(days == 1 ? "" : "s")}.";
                return new OfferResult("broken", cold.Asking, off, terms);
            }
            var (keen, why) = SellKeenness(seller, playerId, p.Level, p.Age, c.Date);
            // what his club asks, for the time left on his deal (FeeValue)
            var want = TransferRules.Answer(0, FeeValue(p.Value, p.Contract?.Ends, c.Date), KeyPlayer(seller, playerId, c.Date)).Asking;
            var t = BeginTalk(TalkKinds.Transfer, playerId, seller, null, want, keen, SellGiveaway, playerId, why,
                c.Date, rival: RivalFor(playerId, p.Level, want, seller, c.Date));
            if (step == OfferStep.Send)
            {
                var due = Post(SentKinds.Offer, playerId, seller, fee, w, y, null, null, "club", AnswerDays(t, fee, c.Date), c.Date, deal, extras);
                var waits = ViewOf(t, c.Date);
                return new OfferResult("sent", want, "The offer is with them."
                    + (waits.Rival is { } other ? $" {other} are in for him too, and they want to hear both before they answer." : ""),
                    terms, waits, Iso(due));
            }
            // the club in against you has its say first: it can take him, or drop out (docs/negotiation.md)
            var against = t.RivalClubId;
            if (RivalTakes(t, offered, w, c.Date, fee) is { } gone)
            {
                CloseTalks(playerId);
                return new OfferResult("gone", t.Wants ?? t.Asking, gone, terms, ViewOf(t, c.Date));
            }
            t = TalkOn(TalkKinds.Transfer, playerId) ?? t;
            var insulted = Insulted(t, offered, c.Date);
            var (answer, wants) = Push(t, offered, c.Date);
            asking = wants;
            talk = ViewOf(TalkOn(TalkKinds.Transfer, playerId) ?? t, c.Date);
            if (answer != Haggle.Agreed)
            {
                // selling a young man they think will be worth more, they would take your fee with a
                // share of what you make on him, where that is what closes the gap
                var share = answer == Haggle.Countered ? ShareTheyWant(outlook, p.Age, fee, deal, wants) : null;
                var ask = share is { } part ? deal with { SellOn = part } : null;
                var with = deal.Plain ? "" : $" They count your offer, terms and all, at €{Money(offered)}.";
                var text = answer switch
                {
                    Haggle.Countered when share is { } pc =>
                        $"€{Money(fee)} is not enough on its own, but he is {p.Age} and {p.Club} think he will be worth a lot more. They would take it with "
                        + $"{pc}% of the profit if you ever sell him on. Without that they want €{Money(wants)}."
                        + (against is { } other ? $" {ClubName(other)} are out of it." : ""),
                    Haggle.Rejected =>
                        $"{p.Club} rejected €{Money(fee)} for {p.Name} out of hand. They want €{Money(wants)}, "
                        + $"and asking like that again will end the conversation — {t.Why}." + with,
                    Haggle.Countered =>
                        $"{p.Club} want €{Money(wants)} for {p.Name}"
                        + (wants < t.Asking ? $", down from the €{Money(t.Asking)} they opened at. " : ". ")
                        + $"{Capital(t.Why)}"
                        + (talk.Clock is { } clock ? $", {clock}" : "")
                        + (against is { } rival ? $". {ClubName(rival)} are out of it" : "")
                        + "." + with,
                    _ when insulted => $"{p.Club} did not want to sell, and €{Money(fee)} for a man they value at €{Money(wants)} is not an offer they will "
                        + $"answer twice. The talks are over: they will not discuss him again until {JoinsOn(c.Date.AddDays(TalkCoolOff))}.",
                    _ => $"{p.Club} have broken off talks over {p.Name}. They will not discuss him again for {TalkCoolOff} days.",
                };
                var headline = answer switch
                {
                    Haggle.Rejected => "rejected", Haggle.Countered => "counter-offer", _ => "talks off",
                };
                Send(c.Date, "transfer", $"{p.Club} on {p.Name}: {headline}", text, "player", playerId,
                    data: MoveCard(answer == Haggle.Rejected ? "rejected" : answer == Haggle.Countered ? "countered" : "talksOff",
                                   playerId, p.ClubId, c.ClubId, c.Date, fee: fee, asking: wants));
                // a club that will not sell at all has said no to a move he may have wanted, and
                // then he waits for you (CareerGame.Suitors)
                if (answer == Haggle.BrokenOff && Turned(playerId, seller, c.ClubId, w, c.Date))
                    text += $" {p.Name} wanted the move, though: he will not sign again there, and joins you when his contract runs out.";
                return new OfferResult(answer == Haggle.BrokenOff ? "broken" : answer.ToString().ToLowerInvariant(), wants, text, terms, talk, Ask: ask);
            }
        }
        if (step == OfferStep.Send)
        {
            // nobody to ask but him: a free agent, a release clause met, or a club that has said yes
            var due = Post(SentKinds.Offer, playerId, p.ClubId, fee, w, y, null, null, "man", 1, c.Date, deal, extras);
            return new OfferResult("sent", 0, p.ClubId == null ? $"{p.Name} has your offer." : $"{p.Club} have said yes to that: it is up to him now.",
                terms, null, Iso(due));
        }
        if (step == OfferStep.Club)
            return new OfferResult("fee", asking, $"{p.Club} accept €{Money(fee)} for {p.Name}. Now it is up to him: he answers tomorrow.", terms, talk);
        // and whether he wants to come at all: not down to a club far below him, nor, if he is loyal,
        // away from a club that still wants him (Sim/Wishes.cs). The money is argued over next, so it
        // is not held against you here
        var (goes, unwilling) = Goes(playerId, p.Level, p.Age, ClubStrength(c.ClubId), Math.Max(w, ContractOf(playerId)?.Wage ?? 0), p.ClubId, c.ClubId);
        if (!goes)
        {
            CloseTalk(TalkKinds.Transfer, playerId);
            var no = $"{p.Name} {unwilling} and will not join you" + (p.ClubId == null ? "." : $", whatever {p.Club} have agreed.");
            Send(c.Date, "transfer", $"{p.Name} turns you down", no, "player", playerId,
                data: MoveCard("declined", playerId, p.ClubId, c.ClubId, c.Date, fee: fee, wage: w));
            return new OfferResult("declined", asking, no, terms, talk);
        }
        // the least your club pays a senior man (Sim.Pay): nobody signs beneath it, however long he
        // has waited, and haggling can't take him there either
        if (PayScale(c.ClubId).Floor(p.Value) is var least && w < least)
        {
            var lead = p.ClubId == null ? "" : $"{p.Club} accept €{Money(fee)}, but ";
            return new OfferResult("terms", asking,
                lead + $"{p.Name} will not sign for less than €{Money(least)} a week, the least your club pays a senior player.",
                terms with { Wage = Math.Max(least, terms.Wage) }, talk);
        }
        // and now the man himself, who has a view of his own about the money
        if (WageTalk(playerId, p, w, staying: false, out var wageAnswer, out var wageWants, out var wageTalk, AskFactor(p, extras, c.Date)) is { } said)
        {
            var lead = p.ClubId == null ? "" : $"{p.Club} accept €{Money(fee)}, but ";
            // a wage he has not agreed to is a question of terms, whether he named a number of his
            // own or would not look at yours; only walking out of the room is something else
            return new OfferResult(wageAnswer == Haggle.BrokenOff ? "broken" : "terms", asking, lead + said,
                terms with { Wage = wageWants }, wageTalk ?? talk);
        }

        CloseTalk(TalkKinds.Transfer, playerId);
        CloseTalk(TalkKinds.Contract, playerId);
        var role = extras?.Role ?? terms.Status;
        // out of a window a man with a club has agreed, and moves when the next one opens; a free
        // agent is nobody's and joins today
        if (p.ClubId is { } from && WindowShut(c.Date))
        {
            var moves = Agree(playerId, from, c.ClubId, AgreedKinds.Transfer, fee, w, y, role, extras?.Clause, null, null, false, c.Date, deal);
            var agreed = $"{p.Club} accept €{Money(fee)} and {p.Name} has agreed €{Money(w)} a week: he joins you on {JoinsOn(moves)}, "
                       + "when the window opens.";
            Send(c.Date, "transfer", $"{p.Name}: deal agreed", agreed, "player", playerId);
            return new OfferResult("agreed", asking, agreed, terms);
        }
        Move(playerId, p.ClubId, c.ClubId, fee, w, y, role, extras?.Clause, c.Date, deal);
        PromiseRole(playerId, terms.Status, extras?.Role, c.Date);
        var done = p.ClubId == null
            ? $"{p.Name} has joined you on a free transfer, on €{Money(w)} a week."
            : $"{p.Name} has joined you from {p.Club} for €{Money(fee)}, on €{Money(w)} a week.";
        Send(c.Date, "transfer", $"{p.Name} signs", done, "player", playerId,
            data: MoveCard("signed", playerId, p.ClubId, c.ClubId, c.Date, fee: fee, wage: w));
        return new OfferResult("accepted", asking, done, terms);
    }

    /// <summary>What letting a player go costs: half his wages to the end of his contract.</summary>
    long PayOffOf(PlayerCard p)
    {
        if (p.Contract == null) return 0;
        var ends = DateOnly.ParseExact(p.Contract.Ends, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var weeks = Math.Max(0, (ends.DayNumber - Require().Date.DayNumber) / 7);
        return Economy.Round(weeks * p.Contract.Wage * Contracts.PayOff);
    }

    /// <summary>Lets one of your players go: he becomes a free agent, and the club pays off his contract.</summary>
    public void Release(long playerId)
    {
        var c = Require();
        AtWork(c);
        var p = Player(playerId);
        if (!p.Yours) throw new InvalidOperationException($"{p.Name} isn't your player");
        NotAgreedYet(playerId, p.Name);
        if (LoanOf(playerId) is { } loan)
            throw new InvalidOperationException(loan.OwnerClubId == c.ClubId
                ? $"{p.Name} is out on loan at {ClubName(loan.ClubId)}; recall him first"
                : $"{p.Name} is only on loan from {ClubName(loan.OwnerClubId)}; he isn't yours to release");
        var cost = PayOffOf(p);
        using (var tx = _conn.BeginTransaction())
        {
            LeaveClub(playerId, c.ClubId, c.Date, tx);
            _conn.Execute("UPDATE career_club SET balance = balance - @cost WHERE club_id = @club", new { cost, club = c.ClubId }, tx);
            DropFromWageBill(c.ClubId, p.Contract?.Wage ?? Economy.Wage(p.Value), tx);
            tx.Commit();
        }
        Send(c.Date, "transfer", $"{p.Name} released",
            $"{p.Name} has left the club and is a free agent.{(cost > 0 ? $" Paying off his contract cost €{Money(cost)}." : "")}", "player", playerId,
            data: MoveCard("released", playerId, c.ClubId, null, c.Date, wage: p.Contract?.Wage ?? 0, cost: cost));
    }

    /// <summary>Your club's transfers first, then the rest of the league's.</summary>
    public List<TransferRecordView> Transfers()
    {
        var c = Require();
        return _conn.Rows<(long Id, string Date, long PlayerId, string Player, string? From, string? To, long Fee)>("""
            SELECT t.id, t.date, t.player_id, p.name, f.name, tc.name, t.fee FROM transfer t JOIN player p ON p.id = t.player_id
            LEFT JOIN club f ON f.id = t.from_club_id LEFT JOIN club tc ON tc.id = t.to_club_id
            WHERE t.from_club_id IN (SELECT club_id FROM career_club) OR t.to_club_id IN (SELECT club_id FROM career_club)
            ORDER BY t.from_club_id = @club OR t.to_club_id = @club DESC, t.date DESC, t.id DESC LIMIT 1000
            """, new { club = MyClub(c) }).Select(t => new TransferRecordView(t.Id, t.Date, t.PlayerId, t.Player, t.From, t.To, t.Fee)).ToList();
    }

    // ---- the club ----

    BoardView BoardOf(Row c, int? season = null)
    {
        var squads = Squads(c.CompetitionId, c.Date);
        var rank = StrengthRanks(squads).GetValueOrDefault(c.ClubId, squads.Count);
        var position = Table().FirstOrDefault(r => r.Yours && r.Played > 0)?.Position;
        // what the board asked for, as it asked for it. This used to be Board.Expectation of the
        // squad as it stands today, which meant signing a player could make your own objective
        // harder and the target shown all season was not the one you were judged against
        // (docs/objectives.md).
        var now = YourSeason(c);
        var shown = season ?? now;
        var objectives = Objectives(shown == now ? null : shown);
        var league = objectives.FirstOrDefault(o => o.Kind == ObjectiveKinds.League
                                                    && o.Outcome != ObjectiveOutcomes.Superseded);
        var (target, text) = league != null
            ? ((int)league.Target, league.Text)
            : Board.Expectation(rank, squads.Count);
        var seasons = BoardSeasons(c.ClubId);
        if (!seasons.Contains(now)) seasons.Insert(0, now);
        return new BoardView((int)c.BoardConfidence, Board.Mood((int)c.BoardConfidence), text, target, position, rank,
                             squads.Count, objectives, shown, YourSeasonLabel(c, shown), seasons, BoardMoves(c.ClubId, shown));
    }

    /// <summary>The club you are running, or none at all while you are between jobs.</summary>
    public ClubView? Club(int? season = null)
    {
        var c = Require();
        if (MyClub(c) is not { } club) return null;
        var names = _conn.QuerySingle<(string Name, string? Nation, string? Competition)>("""
            SELECT cl.name, n.name, co.name FROM club cl LEFT JOIN nation n ON n.id = cl.nation_id LEFT JOIN competition co ON co.id = cl.competition_id
            WHERE cl.id = @id
            """, new { id = club });
        return new ClubView(club, names.Name, names.Nation, names.Competition, Finance(club), BoardOf(c, season), Squad(club, c.Date).Count);
    }

    // ---- the manager ----

    public ManagerView Manager()
    {
        var c = Require();
        // newest first, by the day each spell ended: the day you left, or else the day that
        // league's season finished (or was to). A season number is not enough: a calendar-year league's 2029
        // ends before a 2029/30, and a season shared by two clubs has a row for each
        var seasons = _conn.Rows<(long Season, long CompetitionId, string Club, string Competition, long Position, long Points, long Confidence,
                string? Left, string? Why, long? Played)>("""
            SELECT s.season, s.competition_id, cl.name, co.name, s.position, s.points, s.board_confidence, s.left_on, s.why, s.played
            FROM career_season s JOIN club cl ON cl.id = s.club_id JOIN competition co ON co.id = s.competition_id
            LEFT JOIN career_competition_season cs ON cs.competition_id = s.competition_id AND cs.season = s.season
            ORDER BY coalesce(s.left_on, cs.settled_on, cs.ends, (s.season + 1) || '-12-31') DESC, s.season DESC, s.rowid DESC
            """).Select(s => new SeasonRow(LeagueSeasonLabel(s.CompetitionId, (int)s.Season), s.Club, s.Competition, (int)s.Position, (int)s.Points,
                (int)s.Confidence, s.Left, s.Why, (int?)s.Played)).ToList();
        // a manager's record is his spells', not his clubs': the matches a club played before he
        // came, or after he left, are not his
        var spells = SpellViews();
        var played = spells.Sum(s => s.Record.Played);
        var won = spells.Sum(s => s.Record.Won);
        var drawn = spells.Sum(s => s.Record.Drawn);
        return new ManagerView(c.ManagerName, ClubName(c.ClubId), c.StartedAt,
            spells.FirstOrDefault()?.Started ?? c.StartedAt, seasons,
            played, won, drawn, played - won - drawn, Managing(c), spells,
            WhereKnown(), LabelsOf(c), RecordOf(), ChangedSince(c, c.Date.AddYears(-1)),
            (int)_conn.ExecuteScalar<long>("SELECT count(*) FROM career_watch"), YourManagerHonours());
    }
}
