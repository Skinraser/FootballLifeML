using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// Which club takes each continental place a country has (docs/continental-places.md).
//
// A body's access list says how many places a country gets and what each is called; the
// country's file says which club each name means, and where it says nothing the body's own
// default for the name stands. A country is settled once per body and edition, all of the body's
// club competitions together, senior first: a club takes the first place that selects it, and a
// place whose club is in already passes down by the country's rule. What it settles to is kept in
// career_cont_place, which the draw reads (CareerGame.Continental, BeginEdition).

public sealed partial class CareerGame
{
    /// <summary>One place a country holds in an edition: the competition, the name, which of a repeated name, the stage.</summary>
    internal sealed record Seat(CompetitionDef Competition, string Slot, int N, string Stage);

    /// <summary>A place and the club that took it, or none, with why in words.</summary>
    public sealed record SettledPlace(string Competition, string Slot, int N, string Stage, long? ClubId, string How);

    enum Miss { None, Taken, Ineligible, Unknown }

    /// <summary>What a settling knows while it fills one country's places.</summary>
    sealed class Settling
    {
        public required BodyStructure Body { get; init; }
        public required string Code { get; init; }
        /// <summary>The country's top league; none for a country whose clubs play in another's (Liechtenstein).</summary>
        public required WorldLeague? Top { get; init; }
        public required CountryStructure Country { get; init; }
        public CountryContinental? Own { get; init; }
        public required int Edition { get; init; }
        /// <summary>The country's season that feeds the edition, by the year it starts in.</summary>
        public required int Season { get; init; }
        public required HashSet<long> Taken { get; init; }
        public required HashSet<long> Relegated { get; init; }
        /// <summary>Places already settled that stand as they are: those of a competition already drawn.</summary>
        public IReadOnlyDictionary<(string Competition, string Slot, int N), SettledPlace>? Keep { get; init; }
        /// <summary>Set when a source read something not decided yet (a cup final still to come).</summary>
        public bool Pending { get; set; }
    }

    /// <summary>The country's season that feeds an edition: the one before, unless its file says otherwise.</summary>
    static int FeedingSeason(CountryContinental? own, int edition) =>
        own?.Feeds.FirstOrDefault(f => f.Edition == edition)?.Season ?? edition - Math.Max(1, own?.SeasonsBefore ?? 1);

    /// <summary>
    /// A country's own rules for a body's places, if its file has any. Every place is named in the
    /// country's own file, for every body: how many places a country gets and what each is called
    /// stays the body's (UEFA's ranking decides that), but which club each name means is the
    /// country's to say, the same for a ranked body as for one that names its members.
    /// </summary>
    CountryContinental? OwnRules(CountryStructure country, string bodyId) =>
        country.Continental.GetValueOrDefault(bodyId);

    /// <summary>
    /// The places an association holds in a body's club competitions, in the order they are filled:
    /// the senior competition first, each in the order its access row lists them. A country that
    /// gives itself places (<see cref="CountryContinental.Override"/>) has those instead.
    /// </summary>
    internal List<Seat> SeatsOf(BodyStructure body, string code, CountryContinental? own)
    {
        var seats = new List<Seat>();
        var clubCups = body.Competitions.Where(c => c.Kind == "club").ToList();
        if (own is { Override.Count: > 0 })
        {
            foreach (var competition in clubCups)
            foreach (var o in own.Override.Where(o => o.Competition == competition.Id))
                for (var n = 0; n < Math.Max(1, o.Count); n++)
                    seats.Add(new Seat(competition, o.Slot, n, o.Stage));
            return seats;
        }
        foreach (var competition in clubCups)
        {
            var only = competition.Entry.Members.FirstOrDefault(m => string.Equals(m.Code, code, StringComparison.OrdinalIgnoreCase))?.Only;
            foreach (var row in competition.Entry.Rows.Where(r => r.Edition == null))
            {
                if (!Covers(body, competition, row, code)) continue;
                foreach (var place in row.Places)
                {
                    if (only != null && !only.Contains(place.Slot)) continue;
                    // "all" is a national-team entry, and a rule-made place of no association is
                    // not one a country fills
                    if (place.Slot is "all") continue;
                    for (var n = 0; n < Math.Max(1, place.Count); n++)
                        seats.Add(new Seat(competition, place.Slot, n, place.Stage));
                }
            }
        }
        return seats;
    }

    /// <summary>What a name means for a country: its own rule, else the body's default, else the old reading of the name.</summary>
    static (PlaceSource Source, PlaceSource? IfTaken, PlaceSource? IfIneligible, string? Note) SourceOf(
        BodyStructure body, CountryContinental? own, string slot)
    {
        if (own?.Places.FirstOrDefault(r => r.Slots.Contains(slot)) is { } rule)
        {
            var def = body.Slots.FirstOrDefault(s => s.Id == slot);
            return (rule.Source, rule.IfTaken ?? def?.IfTaken, rule.IfIneligible ?? def?.IfIneligible,
                    rule.Note.Length > 0 ? rule.Note : null);
        }
        if (body.Slots.FirstOrDefault(s => s.Id == slot) is { } named)
            return (named.Source ?? new PlaceSource { Kind = SourceKinds.Best }, named.IfTaken, named.IfIneligible, null);
        return (LegacySource(slot), null, null, null);
    }

    /// <summary>
    /// The meaning a name had before bodies wrote their names down, for one a body does not list:
    /// CH the champions, Nk and a bare number that place, CW the first knockout cup's winner, LC
    /// the second's, and anything else the best club not yet in.
    /// </summary>
    static PlaceSource LegacySource(string slot) => slot switch
    {
        "CH" => new PlaceSource { Kind = SourceKinds.Table, Place = 1 },
        "CW" => new PlaceSource { Kind = SourceKinds.Cup },
        "LC" => new PlaceSource { Kind = SourceKinds.Cup, Cup = "#2" },
        _ when slot.StartsWith('N') && int.TryParse(slot[1..], out var n) => new PlaceSource { Kind = SourceKinds.Table, Place = n },
        _ when int.TryParse(slot, out var n) => new PlaceSource { Kind = SourceKinds.Table, Place = n },
        _ => new PlaceSource { Kind = SourceKinds.Best },
    };

    /// <summary>
    /// Fills a country's places in a body's edition, in order. <paramref name="stopAt"/> stops at the
    /// first place a continental play-off of that id fills, which is how the play-off finds out
    /// which clubs are still free to play it.
    /// </summary>
    List<SettledPlace> SettleCountry(Settling x, string? stopAt = null)
    {
        var list = new List<SettledPlace>();
        var seats = SeatsOf(x.Body, x.Code, x.Own).Select(s => (Seat: s, Rule: SourceOf(x.Body, x.Own, s.Slot))).ToList();
        // A continental play-off no rule of the country names, played for the last place the
        // ranking gives off the table (PlayoffTakes.Last): the Eredivisie's European play-offs
        // are for its 4th at 7th in the ranking, Austria's for its 3rd at 17th. Its winner takes
        // that place, whatever the rank makes it.
        var named = x.Own?.Places.Where(r => r.Source.Kind == SourceKinds.Playoff).Select(r => r.Source.Playoff).ToHashSet() ?? [];
        foreach (var po in x.Country.Leagues.SelectMany(l => l.Playoffs)
                     .Where(p => p.For == PlayoffPurposes.Continental && p.Takes == PlayoffTakes.Last && p.Id != null && !named.Contains(p.Id))
                     .Reverse())
        {
            // a second such play-off takes the place before it, as the first is no longer a table's
            var at = seats.FindLastIndex(s => s.Rule.Source is { League: null, Kind: SourceKinds.Table or SourceKinds.Best } src
                                              && src.Table is null or "final" or "aggregate");
            if (at < 0) break;
            seats[at] = (seats[at].Seat, (new PlaceSource { Kind = SourceKinds.Playoff, Playoff = po.Id }, null, null,
                         $"the {po.Id} play-off, for the last place off the table"));
        }
        // A club holds one place among the competitions played at the same time, but one of
        // another part of the year is open to it: Liga MX's six in the spring's Champions Cup play
        // the summer's Leagues Cup as well, which takes all eighteen. So what a seat counts as
        // taken is what came in from outside, and the clubs placed so far in its own competition
        // and the ones it overlaps; afterwards every club placed counts, for those who read it.
        var outside = x.Taken.ToHashSet();
        var placed = new Dictionary<string, HashSet<long>>();
        var spans = new Dictionary<string, (DateOnly First, DateOnly Last)?>();
        (DateOnly First, DateOnly Last)? SpanOf(CompetitionDef c) =>
            spans.TryGetValue(c.Id, out var s) ? s : spans[c.Id] = EditionSpan(c, x.Edition);
        var defs = seats.Select(s => s.Seat.Competition).DistinctBy(c => c.Id).ToDictionary(c => c.Id);
        void TakenFor(CompetitionDef c)
        {
            x.Taken.Clear();
            x.Taken.UnionWith(outside);
            foreach (var (id, clubs) in placed)
                if (id == c.Id || Overlap(SpanOf(defs[id]), SpanOf(c))) x.Taken.UnionWith(clubs);
        }
        void Placed(CompetitionDef c, long club) =>
            (placed.TryGetValue(c.Id, out var set) ? set : placed[c.Id] = []).Add(club);
        try
        {
            SettleSeats();
        }
        finally
        {
            x.Taken.Clear();
            x.Taken.UnionWith(outside);
            foreach (var clubs in placed.Values) x.Taken.UnionWith(clubs);
        }
        return list;

        void SettleSeats()
        {
        foreach (var (seat, rule) in seats)
        {
            TakenFor(seat.Competition);
            if (x.Keep?.GetValueOrDefault((seat.Competition.Id, seat.Slot, seat.N)) is { } kept)
            {
                if (kept.ClubId is { } k) Placed(seat.Competition, k);
                list.Add(kept);
                continue;
            }
            var (source, ifTaken, ifIneligible, note) = rule;
            if (stopAt != null && source.Kind == SourceKinds.Playoff && source.Playoff == stopAt) break;
            var (club, miss, how) = Pick(x, source, seat.N);
            if (club == null)
            {
                var alt = miss == Miss.Taken ? ifTaken : miss == Miss.Ineligible ? ifIneligible : null;
                var why = miss switch
                {
                    Miss.Taken => "already in",
                    Miss.Ineligible => "may not enter",
                    _ => "not decided",
                };
                if (alt != null && Pick(x, alt, 0) is { Club: { } c2 } got)
                    (club, how) = (c2, $"{got.How}, as the {how} is {why}");
                else if (PassDown(x, source, seat.N) is { Club: { } c3 } down)
                    (club, how) = (c3, $"{down.How}, as the {how} is {why}");
            }
            if (club is { } taken) Placed(seat.Competition, taken);
            list.Add(new SettledPlace(seat.Competition.Id, seat.Slot, seat.N, seat.Stage, club,
                note != null ? $"{Capital(how)} ({note})" : Capital(how)));
        }
        }
    }

    /// <summary>
    /// Where a place goes whose own club is in already or cannot enter: the country's rule, the
    /// body's, or — where neither says — the next club down the same table for a place that is a
    /// position on one, and the best club of the top league not in yet for any other.
    /// </summary>
    (long? Club, Miss Miss, string How) PassDown(Settling x, PlaceSource source, int n)
    {
        if ((x.Own?.PassDown ?? x.Body.PassDown) is { } rule) return Pick(x, rule, 0);
        if (source.Kind == SourceKinds.Table && x.Top != null)
        {
            var league = LeagueOfSource(x, source.League);
            var (order, _) = TableOrder(league, source.Table, x.Season, x);
            for (var i = (source.Place ?? 1) - 1 + n; i < order.Count; i++)
                if (Free(x, order[i])) return (order[i], Miss.None, $"{Ordinal(i + 1)}{TableWords(league, x, source.Table)}");
            return (null, Miss.Unknown, "");
        }
        return Pick(x, new PlaceSource { Kind = SourceKinds.Best }, 0);
    }

    bool Free(Settling x, long club) => !x.Taken.Contains(club) && !Excluded(x, club);

    bool Excluded(Settling x, long club) =>
        x.Body.Exclude.Contains(PlaceExclusions.Relegated) && x.Relegated.Contains(club)
        // a club of another association that plays in this country's leagues takes none of its places
        || GuestOfAnother(club, x.Country.Country);

    (long? Club, Miss Miss, string How) Check(Settling x, long club, string how) =>
        x.Taken.Contains(club) ? (null, Miss.Taken, how)
        : Excluded(x, club) ? (null, Miss.Ineligible, how)
        : (club, Miss.None, how);

    /// <summary>The club a source names, or why there is none.</summary>
    (long? Club, Miss Miss, string How) Pick(Settling x, PlaceSource s, int n)
    {
        // a country with no league has no table: its named clubs, strongest first, stand for one
        if (x.Top == null && s.Kind != SourceKinds.Cup && s.Kind != SourceKinds.Competition)
        {
            if (s.Kind == SourceKinds.Best)
                foreach (var club in NamedClubs(x.Country))
                    if (Free(x, club)) return (club, Miss.None, "best club not yet in");
            return (null, Miss.Unknown, s.Kind);
        }
        switch (s.Kind)
        {
            case SourceKinds.Table:
            {
                var league = LeagueOfSource(x, s.League);
                var (order, _) = TableOrder(league, s.Table, x.Season, x);
                var at = (s.Place ?? 1) + n;
                var how = $"{Ordinal(at)}{TableWords(league, x, s.Table)}";
                return at >= 1 && at <= order.Count ? Check(x, order[at - 1], how) : (null, Miss.Unknown, how);
            }
            case SourceKinds.Best:
            {
                var league = LeagueOfSource(x, s.League);
                var (order, _) = TableOrder(league, s.Table, x.Season, x);
                for (var i = 0; i < order.Count; i++)
                    if (Free(x, order[i])) return (order[i], Miss.None, $"{Ordinal(i + 1)}{TableWords(league, x, s.Table)}");
                return (null, Miss.Unknown, "best club not yet in");
            }
            case SourceKinds.Champion when n == 0:
            {
                var league = LeagueOfSource(x, s.League);
                var how = league == x.Top ? "champions" : $"{league.Name} champions";
                if (TitlePlayoffs().FirstOrDefault(t => t.League.CompetitionId == league.CompetitionId && t.Tournament == null) is { } title)
                {
                    if (TitleWinner(title, x.Season) is { } won) return Check(x, won, how);
                    if (Playing(league.CompetitionId, x.Season)) x.Pending = true;
                    return (null, Miss.Unknown, how);
                }
                var (order, _) = TableOrder(league, null, x.Season, x);
                return order.Count > 0 ? Check(x, order[0], how) : (null, Miss.Unknown, how);
            }
            case SourceKinds.Tournament when n == 0:
            {
                var league = LeagueOfSource(x, s.League);
                var name = s.Tournament ?? s.Table ?? "";
                var runnerUp = s.Result == PlaceResults.RunnerUp;
                var how = $"{name} {(runnerUp ? "runners-up" : "champions")}";
                var t = league.League.Phases?.Tournaments.FirstOrDefault(t => string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase));
                if (t == null || !Playing(league.CompetitionId, x.Season)) return (null, Miss.Unknown, how);
                if (!Settled(league.CompetitionId, x.Season, t.Name)) { x.Pending = true; return (null, Miss.Unknown, how); }
                long? club = runnerUp
                    ? Table(league.CompetitionId, phase: t.Name, season: x.Season).Select(r => (long?)r.ClubId).Skip(1).FirstOrDefault()
                    : TournamentChampion(league, t, x.Season);
                if (club == null && t.Playoff != null) x.Pending = true;
                return club is { } c ? Check(x, c, how) : (null, Miss.Unknown, how);
            }
            case SourceKinds.Cup when n == 0:
            {
                var cup = CupOfSource(x, s.Cup);
                var runnerUp = s.Result is PlaceResults.RunnerUp or PlaceResults.Loser;
                var how = cup == null ? "cup winners" : $"{cup.Name} {(runnerUp ? "runners-up" : "winners")}";
                if (cup == null) return (null, Miss.Unknown, how);
                long? club = runnerUp ? CupRunnerUp(cup.Id, x.Season) : CupWinner(cup.Id, x.Season + 1);
                if (club == null && CupPlayed(cup.Id, x.Season)) x.Pending = true;
                return club is { } c ? Check(x, c, how) : (null, Miss.Unknown, how);
            }
            case SourceKinds.Playoff when n == 0:
            {
                var po = Playoffs().FirstOrDefault(p => p.League.CountryCode == x.Country.Country && p.Rules.Id == s.Playoff);
                var loser = s.Result is PlaceResults.Loser or PlaceResults.RunnerUp || s.Place == 2;
                var how = $"{po?.Cup.Name ?? s.Playoff} {(loser ? "losers" : "winners")}";
                if (po == null) return (null, Miss.Unknown, how);
                var club = loser ? PlayoffLoser(po, x.Season) : PlayoffWinner(po, x.Season);
                if (club == null && Current is { } c0 && !PlayoffOver(po, x.Season, c0.Date)) x.Pending = true;
                return club is { } c ? Check(x, c, how) : (null, Miss.Unknown, how);
            }
            case SourceKinds.Competition when n == 0:
            {
                var how = $"{s.Competition} winners";
                return s.Competition != null && HolderOf(s.Competition, x.Edition) is { } won ? Check(x, won, how) : (null, Miss.Unknown, how);
            }
            default:
                return (null, Miss.Unknown, s.Kind);
        }
    }

    /// <summary>The league a source names, in the country; its top league when it names none.</summary>
    WorldLeague LeagueOfSource(Settling x, string? id) => LeagueIn(x.Top!, id) ?? x.Top!;

    /// <summary>" in Liga MX", " in the Apertura": what the table is, where it is not the top league's final one.</summary>
    static string TableWords(WorldLeague league, Settling x, string? table)
    {
        var of = league == x.Top ? "" : $" in {league.Name}";
        return table is null or "final" or "aggregate" ? of : $"{of} in the {table}";
    }

    /// <summary>A cup of the country by id, or its first knockout cup ("#2" its second).</summary>
    CupStructure? CupOfSource(Settling x, string? id)
    {
        var cups = x.Country.Cups.Where(c => c.Kind == CupKinds.Knockout).ToList();
        if (id == null) return cups.FirstOrDefault();
        if (id.StartsWith('#') && int.TryParse(id[1..], out var k)) return cups.Skip(k - 1).FirstOrDefault();
        return x.Country.Cups.FirstOrDefault(c => c.Id == id);
    }

    /// <summary>Whether a league has fixtures in a season: it is being, or has been, played.</summary>
    bool Playing(long competitionId, int season) =>
        _conn.ExecuteScalar<long>("SELECT count(*) FROM fixture WHERE season = @season AND competition_id = @competitionId LIMIT 1",
            new { season, competitionId }) > 0;

    /// <summary>Whether a cup has clubs in it this season: one with none has not been played and will not be.</summary>
    bool CupPlayed(string cup, int season) =>
        _conn.ExecuteScalar<long>("SELECT count(*) FROM career_cup_entry WHERE season = @season AND cup = @cup LIMIT 1",
            new { season, cup }) > 0;

    /// <summary>The club beaten in a cup's final, once it is played.</summary>
    long? CupRunnerUp(string cup, int season) => _conn.ExecuteScalar<long?>("""
        SELECT CASE WHEN winner_club_id = home_club_id THEN away_club_id ELSE home_club_id END
        FROM career_cup_tie t
        WHERE season = @season AND cup = @cup AND winner_club_id IS NOT NULL AND away_club_id IS NOT NULL
          AND round_no = (SELECT max(round_no) FROM career_cup_tie o WHERE o.season = t.season AND o.cup = t.cup)
        LIMIT 1
        """, new { season, cup });

    /// <summary>
    /// A table's order in a season: the final table (which for a season of tournaments is the
    /// aggregate), or one tournament's or group's own. A season the career never played reads the
    /// clubs by strength, as a new career has to start somewhere (<see cref="FinalOrder"/>).
    /// </summary>
    (List<long> Order, bool Pending) TableOrder(WorldLeague league, string? table, int season, Settling? x = null)
    {
        if (table is null or "final" or "aggregate")
        {
            var final = _conn.Rows<long>("""
                SELECT club_id FROM career_league_final WHERE season = @season AND competition_id = @id ORDER BY position
                """, new { season, id = league.CompetitionId });
            if (final.Count > 0) return (final, false);
            var playing = Playing(league.CompetitionId, season);
            if (playing && x != null) x.Pending = true;
            // a season under way is read as it stands; one never played, by strength
            if (playing && Current != null)
                return (Table(league.CompetitionId, season: season).Select(r => r.ClubId).ToList(), true);
            return (FinalOrder(league.CompetitionId, season + 1), playing);
        }
        if (Current != null && Playing(league.CompetitionId, season))
        {
            var rows = Table(league.CompetitionId, phase: table, season: season).Select(r => r.ClubId).ToList();
            if (rows.Count > 0)
            {
                var open = !Settled(league.CompetitionId, season, table);
                if (open && x != null) x.Pending = true;
                return (rows, open);
            }
        }
        return (FinalOrder(league.CompetitionId, season + 1), false);
    }

    /// <summary>The clubs relegated out of a season: they may not take a place where the body says so.</summary>
    HashSet<long> RelegatedIn(int season) => _conn.Rows<long>(
        "SELECT club_id FROM career_division_move WHERE season = @season AND up = 0", new { season }).ToHashSet();

    /// <summary>
    /// The associations that have places in a body's club competitions this edition: the ones its
    /// rows name or rank, and any country giving itself places.
    /// </summary>
    List<string> AssociationsWithPlaces(BodyStructure body)
    {
        var codes = new List<string>();
        foreach (var competition in body.Competitions.Where(c => c.Kind == "club"))
        foreach (var row in competition.Entry.Rows.Where(r => r.Edition == null))
        foreach (var code in AssociationsOf(body, competition, row))
            if (!codes.Contains(code, StringComparer.OrdinalIgnoreCase)) codes.Add(code);
        foreach (var league in WorldLeagues().Where(l => l.League.Level == 1))
            if (OwnRules(league.Country, body.Id) is { Override.Count: > 0 } && NationCodeOf(league.NationId) is { } code
                && !codes.Contains(code, StringComparer.OrdinalIgnoreCase))
                codes.Add(code);
        return codes;
    }

    /// <summary>
    /// Settles every country's places in a body's edition, once: the holders that keep their own
    /// place and pass their league one down are taken first, then each country in turn, then the
    /// body's caps. Kept in career_cont_place.
    /// </summary>
    internal void SettleEdition(BodyStructure body, int edition)
    {
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_cont_place WHERE edition = @edition AND body = @body",
                new { edition, body = body.Id }) > 0) return;
        // the clubs already in a competition played while the ones still to begin are: one of
        // another part of the year (the spring's Champions Cup, for the autumn's Caribbean Cup) is
        // another season's, and its clubs are free to take places in these
        var cups = body.Competitions.Where(c => c.Kind == "club").ToList();
        var open = cups.Where(c => !EditionStarted(edition, c.Id)).Select(c => EditionSpan(c, edition)).ToList();
        var clubCups = cups.Where(c => open.Any(s => Overlap(EditionSpan(c, edition), s))).Select(c => c.Id).ToList();
        var already = _conn.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @edition AND competition IN @clubCups",
            new { edition, clubCups }).ToHashSet();
        // a holder whose league place passes down holds its place as holder, so its league does
        // not count it among the clubs it sends (CONMEBOL)
        foreach (var competition in body.Competitions.Where(c => c.Kind == "club"))
        foreach (var holder in competition.Entry.Holders.Where(h => h.PassesDown))
            if (HolderOf(holder.Of, edition) is { } won) already.Add(won);

        var rows = new List<object>();
        foreach (var code in AssociationsWithPlaces(body))
        {
            var settled = SettledFor(body, code, edition, already, out _);
            if (settled == null) continue;
            var ord = 0;
            foreach (var p in ApplyCaps(body, code, edition, settled))
                rows.Add(new { edition, body = body.Id, country = code, competition = p.Competition, slot = p.Slot, n = p.N,
                               stage = p.Stage, club = p.ClubId, how = p.How, ord = ord++ });
        }
        _conn.Execute("""
            INSERT OR REPLACE INTO career_cont_place (edition, body, country, competition, slot, n, stage, club_id, how, ord)
            VALUES (@edition, @body, @country, @competition, @slot, @n, @stage, @club, @how, @ord)
            """, rows);
    }

    /// <summary>
    /// A competition just drawn may have taken clubs on top of the places — a holder, a holder's
    /// place played for by somebody else, UEFA's European Performance Spots — that hold a place in
    /// a competition of the same months still to be drawn: Arsenal, in the Europa League by the FA
    /// Cup, taken into the Champions League. A club plays one of them, so that place passes down by
    /// the country's rule as though the club had been in already when the places were settled.
    /// The places of competitions already drawn stand.
    /// </summary>
    internal void PassDownDisplaced(BodyStructure body, CompetitionDef competition, int edition)
    {
        var alsoIn = AtTheSameTime(body, competition, edition);
        var started = alsoIn.Where(id => EditionStarted(edition, id)).ToList();
        var waiting = alsoIn.Except(started).ToList();
        if (waiting.Count == 0) return;
        var entered = _conn.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @edition AND competition IN @started",
            new { edition, started }).ToHashSet();
        var countries = _conn.Rows<string>("""
            SELECT DISTINCT country FROM career_cont_place
            WHERE edition = @edition AND body = @body AND competition IN @waiting AND club_id IN @entered
            """, new { edition, body = body.Id, waiting, entered = entered.ToList() }).ToList();
        foreach (var code in countries)
        {
            var keep = _conn.Rows<(string Competition, string Slot, long N, string Stage, long? ClubId, string How)>("""
                    SELECT competition, slot, n, stage, club_id, how FROM career_cont_place
                    WHERE edition = @edition AND body = @body AND country = @code
                    """, new { edition, body = body.Id, code })
                .Where(r => !waiting.Contains(r.Competition))
                .ToDictionary(r => (r.Competition, r.Slot, (int)r.N), r => new SettledPlace(r.Competition, r.Slot, (int)r.N, r.Stage, r.ClubId, r.How));
            var taken = new HashSet<long>(entered);
            foreach (var other in body.Competitions.Where(c => c.Kind == "club"))
            foreach (var holder in other.Entry.Holders.Where(h => h.PassesDown))
                if (HolderOf(holder.Of, edition) is { } won) taken.Add(won);
            if (SettledFor(body, code, edition, taken, out _, keep: keep) is not { } settled) continue;
            var placed = ApplyCaps(body, code, edition, settled);
            using var tx = _conn.BeginTransaction();
            _conn.Execute("DELETE FROM career_cont_place WHERE edition = @edition AND body = @body AND country = @code AND competition IN @waiting",
                new { edition, body = body.Id, code, waiting }, tx);
            _conn.Execute("""
                INSERT OR REPLACE INTO career_cont_place (edition, body, country, competition, slot, n, stage, club_id, how, ord)
                VALUES (@edition, @body, @country, @competition, @slot, @n, @stage, @club, @how, @ord)
                """, placed.Select((p, ord) => (p, ord)).Where(t => waiting.Contains(t.p.Competition))
                    .Select(t => new { edition, body = body.Id, country = code, competition = t.p.Competition, slot = t.p.Slot, n = t.p.N,
                                       stage = t.p.Stage, club = t.p.ClubId, how = t.p.How, ord = t.ord }), tx);
            tx.Commit();
        }
    }

    /// <summary>
    /// One country's places in an edition, with the clubs <paramref name="taken"/> counted as in
    /// already. Null when it has neither a league nor a cup of its own clubs.
    /// </summary>
    List<SettledPlace>? SettledFor(BodyStructure body, string code, int edition, HashSet<long> taken, out bool pending,
                                   string? stopAt = null,
                                   IReadOnlyDictionary<(string Competition, string Slot, int N), SettledPlace>? keep = null)
    {
        pending = false;
        var top = TopLeagueOf(code);
        if ((top?.Country ?? LeaguelessCountryOf(code)) is not { } country) return null;
        var own = OwnRules(country, body.Id);
        var season = FeedingSeason(own, edition);
        var x = new Settling
        {
            Body = body, Code = code, Top = top, Country = country, Own = own, Edition = edition, Season = season,
            Taken = taken, Relegated = body.Exclude.Contains(PlaceExclusions.Relegated) ? RelegatedIn(season) : [],
            Keep = keep,
        };
        var list = SettleCountry(x, stopAt);
        pending = x.Pending;
        return list;
    }

    /// <summary>
    /// The body's caps on one association: past one, its last places are given up, the holders it
    /// has in those competitions counted where the cap says so.
    /// </summary>
    List<SettledPlace> ApplyCaps(BodyStructure body, string code, int edition, List<SettledPlace> places)
    {
        if (body.Caps.Count == 0) return places;
        var nations = ClubNations();
        var result = places.ToList();
        foreach (var cap in body.Caps.Where(c => c.Max > 0))
        {
            bool Counts(string competition) => cap.Competitions.Count == 0 || cap.Competitions.Contains(competition);
            var holders = !cap.Holders ? 0 : body.Competitions.Where(c => c.Kind == "club" && Counts(c.Id))
                .SelectMany(c => c.Entry.Holders.Select(h => HolderOf(h.Of, edition)))
                .OfType<long>().Distinct()
                .Count(h => string.Equals(nations.GetValueOrDefault(h), code, StringComparison.OrdinalIgnoreCase)
                            && !result.Any(p => p.ClubId == h));
            var mine = result.Select((p, i) => (p, i)).Where(t => t.p.ClubId != null && Counts(t.p.Competition)).ToList();
            var over = mine.Count + holders - cap.Max;
            foreach (var (p, i) in mine.AsEnumerable().Reverse().Take(Math.Max(0, over)))
                result[i] = p with { ClubId = null, How = $"Given up: at most {cap.Max} clubs of one association" };
        }
        return result;
    }

    /// <summary>
    /// The clubs free to play a continental play-off: the best of the final table with none of the
    /// places that come before the play-off's own. Null while one of those places is not decided
    /// yet — a cup final still to be played — so the draw waits for it.
    /// </summary>
    internal List<long>? ContinentalField(LeaguePlayoff po, int best, int season)
    {
        var edition = season + 1;
        var code = NationCodeOf(po.League.NationId);
        if (code == null) return null;
        // the body whose places the play-off fills: the one the country's file points at it from
        var body = Bodies().FirstOrDefault(b => OwnRules(po.League.Country, b.Id)?.Places
                       .Any(r => r.Source.Kind == SourceKinds.Playoff && r.Source.Playoff == po.Rules.Id) == true)
                   // or, for one that takes the last place off the table, the body that gives the country places
                   ?? Bodies().FirstOrDefault(b => b.Kind == "confederation"
                       && AssociationsWithPlaces(b).Contains(code, StringComparer.OrdinalIgnoreCase));
        var taken = new HashSet<long>();
        var pending = false;
        if (body != null && po.Rules.Id != null)
        {
            var settled = SettledFor(body, code, edition, taken, out pending, stopAt: po.Rules.Id);
            if (settled == null) return null;
        }
        if (pending && !PlayoffOver(po, season, Require().Date)) return null;
        var excluded = body?.Exclude.Contains(PlaceExclusions.Relegated) == true ? RelegatedIn(season) : [];
        var (order, _) = TableOrder(po.League, null, season);
        return order.Where(c => !taken.Contains(c) && !excluded.Contains(c) && !GuestOfAnother(c, po.League.CountryCode))
            .Take(best).ToList();
    }

    /// <summary>
    /// What a country's places would go to if its season ended now — or, for one that has ended,
    /// what they went to: the screens' answer before the edition is drawn.
    /// </summary>
    internal List<SettledPlace> ProjectedPlaces(BodyStructure body, string code, int edition) =>
        SettledFor(body, code, edition, [], out _) ?? [];
}
