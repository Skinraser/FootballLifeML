using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// Who goes up and who goes down. Each league's structure file names the places that move and the
// league they move to; a play-off decides the places the table does not (CareerGame.Playoffs).
// The moves of a whole country are worked out together and made at once, so no club is counted
// twice and no league is left the wrong size.

public sealed partial class CareerGame
{
    /// <summary>One club changing division at the end of a season.</summary>
    public sealed record DivisionMove(long ClubId, string Club, long FromId, string From, long ToId, string To, bool Up, string Why);

    /// <summary>
    /// Every club that goes up or down this season, worked out from the final tables and the
    /// play-offs. Nothing is written: <see cref="ApplyMoves"/> does that.
    /// </summary>
    /// <summary>
    /// This season's moves: the ones already made, as they were made, and the ones the tables
    /// still imply for the countries whose season is not over. Once a club has moved, the tables
    /// no longer say what moved it, so what was done is what is remembered.
    /// </summary>
    /// <param name="country">One country's moves alone; null for the whole world.</param>
    public List<DivisionMove> Moves(int season, int? country = null)
    {
        var names = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM club").ToDictionary(x => x.Id, x => x.Name);
        var leagueNames = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM competition").ToDictionary(x => x.Id, x => x.Name);
        var done = _conn.Rows<MoveRow>(
            """
            SELECT season AS Season, club_id AS ClubId, from_id AS FromId, to_id AS ToId, up AS Up, why AS Why
            FROM career_division_move WHERE season = @season
            """, new { season })
            .Select(m => new DivisionMove(m.ClubId, names.GetValueOrDefault(m.ClubId, "?"),
                m.FromId, leagueNames.GetValueOrDefault(m.FromId, "?"),
                m.ToId, leagueNames.GetValueOrDefault(m.ToId, "?"), m.Up != 0, m.Why))
            .ToList();
        var byCompetition = WorldLeagues().ToDictionary(l => l.CompetitionId, l => l.CountryCode);
        if (country != null) done = done.Where(m => byCompetition.GetValueOrDefault(m.FromId, -1) == country).ToList();
        var settled = SettledCountries(season);
        var computed = ComputeMoves(season, country)
            .Where(m => !settled.Contains(byCompetition.GetValueOrDefault(m.FromId, -1)))
            .ToList();
        return [.. done, .. computed];
    }

    sealed record MoveRow(long Season, long ClubId, long FromId, long ToId, long Up, string Why);

    /// <summary>What the tables and play-offs say should happen, taking no account of what has.</summary>
    List<DivisionMove> ComputeMoves(int season, int? country = null)
    {
        var all = WorldLeagues();
        if (all.Count == 0) return [];
        var leagues = country == null ? all : all.Where(l => l.CountryCode == country).ToList();
        if (leagues.Count == 0) return [];
        var byId = all.ToDictionary(l => (l.CountryCode, l.League.Id));
        var names = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM club").ToDictionary(x => x.Id, x => x.Name);
        var tables = new Dictionary<string, List<long>>();
        List<long> TableOf(WorldLeague l, string? group = null, string? inLeague = null)
        {
            // a movement row can read a group's table instead of the league's, and that group can
            // belong to another league: Moldova settles promotion and relegation in a group its
            // two divisions play together
            var of = inLeague == null ? l : byId.GetValueOrDefault((l.CountryCode, inLeague)) ?? l;
            var key = $"{of.League.Id}/{group}";
            return tables.TryGetValue(key, out var t)
                ? t
                : tables[key] = Table(of.CompetitionId, phase: group, season: season).Select(r => r.ClubId).ToList();
        }

        var moves = new List<DivisionMove>();
        var moved = new HashSet<long>();
        var now = _conn.Rows<(long Id, long? Competition)>("SELECT id, competition_id FROM club")
            .ToDictionary(x => x.Id, x => x.Competition);

        var leagueNames = leagues.ToDictionary(l => l.CompetitionId, l => l.Name);

        // moves to a level that is split into groups of its own (Ukraine's Second League is
        // ukr-3a and ukr-3b, a file's rule says "ukr-3"): which group each club joins is decided
        // once all the moves are known, so the groups come out even (see Share below)
        var toShare = new List<(long Club, WorldLeague From, string Level, bool Up, string Why)>();

        void Add(long club, WorldLeague from, string toId, bool up, string why)
        {
            if (!byId.TryGetValue((from.CountryCode, toId), out var to))
            {
                var groups = GroupsOf(all, from.CountryCode, toId);
                if (groups.Count == 0 || club == 0 || groups.Any(g => now.GetValueOrDefault(club) == g.CompetitionId) || !moved.Add(club)) return;
                toShare.Add((club, from, toId, up, why));
                return;
            }
            if (club == 0) return;
            // a club of the division above, playing the one below for its place, that comes
            // through simply keeps it: it is settled, so nothing can send it down afterwards
            if (now.GetValueOrDefault(club) == to.CompetitionId) { moved.Add(club); return; }
            // and a reserve side never takes a place in the league its first team plays in,
            // however it won that place — a table, a play-off round, a bracket's final. The
            // tables leave the place to the next club (Places); a knockout has no next club, so
            // the one that won it simply stays where it is.
            if (up && !MayJoin(club, to.CompetitionId)) return;
            if (!moved.Add(club)) return;
            // where the club actually was, not the league whose rule moved it: a rule read off a
            // group can move a club of another division, and saying it came from the league that
            // owns the rule would be a record of something that never happened
            var fromId = now.GetValueOrDefault(club) ?? from.CompetitionId;
            moves.Add(new DivisionMove(club, names.GetValueOrDefault(club, "?"),
                fromId, leagueNames.GetValueOrDefault(fromId, from.Name), to.CompetitionId, to.Name, up, why));
        }

        var mine = leagues.Select(l => l.CompetitionId).ToHashSet();
        // the play-offs first: their winners take the places the tables leave open
        foreach (var po in Playoffs().Where(p => mine.Contains(p.League.CompetitionId)))
        {
            if (PlayoffWinner(po, season) is not { } winner || po.Rules.To == null) continue;
            if (po.Rules.For == PlayoffPurposes.Relegation) continue;   // a place defended, not won: nobody moves
            if (po.Rules.For == PlayoffPurposes.Continental) continue;  // a place in a confederation's cup, not a division
            // a club of the league above that wins keeps its place rather than going up again
            if (po.Rules.Against is { } against && byId.TryGetValue((po.League.CountryCode, against.League), out var above)
                && TableOf(above).Contains(winner)) continue;
            Add(winner, po.League, po.Rules.To, up: true, $"won the {po.Cup.Name}");
        }

        // What each stage of a play-off says becomes of the clubs that win and lose it. A stage
        // may send them to another stage, which moves nobody, or to a league, which moves them
        // all: one play-off can send some clubs up, some down, and the rest into its next round.
        foreach (var po in Playoffs().Where(p => mine.Contains(p.League.CompetitionId) && p.Rules.For != PlayoffPurposes.Continental))
        {
            var stages = PlayoffStages.Of(po.Rules);
            var ids = stages.Select(st => st.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
            for (var k = 0; k < stages.Count; k++)
            {
                var stage = stages[k];
                if (Through(season, po.Cup.Id, k, out var won)) Move(stage, stage.WinnersTo, won, "won");
                if (Beaten(season, po.Cup.Id, k, out var lost)) Move(stage, stage.LosersTo, lost, "lost");
            }

            void Move(PlayoffStage stage, string? to, List<long> who, string what)
            {
                // null, or another stage of the same play-off: nobody changes division for it
                if (to == null || ids.Contains(to)) return;
                var name = stage.Name.Length > 0 ? stage.Name.ToLowerInvariant() : "play-off";
                var level = LevelOf(po.League, to);
                foreach (var club in who)
                {
                    // up or down for the club, not for the league that owns the bracket. Moldova's
                    // is the Super Liga's, and a Liga 1 club winning it goes up into the Super
                    // Liga — the same move the Super Liga's own clubs make to stay where they are.
                    var from = leagues.FirstOrDefault(l => l.CompetitionId == now.GetValueOrDefault(club));
                    Add(club, po.League, to, level < (from?.League.Level ?? po.League.League.Level),
                        $"{what} the {name} of the {po.Cup.Name}");
                }
            }
        }

        // a club of the league above beaten in a play-off for its place goes down
        foreach (var po in Playoffs().Where(p => mine.Contains(p.League.CompetitionId)))
        {
            if (po.Rules.Against is not { } against
                || !byId.TryGetValue((po.League.CountryCode, against.League), out var above)) continue;
            if (PlayoffWinner(po, season) is not { } winner) continue;
            // the club that actually played the final for its place, not whoever stands in that
            // place now: the two can differ if the table above moved after the draw
            var final = _conn.Rows<(long Home, long? Away)>("""
                SELECT home_club_id, away_club_id FROM career_cup_tie WHERE season = @season AND cup = @cup AND round_no = @last
                """, new { season, cup = po.Cup.Id, last = po.Cup.Rounds.Count - 1 });
            var fromAbove = TableOf(above).ToHashSet();
            var theirs = final.SelectMany(t => new[] { t.Home, t.Away ?? 0 }).FirstOrDefault(club => club != 0 && fromAbove.Contains(club));
            if (theirs != 0 && theirs != winner)
                Add(theirs, above, po.League.League.Id, up: false, $"lost the {po.Cup.Name}");
        }

        // a level split by region cannot keep its leagues the size the file says by choosing who
        // joins them — where a club is from settles that — so it keeps them by how many each one
        // sends up: the league that has taken clubs it has no room for promotes an extra, the one
        // left short promotes one fewer, and the level sends up the same number either way. The
        // clubs on their way down are counted first, so a wing is put right in the season it is
        // knocked out of shape rather than the one after.
        var quota = PromotionQuotas(leagues, now, Coming);

        foreach (var league in leagues)
        foreach (var m in league.League.Promotion)
        {
            // a club that cannot play in the league above — its own first team is there — does
            // not take the place: it stands down and the next club in the table goes up
            var into = byId.GetValueOrDefault((league.CountryCode, m.To))?.CompetitionId;
            var places = quota.TryGetValue(league.CompetitionId, out var many) ? [1, many] : m.Places;
            if (places is [_, < 1]) continue;
            foreach (var club in Places(TableOf(league, m.Group, m.In), places, into))
                Add(club, league, m.To, up: true, m.Group == null ? "promoted" : $"promoted from the {m.Group}");
        }

        foreach (var league in leagues)
        foreach (var m in league.League.Relegation)
        {
            var (going, swapped) = GoingDown(league, m, now);
            foreach (var club in going)
                Add(club, league, m.To, up: false,
                    swapped.TryGetValue(club, out var insteadOf)
                        ? $"relegated in place of {names.GetValueOrDefault(insteadOf, "?")}, to keep its own league in shape"
                        : m.Group == null ? "relegated" : $"relegated from the {m.Group}");
        }

        Share();
        return moves;

        // the clubs a relegation row sends down, with any that were sent in another's place to
        // keep a split level's leagues inside the sizes their file gives them
        (List<long> Going, Dictionary<long, long> Swapped) GoingDown(WorldLeague from, Movement m, Dictionary<long, long?> sizes)
        {
            var table = TableOf(from, m.Group, m.In);
            var going = Places(table, m.Places).ToList();
            return (going, KeepTheRegionsInShape(from, m.To, table, going, sizes));
        }

        // The clubs on their way down into a league, read before any of them has been moved: the
        // relegation rows are only counted here, not acted on, because a club that is promoted
        // and relegated by two rules at once is promoted, and that is settled by the order the
        // moves are really made in.
        int Coming(WorldLeague league)
        {
            var count = 0;
            foreach (var from in leagues.Where(x => x.CountryCode == league.CountryCode))
            foreach (var m in from.League.Relegation)
            {
                var (going, _) = GoingDown(from, m, now);
                if (byId.TryGetValue((from.CountryCode, m.To), out var straight))
                { if (straight.CompetitionId == league.CompetitionId) count += going.Count; continue; }
                var region = RegionsOf(GroupsOf(all, from.CountryCode, m.To));
                if (region.Count == 0) continue;
                count += going.Count(c => region.GetValueOrDefault(names.GetValueOrDefault(c, "")) is { } g
                                          && g.CompetitionId == league.CompetitionId);
            }
            return count;
        }

        // Each club going to a split level joins its own region's league where the country says
        // which region it belongs to, and otherwise the group with the most room left once every
        // other move is counted (its standard size, less the clubs staying in it, less the ones
        // already given to it), the better-placed clubs choosing first. Two clubs relegated into
        // a level of two groups that have each sent one club up go one to each group.
        void Share()
        {
            foreach (var batch in toShare.GroupBy(x => (x.From.CountryCode, x.Level)))
            {
                var groups = GroupsOf(all, batch.Key.CountryCode, batch.Key.Level);
                var byRegion = RegionsOf(groups);
                var room = groups.ToDictionary(g => g.CompetitionId, g =>
                    g.League.Clubs
                    - now.Count(c => c.Value == g.CompetitionId)
                    + moves.Count(m => m.FromId == g.CompetitionId)
                    - moves.Count(m => m.ToId == g.CompetitionId));
                var given = groups.ToDictionary(g => g.CompetitionId, _ => 0);
                foreach (var (club, from, _, up, why) in batch)
                {
                    // where a club is from settles it: a Flemish club goes down into the Flemish
                    // league however much room the Francophone one has
                    var to = byRegion.GetValueOrDefault(names.GetValueOrDefault(club, ""))
                             ?? groups.OrderByDescending(g => room[g.CompetitionId]).ThenBy(g => given[g.CompetitionId]).First();
                    room[to.CompetitionId]--;
                    given[to.CompetitionId]++;
                    var fromId = now.GetValueOrDefault(club) ?? from.CompetitionId;
                    moves.Add(new DivisionMove(club, names.GetValueOrDefault(club, "?"),
                        fromId, leagueNames.GetValueOrDefault(fromId, from.Name), to.CompetitionId, to.Name, up, why));
                }
            }
        }
    }

    /// <summary>
    /// A league of a level split by region may drift no further than two clubs from the size its
    /// file gives it. Its champion goes up whatever happens, and where its clubs come from is not
    /// ours to choose, so the one thing left is which clubs come down into it: when the clubs on
    /// their way down would push one league past its limit while another is past its own, the
    /// lowest of them is put back and the next club up the table of the league that needs one is
    /// sent down instead. Belgium's old wing rule did the same thing, relegating "the next-highest
    /// non-U23 team instead" when the drops fell the wrong way.
    /// </summary>
    /// <param name="going">The clubs relegated, which this changes in place.</param>
    /// <returns>Each club sent down in another's place, against the club it replaced.</returns>
    Dictionary<long, long> KeepTheRegionsInShape(WorldLeague from, string to, List<long> table,
                                                 List<long> going, Dictionary<long, long?> now)
    {
        var swapped = new Dictionary<long, long>();
        var groups = GroupsOf(WorldLeagues(), from.CountryCode, to);
        var region = RegionsOf(groups);
        if (region.Count == 0) return swapped;
        var names = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM club").ToDictionary(x => x.Id, x => x.Name);
        long? Into(long club) => region.GetValueOrDefault(names.GetValueOrDefault(club, ""))?.CompetitionId;

        // the size each of them would come out at once the season's moves are all made: the
        // clubs it has, plus the ones on their way down into it, less the ones it will send up.
        // Counting the clubs it sends up is what makes the limit mean the size you actually see
        // at the end of the season rather than the one it passes through in the middle of it.
        var size = groups.ToDictionary(g => g.CompetitionId,
            g => now.Count(c => c.Value == g.CompetitionId)
                 - g.League.Promotion.Sum(up => up.Places.Count > 1 ? up.Places[^1] - up.Places[0] + 1 : 1));
        var want = groups.ToDictionary(g => g.CompetitionId, g => g.League.Clubs);
        foreach (var club in going) if (Into(club) is { } g) size[g]++;

        for (var guard = 0; guard < groups.Count * 4; guard++)
        {
            // one league past the limit is enough to act on, in either direction: the level holds
            // the same clubs however they are shared out, so a league three over its size has
            // another three under it, and the club is moved between those two
            var past = size.Any(x => Math.Abs(x.Value - want[x.Key]) > MostARegionMayDrift);
            if (!past) break;
            var full = size.OrderByDescending(x => x.Value - want[x.Key]).First();
            var empty = size.OrderBy(x => x.Value - want[x.Key]).First();
            if (full.Key == empty.Key) break;
            // the highest-placed club of the full league among those going down, and the lowest
            // of the league that needs one among those who were not: the club at the foot of the
            // table always goes down, so it is the place above it that is given away
            var leaving = going.FirstOrDefault(c => Into(c) == full.Key);
            var instead = table.LastOrDefault(c => !going.Contains(c) && Into(c) == empty.Key);
            if (leaving == 0 || instead == 0) break;
            going[going.IndexOf(leaving)] = instead;
            swapped[instead] = leaving;
            size[full.Key]--;
            size[empty.Key]++;
        }
        return swapped;
    }

    /// <summary>How far a league of a level split by region may stray from the size its file gives it.</summary>
    const int MostARegionMayDrift = 2;

    /// <summary>
    /// How many clubs each league of a level split by region sends up, where that is not simply
    /// what its own rule says. A league cannot keep its size by choosing who joins it — where a
    /// club is from settles that — so it keeps it by how many it sends up: a place is moved from
    /// a league that would be left short to one that would be left over its size, and that is
    /// repeated until no such pair is left.
    ///
    /// A league always sends its champion up, whatever that does to its size, so only a second or
    /// later place is ever given away. A level whose leagues promote one each therefore has no
    /// place it may move and is left exactly as its file writes it, its leagues drifting with the
    /// clubs that come down into them.
    ///
    /// The level sends up the same number of clubs either way, so the league above is untouched,
    /// and a level whose leagues are already their proper size is left exactly as its file writes
    /// it. Empty for every league of a level that is not split by region.
    /// </summary>
    static Dictionary<long, int> PromotionQuotas(IReadOnlyList<WorldLeague> leagues, Dictionary<long, long?> now,
                                                 Func<WorldLeague, int> coming)
    {
        var quotas = new Dictionary<long, int>();
        foreach (var level in leagues.Where(l => l.League.Region is { Length: > 0 })
                     .GroupBy(l => (l.CountryCode, l.League.Level)).Where(g => g.Count() > 1))
        {
            // one plain promotion row each, from the top of the table, all to the same league
            // above: anything subtler is the file's own business and is left as it is written
            var rows = level.Select(l => (League: l, Up: l.League.Promotion.Count == 1 ? l.League.Promotion[0] : null)).ToList();
            if (rows.Any(r => r.Up is not { Group: null, Places.Count: 2 } up || up.Places[0] != 1)) continue;
            if (rows.Select(r => r.Up!.To).Distinct().Count() != 1) continue;

            var take = rows.ToDictionary(r => r.League.CompetitionId, r => r.Up!.Places[1]);
            // how far off its proper size each of them would come out, were every one of them to
            // send up the places its own rule gives it: the clubs it has, plus the ones on their
            // way down into it, less the ones it would promote, against the size its file gives
            var left = rows.ToDictionary(r => r.League.CompetitionId,
                r => now.Count(c => c.Value == r.League.CompetitionId) + coming(r.League)
                     - r.Up!.Places[1] - r.League.League.Clubs);

            // hand a place from whoever would be shortest to whoever would be furthest over, and
            // keep doing it while that leaves both of them nearer the size their file gives them
            while (true)
            {
                // a league always sends its champion up, whatever that does to its size: only a
                // second or later place is ever given away
                var short_ = left.Where(x => x.Value < 0 && take[x.Key] > 1).OrderBy(x => x.Value).ToList();
                var over = left.Where(x => x.Value > 0).OrderByDescending(x => x.Value).ToList();
                if (short_.Count == 0 || over.Count == 0 || short_[0].Key == over[0].Key) break;
                take[short_[0].Key]--;
                take[over[0].Key]++;
                left[short_[0].Key]++;
                left[over[0].Key]--;
            }
            foreach (var (competition, many) in take) quotas[competition] = many;
        }
        return quotas;
    }

    /// <summary>
    /// Each club the country puts in a region, against the league of that region at this level.
    /// Empty where the level's leagues name no region, which leaves every club to the room rule.
    /// </summary>
    static Dictionary<string, WorldLeague> RegionsOf(List<WorldLeague> groups)
    {
        var byRegion = groups.Where(g => g.League.Region is { Length: > 0 })
            .GroupBy(g => g.League.Region!).ToDictionary(g => g.Key, g => g.First());
        var clubs = new Dictionary<string, WorldLeague>();
        if (byRegion.Count == 0) return clubs;
        foreach (var region in groups[0].Country.Regions)
            if (byRegion.TryGetValue(region.Id, out var league))
                foreach (var club in region.Clubs)
                    clubs[club] = league;
        return clubs;
    }

    /// <summary>
    /// The leagues a level is split into, when a rule names the level and not one of them: a
    /// group of parallel leagues the country's file declares ("eng-6" for North and South), or,
    /// where the file declares none, the leagues whose ids are the level's with a letter added
    /// ("ukr-3" for ukr-3a and ukr-3b). Empty when the id names nothing at all (the bottom of a
    /// pyramid the database doesn't go below).
    /// </summary>
    static List<WorldLeague> GroupsOf(IReadOnlyList<WorldLeague> all, int country, string level)
    {
        var inCountry = all.Where(l => l.CountryCode == country).ToList();
        if (inCountry.Count == 0) return [];
        if (inCountry[0].Country.Groups.FirstOrDefault(g => g.Id == level) is { } declared)
            return declared.Leagues.Select(id => inCountry.FirstOrDefault(l => l.League.Id == id)).OfType<WorldLeague>().ToList();
        return inCountry.Where(l => l.League.Id.Length > level.Length
                                    && l.League.Id.StartsWith(level, StringComparison.Ordinal)
                                    && char.IsLetter(l.League.Id[level.Length]))
            .OrderBy(l => l.League.Id, StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// The clubs of a run of places. With <paramref name="into"/> it is the league those places
    /// lead to: a club that may not join it is passed over and the run reaches further down the
    /// table, so the places on offer are all taken.
    /// </summary>
    /// <summary>The level of a league of this country; the bottom of the pyramid when there is none.</summary>
    int LevelOf(WorldLeague of, string leagueId) =>
        WorldLeagues().FirstOrDefault(l => l.CountryCode == of.CountryCode && l.League.Id == leagueId)?.League.Level ?? int.MaxValue;

    /// <param name="skip">Clubs the place cannot go to either, because they already have one.</param>
    IEnumerable<long> Places(List<long> table, List<int> places, long? into = null, IReadOnlySet<long>? skip = null)
    {
        if (places.Count == 0) yield break;
        var from = places[0];
        var to = places.Count > 1 ? places[^1] : from;
        var want = to - from + 1;
        // a place that cannot go to the club holding it passes down the table until it finds one
        var reads = into == null && skip == null ? to : table.Count;
        for (var p = from; p <= reads && want > 0; p++)
        {
            if (p < 1 || p > table.Count) continue;
            if (skip != null && skip.Contains(table[p - 1])) continue;
            if (into is { } competition && !MayJoin(table[p - 1], competition)) continue;
            want--;
            yield return table[p - 1];
        }
    }

    /// <summary>Moves the clubs to their new leagues, and tells you about your own.</summary>
    /// <param name="country">One country's moves alone; null for every country that is left.</param>
    internal void ApplyMoves(int season, int? country = null)
    {
        var moves = ComputeMoves(season, country);
        if (country == null && SettledCountries(season) is { Count: > 0 } already)
        {
            // the countries that settled on their own dates have moved their clubs already
            var byCompetition = WorldLeagues().ToDictionary(l => l.CompetitionId, l => l.CountryCode);
            moves = moves.Where(m => !already.Contains(byCompetition.GetValueOrDefault(m.FromId, -1))).ToList();
        }
        if (country == null && Current is { } now && CountriesStillPlaying(season, now.Date) is { Count: > 0 } playing)
        {
            // and the ones still in the middle of their season move when it ends, not on the
            // career's date: their tables are half-played
            var byCompetition = WorldLeagues().ToDictionary(l => l.CompetitionId, l => l.CountryCode);
            moves = moves.Where(m => !playing.Contains(byCompetition.GetValueOrDefault(m.FromId, -1))).ToList();
        }
        if (moves.Count == 0) return;
        var c = Require();
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("UPDATE club SET competition_id = @ToId WHERE id = @ClubId", moves, tx);
            _conn.Execute("""
                INSERT OR REPLACE INTO career_division_move (season, club_id, from_id, to_id, up, why, applied_on)
                VALUES (@season, @ClubId, @FromId, @ToId, @up, @Why, @day)
                """, moves.Select(m => new { season, m.ClubId, m.FromId, m.ToId, up = m.Up ? 1 : 0, m.Why, day = Iso(c.Date) }), tx);
            tx.Commit();
        }
        var yours = moves.FirstOrDefault(m => m.ClubId == MyClub(c));
        if (yours != null)
        {
            // the club changes division now; the CAREER does not follow it until you start the
            // next season. Until then this is still the league you played, with its own table —
            // your new division is next season's business (NextSeason moves the career over).
            Send(c.Date, "board", yours.Up ? $"{yours.Club} are promoted" : $"{yours.Club} are relegated",
                yours.Up
                    ? $"{yours.Club} go up to the {yours.To} for next season — {yours.Why}."
                    : $"{yours.Club} drop to the {yours.To} for next season — {yours.Why}.", importance: Importance.Stop,
                data: new { card = "movement", yours = new { club = CardClubOf(yours.ClubId), up = yours.Up, from = yours.From, to = yours.To, why = yours.Why },
                            countries = Array.Empty<object>() });
        }
        TellAboutMoves(c.Date, moves);
    }

    /// <summary>
    /// What went up and what came down, league by league and club by club. ApplyMoves is almost
    /// always one country's business — a country settles on its own date, not the world's — so a
    /// line of counts "across the world" said nothing about the only moves it had just made.
    /// </summary>
    void TellAboutMoves(DateOnly day, IReadOnlyList<DivisionMove> moves)
    {
        if (moves.Count == 0) return;
        var countries = _conn.Rows<(long Competition, string Nation)>("""
            SELECT c.id, n.name FROM competition c JOIN nation n ON n.id = c.nation_id
            """).ToDictionary(x => x.Competition, x => x.Nation);
        var byCountry = moves.GroupBy(m => countries.GetValueOrDefault(m.FromId, ""))
            .Select(g => (Country: g.Key, Text: LeagueLines(g.ToList()), Moves: g.ToList()))
            .Where(x => x.Text.Length > 0)
            .OrderBy(x => x.Country, StringComparer.OrdinalIgnoreCase).ToList();
        if (byCountry.Count == 0) return;
        // your own country's moves are news; the rest of the world's are kept for reference and
        // filed as read, or a summer of countries settling one by one buries the inbox
        var home = Current is { } c && MyClub(c) is { } mine
            ? _conn.ExecuteScalar<string?>("""
                SELECT n.name FROM club cl JOIN competition co ON co.id = cl.competition_id
                JOIN nation n ON n.id = co.nation_id WHERE cl.id = @mine
                """, new { mine })
            : null;
        var yours = byCountry.Any(x => x.Country == home);
        if (byCountry.Count == 1)
        {
            var one = byCountry[0];
            Send(day, "news", one.Country.Length > 0 ? $"Promotion and relegation in {one.Country}" : "Promotion and relegation", one.Text,
                read: !yours, data: MovesCard([one]));
            return;
        }
        // the countries whose season ran past the career's year all settle together; each gets its
        // own sentence, and a long tail is counted rather than listed
        const int most = 8;
        var listed = byCountry.Take(most).Select(x => $"{x.Country}: {x.Text}");
        var rest = byCountry.Count - most;
        Send(day, "news", "Promotion and relegation",
            string.Join(" ", listed) + (rest > 0 ? $" And {rest} other countries settled their divisions." : ""), read: !yours,
            data: MovesCard(byCountry.Take(most)));
    }

    /// <summary>Each country's moves as a card draws them: the club, from where, to where.</summary>
    static object MovesCard(IEnumerable<(string Country, string Text, List<DivisionMove> Moves)> countries) => new
    {
        card = "movement", yours = (object?)null,
        countries = countries.Select(x => new
        {
            country = x.Country,
            moves = x.Moves.OrderByDescending(m => m.Up).Select(m => new { club = new CardClub(m.ClubId, m.Club, null, null), from = m.From, to = m.To, up = m.Up }).ToList(),
        }).ToList(),
    };

    /// <summary>One country's moves as sentences: the clubs that left each league, and where for.</summary>
    string LeagueLines(IReadOnlyList<DivisionMove> moves)
    {
        var levels = WorldLeagues().ToDictionary(l => l.CompetitionId, l => l.League.Level);
        var lines = moves
            .GroupBy(m => (m.FromId, m.From, m.ToId, m.To, m.Up))
            .OrderBy(g => levels.GetValueOrDefault(g.Key.FromId, int.MaxValue))
            .ThenBy(g => g.Key.From, StringComparer.OrdinalIgnoreCase)
            .ThenByDescending(g => g.Key.Up)
            .Select(g => $"{g.Key.From}: {Names(g.Select(m => m.Club).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList())} " +
                         $"{(g.Key.Up ? "up to" : "down to")} {g.Key.To}.")
            .ToList();
        return string.Join(" ", lines);
    }

    /// <summary>"A", "A and B", "A, B and C", and a long list counted at the end.</summary>
    static string Names(IReadOnlyList<string> names)
    {
        const int most = 10;
        if (names.Count == 0) return "nobody";
        var shown = names.Take(most).ToList();
        var tail = names.Count - shown.Count;
        var text = shown.Count == 1 ? shown[0] : string.Join(", ", shown.Take(shown.Count - 1)) + " and " + shown[^1];
        return tail > 0 ? $"{text} and {tail} more" : text;
    }
}
