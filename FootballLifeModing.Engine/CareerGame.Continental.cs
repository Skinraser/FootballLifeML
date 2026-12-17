using System.Globalization;
using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// The confederations' club competitions (docs/continental-competitions.md). Who enters comes from
// the body's ranking of its associations and from how last season ended at home — champions,
// runners-up, cup winners. A stage is drawn when its first match day comes round and played over
// its own dates, and the clubs that come through flow on to the stage the file sends them to,
// which may belong to another competition of the same body: that is how a club knocked out of the
// Champions League lands in the Europa League.

public sealed partial class CareerGame
{
    /// <summary>A stage of a body, with the competition it belongs to and where it sits in it.</summary>
    internal sealed record BodyStage(BodyStructure Body, CompetitionDef Competition, StageDef Stage, int Index);

    List<BodyStructure>? _bodies;

    internal List<BodyStructure> Bodies()
    {
        // a competition with a next format is read in the one being played (CareerGame.NextFormat);
        // and read again on the first day that can change (CareerGame.NextFormat)
        if (_bodies != null && (_formatsRecheck is not { } recheck || (Current is { } now && now.Date < recheck))) return _bodies;
        if (_structuresDir == null) return _bodies = [];
        _formatsRecheck = null;
        var dir = Path.Combine(_structuresDir, "confederations");
        return _bodies = Directory.Exists(dir) ? new BodyStore(dir).LoadAllShared().Select(f => WithFormats(f.Structure)).ToList() : [];
    }


    /// <summary>
    /// Every competition a confederation stages for clubs: its cups, and its super cup. A super
    /// cup is one match between two holders rather than a competition associations have places
    /// in, so anything that reads what a LEAGUE PLACE is worth filters it back out by its kind
    /// (<see cref="NationRankings"/>, <see cref="ContinentalPlaces"/>, the season's outcome).
    /// </summary>
    internal IEnumerable<(BodyStructure Body, CompetitionDef Competition)> ContinentalCompetitions() =>
        Bodies().Where(b => b.Kind is "confederation" or "world")
            .SelectMany(b => b.Competitions.Where(c => c.Kind is "club" or "super_cup" && c.Stages.Count > 0).Select(c => (b, c)));

    /// <summary>
    /// The club competitions a league place can lead to: a confederation's. FIFA's are entered
    /// through what clubs win in those, never straight from a table (CareerGame.WorldClubCups).
    /// </summary>
    internal IEnumerable<(BodyStructure Body, CompetitionDef Competition)> PlaceCompetitions() =>
        ContinentalCompetitions().Where(x => x.Body.Kind == "confederation");

    /// <summary>Every stage of a body by its id, so a flow can name a stage of another of its competitions.</summary>
    Dictionary<string, BodyStage> StagesOf(BodyStructure body) =>
        body.Competitions
            .SelectMany(c => c.Stages.Select((s, i) => new BodyStage(body, c, s, i)))
            .GroupBy(s => s.Stage.Id)
            .ToDictionary(g => g.Key, g => g.First());

    // ---- who enters ----

    /// <summary>
    /// The year a competition's edition is named by: the one its first stage falls in. A
    /// confederation's year is its own, so this is not the career's season — UEFA's edition runs
    /// from July to May, CONMEBOL's from February to November.
    /// </summary>
    /// <remarks>
    /// Taken from the whole schedule, not from the file's dates alone: a competition whose file
    /// only dates its final (AFC's) has its earlier rounds filled in before it, and those are what
    /// the edition starts with.
    /// </remarks>
    static int? FirstYear(CompetitionDef competition)
    {
        var schedule = Schedule(competition, 0);
        return schedule.Count == 0 ? null : schedule.Values.SelectMany(d => d).Min().Year;
    }

    /// <summary>The first and last day of a competition's edition, or null when it has no days.</summary>
    static (DateOnly First, DateOnly Last)? EditionSpan(CompetitionDef competition, int edition)
    {
        if (FirstYear(competition) is not { } fileYear) return null;
        var days = Schedule(competition, edition - fileYear).Values.SelectMany(d => d).ToList();
        return days.Count == 0 ? null : (days.Min(), days.Max());
    }

    /// <summary>Whether two editions are played at the same time; one with no days is taken to be.</summary>
    static bool Overlap((DateOnly First, DateOnly Last)? a, (DateOnly First, DateOnly Last)? b) =>
        a is not { } x || b is not { } y || (x.First <= y.Last && y.First <= x.Last);

    /// <summary>
    /// The body's competitions whose edition is played while this one's is, this one included. A
    /// club is in one of them at a time; one played in another part of the year is open to it.
    /// </summary>
    List<string> AtTheSameTime(BodyStructure body, CompetitionDef competition, int edition)
    {
        var span = EditionSpan(competition, edition);
        return body.Competitions.Where(c => c.Id == competition.Id || Overlap(EditionSpan(c, edition), span))
            .Select(c => c.Id).ToList();
    }

    bool EditionStarted(int edition, string competition) =>
        _conn.ExecuteScalar<long>("SELECT count(*) FROM career_cont_entry WHERE edition = @edition AND competition = @competition",
            new { edition, competition }) > 0;

    /// <summary>
    /// Settles a competition's field for one edition, from the body's ranking of its associations
    /// and the places those associations' leagues and cups gave out last season.
    /// </summary>
    internal void BeginEdition(BodyStructure body, CompetitionDef competition, int edition)
    {
        // FIFA's field is filled stage by stage, as each is drawn (Draw, FillWorldStage)
        if (body.Kind == "world") return;
        var rows = new List<object>();
        // The clubs already in another of the body's competitions this edition count as taken: a
        // club plays in one of them at a time. The senior competition is seeded first, since its
        // first round comes round first. One whose dates don't meet this one's is another season's
        // (the Champions Cup of the spring, and the Caribbean Cup of the autumn that leads to the
        // next one), so its clubs are free to play this.
        var alsoIn = AtTheSameTime(body, competition, edition);
        var taken = new HashSet<long>(_conn.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @edition AND competition IN @alsoIn",
            new { edition, alsoIn }));
        // the associations as the career ranks them now, best first (CareerGame.Coefficients)
        var order = LiveOrder(body, competition.Entry.Ranking);

        // the best club of an association that is not in the competition yet, by the season that
        // feeds this edition (FinalOrder reads the one before the year it is given)
        long? BestOf(string? code) =>
            code != null && TopLeagueOf(code) is { } league && NextFree(league.CompetitionId, edition, taken) is { } club
            && taken.Add(club) ? club : null;

        // a place nobody could fill is not lost: it goes to the best club of the best-ranked
        // association that isn't in yet, which is what the files say happens to a vacated place
        long? Spare() => order.Select(BestOf).FirstOrDefault(c => c != null);

        // A super cup is not a competition associations have places in: it is one match between
        // the clubs that won two other competitions. Both have to exist for there to be a match
        // at all, so a career's first edition — where nobody has won anything yet — simply does
        // not stage it, rather than filling the places with somebody who earned neither.
        if (competition.Kind == "super_cup")
        {
            var holders = competition.Entry.Holders
                .Select(h => (h.Stage, Club: HolderOf(h.Of, edition)))
                .ToList();
            if (holders.Count < 2 || holders.Any(h => h.Club == null)
                || holders.Select(h => h.Club).Distinct().Count() < holders.Count)
                return;
            Enter(holders.Select(h => new { edition, competition = competition.Id, stage = h.Stage, club = h.Club!.Value }));
            return;
        }

        // the edition a career begins in, whose field was really settled before the world began
        // (the 2026 Libertadores, by Brazil's 2025): the file names its clubs, and they are the
        // field — no league place, holder or extra place is worked out for it (docs/real-past.md)
        var named = competition.Entry.Rows.Where(r => r.Edition == edition && r.Clubs is { Count: > 0 } && r.Places.Count > 0).ToList();
        if (named.Count > 0)
        {
            // a real field is the field: a club named here plays it even if it also played another
            // of the body's competitions this edition (the Champions Cup's Mexicans, then the
            // Leagues Cup); only a club named twice is kept out
            var found = named.SelectMany(row => row.Clubs!.Select(name => (Row: row, Code: row.Members.FirstOrDefault(), Club: NamedClub(name, row.Members.FirstOrDefault()))))
                .ToList();
            // the named clubs are nobody's replacement
            taken.UnionWith(found.Where(x => x.Club != null).Select(x => x.Club!.Value));
            var here = new HashSet<long>();
            foreach (var (row, code, byName) in found)
            {
                // a club the database doesn't have leaves its place to its association's best club
                // that isn't in; an association the database has no league of leaves it empty, as
                // its places by the rules would be (the Caribbean's smallest)
                var club = byName is { } c && !here.Contains(c) ? c : code != null ? BestOf(code) : null;
                if (club is { } entered && here.Add(entered))
                    rows.Add(new { edition, competition = competition.Id, stage = row.Places[0].Stage, club = entered });
            }
            Enter(rows);
            return;
        }

        // every country's places in the body's edition, settled once for all its competitions
        // together (CareerGame.Places): which club each name the access list gives means
        SettleEdition(body, edition);
        // the places the edition before's regional cups gave in this one (Flow.Next): the Central
        // American Cup's, the Caribbean Cup's and the Leagues Cup's finalists in the Champions Cup.
        // They come first; a league place one of them holds as well passes to its league's next club.
        var sent = SentFromLastEdition(body, competition, edition);
        foreach (var (stage, club) in sent)
            if (taken.Add(club))
                rows.Add(new { edition, competition = competition.Id, stage, club });
        var bySent = sent.Select(s => s.Club).ToHashSet();
        foreach (var (country, slot, n, stage, club) in _conn.Rows<(string Country, string Slot, long N, string Stage, long? Club)>("""
                     SELECT country, slot, n, stage, club_id FROM career_cont_place
                     WHERE edition = @edition AND body = @body AND competition = @competition
                     ORDER BY rowid
                     """, new { edition, body = body.Id, competition = competition.Id }))
        {
            if (club is { } c && bySent.Contains(c) && BestOf(country) is { } next)
            {
                _conn.Execute("""
                    UPDATE career_cont_place SET club_id = @next, how = how || ' — passed on, as that club is in by a regional cup'
                    WHERE edition = @edition AND body = @body AND country = @country AND competition = @competition AND slot = @slot AND n = @n
                    """, new { next, edition, body = body.Id, country, competition = competition.Id, slot, n });
                rows.Add(new { edition, competition = competition.Id, stage, club = next });
            }
            else if (club is { } other && taken.Add(other))
                rows.Add(new { edition, competition = competition.Id, stage, club = other });
        }

        // the holders: the clubs that won this body's competitions in the edition before. A holder
        // that got in through its league anyway — or that doesn't exist yet, in a career's first
        // edition — leaves its place behind, and the place is still played for (see Spare). One
        // whose league place passes down (CONMEBOL) was kept out of its country's places above.
        foreach (var holder in competition.Entry.Holders)
        {
            var club = HolderOf(holder.Of, edition);
            // a place that comes on top of the association's (UEFA, CONMEBOL) is played for by
            // somebody else when its holder is in already; one that comes out of them (AFC, CAF)
            // simply goes back to the association, and the field is the right size without it
            if (club is { } won && taken.Add(won))
                rows.Add(new { edition, competition = competition.Id, stage = holder.Stage, club = won });
            // where the file says so, the place left behind goes to the best club already entering
            // a qualifying round, which moves up into it (UEFA): no country gains a club by it
            else if (holder.Adds && holder.VacatedFrom is { Count: > 0 } from && MoveUp(from) is { } up)
            {
                rows.Add(new { edition, competition = competition.Id, stage = holder.Stage, club = up.Club });
                Refill(from, up.Stage);
            }
            else if (holder.Adds && Spare() is { } spare)
                rows.Add(new { edition, competition = competition.Id, stage = holder.Stage, club = spare });
        }

        // the club with the best club coefficient as the edition began (CareerGame.ClubCoefficients)
        // among those entering one of these stages, taken out of its round. A club never moves up
        // past a club of its own association that enters a later round (UEFA's rule against
        // leapfrogging). Without a club ranking, the best club of the best-ranked association.
        // and the round that club left is filled the same way from the rounds before it, on its own
        // path, so it is the earliest round that ends up a club short. Left where it was, a play-off
        // played with 23 clubs: a bye, one loser too few, and a Conference League of 35.
        void Refill(List<string> stages, string gap)
        {
            var at = competition.Stages.Select((st, i) => (st, i)).ToDictionary(x => x.st.Id, x => (x.i, x.st.Path));
            while (true)
            {
                var below = stages.Where(s => at.ContainsKey(s) && at[s].i < at[gap].i
                                              && (at[s].Path == null || at[gap].Path == null || at[s].Path == at[gap].Path)).ToList();
                if (below.Count == 0 || MoveUp(below) is not { } next) return;
                rows.Add(new { edition, competition = competition.Id, stage = gap, club = next.Club });
                gap = next.Stage;
            }
        }

        (long Club, string Stage)? MoveUp(List<string> stages)
        {
            var at = competition.Stages.Select((st, i) => (st.Id, i)).ToDictionary(x => x.Id, x => x.i);
            var entering = rows
                .Select(r => (Row: r, Stage: (string)((dynamic)r).stage, Club: (long)((dynamic)r).club))
                .Where(x => at.ContainsKey(x.Stage) && x.Stage != competition.Stages.FirstOrDefault(st => st.Kind is "league_phase" or "groups")?.Id)
                .ToList();
            var nations = ClubNations();
            var furthest = entering.GroupBy(x => nations.GetValueOrDefault(x.Club) ?? "")
                .ToDictionary(g => g.Key, g => g.Max(x => at[x.Stage]));
            var coefficient = ClubCoefficientsBefore(body, edition);
            var rank = order.Select((code, i) => (code, i)).ToDictionary(x => x.code, x => x.i, StringComparer.OrdinalIgnoreCase);
            var best = entering
                .Where(x => stages.Contains(x.Stage) && at[x.Stage] >= furthest.GetValueOrDefault(nations.GetValueOrDefault(x.Club) ?? ""))
                .OrderByDescending(x => coefficient.GetValueOrDefault(x.Club))
                .ThenBy(x => rank.GetValueOrDefault(nations.GetValueOrDefault(x.Club) ?? "", int.MaxValue))
                .FirstOrDefault();
            if (best.Row == null) return null;
            rows.Remove(best.Row);
            return (best.Club, best.Stage);
        }

        // the places a body hands out by a rule of its own rather than by an association's rank:
        // UEFA's European Performance Spots, which the best associations of last season get
        foreach (var extra in competition.Entry.Extra.Where(x => x.From is not { Length: > 0 }))
            for (var n = 0; n < Math.Max(0, extra.Count); n++)
                if (BestOf(order.Skip(n).FirstOrDefault()) is { } club)
                    rows.Add(new { edition, competition = competition.Id, stage = extra.Stage, club });

        Enter(rows);
        // and a place in a competition still to be drawn whose club this one has just taken goes
        // to the next club, rather than being lost (CareerGame.Places)
        PassDownDisplaced(body, competition, edition);
    }

    /// <summary>
    /// The clubs the body's competitions of the edition before sent into this one by a place in the
    /// next edition (<see cref="Flow.Next"/>), each once, into the furthest stage it earned: the
    /// Caribbean Cup's winner into the Champions Cup's round of 16, its runner-up into round one.
    /// Only rounds that were played out count.
    /// </summary>
    List<(string Stage, long Club)> SentFromLastEdition(BodyStructure body, CompetitionDef competition, int edition)
    {
        var stages = StagesOf(body);
        var order = competition.Stages.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var sent = new List<(string Stage, long Club)>();
        foreach (var other in body.Competitions)
        foreach (var stage in other.Stages)
        foreach (var flow in stage.Out.Where(f => f.Next))
        {
            if (Target(body, stages, flow.To) is not { } to || to.Competition.Id != competition.Id) continue;
            // the edition of the other competition whose next edition this is
            var from = edition - 1 - EditionOf(other, 0, competition, flow);
            if (!Cycle.Plays(other, from) || !StageDrawn(from, other.Id, stage.Id) || !StagePlayedOut(from, other.Id, stage.Id)) continue;
            sent.AddRange(ClubsLeaving(from, other.Id, stage, flow).Select(c => (to.Stage.Id, c)));
        }
        return sent.OrderByDescending(s => order.GetValueOrDefault(s.Stage)).DistinctBy(s => s.Club).ToList();
    }

    /// <summary>The club that won a competition of a body in the edition before this one.</summary>
    long? HolderOf(string of, int edition)
    {
        var id = of.Contains('/') ? of[(of.IndexOf('/') + 1)..] : of;
        return _conn.ExecuteScalar<long?>(
            "SELECT club_id FROM career_cont_won WHERE competition = @id AND edition < @edition ORDER BY edition DESC LIMIT 1",
            new { edition, id });
    }

    /// <summary>Writes a field down. A competition nobody could be found for is simply not staged.</summary>
    void Enter(IEnumerable<object> rows)
    {
        var all = rows.ToList();
        if (all.Count == 0) return;
        using var tx = _conn.BeginTransaction();
        _conn.Execute("""
            INSERT OR IGNORE INTO career_cont_entry (edition, competition, stage, club_id) VALUES (@edition, @competition, @stage, @club)
            """, all, tx);
        tx.Commit();
    }

    /// <summary>
    /// The body's associations, best first, by the ranking the entry rules name. A body that ranks
    /// its regions apart (AFC's west and east) has a ranking for each.
    /// </summary>
    List<string> AssociationOrder(BodyStructure body, string? rankingId, string? region = null)
    {
        if (AssociationRanking(body, rankingId, region) is not { } ranking) return [];
        var weights = ranking.Columns.Select(c => c.Weight).ToList();
        double Total(RankingRow r) => r.Total ?? r.Values.Select((v, i) => (v ?? 0) * (i < weights.Count ? weights[i] : 1)).Sum();
        var order = ranking.Table.OrderByDescending(Total).Select(r => r.Code).ToList();
        // a ranking kept for the whole body, read for one of its regions, counts only that region
        if (region != null && body.Regions.FirstOrDefault(r => r.Id == region) is { } members)
            order = order.Where(c => members.Members.Contains(c, StringComparer.OrdinalIgnoreCase)).ToList();
        return order;
    }

    /// <summary>The associations an access row is about: the ones ranked in its range, or the ones it names.</summary>
    IEnumerable<string> AssociationsOf(BodyStructure body, CompetitionDef competition, AccessRow row)
    {
        if (row.Members.Count > 0) return row.Members;
        if (row.Ranks.Count == 0) return [];
        // the ranking as the career has it, so a country that has done well in Europe really does
        // climb into another place (CareerGame.Coefficients)
        var order = LiveOrder(body, competition.Entry.Ranking, row.Region);
        var from = Math.Max(1, row.Ranks[0]);
        var to = row.Ranks.Count > 1 ? row.Ranks[^1] : from;
        return order.Skip(from - 1).Take(Math.Max(0, to - from + 1));
    }

    long? NextFree(long competitionId, int season, HashSet<long> taken)
    {
        // a club of another association playing in this league is not this league's to send (Vaduz)
        var country = WorldLeagues().FirstOrDefault(l => l.CompetitionId == competitionId)?.CountryCode;
        var club = FinalOrder(competitionId, season)
            .FirstOrDefault(c => !taken.Contains(c) && !(country is { } k && GuestOfAnother(c, k)));
        return club == 0 ? null : club;
    }

    Dictionary<string, WorldLeague>? _topLeagues;

    /// <summary>An association's first-tier league, by its FIFA code.</summary>
    WorldLeague? TopLeagueOf(string code)
    {
        if (_topLeagues == null)
        {
            var codes = _conn.Rows<(long Id, string? Code)>("SELECT id, code FROM nation")
                .Where(n => n.Code != null).ToDictionary(n => n.Id, n => n.Code!);
            _topLeagues = WorldLeagues()
                .Where(l => codes.ContainsKey(l.NationId))
                .GroupBy(l => codes[l.NationId])
                .ToDictionary(g => g.Key, g => g.OrderBy(l => l.League.Level).First(), StringComparer.OrdinalIgnoreCase);
        }
        return _topLeagues.GetValueOrDefault(code);
    }

    // ---- drawing and playing a stage ----

    /// <summary>Every continental stage that starts today is drawn and laid out; every match dated today is played.</summary>
    internal int PlayContinentalDay(DateOnly day)
    {
        if (Bodies().Count == 0 || WorldLeagues().Count == 0) return 0;
        foreach (var (body, competition) in ContinentalCompetitions())
        {
            if (FirstYear(competition) is not { } fileYear) continue;
            // an edition can run over a year boundary, so today may belong to this year's or last year's
            foreach (var edition in new[] { day.Year, day.Year - 1 })
            {
                // the Club World Cup is played every four years, not in between
                if (!Cycle.Plays(competition, edition)) continue;
                var shift = edition - fileYear;
                var schedule = Schedule(competition, shift, ClosedDays());
                foreach (var stage in competition.Stages)
                {
                    if (!schedule.TryGetValue(stage.Id, out var dates) || dates[0] != day || StageDrawn(edition, competition.Id, stage.Id)) continue;
                    // the first stage to come round settles the whole edition's field — unless the
                    // edition was already under way before the career began (the knock-outs of a
                    // Champions League a January career walks into): it isn't joined half-way
                    if (!EditionStarted(edition, competition.Id))
                    {
                        if (BeganBeforeTheCareer(schedule)) continue;
                        BeginEdition(body, competition, edition);
                    }
                    // a round whose clubs come from a round still being played waits for it: drawn
                    // now it would be drawn empty, and nobody would ever play it. It is drawn once
                    // that round is over, on the next nights free (DrawStagesAhead)
                    else if (stage.Kind is "knockout" or "final" && FeedingRoundsUnfinished(body, competition, stage, edition))
                        continue;
                    Draw(body, competition, stage, dates, edition);
                }
            }
        }
        var played = PlayContinentalMatches(day);
        // and a knockout round whose field the day has just decided is drawn now, for its own
        // nights, rather than on the first of them (CareerGame.Draws)
        DrawStagesAhead(day, ContinentalCompetitions(), FirstYear,
            (competition, edition, fileYear) => Schedule(competition, edition - fileYear, ClosedDays()),
            _ => [day.Year, day.Year - 1]);
        // and an edition's opening stage as soon as its field is known, not on its first night — after the
        // day's football, so the places it is filled from have the day's results in them
        DrawOpeningStagesAhead(day, ContinentalCompetitions(), FirstYear,
            (competition, edition, fileYear) => Schedule(competition, edition - fileYear, ClosedDays()),
            _ => [day.Year, day.Year + 1], club: true,
            (body, competition, _, edition, _) =>
            {
                if (!EditionStarted(edition, competition.Id)) BeginEdition(body, competition, edition);
            });
        return played;
    }

    /// <summary>
    /// The knockout stages whose field is settled before their first night: every stage that sends
    /// clubs into one is played — its own competition's, or this edition's round of another (the
    /// losers of one cup dropping into the next). A stage that takes extra places a file names, or
    /// holders of other trophies, waits for its first night as before.
    /// </summary>
    /// <param name="firstYear">The year a competition's file describes.</param>
    /// <param name="schedule">A competition's stages' days in an edition, given the edition and the file's year.</param>
    /// <param name="editions">The editions that can be under way today.</param>
    void DrawStagesAhead(DateOnly day, IEnumerable<(BodyStructure Body, CompetitionDef Competition)> competitions,
                         Func<CompetitionDef, int?> firstYear,
                         Func<CompetitionDef, int, int, Dictionary<string, List<DateOnly>>> schedule,
                         Func<CompetitionDef, IEnumerable<int>> editions)
    {
        foreach (var (body, competition) in competitions)
        {
            if (firstYear(competition) is not { } fileYear) continue;
            var stages = StagesOf(body);
            foreach (var edition in editions(competition))
            {
                if (!Cycle.Plays(competition, edition) || !EditionStarted(edition, competition.Id)) continue;
                var days = schedule(competition, edition, fileYear);
                foreach (var stage in competition.Stages)
                {
                    // every round after the first, a group stage or a league phase as much as a
                    // knockout, is drawn once the rounds feeding it are played out
                    var knockout = stage.Kind is "knockout" or "final";
                    if (!days.TryGetValue(stage.Id, out var dates) || dates.Count == 0) continue;
                    if (StageDrawn(edition, competition.Id, stage.Id)) continue;
                    // a round whose file names its draw day is not drawn before it, its field known or not
                    if (ParseDate(stage.DrawDate) is { } given && day < WorldCalendar.AddYears(given, edition - fileYear)) continue;
                    var feeders = stages.Values
                        .Where(f => f.Stage.Out.Any(flow => !flow.Next && Target(body, stages, flow.To) is { } to
                                                            && to.Competition.Id == competition.Id && to.Stage.Id == stage.Id))
                        .ToList();
                    if (feeders.Count == 0) continue;
                    if (dates[0] <= day)
                    {
                        // a group stage come round undrawn is its first night's (PlayContinentalDay)
                        if (!knockout) continue;
                        // a round whose first night came while the round feeding it was still being
                        // played — moved on to its own dates by the rest its clubs needed — was held
                        // back then (PlayContinentalDay). Now that round is over it is drawn, its
                        // nights moved on by whole weeks so they stay the nights they were.
                        if (!RanInto(edition, competition.Id, feeders.Where(f => f.Competition.Id == competition.Id).Select(f => f.Stage.Id), dates[0]))
                            continue;
                        dates = WeeksOn(dates, day);
                    }
                    // places filled from outside the stages wait until what they are read from is over
                    else if (!OutsidePlacesKnown(body, competition, stage, dates[0])) continue;
                    // a stage fed from another competition too — the Conference League's third
                    // round takes the Europa League's second-round losers — is drawn as soon as
                    // that one's round is over as well, as UEFA does, rather than on its own first
                    // night with the round before it long finished. The feeding round has to be
                    // this edition's: drawn, played out, and on its days before this stage's.
                    if (!feeders.All(f => f.Competition.Id == competition.Id
                            ? StageDrawn(edition, competition.Id, f.Stage.Id) && StagePlayedOut(edition, competition.Id, f.Stage.Id)
                            : FedThisEdition(f.Competition, f.Stage, edition, dates[0])))
                        continue;
                    Draw(body, competition, stage, dates, edition);
                }
            }
        }

        // a round of another competition that feeds this one: its edition is being played, it is
        // drawn and played out, and its days in that edition all come before the stage it feeds
        bool FedThisEdition(CompetitionDef other, StageDef round, int edition, DateOnly first)
        {
            if (!Cycle.Plays(other, edition) || firstYear(other) is not { } otherYear) return false;
            if (!StageDrawn(edition, other.Id, round.Id) || !StagePlayedOut(edition, other.Id, round.Id)) return false;
            return schedule(other, edition, otherYear).TryGetValue(round.Id, out var days) && days.Count > 0 && days[^1] < first;
        }
    }

    /// <summary>How long before its first match day a national edition's opening stage is drawn, when its file gives no day.</summary>
    internal const int NationalDrawLeadDays = 90;
    /// <summary>
    /// The day an edition's opening stage is drawn: its file's draw_date moved to the edition, or
    /// <paramref name="lead"/> days before its first match day — never later than that day itself.
    /// A club edition with no day in its file is drawn as soon as it can be: on the season's turn,
    /// once the leagues that send clubs to it are over (<see cref="ReadyToDrawAhead"/>). A club draw
    /// stays on the same side of 1 July or 1 January as its first night: the season's turn is when
    /// the places, the rankings and your fixture list move on, and a field settled the week before
    /// would be last season's.
    /// </summary>
    internal static DateOnly DrawDayOf(StageDef stage, DateOnly first, int shift, int lead, bool club)
    {
        var turn = first.Month >= 7 ? new DateOnly(first.Year, 7, 1) : new DateOnly(first.Year, 1, 1);
        var day = ParseDate(stage.DrawDate) is { } given ? WorldCalendar.AddYears(given, shift)
            : club ? turn : first.AddDays(-lead);
        if (club && day < turn) day = turn;
        return day < first ? day : first;
    }

    /// <summary>
    /// Whether every country's league that sends clubs to a body's edition has finished the season
    /// that feeds it: until then its places would be read off a table still being played. Once the
    /// edition's places are settled (<see cref="SettleEdition"/>) they stand, and this is true.
    /// </summary>
    bool FeedingLeaguesOver(BodyStructure body, int edition)
    {
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_cont_place WHERE edition = @edition AND body = @body",
                new { edition, body = body.Id }) > 0) return true;
        foreach (var code in AssociationsWithPlaces(body))
        {
            if (TopLeagueOf(code) is not { } top) continue;
            var season = FeedingSeason(OwnRules(top.Country, body.Id), edition);
            if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_league_final WHERE season = @season AND competition_id = @id",
                    new { season, id = top.CompetitionId }) > 0) continue;
            if (Playing(top.CompetitionId, season)) return false;
        }
        return true;
    }

    /// <summary>
    /// The opening stages of the editions to come, drawn on their draw day rather than on their
    /// first match day: the groups of a World Cup qualifying campaign are known months before its
    /// first match, and sit in the calendar and on the competition's screens until then. The
    /// edition's field is settled that day, by the same rules and ranking as on its first day.
    /// A stage whose field is not settled by then — teams sent in by a round still to come, places
    /// filled from another competition's results or by holders, the edition before or the
    /// competition it is seeded from still being played — is drawn on its first match day as before.
    /// </summary>
    /// <param name="club">Club competitions: drawn from the season's turn, once their leagues are over (<see cref="DrawDayOf"/>).</param>
    /// <param name="begin">Settles an edition's field before its opening stage is drawn, as the first day would.</param>
    void DrawOpeningStagesAhead(DateOnly day, IEnumerable<(BodyStructure Body, CompetitionDef Competition)> competitions,
                                Func<CompetitionDef, int?> firstYear,
                                Func<CompetitionDef, int, int, Dictionary<string, List<DateOnly>>> schedule,
                                Func<CompetitionDef, IEnumerable<int>> editions, bool club,
                                Action<BodyStructure, CompetitionDef, StageDef, int, Dictionary<string, List<DateOnly>>> begin)
    {
        foreach (var (body, competition) in competitions)
        {
            if (firstYear(competition) is not { } fileYear) continue;
            // FIFA's club competitions fill each stage from the winners of the day (FillWorldStage)
            if (club && body.Kind == "world") continue;
            foreach (var edition in editions(competition))
            {
                if (!Cycle.Plays(competition, edition)) continue;
                var days = schedule(competition, edition, fileYear);
                if (days.Count == 0 || BeganBeforeTheCareer(days)) continue;
                // every stage nothing of this edition sends teams to is a first round: the Nations
                // League's League A as much as League C, three days earlier, and a qualifying round
                // only clubs entering at it play (ReadyToDrawAhead)
                foreach (var stage in competition.Stages)
                {
                    if (!days.TryGetValue(stage.Id, out var dates) || dates.Count == 0) continue;
                    // on or after its first day the day's own draw has it (PlayContinentalDay, PlayNationalCupDay)
                    if (day >= dates[0]) continue;
                    if (day < DrawDayOf(stage, dates[0], edition - fileYear, NationalDrawLeadDays, club)) continue;
                    if (StageDrawn(edition, competition.Id, stage.Id)) continue;
                    if (!ReadyToDrawAhead(body, competition, stage, edition, dates[0], club)) continue;
                    begin(body, competition, stage, edition, days);
                    Draw(body, competition, stage, dates, edition);
                    TellTheDrawAhead(competition, stage, edition, day);
                }
            }
        }
    }

    /// <summary>
    /// Whether a first round's field can be settled before its first day (<see cref="DrawOpeningStagesAhead"/>):
    /// no round of this edition sends teams to it, and nothing its field is read from is still played.
    /// </summary>
    bool ReadyToDrawAhead(BodyStructure body, CompetitionDef competition, StageDef stage, int edition, DateOnly first, bool club)
    {
        if (!OutsidePlacesKnown(body, competition, stage, first)) return false;
        var stages = StagesOf(body);
        var sources = new HashSet<string>(StringComparer.Ordinal) { competition.Id };
        foreach (var from in stages.Values)
        foreach (var flow in from.Stage.Out)
        {
            if (Target(body, stages, flow.To) is not { } to || to.Competition.Id != competition.Id || to.Stage.Id != stage.Id) continue;
            // teams this edition's rounds send in (CFU Club Shield to the Caribbean Cup) are known
            // only when those are played: the stage waits for them as before
            if (!flow.Next) return false;
            // the edition before's regional cups that give places in this one have to be over
            sources.Add(from.Competition.Id);
        }
        if (stage.SeedFrom is { Length: > 0 } seed) sources.Add(seed);
        if (stage.SmallGroups is { } small)
        {
            sources.Add(small.Competition);
            // the teams that go in the smaller groups are not known yet (the Nations League's
            // quarter-finalists, before its league phase is over)
            if (SmallGroupTeams(body, competition, stage, edition) is { Count: 0 }) return false;
        }
        // a club edition's places come from the leagues' last season: not while one is still played
        if (club && !FeedingLeaguesOver(body, edition)) return false;
        // nothing the field or the pots are read from — the competition's own last edition (a
        // tiered one's promotions), the one it is seeded from, the cups that send teams in — is
        // still to be played before this stage begins. Every confederation runs a "wcq", so a
        // national competition is looked for among the body's own countries' matches. This
        // edition's own other rounds don't count: none of them sends teams here.
        var teams = club ? null : NationalTeamsOf(body);
        return _conn.ExecuteScalar<long>($"""
            SELECT count(*) FROM career_cont_match
            WHERE competition IN @sources AND home_goals IS NULL AND date < @first
              AND NOT (competition = @own AND edition = @edition)
              {(teams == null ? "" : "AND home_club_id IN @teams")}
            """, new { sources = sources.ToList(), first = Iso(first), teams, own = competition.Id, edition }) == 0;
    }

    /// <summary>
    /// Whether the places a stage takes from outside its own rounds can be filled before its first
    /// day. Holders come in when the edition begins (BeginEdition), so they are known; extra places
    /// read from another competition's results (FillExtraPlaces, at the draw) once that one has no
    /// match left to play before the stage begins. FIFA's competitions fill their holders' places
    /// on the day (FillWorldStage), and a super cup is one match between the holders of the day:
    /// both keep their first day.
    /// </summary>
    bool OutsidePlacesKnown(BodyStructure body, CompetitionDef competition, StageDef stage, DateOnly first)
    {
        var holders = competition.Entry.Holders.Any(h => h.Stage == stage.Id);
        if (holders && (body.Kind == "world" || competition.Kind == "super_cup")) return false;
        var sources = competition.Entry.Extra
            .Where(x => x.Stage == stage.Id && x.From is { Length: > 0 })
            .Select(x => CompetitionOf(body, x.From!)?.Competition.Id)
            .OfType<string>().Distinct().ToList();
        if (sources.Count == 0) return true;
        return _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_cont_match WHERE competition IN @sources AND home_goals IS NULL AND date < @first
            """, new { sources, first = Iso(first) }) == 0;
    }

    /// <summary>
    /// The inbox hears an opening stage's draw for your club or your country: who you have, and
    /// the first match. Drawn on its first day, the match is the news; drawn months ahead, this is.
    /// </summary>
    void TellTheDrawAhead(CompetitionDef competition, StageDef stage, int edition, DateOnly day)
    {
        var c = Current;
        if (c == null) return;
        foreach (var side in new[] { MyClub(c), c.NationClubId }.OfType<long>().Distinct())
        {
            var mine = _conn.Rows<(string Date, long Home, long Away, long Group)>("""
                SELECT date, home_club_id, away_club_id, grp FROM career_cont_match
                WHERE edition = @edition AND competition = @competition AND stage = @stage
                  AND (home_club_id = @side OR away_club_id = @side)
                ORDER BY date, id
                """, new { edition, competition = competition.Id, stage = stage.Id, side }).ToList();
            if (mine.Count == 0) continue;
            var them = mine.Select(m => m.Home == side ? m.Away : m.Home).Distinct().Select(ClubName).ToList();
            var first = mine[0];
            var when = DateOnly.ParseExact(first.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture)
                .ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
            var opener = first.Home == side ? $"at home to {ClubName(first.Away)}" : $"away to {ClubName(first.Home)}";
            var where = stage.Kind == "groups" && first.Group > 0 ? $"Group {(char)('A' + first.Group - 1)}, with " : "drawn against ";
            var list = them.Count == 1 ? them[0] : string.Join(", ", them.Take(them.Count - 1)) + " and " + them[^1];
            Send(day, "news", $"{competition.Name}: the draw",
                $"The draw for the {stage.Name.ToLowerInvariant()} of the {competition.Name} has been made. "
                + $"{ClubName(side)}: {where}{list}. The first match is {opener} on {when}.");
        }
    }

    /// <summary>
    /// Whether a round of the competition that sends clubs into this stage is not yet drawn or not
    /// yet played out: the Club World Cup's quarter-finals, moved on to the semi-finals' own night
    /// by the rest their clubs needed, still to be played when the semi-finals come round.
    /// </summary>
    bool FeedingRoundsUnfinished(BodyStructure body, CompetitionDef competition, StageDef stage, int edition)
    {
        var stages = StagesOf(body);
        return competition.Stages.Any(f => f.Id != stage.Id
            && f.Out.Any(flow => !flow.Next && Target(body, stages, flow.To) is { } to
                                 && to.Competition.Id == competition.Id && to.Stage.Id == stage.Id)
            && !(StageDrawn(edition, competition.Id, f.Id) && StagePlayedOut(edition, competition.Id, f.Id)));
    }

    /// <summary>Whether any of the rounds was still being played on or after a day: the day of the round it feeds.</summary>
    bool RanInto(int edition, string competition, IEnumerable<string> rounds, DateOnly first)
    {
        var ids = rounds.ToList();
        return ids.Count > 0 && _conn.ExecuteScalar<string?>("""
            SELECT max(date) FROM career_cont_match WHERE edition = @edition AND competition = @competition AND stage IN @ids
            """, new { edition, competition, ids }) is { } last && string.CompareOrdinal(last, Iso(first)) >= 0;
    }

    /// <summary>A stage's days moved on by whole weeks, the fewest that put its first after today.</summary>
    static List<DateOnly> WeeksOn(List<DateOnly> dates, DateOnly today)
    {
        var weeks = (today.DayNumber - dates[0].DayNumber) / 7 + 1;
        return dates.Select(d => d.AddDays(7 * weeks)).ToList();
    }

    /// <summary>Whether every match of a stage has been played and every tie of it decided.</summary>
    bool StagePlayedOut(int edition, string competition, string stage) => _conn.ExecuteScalar<long>("""
        SELECT count(*) FROM career_cont_match
        WHERE edition = @edition AND competition = @competition AND stage = @stage AND home_goals IS NULL
        """, new { edition, competition, stage }) == 0;

    /// <summary>Whether an edition's first match day came before the world's first day (1 January): one the career never saw begin, whose real winner stands.</summary>
    bool BeganBeforeTheCareer(Dictionary<string, List<DateOnly>> schedule) =>
        schedule.Count > 0 && WorldBegan() is { } began && schedule.Values.SelectMany(d => d).Min() < began;

    /// <summary>Tuesday to Thursday: the nights Europe is played on, so nobody plays twice in three days.</summary>
    static readonly DayOfWeek[] EuropeanNights = [DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday];

    /// <summary>
    /// A stage's days moved on to European nights. The leagues have the weekend
    /// (FixtureGenerator.Spread) and the cups Tuesday and Wednesday, so a club that played on
    /// Saturday is not out again before Tuesday, which is UEFA's own two rest days.
    /// </summary>
    static List<DateOnly> Nights(List<DateOnly> dates, IReadOnlySet<string>? closed)
    {
        var nights = new List<DateOnly>();
        foreach (var d in dates)
        {
            var night = Midweek(d, EmptyDays, EuropeanNights, closed);
            // two match days never fall on the same night; the later one waits a week
            while (nights.Contains(night)) night = night.AddDays(7);
            nights.Add(night);
        }
        return nights;
    }

    static readonly HashSet<string> EmptyDays = [];

    static List<DateOnly> StageDates(StageDef stage, int shift) =>
        stage.Dates.Select(ParseDate).Where(d => d != null)
            .Select(d => WorldCalendar.AddYears(d!.Value, shift)).Order().ToList();

    /// <summary>How many match days a stage needs, when its file gives none to go by.</summary>
    static int MatchdaysOf(StageDef stage) => stage.Kind switch
    {
        "groups" => Math.Max(1, (Math.Max(2, (stage.Clubs ?? 16) / Math.Max(1, stage.Groups ?? 4)) - 1) * Math.Max(1, stage.Meetings ?? 2)),
        "league_phase" or "column_league" => Math.Max(1, stage.Matches ?? 8),
        _ => Math.Max(1, stage.Legs),
    };

    /// <summary>
    /// Every stage's match days. Some competitions' files still have stages with no dates (their
    /// own "verify" lists say so), which would leave them unplayable — and a Champions League that
    /// never reaches its final is worse than one whose rounds are a fortnight out. Those stages are
    /// given days between the ones either side of them instead, three weeks apart where there is
    /// room, which is close enough: only a season's own start and end have to be exact.
    /// </summary>
    static Dictionary<string, List<DateOnly>> Schedule(CompetitionDef competition, int shift, IReadOnlySet<string>? closed = null)
    {
        var stages = competition.Stages;
        var dates = stages.Select(s => StageDates(s, shift)).ToList();
        if (dates.All(d => d.Count == 0)) return [];

        for (var i = 0; i < stages.Count; i++)
        {
            if (dates[i].Count > 0) continue;
            var need = MatchdaysOf(stages[i]);
            var before = LastBefore(i);
            var after = FirstAfter(i, out var gap);
            List<DateOnly> made;
            if (before is { } from && after is { } to && to > from.AddDays(14))
            {
                // room between the stage before and the stage after: spread the days over it
                var span = (to.AddDays(-14).DayNumber - from.AddDays(14).DayNumber) / Math.Max(1, gap);
                var start = from.AddDays(14);
                made = Enumerable.Range(0, need).Select(k => start.AddDays(need == 1 ? span / 2 : k * span / Math.Max(1, need))).ToList();
            }
            else if (before is { } f) made = Enumerable.Range(0, need).Select(k => f.AddDays(21 + k * 7)).ToList();
            else if (after is { } t) made = Enumerable.Range(0, need).Select(k => t.AddDays(-21 * gap - (need - 1 - k) * 7)).ToList();
            else continue;
            dates[i] = made;
        }
        return stages.Select((s, i) => (s.Id, Dates: Nights(dates[i], closed))).Where(x => x.Dates.Count > 0)
            .ToDictionary(x => x.Id, x => x.Dates);

        DateOnly? LastBefore(int i)
        {
            for (var j = i - 1; j >= 0; j--)
                if (dates[j].Count > 0) return dates[j][^1];
            return null;
        }

        DateOnly? FirstAfter(int i, out int stagesBetween)
        {
            stagesBetween = 1;
            for (var j = i + 1; j < stages.Count; j++)
            {
                if (dates[j].Count > 0) return dates[j][0];
                stagesBetween++;
            }
            return null;
        }
    }

    bool StageDrawn(int edition, string competition, string stage) =>
        _conn.ExecuteScalar<long>("SELECT count(*) FROM career_cont_drawn WHERE edition = @edition AND competition = @competition AND stage = @stage",
            new { edition, competition, stage }) > 0;

    void Draw(BodyStructure body, CompetitionDef competition, StageDef stage, List<DateOnly> dates, int edition)
    {
        if (body.Kind == "world") FillWorldStage(body, competition, stage, edition);
        FillExtraPlaces(body, competition, stage, edition);
        var pool = _conn.Rows<long>("""
            SELECT club_id FROM career_cont_entry WHERE edition = @edition AND competition = @competition AND stage = @stage
            """, new { edition, competition = competition.Id, stage = stage.Id });
        // a competition's last round is played for its trophy, not only for the places it gives:
        // a finalist already in the competition those lead to still plays the final (and keeps
        // its own place there, Advance). Taken out, the other finalist won it without a match.
        var through = competition.Stages[^1].Id == stage.Id ? new HashSet<long>() : AlreadyThrough(body, competition, stage, edition);
        if (through.Count > 0) pool = pool.Where(c => !through.Contains(c)).ToList();
        // the best-ranked of a round that lets them skip it wait in the next one (StageDef.SeedsThrough)
        var waiting = new List<long>();
        if (stage.Kind == "knockout" && stage.SeedsThrough is > 0 and var seeds && pool.Count > seeds)
        {
            var ranked = Strengths(pool);
            waiting = pool.OrderByDescending(c => ranked.GetValueOrDefault(c, DefaultStrength)).ThenBy(c => c).Take(seeds).ToList();
            pool = pool.Except(waiting).ToList();
        }
        // A knockout round whose field is half its size or less has nobody to knock out: its clubs
        // go straight on to the next. Played anyway, a small field — the CFU Club Shield's seven, in
        // a bracket of sixteen — halves round after round and reaches its final with one club, who
        // wins it unplayed, and the runner-up's place it gives is lost.
        if (stage.Kind == "knockout" && stage.Clubs is > 0 and var size && pool.Count >= 2 && pool.Count * 2 <= size
            && waiting.Count == 0 && stage.Out.Any(f => f.Who == "winners" && !f.Next))
        {
            _conn.Execute("INSERT OR IGNORE INTO career_cont_drawn (edition, competition, stage) VALUES (@edition, @competition, @stage)",
                new { edition, competition = competition.Id, stage = stage.Id });
            PayStageReached(body, competition, stage, edition, pool);
            foreach (var club in pool) SendOn(body, competition, stage, edition, club, alone: false);
            return;
        }
        using var tx = _conn.BeginTransaction();
        _conn.Execute("INSERT OR IGNORE INTO career_cont_drawn (edition, competition, stage) VALUES (@edition, @competition, @stage)",
            new { edition, competition = competition.Id, stage = stage.Id }, tx);
        // A knockout round with an odd number of clubs gives one of them a bye: the best of the
        // field, or the club the board left without a partner. Paired off as it was, the odd club
        // simply dropped out — and a final left with one club crowned nobody. A field is odd when
        // places in it could not be filled (a career's first editions, a confederation whose
        // feeding competitions it does not play).
        var knockout = stage.Kind is "knockout" or "final";
        long? bye = null;
        List<long>? bracket = null;
        var drawn = new List<(long Team, DateOnly Date)>();
        if (knockout && pool.Count % 2 == 1)
        {
            bracket = BracketOrder(body, competition, stage, edition, pool);
            bye = bracket is { Count: > 1 } && bracket.Count % 2 == 1 ? bracket[^1]
                : Strengths(pool).OrderByDescending(x => x.Value).Select(x => (long?)x.Key).FirstOrDefault() ?? pool[0];
            pool = pool.Where(c => c != bye).ToList();
            bracket = bracket?.Where(c => c != bye).ToList();
        }
        if (pool.Count >= 2)
        {
            var rng = Seeded.Rng(Require().Seed, 51, HashOf(competition.Id + stage.Id));
            var strengths = Strengths(pool);
            // a knockout's board: the round before's, or, out of a group stage or league phase,
            // one seeded on where the teams finished (CareerGame.KnockoutSeeding)
            var board = knockout ? bye != null ? bracket : BracketOrder(body, competition, stage, edition, pool) : null;
            var placed = knockout && board == null && pool.Count % 2 == 0 ? PlacedSeeds(body, competition, stage, edition, pool) : null;
            if (placed != null && stage.DrawRules.Contains("seeded_by_record"))
            {
                board = RankedBracket(placed);
                strengths = placed.Select((s, i) => (s.Club, i)).ToDictionary(x => x.Club, x => (double)(placed.Count - x.i));
            }
            else if (placed != null && stage.Bracket is { Count: > 0 } shape && ShapedBracket(shape, placed, rng) is { } shaped)
            {
                board = shaped;
                // each tie as the shape writes it: the better place named first (KnockoutMatches
                // puts the weaker side first at a neutral ground, the seeded one at home elsewhere)
                strengths = shaped.Select((c, i) => (c, i)).ToDictionary(x => x.c, x => x.i % 2 == 0 ^ stage.Neutral ? 1.0 : 0.0);
            }
            else if (placed != null)
            {
                board = PlacedBracket(placed, stage.Draw == "fixed", rng, AssociationOf(stage));
                // the better placed counts as seeded: at home in the second leg
                strengths = placed.Select((s, i) => (s.Club, i)).ToDictionary(x => x.Club, x => (double)(placed.Count - x.i));
            }
            // a round from no table (a qualifying round) keeps the associations apart its file asks
            // to keep apart, as the rounds out of a group stage do (PlacedBracket)
            else if (knockout && board == null && AssociationOf(stage) is { } association)
                board = SeededBracket(pool, strengths, rng, association);
            var matches = stage.Kind switch
            {
                "groups" => FirstGroupsOf(competition, stage, edition, pool) is { } fixedGroups
                    ? FixedGroupMatches(fixedGroups, stage, dates, rng)
                    : GroupMatches(GroupSeeding(body, competition, stage, edition, pool), stage, dates, rng,
                        SmallGroupTeams(body, competition, stage, edition), GroupApart(body, competition, stage)),
                "league_phase" when stage.DrawRules.Contains("cross_league") => CrossLeagueMatches(pool, stage, dates, rng, NationOf),
                "league_phase" => stage.Draw == "pots"
                    ? LeaguePhaseMatches(GroupSeeding(body, competition, stage, edition, pool), stage, dates, rng,
                        AssociationOf(stage), stage.DrawRules.Contains("banned_pairs") ? BannedPair : null)
                    : LeaguePhaseMatches(pool, stage, dates, rng),
                "column_league" => ColumnLeagueMatches(body, competition, stage, edition, pool, dates, rng),
                _ => KnockoutMatches(pool, stage, dates, rng, strengths, board),
            };
            // each competition's days come from its own file, so a country in the World Cup's and
            // its continent's qualifiers at once, or a club in two cups, can be given two matches on
            // one day: those are moved to the nearest day both sides are free
            matches = Spread(matches, BusyDays(matches, edition, competition.Id, stage.Id, tx),
                Require().Date.AddDays(1), MoveDays(competition));
            _conn.Execute("""
                INSERT INTO career_cont_match (edition, competition, stage, grp, matchday, tie, leg, date, home_club_id, away_club_id)
                VALUES (@edition, @competition, @stage, @Group, @Matchday, @Tie, @Leg, @date, @Home, @Away)
                """, matches.Select(m => new
            {
                edition, competition = competition.Id, stage = stage.Id, m.Group, m.Matchday, m.Tie, m.Leg, date = Iso(m.Date), m.Home, m.Away,
            }), tx);
            drawn.AddRange(matches.SelectMany(m => new[] { (m.Home, m.Date), (m.Away, m.Date) }));
        }
        tx.Commit();
        // a country drawn to play beside a friendly it had arranged plays the real match
        if (drawn.Count > 0) CallOffFriendliesBeside(drawn);
        // reaching the stage is paid for on the day it is drawn, a bye as much as a tie (CareerGame.ContinentalPrizes)
        PayStageReached(body, competition, stage, edition, [.. pool, .. bye is { } got ? [got] : new List<long>(), .. waiting]);
        ScheduleYourNights(edition, competition.Id, stage.Id);
        if (bye is { } free) SendOn(body, competition, stage, edition, free, alone: pool.Count == 0);
        foreach (var seed in waiting) SendOn(body, competition, stage, edition, seed, alone: false);
        // a stage nobody reached, or one of a single club, sends its clubs straight on
        if (pool.Count < 2) Advance(body, competition, stage, edition);
    }

    /// <summary>
    /// A club through a knockout round without playing it: on to wherever the round's winners go,
    /// and — where it was the round's only club and the round is the competition's last — its winner.
    /// </summary>
    void SendOn(BodyStructure body, CompetitionDef competition, StageDef stage, int edition, long club, bool alone)
    {
        var stages = StagesOf(body);
        foreach (var flow in stage.Out.Where(f => f.Who == "winners" && !f.Next))
        {
            if (Target(body, stages, flow.To) is not { } to) continue;
            var into = EditionOf(competition, edition, to.Competition, flow);
            if (to.Competition.Id != competition.Id) BeginBeforeSending(to, into);
            _conn.Execute("INSERT OR IGNORE INTO career_cont_entry (edition, competition, stage, club_id) VALUES (@into, @competition, @stage, @club)",
                new { into, competition = to.Competition.Id, stage = to.Stage.Id, club });
        }
        if (alone && competition.Stages[^1].Id == stage.Id)
        {
            _conn.Execute("INSERT OR REPLACE INTO career_cont_won (edition, competition, club_id) VALUES (@edition, @competition, @club)",
                new { edition, competition = competition.Id, club });
            // won: it takes the general folder's version of itself for the next (CareerGame.StructureRefresh)
            _wonToday.Add(competition.Id);
            PayWinner(competition, edition, club);
        }
    }

    /// <summary>
    /// Teams that do not need the stage they were put in, because they are already in the
    /// competition it feeds. A Nations League group winner sent to the Euro play-offs who then
    /// won his qualifying group is in the finals already, and plays no play-off.
    /// </summary>
    HashSet<long> AlreadyThrough(BodyStructure body, CompetitionDef competition, StageDef stage, int edition)
    {
        var stages = StagesOf(body);
        var through = new HashSet<long>();
        // a place in the next edition (Flow.Next) is next year's: being in this year's says nothing
        // of it — the Leagues Cup's semi-final losers are in the Champions Cup being played now,
        // and still play their third-place match for a place in the next one
        foreach (var flow in stage.Out.Where(f => !f.Next))
        {
            if (Target(body, stages, flow.To) is not { } to || to.Competition.Id == competition.Id) continue;
            var into = EditionOf(competition, edition, to.Competition, flow);
            foreach (var club in _conn.Rows<long>("""
                         SELECT club_id FROM career_cont_entry WHERE edition = @into AND competition = @competition
                         """, new { into, competition = to.Competition.Id }))
                through.Add(club);
        }
        return through;
    }

    public sealed record ContMatch(int Group, int Matchday, int Tie, int Leg, DateOnly Date, long Home, long Away);

    /// <summary>The days apart a team's matches of different competitions have to be: two days' rest between them.</summary>
    const int RestDays = 3;

    /// <summary>
    /// The days a match of a competition may be moved to: any for a country, whose windows have no
    /// league around them; a European night for a club, whose weekends are its league's.
    /// </summary>
    static Func<DateOnly, bool> MoveDays(CompetitionDef competition) =>
        competition.Kind == "national_team" ? _ => true : d => EuropeanNights.Contains(d.DayOfWeek);

    /// <summary>The days the stage's teams already play other competitions' matches, or this one's other stages.</summary>
    Dictionary<long, List<DateOnly>> BusyDays(List<ContMatch> matches, int edition, string competition, string stage,
                                              SqliteTransaction? tx = null)
    {
        var teams = matches.SelectMany(m => new[] { m.Home, m.Away }).ToHashSet();
        var busy = new Dictionary<long, List<DateOnly>>();
        if (teams.Count == 0) return busy;
        var from = Iso(matches.Min(m => m.Date).AddDays(-30));
        var to = Iso(matches.Max(m => m.Date).AddDays(30));
        foreach (var (date, home, away) in _conn.Query<(string, long, long)>("""
                     SELECT date, home_club_id, away_club_id FROM career_cont_match
                     WHERE date BETWEEN @from AND @to AND NOT (edition = @edition AND competition = @competition AND stage = @stage)
                     """, new { from, to, edition, competition, stage }, tx))
            foreach (var t in new[] { home, away })
                if (teams.Contains(t))
                    (busy.TryGetValue(t, out var l) ? l : busy[t] = []).Add(ParseDate(date)!.Value);
        return busy;
    }

    /// <summary>
    /// A stage's matches with no team playing twice too close together. A match keeps its day
    /// unless one of its teams plays another competition within <see cref="RestDays"/> of it, or
    /// this stage again that same day; then it goes to the nearest day, later first, that is free
    /// for both — never before <paramref name="notBefore"/>, and a tie's later leg never before
    /// its earlier one. The days a file sets for a stage itself may be closer than the rest (a
    /// tournament can play every other day); a moved match keeps the full rest from everything. A
    /// match with no free day within a fortnight keeps its own.
    /// </summary>
    public static List<ContMatch> Spread(List<ContMatch> matches, IReadOnlyDictionary<long, List<DateOnly>> busy,
                                         DateOnly notBefore, Func<DateOnly, bool>? allowed = null, int reach = 14)
    {
        // every team's days so far: Strict for other competitions and moved matches, else the file's own day
        var days = new Dictionary<long, List<(DateOnly Day, bool Strict)>>();
        foreach (var (t, l) in busy) days[t] = l.Select(d => (d, true)).ToList();
        var legs = new Dictionary<(int, int, long, long), DateOnly>();
        var result = new List<ContMatch>(matches.Count);
        foreach (var m in matches.OrderBy(m => m.Date).ThenBy(m => m.Leg).ThenBy(m => m.Matchday))
        {
            var tie = (m.Group, m.Tie, Math.Min(m.Home, m.Away), Math.Max(m.Home, m.Away));
            DateOnly? after = m.Tie > 0 && legs.TryGetValue(tie, out var earlier) ? earlier : null;
            var day = m.Date;
            if (!Free(m.Home, day, false) || !Free(m.Away, day, false) || day <= after)
            {
                DateOnly? found = null;
                for (var k = 1; k <= reach && found == null; k++)
                    foreach (var d in new[] { m.Date.AddDays(k), m.Date.AddDays(-k) })
                        if (d >= notBefore && (after == null || d > after) && (allowed == null || allowed(d))
                            && Free(m.Home, d, true) && Free(m.Away, d, true))
                        { found = d; break; }
                if (found is { } f) day = f;
            }
            var moved = day != m.Date;
            foreach (var t in new[] { m.Home, m.Away })
                (days.TryGetValue(t, out var l) ? l : days[t] = []).Add((day, moved));
            if (m.Tie > 0) legs[tie] = day;
            result.Add(moved ? m with { Date = day } : m);
        }
        return result;

        bool Free(long team, DateOnly d, bool moving)
        {
            if (!days.TryGetValue(team, out var l)) return true;
            foreach (var (b, strict) in l)
                if (Math.Abs(b.DayNumber - d.DayNumber) < (strict || moving ? RestDays : 1)) return false;
            return true;
        }
    }

    /// <summary>
    /// Matches still to play that put a team on the pitch twice in one day — drawn by an older
    /// build, before a stage looked at the others' days — moved apart the way a draw now does
    /// (Spread). Each stage gives way only to the stages drawn before it, so the later one moves.
    /// </summary>
    internal void SpreadDrawnClashes()
    {
        var c = Current;
        if (c == null) return;
        var today = Iso(c.Date);
        var clashing = _conn.Query<(long Edition, string Competition, string Stage, long First)>("""
            SELECT b.edition, b.competition, b.stage, min(b.id) FROM career_cont_match a
            JOIN career_cont_match b ON b.id > a.id AND b.date = a.date
             AND (b.home_club_id IN (a.home_club_id, a.away_club_id) OR b.away_club_id IN (a.home_club_id, a.away_club_id))
            WHERE a.date > @today AND b.home_goals IS NULL
            GROUP BY b.edition, b.competition, b.stage ORDER BY min(b.id)
            """, new { today }).ToList();
        if (clashing.Count == 0) return;
        var defs = ContinentalCompetitions().GroupBy(x => x.Competition.Id).ToDictionary(g => g.Key, g => g.First().Competition);
        foreach (var (edition, competition, stage, _) in clashing)
        {
            var rows = _conn.Query<(long Id, long Grp, long Matchday, long Tie, long Leg, string Date, long Home, long Away)>("""
                SELECT id, grp, matchday, tie, leg, date, home_club_id, away_club_id FROM career_cont_match
                WHERE edition = @edition AND competition = @competition AND stage = @stage AND home_goals IS NULL AND date > @today
                """, new { edition, competition, stage, today }).ToList();
            if (rows.Count == 0) continue;
            var matches = rows.Select(r => new ContMatch((int)r.Grp, (int)r.Matchday, (int)r.Tie, (int)r.Leg,
                ParseDate(r.Date)!.Value, r.Home, r.Away)).ToList();
            var teams = matches.SelectMany(m => new[] { m.Home, m.Away }).ToHashSet();
            // what stands in its way: the stages drawn before it, played or not, and its own matches already played
            var first = rows.Min(r => r.Id);
            var busy = new Dictionary<long, List<DateOnly>>();
            foreach (var (date, home, away) in _conn.Query<(string, long, long)>("""
                         SELECT date, home_club_id, away_club_id FROM career_cont_match
                         WHERE CASE WHEN edition = @edition AND competition = @competition AND stage = @stage
                                    THEN home_goals IS NOT NULL OR date <= @today ELSE id < @first END
                         """, new { first, edition, competition, stage, today }))
                foreach (var t in new[] { home, away })
                    if (teams.Contains(t)) (busy.TryGetValue(t, out var l) ? l : busy[t] = []).Add(ParseDate(date)!.Value);
            var spread = Spread(matches, busy, c.Date.AddDays(1), defs.TryGetValue(competition, out var def) ? MoveDays(def) : null);
            // Spread keeps each match's teams, leg and round, so each is found again by them
            var now = spread.ToDictionary(m => (m.Group, m.Matchday, m.Tie, m.Leg, m.Home, m.Away), m => m.Date);
            using var tx = _conn.BeginTransaction();
            foreach (var (r, m) in rows.Zip(matches))
            {
                if (!now.TryGetValue((m.Group, m.Matchday, m.Tie, m.Leg, m.Home, m.Away), out var d) || d == m.Date) continue;
                _conn.Execute("UPDATE career_cont_match SET date = @date WHERE id = @id", new { date = Iso(d), id = r.Id }, tx);
                // a match of a team of yours is on your fixture list as well
                _conn.Execute("UPDATE fixture SET date = @date WHERE cont_match_id = @id AND home_goals IS NULL",
                    new { date = Iso(d), id = r.Id }, tx);
            }
            tx.Commit();
        }
    }

    /// <summary>
    /// The order a knockout round takes its clubs in, when it follows another knockout of the same
    /// competition: the winner of the first tie meets the winner of the second, the third the
    /// fourth, and so on. A round drawn afresh cannot be drawn as a board at all — a club on the
    /// left of the sixteen turns up on the right of the quarters — and from the round of 16 the
    /// real competitions do not redraw either. Null where the stage is fed by anything else (a
    /// group stage, or clubs entering here), which is the round that sets the board.
    /// </summary>
    /// <summary>A club's association code, or null.</summary>
    string? NationOf(long club) => ClubNations().GetValueOrDefault(club);

    List<long>? BracketOrder(BodyStructure body, CompetitionDef competition, StageDef stage, int edition, List<long> pool)
    {
        var stages = StagesOf(body);
        // out of two leagues' tables (cross_league), each league's best meets the other's fourth,
        // its second the other's third — the Leagues Cup's quarter-finals — in a bracket that keeps
        // the two leagues' winners apart until the final: 1–4 and 3–2 in one half, 4–1 and 2–3 in
        // the other (ties are paired off in order for the semi-finals)
        var tables = competition.Stages.FirstOrDefault(s => s.Kind == "league_phase" && s.DrawRules.Contains("cross_league")
            && s.Out.Any(f => !f.Next && f.Who == "places" && Target(body, stages, f.To) is { } t
                              && t.Competition.Id == competition.Id && t.Stage.Id == stage.Id));
        if (tables != null)
        {
            var rows = ContinentalStandings(edition, competition.Id, tables.Id);
            var half = pool.Count / 2;
            var one = rows.Where(r => r.Group == 1 && pool.Contains(r.ClubId)).OrderBy(r => r.Position).Select(r => r.ClubId).ToList();
            var two = rows.Where(r => r.Group == 2 && pool.Contains(r.ClubId)).OrderBy(r => r.Position).Select(r => r.ClubId).ToList();
            if (one.Count != half || two.Count != half || half == 0) return null;
            if (half != 4)
                return Enumerable.Range(0, half).SelectMany(k => new[] { one[k], two[half - 1 - k] }).ToList();
            return [one[0], two[3], two[1], one[2], two[0], one[3], one[1], two[2]];
        }
        var from = competition.Stages.FirstOrDefault(s =>
            s.Id != stage.Id && s.Kind is "knockout" &&
            s.Out.Any(f => !f.Next && f.Who == "winners" && Target(body, stages, f.To) is { } t
                           && t.Competition.Id == competition.Id && t.Stage.Id == stage.Id));
        if (from == null) return null;
        var winners = _conn.Rows<long?>("""
            SELECT winner_club_id FROM career_cont_match
            WHERE edition = @edition AND competition = @competition AND stage = @stage AND leg = 1
            ORDER BY tie
            """, new { edition, competition = competition.Id, stage = from.Id })
            .Where(w => w != null).Select(w => w!.Value).ToList();
        // the teams that waited out the round before (StageDef.SeedsThrough), best first, each
        // against one of its winners: the best seed meets the first tie's winner, and so on
        if (from.SeedsThrough is > 0 and var seeds)
        {
            var waited = pool.Where(c => !winners.Contains(c)).ToList();
            if (waited.Count == seeds && winners.Count == seeds && pool.Count == 2 * seeds)
            {
                var ranked = Strengths(waited);
                waited = waited.OrderByDescending(c => ranked.GetValueOrDefault(c, DefaultStrength)).ThenBy(c => c).ToList();
                return waited.Zip(winners).SelectMany(p => new[] { p.First, p.Second }).ToList();
            }
        }
        // only when this round is exactly those winners: a stage others also enter is drawn afresh
        return winners.Count == pool.Count && pool.All(winners.Contains) ? winners : null;
    }

    /// <summary>Knockout ties: the stronger half is drawn against the weaker, one or two legs.</summary>
    static List<ContMatch> KnockoutMatches(List<long> pool, StageDef stage, List<DateOnly> dates, Random rng,
                                           Dictionary<long, double> strengths, List<long>? bracket = null)
    {
        List<long> seeded, rest;
        if (bracket is { Count: > 1 })
        {
            // the board the round before left: each pair is already settled, and only which of the
            // two counts as seeded — the one at home in the second leg — is read off strength
            seeded = [];
            rest = [];
            for (var i = 0; i + 1 < bracket.Count; i += 2)
            {
                var (a, b) = (bracket[i], bracket[i + 1]);
                var first = strengths.GetValueOrDefault(a, DefaultStrength) >= strengths.GetValueOrDefault(b, DefaultStrength);
                seeded.Add(first ? a : b);
                rest.Add(first ? b : a);
            }
        }
        else
        {
            var ordered = pool.OrderByDescending(p => strengths.GetValueOrDefault(p, DefaultStrength)).ToList();
            var half = ordered.Count / 2;
            seeded = ordered.Take(half).OrderBy(_ => rng.Next()).ToList();
            rest = ordered.Skip(half).OrderBy(_ => rng.Next()).ToList();
        }
        var list = new List<ContMatch>();
        for (var i = 0; i < seeded.Count && i < rest.Count; i++)
        {
            // the seeded club is at home in the second leg, as the draw usually gives it
            var legs = Math.Max(1, Math.Min(stage.Legs, dates.Count));
            if (legs == 1) list.Add(new ContMatch(0, 1, i, 1, dates[0], stage.Neutral ? rest[i] : seeded[i], stage.Neutral ? seeded[i] : rest[i]));
            else
            {
                list.Add(new ContMatch(0, 1, i, 1, dates[0], rest[i], seeded[i]));
                list.Add(new ContMatch(0, 2, i, 2, dates[1], seeded[i], rest[i]));
            }
        }
        return list;
    }

    /// <summary>A group stage's draw, for tests: <paramref name="pool"/> is best seed first, and <paramref name="small"/> are the teams for the smaller groups.</summary>
    public static List<ContMatch> GroupDraw(List<long> pool, StageDef stage, List<DateOnly> dates, Random rng, IReadOnlyList<long>? small = null,
                                            Func<long, List<long>, bool>? apart = null) =>
        GroupMatches(pool, stage, dates, rng, small, apart);

    /// <summary>
    /// Groups, drawn from pots: <paramref name="seeded"/> is the field best first, and each pot is
    /// the next as many teams as there are groups still to be given one, drawn one to a group —
    /// so every group has one of the best, one of the next and so on, rather than one group of
    /// the five weakest. The teams the file sends to the smaller groups (Euro qualifying's Nations
    /// League quarter-finalists) are spread over those first, best apart. <paramref name="apart"/>
    /// says when a team may not join a group as it stands (a second club of its association, a
    /// second national team of its confederation); a pot no draw can keep apart is drawn without it.
    /// </summary>
    static List<ContMatch> GroupMatches(List<long> seeded, StageDef stage, List<DateOnly> dates, Random rng,
                                        IReadOnlyList<long>? small = null, Func<long, List<long>, bool>? apart = null)
    {
        var groups = Math.Max(1, Math.Min(stage.Groups ?? 1, seeded.Count / 2));
        var buckets = Enumerable.Range(0, groups).Select(_ => new List<long>()).ToList();
        var big = seeded.Count % groups;
        var size = seeded.Count / groups;
        var meetings = Math.Max(1, stage.Meetings ?? 2);
        int Room(int g) => size + (g < big ? 1 : 0);
        var rest = seeded.ToList();
        // the named teams drawn into a bigger group: their rest days are put on the first match days (below)
        var over = new HashSet<long>();
        if (small is { Count: > 0 } && big > 0 && PotDraw(seeded, groups, big, small.ToHashSet(), apart, rng) is { } drawn)
        {
            for (var g = 0; g < groups; g++) buckets[g].AddRange(drawn[g]);
            over = drawn.Take(big).SelectMany(x => x).Where(small.Contains).ToHashSet();
            rest = [];
        }
        // pot by pot: the groups with the fewest teams and room left each take one of the next best
        while (rest.Count > 0)
        {
            var open = Enumerable.Range(0, groups).Where(g => buckets[g].Count < Room(g)).ToList();
            if (open.Count == 0) break;
            var fewest = open.Min(g => buckets[g].Count);
            open = open.Where(g => buckets[g].Count == fewest).ToList();
            var pot = rest.Take(open.Count).ToList();
            rest = rest.Skip(pot.Count).ToList();
            DrawPot(pot, open);
        }

        // One pot into as many groups: drawn at random, each team to a group none of whose teams
        // it must be kept apart from; tried again where the draw ran itself into a corner, and
        // drawn freely if it can't be done at all.
        void DrawPot(List<long> pot, List<int> open)
        {
            for (var attempt = 0; attempt < 200; attempt++)
            {
                var free = open.OrderBy(_ => rng.Next()).ToList();
                var into = new List<(long Team, int Group)>();
                foreach (var team in pot.OrderBy(_ => rng.Next()))
                {
                    var g = free.FindIndex(k => apart == null || attempt == 199 || !apart(team, buckets[k]));
                    if (g < 0) break;
                    into.Add((team, free[g]));
                    free.RemoveAt(g);
                }
                if (into.Count < pot.Count) continue;
                foreach (var (team, g) in into) buckets[g].Add(team);
                return;
            }
        }
        var most = buckets.Max(b => b.Count);
        var list = new List<ContMatch>();
        foreach (var (clubs, g) in buckets.Select((b, i) => (b, i)))
        {
            // a smaller group plays the last match days only, leaving the first free for what its
            // teams are busy with (Euro qualifying's four-team groups and the Nations League)
            IReadOnlyList<DateOnly> days = dates;
            if (small != null && clubs.Count < most)
            {
                var rounds = (clubs.Count % 2 == 0 ? clubs.Count - 1 : clubs.Count) * meetings;
                days = dates.Skip(Math.Max(0, dates.Count - rounds)).ToList();
            }
            // pot rivals: the other team of its pot twice, everybody else once (CareerGame.NextFormat)
            if (stage.PotRivals)
            {
                foreach (var f in PotRivalMatches(clubs, rng, dates))
                    list.Add(new ContMatch(g + 1, f.Round, 0, 1, f.Date, f.Home, f.Away));
                continue;
            }
            // a round robin, so every club of the group plays once on each match day — counting a
            // match at a time would put several of a club's matches on the same day and leave it
            // with nothing on another
            var fixtures = RoundRobin(clubs, meetings, rng, days).ToList();
            // a named team in a bigger group (no room in the smaller ones): the rounds it sits out
            // come first, so its first match days are free all the same — a group of five has two
            if (clubs.FirstOrDefault(over.Contains) is var busy && busy != 0)
            {
                var order = fixtures.Select(f => f.Round).Distinct()
                    .OrderBy(r => fixtures.Any(f => f.Round == r && (f.Home == busy || f.Away == busy)) ? 1 : 0).ThenBy(r => r).ToList();
                fixtures = fixtures.Select(f => { var i = order.IndexOf(f.Round); return f with { Round = i + 1, Date = days[i] }; })
                    .OrderBy(f => f.Round).ToList();
            }
            foreach (var f in fixtures)
                list.Add(new ContMatch(g + 1, f.Round, 0, 1, f.Date, f.Home, f.Away));
        }
        return list;
    }

    /// <summary>
    /// Groups of two sizes drawn as UEFA draws Euro qualifying: pots of as many teams as there are
    /// groups, from <paramref name="seeded"/> best first, each group taking one team of every pot;
    /// the last pot, of as many as there are bigger groups, only into those. The teams with other
    /// matches on the first match days (<paramref name="busy"/>: the Nations League's March) go in
    /// a smaller group, or one to a bigger group, which can rest a single team on both of its first
    /// two match days. Drawn at random, team by team, stepping back where a choice leaves the rest
    /// no way through. Null where it cannot be done (more busy teams than there is room for, or
    /// pots that do not fit the groups): the ordinary draw is made instead.
    /// </summary>
    internal static List<List<long>>? PotDraw(List<long> seeded, int groups, int big, IReadOnlySet<long> busy,
                                              Func<long, List<long>, bool>? apart, Random rng)
    {
        var size = seeded.Count / groups;
        if (big <= 0 || size < 2 || seeded.Count != size * groups + big) return null;
        var pots = Enumerable.Range(0, size + 1).Select(p => seeded.Skip(p * groups).Take(groups).ToList()).ToList();
        var busyCount = seeded.Count(busy.Contains);
        if (busyCount > (groups - big) * size + big) return null;
        var buckets = Enumerable.Range(0, groups).Select(_ => new List<long>()).ToList();
        // the order the teams are drawn in: pot by pot, each pot shuffled
        var order = pots.SelectMany((pot, p) => pot.OrderBy(_ => rng.Next()).Select(t => (Team: t, Pot: p))).ToList();
        var steps = 0;

        bool Fits(long team, int pot, int g, bool keepApart) =>
            buckets[g].Count == pot                                  // one of every pot, in turn
            && (pot < size || g < big)                               // the last pot only into the bigger groups
            && (!busy.Contains(team) || g >= big || !buckets[g].Any(busy.Contains))
            && (!keepApart || apart == null || !apart(team, buckets[g]));

        // whether the busy teams still to come can all be placed: pot by pot, those a smaller group
        // has no place left for need a bigger group of their own, with no busy team yet and room
        // in that pot
        bool Room(int from)
        {
            var left = new int[pots.Count];
            for (var i = from; i < order.Count; i++) if (busy.Contains(order[i].Team)) left[order[i].Pot]++;
            var spare = Enumerable.Range(0, big).Where(g => !buckets[g].Any(busy.Contains)).ToList();
            var need = 0;
            for (var p = 0; p < pots.Count; p++)
            {
                if (left[p] == 0) continue;
                var smallFree = p >= size ? 0 : Enumerable.Range(big, groups - big).Count(g => buckets[g].Count <= p);
                var over = Math.Max(0, left[p] - smallFree);
                if (over > spare.Count(g => buckets[g].Count <= p)) return false;
                need += over;
            }
            return need <= spare.Count;
        }

        bool Place(int i, bool keepApart)
        {
            if (i == order.Count) return true;
            if (++steps > 200_000) return false;
            var (team, pot) = order[i];
            foreach (var g in Enumerable.Range(0, groups).OrderBy(_ => rng.Next()))
            {
                if (!Fits(team, pot, g, keepApart)) continue;
                buckets[g].Add(team);
                if (Room(i + 1) && Place(i + 1, keepApart)) return true;
                buckets[g].RemoveAt(buckets[g].Count - 1);
            }
            return false;
        }

        if (Place(0, true)) return buckets;
        foreach (var b in buckets) b.Clear();
        steps = 0;
        return apart != null && Place(0, false) ? buckets : null;
    }

    /// <summary>
    /// A group stage's field, best seed first, for its pots. National teams by the world ranking
    /// (the Copa América's guests from CONCACAF among the hosts' own), or a Nations League's own
    /// ranking where the file says (seed_from). Clubs by their confederation's club ranking where
    /// it keeps one (UEFA's and CAF's coefficients as the career counts them, CONMEBOL's and
    /// CONCACAF's as published), the Club World Cup's by strength, and otherwise (the AFC, which
    /// ranks only associations) by their association's rank and their place in it
    /// (<see cref="ColumnSeeding"/>). The holder first where the file puts it in pot one.
    /// </summary>
    List<long> GroupSeeding(BodyStructure body, CompetitionDef competition, StageDef stage, int edition, List<long> pool)
    {
        List<long> order;
        if (competition.Kind == "national_team")
        {
            var rank = WorldNationalRanking().Select((t, i) => (t, i)).ToDictionary(x => x.t, x => x.i);
            order = pool.OrderBy(t => rank.GetValueOrDefault(t, int.MaxValue)).ToList();
            // pots by a Nations League's ranking (Euro qualifying), the rest after it as they were
            if (stage.SeedFrom is { Length: > 0 } from && TierRanking(body, competition, from, edition) is { Count: > 0 } ranked)
            {
                var inPool = pool.ToHashSet();
                var first = ranked.Where(inPool.Contains).ToList();
                order = first.Concat(order.Except(first)).ToList();
            }
        }
        else
        {
            var columns = ColumnSeeding(body, competition, stage, edition, pool).Select(x => x.Club).ToList();
            if (body.Kind == "world")
            {
                var strengths = Strengths(pool);
                order = pool.OrderByDescending(c => strengths.GetValueOrDefault(c, DefaultStrength)).ThenBy(c => c).ToList();
            }
            else if (ClubRankingOrder(body, edition) is { Count: > 0 } clubs)
            {
                var at = clubs.Select((c, i) => (c, i)).GroupBy(x => x.c).ToDictionary(g => g.Key, g => g.First().i);
                var column = columns.Select((c, i) => (c, i)).ToDictionary(x => x.c, x => x.i);
                // a club the ranking does not have comes after those it does, as its association places it
                order = pool.OrderBy(c => at.TryGetValue(c, out var i) ? i : int.MaxValue)
                    .ThenBy(c => column.GetValueOrDefault(c, int.MaxValue)).ToList();
            }
            else order = columns;
            if (stage.DrawRules.Contains("holder_pot_one") && competition.Entry.Holders.Count > 0
                && HolderOf(competition.Entry.Holders[0].Of, edition) is { } holder && order.Remove(holder))
                order.Insert(0, holder);
        }
        // anybody the seeding missed goes last, strongest first
        var missing = pool.Except(order).ToList();
        if (missing.Count > 0)
            order.AddRange(Strengths(missing).OrderByDescending(x => x.Value).Select(x => x.Key));
        return order.Where(pool.Contains).ToList();
    }

    /// <summary>Every national team, best of the world ranking first.</summary>
    List<long> WorldNationalRanking() => _conn.Rows<long>("""
        SELECT c.id FROM club c LEFT JOIN career_nation_rating r ON r.club_id = c.id
        WHERE c.kind = @kind ORDER BY coalesce(r.points, 0) DESC, c.name
        """, new { kind = FootballLifeModing.Domain.Schema.Schemas.ClubKindNation });

    /// <summary>
    /// A body's clubs by its club ranking as an edition begins, best first: the career's own count
    /// where it keeps one (UEFA, CAF), else the file's published table. Empty without one.
    /// </summary>
    List<long> ClubRankingOrder(BodyStructure body, int edition)
    {
        var live = ClubCoefficientsBefore(body, edition);
        if (live.Count > 0) return live.OrderByDescending(x => x.Value).Select(x => x.Key).ToList();
        if (body.Rankings.FirstOrDefault(r => r.Of == "club" && r.Table.Count > 0) is not { } def) return [];
        var (_, clubs, ranked) = PublishedClubs(body, def);
        return ranked.Select(r => clubs.GetValueOrDefault(r.Row)).OfType<long>().Distinct().ToList();
    }

    /// <summary>
    /// The overall ranking of a tiered competition of the body (the Nations League), in the
    /// edition that goes with <paramref name="edition"/> of <paramref name="competition"/>: league
    /// by league, best first, then group position, points, goal difference and goals scored —
    /// from the league phase alone, as UEFA's interim ranking that seeds Euro qualifying. Russia,
    /// in League D, comes in League D by its results there. Empty when that edition was not played.
    /// </summary>
    internal List<long> TierRanking(BodyStructure body, CompetitionDef competition, string from, int edition)
    {
        if (body.Competitions.FirstOrDefault(c => c.Id == from) is not { } other) return [];
        var at = edition + (YearOf(other) - YearOf(competition) ?? 0);
        // the leagues of the format that edition was played in (CareerGame.NextFormat)
        var played = FormatOf(other, at);
        var ranked = new List<long>();
        foreach (var tier in TiersOf(played))
            ranked.AddRange(ContinentalStandings(at, other.Id, tier)
                .OrderBy(r => r.Position).ThenByDescending(r => r.Points)
                .ThenByDescending(r => r.GoalsFor - r.GoalsAgainst).ThenByDescending(r => r.GoalsFor)
                .Select(r => r.ClubId).Where(t => !ranked.Contains(t)));
        return ranked;
    }

    /// <summary>
    /// The associations UEFA does not draw together, for political reasons, where a stage's draw
    /// rules say banned_pairs. The body file has no list of its own (it notes them under verify),
    /// so it is UEFA's long-standing one.
    /// </summary>
    static readonly HashSet<(string, string)> BannedPairs = new[]
    {
        ("RUS", "UKR"), ("KVX", "SRB"), ("KVX", "BIH"), ("KVX", "RUS"), ("ARM", "AZE"), ("GIB", "ESP"), ("BLR", "UKR"),
    }.SelectMany(p => new[] { p, (p.Item2, p.Item1) }).ToHashSet();

    static bool BannedPair(string a, string b) => BannedPairs.Contains((a, b));

    /// <summary>A club's association, for a draw that keeps associations apart; null for a stage whose rules don't.</summary>
    Func<long, string?>? AssociationOf(StageDef stage)
    {
        if (!stage.DrawRules.Any(r => r is "same_association_apart" or "same_association_apart_if_possible" or "max_two_per_association"))
            return null;
        var codes = ClubNations();
        return club => codes.TryGetValue(club, out var code) ? code : null;
    }

    /// <summary>
    /// Who may not join a group as it stands, by the stage's draw rules: a second club of one
    /// association (same_association_apart, or a third with max_two_per_association), or a second
    /// national team of one confederation (confederations_apart; UEFA's may have two, as at the
    /// World Cup). Null when the stage keeps nobody apart.
    /// </summary>
    Func<long, List<long>, bool>? GroupApart(BodyStructure body, CompetitionDef competition, StageDef stage)
    {
        var rules = stage.DrawRules;
        var codes = ClubNations();
        // a second team of one confederation (two for UEFA): national teams at the World Cup,
        // clubs at the Club World Cup
        Func<long, List<long>, bool>? confederations = null;
        if (rules.Contains("confederations_apart"))
        {
            var conf = _conn.Rows<(long Team, long Conf)>("""
                SELECT c.id, coalesce(n.confederation, 0) FROM club c JOIN nation n ON n.id = c.nation_id
                """).ToDictionary(x => x.Team, x => x.Conf);
            var uefa = Array.IndexOf(FootballLifeModing.Domain.Schema.Schemas.Confederations, "UEFA");
            confederations = (team, group) =>
            {
                var mine = conf.GetValueOrDefault(team);
                return mine > 0 && group.Count(o => conf.GetValueOrDefault(o) == mine) >= (mine == uefa ? 2 : 1);
            };
        }
        // associations UEFA does not draw together, national teams as much as clubs
        var banned = rules.Contains("banned_pairs");
        var most = competition.Kind == "national_team" ? 0
            : rules.Contains("same_association_apart") || rules.Contains("same_association_apart_if_possible") ? 1
            : rules.Contains("max_two_per_association") ? 2 : 0;
        if (confederations == null && most == 0 && !banned) return null;
        return (team, group) =>
            (confederations != null && confederations(team, group))
            || (codes.GetValueOrDefault(team) is { } code
                && ((most > 0 && group.Count(o => codes.GetValueOrDefault(o) == code) >= most)
                    || (banned && group.Any(o => codes.GetValueOrDefault(o) is { } other && BannedPair(code, other)))));
    }

    /// <summary>
    /// The groups the file sets for its own edition (<see cref="StageDef.FirstGroups"/>), as teams
    /// of the pool; a team of the pool the file names nowhere joins the smallest group. Null when
    /// the stage sets none or this is a later edition, which is drawn.
    /// </summary>
    List<List<long>>? FirstGroupsOf(CompetitionDef competition, StageDef stage, int edition, List<long> pool)
    {
        if (stage.FirstGroups.Count == 0 || YearOf(competition) != edition) return null;
        var byCode = _conn.Rows<(long Team, string Code)>("""
                SELECT c.id, n.code FROM club c JOIN nation n ON n.id = c.nation_id WHERE c.kind = @kind AND n.code IS NOT NULL
                """, new { kind = FootballLifeModing.Domain.Schema.Schemas.ClubKindNation })
            .ToDictionary(x => x.Code, x => x.Team, StringComparer.OrdinalIgnoreCase);
        var inPool = pool.ToHashSet();
        var groups = stage.FirstGroups
            .Select(g => g.Select(code => byCode.TryGetValue(code, out var t) ? t : 0).Where(inPool.Contains).Distinct().ToList())
            .ToList();
        var named = groups.SelectMany(g => g).ToHashSet();
        foreach (var team in pool.Where(t => !named.Contains(t)))
            groups.OrderBy(g => g.Count).First().Add(team);
        return groups;
    }

    static List<ContMatch> FixedGroupMatches(List<List<long>> groups, StageDef stage, List<DateOnly> dates, Random rng)
    {
        var meetings = Math.Max(1, stage.Meetings ?? 2);
        var list = new List<ContMatch>();
        foreach (var (clubs, g) in groups.Select((b, i) => (b, i)))
            foreach (var f in RoundRobin(clubs, meetings, rng, dates))
                list.Add(new ContMatch(g + 1, f.Round, 0, 1, f.Date, f.Home, f.Away));
        return list;
    }

    /// <summary>
    /// The teams a group stage puts in its smaller groups (<see cref="StageDef.SmallGroups"/>):
    /// those entered in the named stages of another competition of the body, in the edition that
    /// goes with this one. Null when the stage names none.
    /// </summary>
    /// They come in the order the file names the stages, and that is the order they are given the
    /// smaller groups' places when there are more of them than places (Euro qualifying with Russia
    /// back has five groups of four for 24 teams): the Nations League quarter-finalists, who also
    /// play the Finals in June, first.
    IReadOnlyList<long>? SmallGroupTeams(BodyStructure body, CompetitionDef competition, StageDef stage, int edition)
    {
        if (stage.SmallGroups is not { } small) return null;
        var other = body.Competitions.FirstOrDefault(c => c.Id == small.Competition);
        if (other == null) return null;
        var at = small.YearsBefore is { } back ? edition - back : edition + (YearOf(other) - YearOf(competition) ?? 0);
        return small.AllStages().SelectMany(s => _conn.Rows<long>(
                "SELECT club_id FROM career_cont_entry WHERE edition = @at AND competition = @c AND stage = @s",
                new { at, c = other.Id, s }))
            .Distinct().ToList();
    }

    /// <summary>
    /// A competition named by id, of this body, or "body/competition" for another body's (the Copa
    /// América's guests come from CONCACAF's Nations League).
    /// </summary>
    (BodyStructure Body, CompetitionDef Competition)? CompetitionOf(BodyStructure body, string reference)
    {
        var slash = reference.IndexOf('/');
        var owner = slash < 0 ? body : Bodies().FirstOrDefault(b => string.Equals(b.Id, reference[..slash], StringComparison.OrdinalIgnoreCase));
        var id = slash < 0 ? reference : reference[(slash + 1)..];
        return owner?.Competitions.FirstOrDefault(c => c.Id == id) is { } found ? (owner, found) : null;
    }

    /// <summary>
    /// Fills the places of a stage another competition's results give out (<see cref="ExtraPlaces.From"/>),
    /// when the stage is drawn: the best of its named stages, in the order given and then by points,
    /// goal difference and goals, who are not in the stage yet nor already through to where it
    /// leads; then its fallback stages; then the body's ranking. The Euro play-offs take the
    /// Nations League group winners who did not qualify, best-ranked first.
    /// </summary>
    void FillExtraPlaces(BodyStructure body, CompetitionDef competition, StageDef stage, int edition)
    {
        var extras = competition.Entry.Extra.Where(x => x.Stage == stage.Id && x.From is { Length: > 0 } && x.Count > 0).ToList();
        if (extras.Count == 0) return;
        var through = AlreadyThrough(body, competition, stage, edition);
        // and those in the stages of this competition it leads to
        var ahead = stage.Out.Select(f => f.To).Where(to => competition.Stages.Any(st => st.Id == to)).ToList();
        if (ahead.Count > 0)
            through.UnionWith(_conn.Rows<long>(
                "SELECT club_id FROM career_cont_entry WHERE edition = @edition AND competition = @competition AND stage IN @ahead",
                new { edition, competition = competition.Id, ahead }));
        var inStage = _conn.Rows<long>(
            "SELECT club_id FROM career_cont_entry WHERE edition = @edition AND competition = @competition AND stage = @stage",
            new { edition, competition = competition.Id, stage = stage.Id }).ToHashSet();
        var rows = new List<object>();
        foreach (var x in extras)
        {
            if (CompetitionOf(body, x.From!) is not { } source) continue;
            var (fromBody, from) = source;
            var at = x.YearsBefore is { } back ? edition - back : edition + (YearOf(from) - YearOf(competition) ?? 0);
            var first = x.Places.Count > 0 ? x.Places[0] : 1;
            var last = x.Places.Count > 1 ? x.Places[^1] : first;
            // the last resort is the ranking of the body the places come from: the Copa América's
            // guests are CONCACAF's best when no Nations League has been played yet
            var order = NationalTeamsOf(fromBody);
            var rank = order.Select((t, i) => (t, i)).ToDictionary(p => p.t, p => p.i);
            // the named stages in the order given, each by points; the fallback stages by points
            // or, where the file says so, by the national-team ranking (UEFA's League D winners)
            IEnumerable<long> Ranked(IEnumerable<string> stages, bool byRanking) => stages.SelectMany(st =>
            {
                var rows = ContinentalStandings(at, from.Id, st).Where(r => r.Position >= first && r.Position <= last);
                return byRanking
                    ? rows.OrderBy(r => rank.GetValueOrDefault(r.ClubId, int.MaxValue)).Select(r => r.ClubId)
                    : rows.OrderByDescending(r => r.Points).ThenByDescending(r => r.GoalsFor - r.GoalsAgainst)
                        .ThenByDescending(r => r.GoalsFor).Select(r => r.ClubId);
            });
            var taken = 0;
            foreach (var team in Ranked(x.Stages, false).Concat(Ranked(x.Fallback, x.FallbackBy == "ranking")).Concat(order))
            {
                if (taken >= x.Count) break;
                if (through.Contains(team) || !inStage.Add(team)) continue;
                rows.Add(new { edition, competition = competition.Id, stage = stage.Id, club = team });
                taken++;
            }
        }
        if (rows.Count == 0) return;
        _conn.Execute(
            "INSERT OR IGNORE INTO career_cont_entry (edition, competition, stage, club_id) VALUES (@edition, @competition, @stage, @club)",
            rows);
    }

    /// <summary>
    /// A league phase: one table, in which each club plays a set number of the others, half of them
    /// at home (UEFA's Swiss model). Drawn by pots where the file says so: <paramref name="seeded"/>
    /// is the field best first, cut into the stage's pots, and each club meets the same number from
    /// every pot — two of each of four in the Champions League, one of each of six in the
    /// Conference League. <paramref name="country"/> keeps a club from meeting its own association
    /// and from meeting more than two of any other, and <paramref name="banned"/> keeps apart the
    /// associations that may not be drawn together. A field the pots don't divide (one short, as a
    /// career's first editions can be) is drawn as before, from a round robin over the shuffled field.
    /// </summary>
    public static List<ContMatch> LeaguePhaseDraw(List<long> seeded, StageDef stage, List<DateOnly> dates, Random rng,
                                                  Func<long, string?>? country = null, Func<string, string, bool>? banned = null) =>
        LeaguePhaseMatches(seeded, stage, dates, rng, country, banned);

    static List<ContMatch> LeaguePhaseMatches(List<long> seeded, StageDef stage, List<DateOnly> dates, Random rng,
                                              Func<long, string?>? country = null, Func<string, string, bool>? banned = null)
    {
        var want = Math.Clamp(stage.Matches ?? 6, 1, Math.Max(1, seeded.Count - 1));
        var pots = stage.Pots ?? 0;
        if (stage.Draw == "pots" && pots > 1 && seeded.Count % pots == 0 && want % pots == 0 && want % 2 == 0)
            for (var attempt = 0; attempt < 20; attempt++)
            {
                if (PotOpponents(seeded, pots, want / pots, rng, country, banned) is not { } pairs) break;
                if (InRounds(pairs, want, rng) is not { } rounds) continue;
                var homes = HomeAndAway(pairs);
                return rounds.SelectMany((round, r) => round.Select(e =>
                {
                    var (home, away) = homes.Contains((e.A, e.B)) ? (e.A, e.B) : (e.B, e.A);
                    return new ContMatch(0, r + 1, 0, 1, dates[Math.Min(r, dates.Count - 1)], home, away);
                })).ToList();
            }
        // a field the pots don't divide (a club short or over) is drawn the old way, from a round
        // robin over a shuffled field, the shuffle then mended — two clubs change places in it when
        // that breaks no more of the association rules — until it breaks none or time is up
        var order = seeded.OrderBy(_ => rng.Next()).ToList();
        var kept = ShuffledLeague(order, want, dates);
        var keptScore = RuleScore(kept.Select(m => (m.Home, m.Away)).ToList(), country, banned);
        for (var step = 0; step < 20000 && keptScore > 0; step++)
        {
            var (x, y) = (rng.Next(order.Count), rng.Next(order.Count));
            if (x == y) continue;
            (order[x], order[y]) = (order[y], order[x]);
            var drawn = ShuffledLeague(order, want, dates);
            var score = RuleScore(drawn.Select(m => (m.Home, m.Away)).ToList(), country, banned);
            if (score <= keptScore) (kept, keptScore) = (drawn, score);
            else (order[x], order[y]) = (order[y], order[x]);
        }
        return kept;
    }

    /// <summary>
    /// Who meets whom: every club <paramref name="perPot"/> opponents from each pot, its own
    /// included, none twice. Each pair of pots is joined in a ring (club x of one meets clubs x,
    /// x+1, … of the other) and each pot in a ring of itself, over an order drawn afresh each try;
    /// the try that breaks the fewest of the association rules is kept, the first that breaks none
    /// at once. Null when the pots are too small for the number asked.
    /// </summary>
    static List<(long A, long B)>? PotOpponents(List<long> seeded, int pots, int perPot, Random rng,
                                                Func<long, string?>? country, Func<string, string, bool>? banned)
    {
        var size = seeded.Count / pots;
        // a club's opponents from its own pot: a ring of it, so the pot must hold that many others
        if (perPot >= size || (perPot % 2 == 1 && size % 2 == 1)) return null;
        List<(long, long)>? best = null;
        var bestScore = int.MaxValue;
        // a few fresh starts, each a random draw mended step by step: two clubs of a pot change
        // places, or two pots' rings turn; a change is kept when it breaks no more of the rules than
        // before, and now and then when it breaks one more, so the mending doesn't stall
        for (var start = 0; start < 8 && bestScore > 0; start++)
        {
            var order = Enumerable.Range(0, pots)
                .Select(p => seeded.Skip(p * size).Take(size).OrderBy(_ => rng.Next()).ToList()).ToList();
            var shifts = new int[pots, pots];
            for (var i = 0; i < pots; i++)
                for (var j = i + 1; j < pots; j++) shifts[i, j] = rng.Next(size);

            List<(long, long)> Build()
            {
                var pairs = new List<(long, long)>();
                for (var i = 0; i < pots; i++)
                {
                    // its own pot: offsets 1, 2, … each give every club one more opponent either
                    // side, and half way round gives one more where the number is odd
                    for (var d = 1; d <= perPot / 2; d++)
                        for (var x = 0; x < size; x++) pairs.Add((order[i][x], order[i][(x + d) % size]));
                    if (perPot % 2 == 1)
                        for (var x = 0; x < size / 2; x++) pairs.Add((order[i][x], order[i][x + size / 2]));
                    // every pot after it: the next perPot clubs round the other pot's ring
                    for (var j = i + 1; j < pots; j++)
                        for (var x = 0; x < size; x++)
                            for (var t = 0; t < perPot; t++) pairs.Add((order[i][x], order[j][(x + t + shifts[i, j]) % size]));
                }
                return pairs;
            }

            var current = Build();
            var score = RuleScore(current, country, banned);
            if (score < bestScore) (best, bestScore) = (current, score);
            for (var step = 0; step < 15000 && bestScore > 0; step++)
            {
                var p = rng.Next(pots);
                Action undo;
                if (rng.Next(4) == 0 && pots > 1)
                {
                    var q = rng.Next(pots - 1);
                    var (i, j) = p <= q ? (p, q + 1) : (q + 1, p);
                    var was = shifts[i, j];
                    shifts[i, j] = rng.Next(size);
                    undo = () => shifts[i, j] = was;
                }
                else
                {
                    var (x, y) = (rng.Next(size), rng.Next(size));
                    if (x == y) continue;
                    (order[p][x], order[p][y]) = (order[p][y], order[p][x]);
                    undo = () => (order[p][x], order[p][y]) = (order[p][y], order[p][x]);
                }
                var tried = Build();
                var now = RuleScore(tried, country, banned);
                if (now <= score || (now <= score + 1 && rng.Next(50) == 0))
                {
                    (current, score) = (tried, now);
                    if (score < bestScore) (best, bestScore) = (current, score);
                }
                else undo();
            }
        }
        return best;
    }

    /// <summary>How badly a draw breaks the association rules: a club against its own association or a banned one counts heavily, a third opponent of one association lightly.</summary>
    static int RuleScore(List<(long A, long B)> pairs, Func<long, string?>? country, Func<string, string, bool>? banned)
    {
        if (country == null) return 0;
        var score = 0;
        var met = new Dictionary<(long, string), int>();
        foreach (var (a, b) in pairs)
        {
            var (ca, cb) = (country(a), country(b));
            if (ca == null || cb == null) continue;
            if (ca == cb || banned?.Invoke(ca, cb) == true) score += 100;
            met[(a, cb)] = met.GetValueOrDefault((a, cb)) + 1;
            met[(b, ca)] = met.GetValueOrDefault((b, ca)) + 1;
        }
        return score + met.Values.Sum(n => Math.Max(0, n - 2));
    }

    /// <summary>
    /// The matches laid out over the match days, every club once on each: an edge colouring of the
    /// draw, each colour a match day, coloured one match at a time and mended by swapping two match
    /// days along a chain where a match finds no day free for both its clubs. Null when it can't
    /// be done in the days there are.
    /// </summary>
    static List<List<(long A, long B)>>? InRounds(List<(long A, long B)> pairs, int days, Random rng)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            // at[club][day]: who the club plays that day, if anybody
            var at = new Dictionary<long, long?[]>();
            long?[] Of(long club) => at.TryGetValue(club, out var d) ? d : at[club] = new long?[days];
            var failed = false;

            // the chain from `start` on day x, then y, x, …: its days swapped, unless it runs into
            // `avoid`, whose free day x it would take
            bool Swap(long start, long avoid, int x, int y)
            {
                var chain = new List<(long, long, int)>();
                var cur = start;
                var col = x;
                while (Of(cur)[col] is { } next)
                {
                    if (next == avoid || chain.Count > pairs.Count) return false;
                    chain.Add((cur, next, col));
                    cur = next;
                    col = col == x ? y : x;
                }
                if (cur == avoid) return false;
                foreach (var (p, q, c) in chain) { Of(p)[c] = null; Of(q)[c] = null; }
                foreach (var (p, q, c) in chain)
                {
                    var other = c == x ? y : x;
                    Of(p)[other] = q;
                    Of(q)[other] = p;
                }
                return Of(start)[x] == null && Of(avoid)[x] == null;
            }
            foreach (var (a, b) in pairs.OrderBy(_ => rng.Next()))
            {
                var da = Of(a);
                var db = Of(b);
                var both = Enumerable.Range(0, days).Where(d => da[d] == null && db[d] == null).ToList();
                int day;
                if (both.Count > 0) day = both[rng.Next(both.Count)];
                else
                {
                    // no day free for both: swap two days along the chain of matches that starts at
                    // one club, which frees a day there without touching the other — tried for every
                    // pair of days free at one club or the other, from either end
                    day = -1;
                    var freeA = Enumerable.Range(0, days).Where(d => da[d] == null).ToList();
                    var freeB = Enumerable.Range(0, days).Where(d => db[d] == null).ToList();
                    foreach (var (from, to, x, y) in freeA.SelectMany(fa => freeB.Select(fb => (b, a, fa, fb)))
                                 .Concat(freeB.SelectMany(fb => freeA.Select(fa => (a, b, fb, fa)))))
                    {
                        // `from` plays on day x and is free on y; `to` is free on x
                        if (Swap(from, to, x, y)) { day = x; break; }
                    }
                    if (day < 0) { failed = true; break; }
                }
                da[day] = b;
                db[day] = a;
            }
            if (failed) continue;
            var rounds = Enumerable.Range(0, days).Select(_ => new List<(long, long)>()).ToList();
            foreach (var (club, row) in at)
                for (var d = 0; d < days; d++)
                    if (row[d] is { } other && club < other) rounds[d].Add((club, other));
            if (rounds.Sum(r => r.Count) == pairs.Count) return rounds;
        }
        return null;
    }

    /// <summary>
    /// Who is at home in each match: the draw walked round in circuits, each match oriented the
    /// way the walk goes, so every club is at home in exactly half its matches.
    /// </summary>
    static HashSet<(long Home, long Away)> HomeAndAway(List<(long A, long B)> pairs)
    {
        var left = new Dictionary<long, List<(long To, int Edge)>>();
        for (var i = 0; i < pairs.Count; i++)
        {
            var (a, b) = pairs[i];
            (left.TryGetValue(a, out var la) ? la : left[a] = []).Add((b, i));
            (left.TryGetValue(b, out var lb) ? lb : left[b] = []).Add((a, i));
        }
        var used = new bool[pairs.Count];
        var homes = new HashSet<(long, long)>();
        foreach (var start in left.Keys.ToList())
        {
            var cur = start;
            while (true)
            {
                var list = left[cur];
                while (list.Count > 0 && used[list[^1].Edge]) list.RemoveAt(list.Count - 1);
                if (list.Count == 0) break;
                var (to, edge) = list[^1];
                list.RemoveAt(list.Count - 1);
                used[edge] = true;
                homes.Add((cur, to));
                cur = to;
            }
        }
        return homes;
    }

    /// <summary>The old league phase: the first rounds of a round robin over the field in the order given.</summary>
    /// <summary>
    /// A league phase of two leagues whose clubs meet only the other's (cross_league: the Leagues
    /// Cup's MLS and Liga MX). Each round pairs every club of the smaller side with a club of the
    /// other, a different one each round; whoever has been at home less often is at home. Each
    /// league is its own table (<see cref="ContinentalStandings"/>). A field that isn't two leagues
    /// is drawn as any league phase.
    /// </summary>
    public static List<ContMatch> CrossLeagueMatches(List<long> pool, StageDef stage, List<DateOnly> dates, Random rng,
                                                     Func<long, string?> league)
    {
        var sides = pool.GroupBy(c => league(c) ?? "").OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.Ordinal)
            .Select(g => g.OrderBy(_ => rng.Next()).ToList()).ToList();
        if (sides.Count != 2) return LeaguePhaseMatches(pool, stage, dates, rng);
        var (big, small) = (sides[0], sides[1]);
        var want = Math.Clamp(stage.Matches ?? 3, 1, big.Count);
        var shift = rng.Next(big.Count);
        var homes = pool.ToDictionary(c => c, _ => 0);
        var list = new List<ContMatch>();
        for (var round = 0; round < want; round++)
            for (var i = 0; i < small.Count; i++)
            {
                var (a, b) = (small[i], big[(i + round + shift) % big.Count]);
                var home = homes[a] < homes[b] || (homes[a] == homes[b] && (i + round) % 2 == 0) ? a : b;
                var away = home == a ? b : a;
                homes[home]++;
                list.Add(new ContMatch(0, round + 1, 0, 1, dates[Math.Min(round, dates.Count - 1)], home, away));
            }
        return list;
    }

    /// <summary>
    /// For a cross_league stage, each club's table: 1 for the first association its competition's
    /// entry names, 2 for the next — Liga MX's and MLS's in the Leagues Cup. Null for any other stage.
    /// </summary>
    Func<long, int>? LeagueTables(string competition, string stage)
    {
        var def = ContinentalCompetitions().Select(x => x.Competition).FirstOrDefault(c => c.Id == competition);
        if (def?.Stages.FirstOrDefault(s => s.Id == stage) is not { } st || !st.DrawRules.Contains("cross_league")) return null;
        var order = def.Entry.Rows.SelectMany(r => r.Members).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var codes = ClubNations();
        return club => codes.TryGetValue(club, out var code) && order.FindIndex(m => m.Equals(code, StringComparison.OrdinalIgnoreCase)) is >= 0 and var i
            ? i + 1 : order.Count + 1;
    }

    static List<ContMatch> ShuffledLeague(List<long> pool, int want, List<DateOnly> dates)
    {
        var teams = pool.Select(c => (long?)c).ToList();
        if (teams.Count % 2 == 1) teams.Add(null);          // a bye, for an odd field
        var n = teams.Count;
        want = Math.Clamp(want, 1, n - 1);
        var homes = pool.ToDictionary(p => p, _ => 0);
        var list = new List<ContMatch>();
        for (var round = 0; round < want; round++)
        {
            for (var i = 0; i < n / 2; i++)
            {
                var a = teams[i];
                var b = teams[n - 1 - i];
                if (a == null || b == null) continue;
                // whoever has been at home less often takes the home match
                var home = homes[a.Value] <= homes[b.Value] ? a.Value : b.Value;
                var away = home == a.Value ? b.Value : a.Value;
                homes[home]++;
                list.Add(new ContMatch(0, round + 1, 0, 1, dates[Math.Min(round, dates.Count - 1)], home, away));
            }
            // keep the first team fixed, turn the others one place
            var last = teams[n - 1];
            teams.RemoveAt(n - 1);
            teams.Insert(1, last);
        }
        return list;
    }

    /// <summary>
    /// A European night of your own is a match you play, like your league and cup matches: it
    /// goes into the fixture list with no score, and the stage waits for it
    /// (<see cref="SettleContinentalMatch"/>).
    /// </summary>
    /// <summary>
    /// The season of yours a match is filed under on your fixture list, from its date: this one,
    /// or the next once that has begun — a qualifier drawn in June for September is next season's.
    /// Reads <c>m.date</c>, <c>@season</c> and <c>@nextOpens</c> (<see cref="YourSeasonOpens"/>).
    /// </summary>
    const string SeasonOfMatch = "CASE WHEN m.date >= @nextOpens THEN @season + 1 ELSE @season END";

    void ScheduleYourNights(int edition, string competition, string stage)
    {
        var c = Current;
        if (c == null) return;
        // a country's qualifiers and its tournament are continental competitions too, so the
        // country you manage plays its matches the same way your club plays its European nights
        // — and only a club you are actually running: between jobs, or before your first one
        // begins, its European nights are the world's to play like anybody else's
        foreach (var side in new[] { MyClub(c), c.NationClubId }.OfType<long>())
            _conn.Execute($"""
                INSERT INTO fixture (season, competition_id, round, date, home_club_id, away_club_id, cup, cup_round, cont_match_id, leg)
                SELECT {SeasonOfMatch}, NULL, m.matchday, m.date, m.home_club_id, m.away_club_id, m.competition, m.stage, m.id, m.leg
                FROM career_cont_match m
                WHERE m.edition = @edition AND m.competition = @competition AND m.stage = @stage
                  AND (m.home_club_id = @club OR m.away_club_id = @club)
                  AND m.id NOT IN (SELECT cont_match_id FROM fixture WHERE cont_match_id IS NOT NULL)
                """, new { season = c.Season, nextOpens = Iso(YourSeasonOpens(c, c.SeasonYear + 1)), edition, competition, stage, club = side });
    }

    /// <summary>
    /// A European night of yours once you have played it: the score goes into the match, and a
    /// stage with nothing left to play is settled the way it would have been anyway.
    /// </summary>
    void SettleContinentalMatch(long fixtureId)
    {
        var f = _conn.Rows<(long? Match, long? Hg, long? Ag, long? PensHome, long? PensAway)>(
            "SELECT cont_match_id, home_goals, away_goals, pens_home, pens_away FROM fixture WHERE id = @fixtureId",
            new { fixtureId }).FirstOrDefault();
        if (f.Match is not { } id || f.Hg is not { } hg || f.Ag is not { } ag) return;
        _conn.Execute("""
            UPDATE career_cont_match SET home_goals = @hg, away_goals = @ag, pens_home = @ph, pens_away = @pa WHERE id = @id
            """, new { id, hg, ag, ph = f.PensHome, pa = f.PensAway });
        var m = _conn.Rows<(long Edition, string Competition, string Stage)>(
            "SELECT edition, competition, stage FROM career_cont_match WHERE id = @id", new { id }).First();
        if (StageFinished((int)m.Edition, m.Competition, m.Stage)) FinishStage((int)m.Edition, m.Competition, m.Stage);
    }

    /// <summary>Plays every continental match of the day, then moves on any stage that is finished.</summary>
    int PlayContinentalMatches(DateOnly day)
    {
        var matches = _conn.Rows<(long Id, long Edition, string Competition, string Stage, long Home, long Away)>("""
            SELECT id, edition, competition, stage, home_club_id, away_club_id FROM career_cont_match
            WHERE date = @day AND home_goals IS NULL
              AND id NOT IN (SELECT cont_match_id FROM fixture WHERE cont_match_id IS NOT NULL)
            """, new { day = Iso(day) });
        if (matches.Count == 0) return 0;
        // a knockout tie's last leg is played under the stage's rule for a level tie, with the
        // first leg counted in: extra time and the shoot-out happen on the pitch, as in yours.
        // Legs of one day never belong to the same tie, so each reads only earlier days' legs.
        var c = Require();
        var squads = SquadsOf(matches.SelectMany(m => new[] { m.Home, m.Away }), day);
        var games = matches.Select(m => new WorldGame(m.Home, m.Away, Seeded.Rng(c.Seed, 52, m.Id), ContinentalRules(m.Id),
            Neutral: NeutralGround(m.Competition, m.Stage, day))).ToList();
        var played = PlayWorld(games, squads, c.ClubId);
        var results = played.Select((r, i) => new
        {
            id = matches[i].Id, h = r.HomeGoals, a = r.AwayGoals,
            eh = r.Goals.Count(g => g.Home && g.Minute > MatchEngine.FullTime),
            ea = r.Goals.Count(g => !g.Home && g.Minute > MatchEngine.FullTime),
            ph = r.HomePens == r.AwayPens ? (int?)null : r.HomePens, pa = r.HomePens == r.AwayPens ? (int?)null : r.AwayPens,
        }).ToList();
        using (var tx = _conn.BeginTransaction())
        {
            // the score is the whole match, extra time in it, as for your own nights
            _conn.Execute("""
                UPDATE career_cont_match SET home_goals = @h, away_goals = @a, extra_home_goals = @eh, extra_away_goals = @ea,
                                             pens_home = @ph, pens_away = @pa
                WHERE id = @id
                """, results, tx);
            // a European night pays both clubs, and the world's clubs are owed it as much as
            // yours is: before this they got nothing at all and your own club got all of it
            // (docs/economy.md). A country's qualifier pays nobody — it has no club books.
            var countries = NationsAmong(matches.SelectMany(m => new[] { m.Home, m.Away }).Distinct().ToList()).ToHashSet();
            PayContinentalNights(matches.Zip(results).Where(x => !countries.Contains(x.First.Home) && !countries.Contains(x.First.Away))
                .Select(x => (x.First.Id, x.First.Competition, x.First.Home, x.First.Away, x.Second.h, x.Second.a)).ToList(), tx);
            tx.Commit();
        }
        // a country's match is kept against its players too: a cap each, and what it took out of
        // them, which they carry back to their clubs (CareerGame.Caps)
        var nations = NationsAmong(matches.SelectMany(m => new[] { m.Home, m.Away }).Distinct().ToList()).ToHashSet();
        if (nations.Count > 0)
            SaveInternationals(matches.Zip(played)
                .Where(x => nations.Contains(x.First.Home))
                .Select(x => new PlayedInternational(x.First.Home, x.First.Away, x.Second, "international", x.First.Competition))
                .ToList(), squads, day, c.Seed);

        foreach (var (edition, competition, stage) in matches.Select(m => (m.Edition, m.Competition, m.Stage)).Distinct())
            if (StageFinished((int)edition, competition, stage)) FinishStage((int)edition, competition, stage);
        return results.Count;
    }

    bool StageFinished(int edition, string competition, string stage) =>
        _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_cont_match WHERE edition = @edition AND competition = @competition AND stage = @stage AND home_goals IS NULL
            """, new { edition, competition, stage }) == 0;

    void FinishStage(int edition, string competition, string stage)
    {
        // the countries' competitions finish a stage the same way the clubs' do
        var found = ContinentalCompetitions().Concat(NationalCompetitions()).FirstOrDefault(x => x.Competition.Id == competition);
        if (found.Competition == null) return;
        var def = found.Competition.Stages.FirstOrDefault(s => s.Id == stage);
        if (def == null) return;
        if (def.Kind is "knockout" or "final") DecideTies(edition, competition, stage, def);
        Advance(found.Body, found.Competition, def, edition);
    }

    /// <summary>A tie's winner: more goals over its legs, or, level, the side the shoot-out favours.</summary>
    void DecideTies(int edition, string competition, string stage, StageDef def)
    {
        var ties = _conn.Rows<(long Tie, long Home, long Away, long Hg, long Ag, long Leg, long? PensHome, long? PensAway, long? ExtraHome, long? ExtraAway)>("""
            SELECT tie, home_club_id, away_club_id, home_goals, away_goals, leg, pens_home, pens_away, extra_home_goals, extra_away_goals
            FROM career_cont_match
            WHERE edition = @edition AND competition = @competition AND stage = @stage AND home_goals IS NOT NULL
            """, new { edition, competition, stage });
        if (ties.Count == 0) return;
        using var tx = _conn.BeginTransaction();
        foreach (var group in ties.GroupBy(t => t.Tie))
        {
            // the first leg's home side is the tie's "home": the aggregate is counted its way round
            var first = group.OrderBy(t => t.Leg).First();
            var home = first.Home;
            var away = first.Away;
            var forHome = group.Sum(t => t.Home == home ? t.Hg : t.Ag);
            var forAway = group.Sum(t => t.Home == home ? t.Ag : t.Hg);
            long winner;
            string? decided = null;
            var extra = (Home: 0, Away: 0);
            var pens = (Home: 0, Away: 0);
            if (forHome == forAway)
            {
                // the last leg is where it is settled, and it is played at the other ground
                var last = group.OrderByDescending(t => t.Leg).First();
                if (last.PensHome is { } ph && last.PensAway is { } pa && ph != pa)
                {
                    var tieHomeWon = last.Home == home ? ph > pa : pa > ph;
                    winner = tieHomeWon ? home : away;
                    decided = "penalties";
                    pens = last.Home == home ? (Home: (int)ph, Away: (int)pa) : (Home: (int)pa, Away: (int)ph);
                }
                else
                {
                    var rng = Seeded.Rng(Require().Seed, 53, HashOf(competition + stage) * 100 + group.Key);
                    // extra time is played where the last leg was
                    var atHome = last.Home == home;
                    var played = PlayOut(atHome ? home : away, atHome ? away : home, rng,
                        def.ExtraTime ? CupLevelRules.ExtraTime : CupLevelRules.Penalties);
                    (winner, decided) = (played.Winner, played.Decided);
                    extra = atHome ? (played.ExtraHome, played.ExtraAway) : (played.ExtraAway, played.ExtraHome);
                    pens = atHome ? (played.PensHome, played.PensAway) : (played.PensAway, played.PensHome);
                }
            }
            else
            {
                winner = forHome > forAway ? home : away;
                // level after the ninety minutes of the last leg, and settled in its extra time
                var last = group.OrderByDescending(t => t.Leg).First();
                var (eh, ea) = (last.ExtraHome.GetValueOrDefault(), last.ExtraAway.GetValueOrDefault());
                var (extraForHome, extraForAway) = last.Home == home ? (eh, ea) : (ea, eh);
                if (eh + ea > 0 && forHome - extraForHome == forAway - extraForAway) decided = "extra time";
            }
            _conn.Execute("""
                UPDATE career_cont_match SET winner_club_id = @winner, decided_by = @decided
                WHERE edition = @edition AND competition = @competition AND stage = @stage AND tie = @tie
                """, new { edition, competition, stage, tie = group.Key, winner, decided }, tx);
            // what extra time and the shoot-out added belongs to the leg they were played in, and
            // the leg's score is the whole match: extra time goes into it as well as being noted
            // apart, the way a match whose extra time was played on the pitch is written
            if (decided != null && (extra.Home != 0 || extra.Away != 0 || pens.Home != 0 || pens.Away != 0))
            {
                var last = group.OrderByDescending(t => t.Leg).First();
                var atHome = last.Home == home;
                _conn.Execute("""
                    UPDATE career_cont_match SET home_goals = home_goals + @eh, away_goals = away_goals + @ea,
                                                 extra_home_goals = @eh, extra_away_goals = @ea, pens_home = @ph, pens_away = @pa
                    WHERE edition = @edition AND competition = @competition AND stage = @stage AND tie = @tie AND leg = @leg
                    """, new
                {
                    edition, competition, stage, tie = group.Key, leg = last.Leg,
                    eh = atHome ? extra.Home : extra.Away, ea = atHome ? extra.Away : extra.Home,
                    // a tie won in extra time had no shoot-out, and is not written down as a 0–0 one
                    ph = pens.Home == pens.Away ? (int?)null : atHome ? pens.Home : pens.Away,
                    pa = pens.Home == pens.Away ? (int?)null : atHome ? pens.Away : pens.Home,
                }, tx);
            }
        }
        tx.Commit();
    }

    /// <summary>
    /// The stage a flow names: one of this body's, or "body/stage" for another body's — which is
    /// how a confederation's qualifying sends its countries on to FIFA's World Cup.
    /// </summary>
    BodyStage? Target(BodyStructure body, Dictionary<string, BodyStage> stages, string to)
    {
        if (to.Length == 0) return null;
        if (!to.Contains('/')) return stages.GetValueOrDefault(to);
        var otherId = to[..to.IndexOf('/')];
        var stageId = to[(to.IndexOf('/') + 1)..];
        if (string.Equals(otherId, body.Id, StringComparison.OrdinalIgnoreCase)) return stages.GetValueOrDefault(stageId);
        var other = Bodies().FirstOrDefault(b => string.Equals(b.Id, otherId, StringComparison.OrdinalIgnoreCase));
        return other == null ? null : StagesOf(other).GetValueOrDefault(stageId);
    }

    /// <summary>
    /// What each run of places in a stage's table leads to, read off its own <c>out</c> rules.
    /// Only a stage with a table has any: a knockout round sends its winners on, which is not a
    /// thing a table says. Places no rule mentions are left out of the list, because a place that
    /// goes nowhere is a club going home and the screen can say so without being told.
    /// </summary>
    internal List<ContPlaceZone> ZonesOf(BodyStructure body, CompetitionDef competition, StageDef stage)
    {
        if (stage.Kind is not ("groups" or "league_phase" or "column_league")) return [];
        var stages = StagesOf(body);
        // A tiered competition (the Nations League) sends places into play-offs that decide who
        // goes up and who comes down; such a play-off is a play-off, whichever place goes to it.
        var playoffs = competition.Movements.Where(m => m.Who is "winners" or "losers").Select(m => m.From).ToHashSet();
        // which way it can move this league's teams: its winners play in a league above this one
        // (a promotion play-off), or in this one (a relegation play-off, to keep the place)
        var order = competition.Stages.Select(st => st.Id).ToList();
        string Way(string playoff) =>
            competition.Movements.FirstOrDefault(m => m.From == playoff && m.Who == "winners") is { } win
            && order.IndexOf(win.To) is >= 0 and var at
                ? at < order.IndexOf(stage.Id) ? "promotion_playoff" : "relegation_playoff"
                : "playoff";
        var zones = new List<(int From, int To, string Leads, string? Stage, string? Competition, int? Best, int? Worst)>();
        var settled = new List<ContPlaceZone>();
        foreach (var flow in stage.Out.Where(f => f.Who == "places" && f.Places.Count > 0))
        {
            var from = flow.Places[0];
            var to = flow.Places.Count > 1 ? flow.Places[^1] : from;
            if (from < 1) continue;
            var target = Target(body, stages, flow.To);
            // a round of this competition is named by itself; one of another by the competition,
            // because "Europa League" is what a club dropping into it is being told
            var same = target != null && target.Competition.Id == competition.Id;
            var leads = target?.Stage.Name is { Length: > 0 } named
                ? same ? named : $"{ShortName(target!.Competition)} · {named}"
                : flow.To;
            if (playoffs.Contains(flow.To))
            {
                var way = Way(flow.To);
                var told = way == "promotion_playoff" ? $"Promotion play-off · {leads}"
                    : way == "relegation_playoff" ? $"Relegation play-off · {leads}" : leads;
                settled.Add(new ContPlaceZone(from, to, told, way, flow.Best, flow.Worst));
                continue;
            }
            zones.Add((from, to, leads, target?.Stage.Id, target?.Competition.Id, flow.Best, flow.Worst));
        }
        // The best places in the table are going through, whatever they are going through to — a
        // qualifying group's winners reach the finals, which is not a drop however far away the
        // competition they reach is called. After them: the same round again is still going
        // through (the best third places of a group stage); a second route out of places that
        // already have one, or a further round of this competition or of the one the best places
        // reach, is a play-off; and anything else is a drop into another competition.
        var ordered = zones.OrderBy(z => z.From).ThenBy(z => z.To).ToList();
        var best = ordered.FirstOrDefault();
        var read = new List<ContPlaceZone>();
        for (var i = 0; i < ordered.Count; i++)
        {
            var z = ordered[i];
            var again = ordered.Take(i).Any(e => e.From <= z.To && z.From <= e.To);
            var kind = i == 0 || z.Stage == best.Stage ? "through"
                : again || (z.Competition != null && (z.Competition == competition.Id || z.Competition == best.Competition)) ? "playoff"
                : "drop";
            read.Add(new ContPlaceZone(z.From, z.To, z.Leads, kind, z.Best, z.Worst));
        }
        read.AddRange(settled);
        // and the places that change league for the next edition, straight up or straight down:
        // a league above this one is earlier in the file's list of stages
        foreach (var move in competition.Movements.Where(m => m.From == stage.Id && m.Who == "places"))
        {
            var from = move.Places.Count > 0 ? move.Places[0] : 1;
            var to = move.Places.Count > 1 ? move.Places[^1] : from;
            var up = order.IndexOf(move.To) < order.IndexOf(stage.Id);
            var name = stages.GetValueOrDefault(move.To)?.Stage.Name ?? move.To;
            read.Add(new ContPlaceZone(from, to, up ? $"Promoted to {name}" : $"Relegated to {name}",
                up ? "promoted" : "relegated", move.Best, move.Worst));
        }
        return read.OrderBy(z => z.From).ThenBy(z => z.To).ToList();
    }

    /// <summary>
    /// The places of a group stage that are ranked against each other across the groups — the
    /// best eight runners-up of Euro qualifying, a finals' best third-placed teams — as the draw
    /// ranks them: on the same matches where the groups are not the same size (results against the
    /// teams below the smallest group's size left out), then points, goal difference, goals. Each
    /// team is told where its rank took it. One ranking per place; none for a stage of one table.
    /// </summary>
    internal List<ContRankingView> RankingsOf(CompetitionDef def, StageDef stage, int edition,
                                             List<ContStandingRow> table, List<ContPlaceZone> zones)
    {
        var groups = table.Select(r => r.Group).Distinct().Count();
        if (groups < 2) return [];
        var sizes = table.GroupBy(r => r.Group).Select(g => g.Count()).ToList();
        var smallest = sizes.Min();
        var result = new List<ContRankingView>();
        var competition = def.Id;
        var rules = stage.Out.Select(f => (f.Who, f.Places, f.Best, f.Worst, f.SameMatches))
            .Concat(def.Movements.Where(m => m.From == stage.Id).Select(m => (m.Who, m.Places, m.Best, m.Worst, SameMatches: false)));
        var places = rules
            .Where(f => f.Who == "places" && (f.Best != null || f.Worst != null) && f.Places.Count > 0)
            .SelectMany(f => Enumerable.Range(f.Places[0], (f.Places.Count > 1 ? f.Places[^1] : f.Places[0]) - f.Places[0] + 1)
                .Select(p => (Place: p, f.SameMatches)))
            .GroupBy(x => x.Place).OrderBy(g => g.Key);
        foreach (var place in places)
        {
            var same = place.Any(x => x.SameMatches) && sizes.Min() != sizes.Max();
            var candidates = table.Where(r => r.Position == place.Key).ToList();
            if (candidates.Count < 2) continue;
            if (same) candidates = OnSameMatches(edition, competition, stage.Id, table, candidates);
            var ranked = candidates.OrderByDescending(r => r.Points).ThenByDescending(r => r.GoalsFor - r.GoalsAgainst)
                .ThenByDescending(r => r.GoalsFor).ThenBy(r => r.Club, StringComparer.OrdinalIgnoreCase).ToList();
            // what each rank leads to: the zones for this place that take only the best or the worst
            var here = zones.Where(z => place.Key >= z.From && place.Key <= z.To).ToList();
            var plain = here.FirstOrDefault(z => z.Best == null && z.Worst == null);
            var rows = ranked.Select((r, i) =>
            {
                var zone = here.FirstOrDefault(z => z.Best is { } b ? i < b : z.Worst is { } w && i >= ranked.Count - w) ?? plain;
                return new ContRankedRow(i + 1, r.Group, r.ClubId, r.Club, r.Played, r.Won, r.Drawn, r.Lost, r.GoalsFor, r.GoalsAgainst,
                    r.Points, zone?.Leads, zone?.Kind);
            }).ToList();
            var note = same
                ? $"In the groups of more than {smallest}, results against the teams placed below {Ordinal(smallest)} don't count, so every team is ranked on the same matches."
                : null;
            result.Add(new ContRankingView(place.Key, $"Ranking of the {Ordinal(place.Key)}-placed teams", note, rows));
        }
        return result;
    }

    /// <summary>The year a competition's own file is written for, however it is scheduled.</summary>
    static int? YearOf(CompetitionDef competition) =>
        competition.Kind == "national_team" ? TournamentYear(competition) : FirstYear(competition);

    /// <summary>
    /// The edition of the competition a flow goes to. It may be played in another year than this
    /// one: qualifying that runs through 2028 and 2029 fills a World Cup held in 2030, by the two
    /// files' own years — or as many years on as the flow says (the AFC's joint qualifying begun in
    /// 2027 fills the 2031 Asian Cup).
    /// </summary>
    static int EditionOf(CompetitionDef from, int edition, CompetitionDef to, Flow flow) =>
        flow.Years is { } years ? edition + years : edition + (YearOf(to) - YearOf(from) ?? 0);

    /// <summary>
    /// A club competition that clubs are sent into before its own first night has its edition begun
    /// first, so the clubs it takes by its own access list are entered as well. Otherwise the clubs
    /// sent in would be all it has: an edition counts as begun once it has any entry at all
    /// (<see cref="EditionStarted"/>). The CFU Club Shield's finalists go into the Caribbean Cup's
    /// group stage days before it is drawn.
    /// </summary>
    void BeginBeforeSending(BodyStage to, int edition)
    {
        if (to.Competition.Kind != "club" || to.Body.Kind == "world") return;
        if (!Cycle.Plays(to.Competition, edition) || EditionStarted(edition, to.Competition.Id)) return;
        BeginEdition(to.Body, to.Competition, edition);
    }

    /// <summary>The clubs a finished stage sends on, to the stages its file names — of this competition or another.</summary>
    void Advance(BodyStructure body, CompetitionDef competition, StageDef stage, int edition)
    {
        // what the stage pays the clubs it knocked out, or by final place (CareerGame.ContinentalPrizes)
        PayStageDecided(competition, stage, edition);
        var stages = StagesOf(body);
        var rows = new List<object>();
        foreach (var flow in stage.Out)
        {
            // a place in next season's edition isn't this season's business
            if (flow.Next) continue;
            var clubs = ClubsLeaving(edition, competition.Id, stage, flow);
            if (Target(body, stages, flow.To) is not { } to) continue;
            var into = EditionOf(competition, edition, to.Competition, flow);
            if (to.Competition.Id != competition.Id && clubs.Count > 0)
            {
                BeginBeforeSending(to, into);
                // a club already in the other competition keeps the place it has; it is not in it twice
                var already = _conn.Rows<long>("SELECT club_id FROM career_cont_entry WHERE edition = @into AND competition = @competition",
                    new { into, competition = to.Competition.Id }).ToHashSet();
                clubs = clubs.Where(c => !already.Contains(c)).ToList();
            }
            rows.AddRange(clubs.Select(club => new { edition = into, competition = to.Competition.Id, stage = to.Stage.Id, club }));
        }
        // the competition's last stage decides it, even where its winner also earns a place elsewhere
        if (competition.Stages[^1].Id == stage.Id && stage.Kind is "knockout" or "final")
        {
            var won = _conn.ExecuteScalar<long?>("""
                SELECT winner_club_id FROM career_cont_match
                WHERE edition = @edition AND competition = @competition AND stage = @stage AND winner_club_id IS NOT NULL LIMIT 1
                """, new { edition, competition = competition.Id, stage = stage.Id });
            if (won is { } club)
            {
                _conn.Execute("INSERT OR REPLACE INTO career_cont_won (edition, competition, club_id) VALUES (@edition, @competition, @club)",
                    new { edition, competition = competition.Id, club });
                _wonToday.Add(competition.Id);
                PayWinner(competition, edition, club);
            }
        }
        Enter(rows);
    }

    internal List<long> ClubsLeaving(int edition, string competition, StageDef stage, Flow flow)
    {
        if (flow.Who is "winners" or "losers")
        {
            var ties = _conn.Rows<(long Home, long Away, long? Winner)>("""
                SELECT home_club_id, away_club_id, winner_club_id FROM career_cont_match
                WHERE edition = @edition AND competition = @competition AND stage = @stage AND leg = 1
                """, new { edition, competition, stage = stage.Id });
            var going = ties.Where(t => t.Winner != null)
                .Select(t => flow.Who == "winners" ? t.Winner!.Value : t.Winner == t.Home ? t.Away : t.Home)
                .ToList();
            return flow.Places.Count > 0 || flow.Best != null || flow.Worst != null
                ? Pick(RankedOnTies(edition, competition, stage.Id, going), flow)
                : going;
        }
        // places: of each group, or of the one table a league phase makes
        var from = flow.Places.Count > 0 ? flow.Places[0] : 1;
        var to = flow.Places.Count > 1 ? flow.Places[^1] : from;
        // the best or worst of those are ranked against each other across the groups: higher place,
        // then points, goal difference and goals, not by which group they happen to be in
        var standings = ContinentalStandings(edition, competition, stage.Id);
        var candidates = standings.Where(r => r.Position >= from && r.Position <= to).ToList();
        if (flow.SameMatches && (flow.Best != null || flow.Worst != null))
            candidates = OnSameMatches(edition, competition, stage.Id, standings, candidates);
        var picked = candidates
            .OrderBy(r => r.Position).ThenByDescending(r => r.Points)
            .ThenByDescending(r => r.GoalsFor - r.GoalsAgainst).ThenByDescending(r => r.GoalsFor)
            .ToList();
        if (flow.Best is { } best) picked = picked.Take(best).ToList();
        else if (flow.Worst is { } worst) picked = picked.TakeLast(worst).ToList();
        return picked.Select(p => p.ClubId).ToList();
    }

    /// <summary>
    /// Winners or losers of a knockout round ranked against each other on what their ties gave
    /// them: points from each leg, then goal difference, then goals.
    /// </summary>
    List<long> RankedOnTies(int edition, string competition, string stage, List<long> clubs)
    {
        var legs = _conn.Rows<(long Home, long Away, long HomeGoals, long AwayGoals)>("""
            SELECT home_club_id, away_club_id, home_goals, away_goals FROM career_cont_match
            WHERE edition = @edition AND competition = @competition AND stage = @stage
              AND home_goals IS NOT NULL AND away_goals IS NOT NULL
            """, new { edition, competition, stage });
        var record = clubs.ToDictionary(c => c, _ => (Points: 0, For: 0L, Against: 0L));
        void Count(long club, long scored, long conceded)
        {
            if (!record.TryGetValue(club, out var r)) return;
            record[club] = (r.Points + (scored > conceded ? 3 : scored == conceded ? 1 : 0), r.For + scored, r.Against + conceded);
        }
        foreach (var l in legs)
        {
            Count(l.Home, l.HomeGoals, l.AwayGoals);
            Count(l.Away, l.AwayGoals, l.HomeGoals);
        }
        return clubs.OrderByDescending(c => record[c].Points).ThenByDescending(c => record[c].For - record[c].Against)
            .ThenByDescending(c => record[c].For).ToList();
    }

    /// <summary>A flow's range of ranked clubs (places, counted from 1), then its best or worst of them.</summary>
    static List<long> Pick(List<long> ranked, Flow flow)
    {
        var picked = ranked;
        if (flow.Places.Count > 0)
        {
            var from = Math.Max(1, flow.Places[0]);
            var to = flow.Places.Count > 1 ? flow.Places[^1] : from;
            picked = ranked.Skip(from - 1).Take(Math.Max(0, to - from + 1)).ToList();
        }
        if (flow.Best is { } best) picked = picked.Take(best).ToList();
        else if (flow.Worst is { } worst) picked = picked.TakeLast(worst).ToList();
        return picked;
    }

    /// <summary>
    /// The candidates' points, goal difference and goals counted only against the teams placed
    /// within the smallest group's size, so a team of a five-team group is ranked on the same six
    /// matches as one of a four-team group (<see cref="Flow.SameMatches"/>).
    /// </summary>
    List<ContStandingRow> OnSameMatches(int edition, string competition, string stage,
                                        List<ContStandingRow> standings, List<ContStandingRow> candidates)
    {
        var sizes = standings.GroupBy(r => r.Group).Select(g => g.Count()).ToList();
        if (sizes.Count == 0 || sizes.Min() == sizes.Max()) return candidates;
        var smallest = sizes.Min();
        // the teams whose results are left out: those placed below the smallest group's size
        var dropped = standings.Where(r => r.Position > smallest).Select(r => r.ClubId).ToHashSet();
        var matches = _conn.Rows<(long Home, long Away, long? Hg, long? Ag)>("""
            SELECT home_club_id, away_club_id, home_goals, away_goals FROM career_cont_match
            WHERE edition = @edition AND competition = @competition AND stage = @stage AND home_goals IS NOT NULL
            """, new { edition, competition, stage });
        return candidates.Select(r =>
        {
            int points = 0, scored = 0, conceded = 0, won = 0, drawn = 0, lost = 0;
            foreach (var m in matches)
            {
                if (m.Home != r.ClubId && m.Away != r.ClubId) continue;
                var other = m.Home == r.ClubId ? m.Away : m.Home;
                if (dropped.Contains(other)) continue;
                var (f, a) = m.Home == r.ClubId ? ((int)m.Hg!.Value, (int)m.Ag!.Value) : ((int)m.Ag!.Value, (int)m.Hg!.Value);
                scored += f;
                conceded += a;
                points += f > a ? 3 : f == a ? 1 : 0;
                if (f > a) won++; else if (f == a) drawn++; else lost++;
            }
            return r with { Points = points, GoalsFor = scored, GoalsAgainst = conceded, Played = won + drawn + lost, Won = won, Drawn = drawn, Lost = lost };
        }).ToList();
    }

    /// <summary>A stage's table (or one per group): points, goal difference, goals scored.</summary>
    internal Dictionary<int, List<long>> StandingsOf(int edition, string competition, string stage)
    {
        var rows = ContinentalStandings(edition, competition, stage);
        return rows.GroupBy(r => r.Group).ToDictionary(g => g.Key, g => g.Select(r => r.ClubId).ToList());
    }

    internal List<ContStandingRow> ContinentalStandings(int edition, string competition, string stage)
    {
        var matches = _conn.Rows<(long Group, long Home, string HomeName, long Away, string AwayName, long? Hg, long? Ag)>("""
            SELECT m.grp, m.home_club_id, h.name, m.away_club_id, a.name, m.home_goals, m.away_goals
            FROM career_cont_match m JOIN club h ON h.id = m.home_club_id JOIN club a ON a.id = m.away_club_id
            WHERE m.edition = @edition AND m.competition = @competition AND m.stage = @stage
            """, new { edition, competition, stage });
        var rows = new Dictionary<(long Group, long Club), ContStandingRow>();
        // two leagues playing each other keep a table each (cross_league), not the match's group
        var table = LeagueTables(competition, stage);
        foreach (var m in matches)
        {
            var (hgrp, agrp) = table is { } t ? (t(m.Home), t(m.Away)) : (m.Group, m.Group);
            Seed(hgrp, m.Home, m.HomeName);
            Seed(agrp, m.Away, m.AwayName);
            if (m.Hg is not { } hg || m.Ag is not { } ag) continue;
            Add(hgrp, m.Home, (int)hg, (int)ag);
            Add(agrp, m.Away, (int)ag, (int)hg);
        }
        return rows.Values
            .GroupBy(r => r.Group)
            .SelectMany(g => g.OrderByDescending(r => r.Points).ThenByDescending(r => r.GoalsFor - r.GoalsAgainst)
                .ThenByDescending(r => r.GoalsFor).ThenBy(r => r.Club, StringComparer.OrdinalIgnoreCase)
                .Select((r, i) => r with { Position = i + 1 }))
            .OrderBy(r => r.Group).ThenBy(r => r.Position)
            .ToList();

        void Seed(long group, long club, string name) =>
            rows.TryAdd((group, club), new ContStandingRow((int)group, 0, club, name, 0, 0, 0, 0, 0, 0, 0));

        void Add(long group, long club, int scored, int conceded)
        {
            var r = rows[(group, club)];
            rows[(group, club)] = r with
            {
                Played = r.Played + 1,
                Won = r.Won + (scored > conceded ? 1 : 0),
                Drawn = r.Drawn + (scored == conceded ? 1 : 0),
                Lost = r.Lost + (scored < conceded ? 1 : 0),
                GoalsFor = r.GoalsFor + scored,
                GoalsAgainst = r.GoalsAgainst + conceded,
                Points = r.Points + (scored > conceded ? 3 : scored == conceded ? 1 : 0),
            };
        }
    }

    /// <summary>
    /// A club's continental matches, for the calendar and the fixture list. Like a cup tie these
    /// are not rows of <c>fixture</c>, so their ids are negative and nothing opens them.
    /// </summary>
    public List<FixtureView> ContinentalFixtures(long clubId)
    {
        EnsureWorldSeason();
        var c = Current;
        if (c == null) return [];
        var names = ContinentalCompetitions().ToDictionary(x => x.Competition.Id, x => x.Competition);
        if (names.Count == 0) return [];
        var rows = _conn.Rows<ContFixtureRow>("""
            SELECT m.id AS Id, m.competition AS Competition, m.stage AS Stage, m.date AS Date,
                   m.home_club_id AS HomeId, h.name AS Home, m.away_club_id AS AwayId, a.name AS Away,
                   m.home_goals AS HomeGoals, m.away_goals AS AwayGoals, m.pens_home AS PensHome, m.pens_away AS PensAway
            FROM career_cont_match m JOIN club h ON h.id = m.home_club_id JOIN club a ON a.id = m.away_club_id
            WHERE (m.home_club_id = @clubId OR m.away_club_id = @clubId) AND m.date >= @from
              AND m.id NOT IN (SELECT cont_match_id FROM fixture WHERE cont_match_id IS NOT NULL)
            ORDER BY m.date, m.id
            """, new { clubId, from = Iso(SeasonCalendar.Start(c.SeasonYear)) });
        return rows
            .Where(m => names.ContainsKey(m.Competition))
            .Select(m =>
            {
                var comp = names[m.Competition];
                var stage = comp.Stages.FirstOrDefault(s => s.Id == m.Stage)?.Name ?? m.Stage;
                // kept clear of the cup ties' ids, which are the tie's own id doubled
                return new FixtureView(-(1_000_000_000 + m.Id), 0, m.Date, m.HomeId, m.Home, m.AwayId, m.Away,
                    (int?)m.HomeGoals, (int?)m.AwayGoals, null, m.HomeId == MyClub(c) || m.AwayId == MyClub(c),
                    null, comp.Name, WorldCalendar.Continental, stage, CupBadge.Kind, CupBadge.IdOf(comp.Id),
                    (int?)m.PensHome, (int?)m.PensAway);
            })
            .ToList();
    }

    sealed record ContFixtureRow(long Id, string Competition, string Stage, string Date, long HomeId, string Home, long AwayId, string Away,
                                 long? HomeGoals, long? AwayGoals, long? PensHome = null, long? PensAway = null);

    // ---- reading one ----

    /// <summary>
    /// A continental competition's edition: every stage, its table or its ties. The edition shown
    /// is the one being played, or the last one that was.
    /// </summary>
    /// <param name="of">The edition to read, or the latest one when none is given.</param>
    public ContinentalView? Continental(string id, int? of = null)
    {
        EnsureWorldSeason();
        var body = id.Contains('/') ? id[..id.IndexOf('/')] : null;
        var wanted = id.Contains('/') ? id[(id.IndexOf('/') + 1)..] : id;
        // the clubs' competitions and the countries' are read the same way: they are kept in the
        // same tables, because a national team is a row of the club table (CareerGame.Nations).
        // The body is part of what is asked for: a competition id is unique today, but it was not
        // always, and a screen that asks for one body's competition must not be given another's.
        var found = ContinentalCompetitions().Concat(NationalCompetitions())
            .FirstOrDefault(x => x.Competition.Id == wanted && (body == null || x.Body.Id == body));
        if (found.Competition == null) return null;
        var c = Current;
        var national = found.Competition.Kind == "national_team";
        if (c == null || (national ? TournamentYear(found.Competition) : FirstYear(found.Competition)) is not { } fileYear) return null;
        // the latest edition entered — but one still being played comes first, while the next has
        // only its entries (the Nations League's next leagues set by hand before this one's finals)
        var edition = of ?? (_conn.ExecuteScalar<long?>("""
                                 SELECT coalesce(
                                     (SELECT max(edition) FROM career_cont_match WHERE competition = @competition AND home_goals IS NULL),
                                     (SELECT max(edition) FROM career_cont_entry WHERE competition = @competition))
                                 """, new { competition = wanted })
                             is { } e ? (int)e : national ? Cycle.NextFrom(found.Competition, c.Date.Year) : c.Date.Year);
        var shift = edition - fileYear;
        var names = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM club").ToDictionary(x => x.Id, x => x.Name);

        var schedule = national ? TournamentSchedule(found.Competition, shift) : Schedule(found.Competition, shift, ClosedDays());
        var board = BoardStages(found.Competition);
        var stages = found.Competition.Stages.Select(s =>
        {
            var dates = schedule.GetValueOrDefault(s.Id) ?? [];
            var matches = _conn.Rows<ContMatchRow>("""
                SELECT id AS Id, grp AS Grp, matchday AS Matchday, tie AS Tie, leg AS Leg, date AS Date,
                       home_club_id AS HomeId, away_club_id AS AwayId, home_goals AS HomeGoals, away_goals AS AwayGoals,
                       winner_club_id AS WinnerId, decided_by AS DecidedBy, pens_home AS PensHome, pens_away AS PensAway,
                       coalesce(extra_home_goals, 0) AS ExtraHome, coalesce(extra_away_goals, 0) AS ExtraAway
                FROM career_cont_match WHERE edition = @edition AND competition = @competition AND stage = @stage
                ORDER BY grp, matchday, tie, leg
                """, new { edition, competition = found.Competition.Id, stage = s.Id });
            var table = s.Kind is "groups" or "league_phase" or "column_league"
                ? ContinentalStandings(edition, found.Competition.Id, s.Id)
                : [];
            var zones = ZonesOf(found.Body, found.Competition, s);
            var (drawDay, drawAfter) = matches.Count == 0
                ? ExpectedDraw(found.Body, found.Competition, s, edition, shift, schedule, national, c.Date)
                : (null, null);
            return new ContStageView(s.Id, s.Name, s.Kind, dates.Count > 0 ? Iso(dates[0]) : null,
                dates.Count > 1 ? Iso(dates[^1]) : null, s.Legs, s.Groups ?? 0,
                matches.Select(m => m.View(names)).ToList(), table, board.Contains(s.Id),
                zones, s.Path, RankingsOf(found.Competition, s, edition, table, zones),
                drawDay is { } dd ? Iso(dd) : null, drawAfter);
        }).ToList();

        var winner = _conn.ExecuteScalar<long?>("SELECT club_id FROM career_cont_won WHERE edition = @edition AND competition = @competition",
            new { edition, competition = found.Competition.Id });
        // every edition this save holds, newest first, so the screen can look back at the ones
        // already won rather than only at the one being played
        var editions = _conn.Rows<long>("""
            SELECT DISTINCT edition FROM career_cont_entry WHERE competition = @competition ORDER BY edition DESC
            """, new { competition = found.Competition.Id })
            .Select(e => new ContEdition((int)e, EditionLabel(found.Competition, (int)e))).ToList();
        return new ContinentalView($"{found.Body.Id}/{found.Competition.Id}", found.Competition.Name, found.Body.Name,
            EditionLabel(found.Competition, edition), stages, winner == null ? null : names.GetValueOrDefault(winner.Value),
            national ? [] : CountriesIn(stages), edition, editions);
    }

    /// <summary>
    /// When a stage not drawn yet is expected to be drawn, and the round it waits for, as the draws
    /// above make them: a first round on its draw day (<see cref="DrawDayOf"/>), and any later round
    /// the night the rounds feeding it are over, or its file's draw day if that is later. Never before today. Expected, not promised: a round that
    /// runs late, or a field not settled by its draw day, moves it. Nothing for a stage whose days
    /// have gone by.
    /// </summary>
    (DateOnly? Day, string? After) ExpectedDraw(BodyStructure body, CompetitionDef competition, StageDef stage, int edition,
                                                int shift, Dictionary<string, List<DateOnly>> schedule, bool national, DateOnly today)
    {
        if (!schedule.TryGetValue(stage.Id, out var dates) || dates.Count == 0 || dates[^1] < today) return (null, null);
        var first = dates[0];
        DateOnly day;
        string? after = null;
        var stages = StagesOf(body);
        var feeders = stages.Values.Where(f => f.Stage.Out.Any(flow => !flow.Next
            && Target(body, stages, flow.To) is { } to && to.Competition.Id == competition.Id && to.Stage.Id == stage.Id)).ToList();
        // FIFA's club competitions fill every stage on its day (FillWorldStage), and a super cup
        // is one match between the holders of the day
        var holders = competition.Entry.Holders.Any(h => h.Stage == stage.Id);
        if ((!national && body.Kind == "world") || (holders && competition.Kind == "super_cup"))
            day = first;
        // a first round: on its draw day
        else if (feeders.Count == 0)
            day = DrawDayOf(stage, first, shift, NationalDrawLeadDays, !national);
        // any later round: once the rounds feeding it are over, or on its file's draw day if later
        else
        {
            DateOnly? last = null;
            foreach (var f in feeders)
            {
                var own = f.Competition.Id == competition.Id;
                var days = own ? schedule
                    : national ? (TournamentYear(f.Competition) is { } ty ? TournamentSchedule(f.Competition, edition - ty) : null)
                    : (FirstYear(f.Competition) is { } fy ? Schedule(f.Competition, edition - fy, ClosedDays()) : null);
                if (days?.GetValueOrDefault(f.Stage.Id) is not { Count: > 0 } d || (last is { } l && d[^1] <= l)) continue;
                last = d[^1];
                after = own ? f.Stage.Name : $"{(f.Competition.Short is { Length: > 0 } sh ? sh : f.Competition.Name)} {f.Stage.Name}";
            }
            day = last ?? first;
            if (ParseDate(stage.DrawDate) is { } given && WorldCalendar.AddYears(given, shift) is var filed && filed > day)
            {
                day = filed;
                after = null;
            }
        }
        return (day < today ? today : day, after);
    }

    /// <summary>
    /// The stages of a competition that keep the board the stage before them left: each takes the
    /// winners of one knockout of the same competition and nobody else, which is the one case
    /// <see cref="BracketOrder(BodyStructure, CompetitionDef, StageDef, int, List{long})"/> draws in
    /// order. A stage anyone else enters — a group stage's qualifiers, clubs dropping in from
    /// another competition — is drawn afresh, and the screen must not pretend it folds into a board.
    /// </summary>
    HashSet<string> BoardStages(CompetitionDef competition)
    {
        var sources = new Dictionary<string, List<(CompetitionDef From, StageDef Stage, Flow Flow)>>();
        foreach (var b in Bodies())
        {
            var stages = StagesOf(b);
            foreach (var c in b.Competitions)
            foreach (var s in c.Stages)
            foreach (var f in s.Out)
            {
                if (f.Next || Target(b, stages, f.To) is not { } t || t.Competition.Id != competition.Id) continue;
                if (!sources.TryGetValue(t.Stage.Id, out var list)) sources[t.Stage.Id] = list = [];
                list.Add((c, s, f));
            }
        }
        // and a stage clubs enter the competition at is no board either: CONCACAF's round of 16
        // takes six winners of the round before it and two clubs who start there
        var entered = competition.Entry.Rows.SelectMany(r => r.Places.Select(p => p.Stage))
            .Concat(competition.Entry.Holders.Select(h => h.Stage))
            .Concat(competition.Entry.Extra.Select(e => e.Stage))
            .Where(id => id.Length > 0).ToHashSet();
        return competition.Stages
            .Where((s, i) => s.Kind is "knockout" or "final"
                        // a place given per region names the stage without its region's suffix
                        && !entered.Any(id => s.Id == id || s.Id.StartsWith(id + "-", StringComparison.Ordinal))
                        && sources.GetValueOrDefault(s.Id) is { Count: 1 } from
                        && from[0].From.Id == competition.Id && from[0].Stage.Kind == "knockout"
                        && from[0].Flow.Who == "winners"
                        // and it is the stage immediately before it that feeds it, since that is
                        // the one the screen draws beside it
                        && i > 0 && competition.Stages[i - 1].Id == from[0].Stage.Id)
            .Select(s => s.Id).ToHashSet();
    }

    /// <summary>The countries whose clubs play in this edition, and which clubs they are, for the screen to filter by.</summary>
    List<ContCountry> CountriesIn(IReadOnlyList<ContStageView> stages)
    {
        var clubs = stages.SelectMany(s => s.Matches.SelectMany(m => new[] { m.HomeId, m.AwayId }).Concat(s.Table.Select(r => r.ClubId)))
            .Distinct().ToList();
        if (clubs.Count == 0) return [];
        return _conn.Rows<(long Club, long Nation, string Name)>("""
                SELECT c.id, n.id, n.name FROM club c JOIN nation n ON n.id = c.nation_id WHERE c.id IN @clubs
                """, new { clubs })
            .GroupBy(r => (r.Nation, r.Name))
            .Select(g => new ContCountry(g.Key.Nation, g.Key.Name, g.Select(r => r.Club).ToList()))
            .OrderBy(c => c.Name, StringComparer.Ordinal).ToList();
    }

    /// <summary>"2027", or "2026/27" for an edition that runs over the turn of the year.</summary>
    static string EditionLabel(CompetitionDef competition, int edition)
    {
        var dates = Schedule(competition, 0).Values.SelectMany(d => d).ToList();
        if (dates.Count == 0) return edition.ToString();
        return dates.Max().Year > dates.Min().Year ? $"{edition}/{(edition + 1) % 100:00}" : edition.ToString();
    }

    sealed record ContMatchRow(long Id, long Grp, long Matchday, long Tie, long Leg, string Date, long HomeId, long AwayId,
                               long? HomeGoals, long? AwayGoals, long? WinnerId, string? DecidedBy,
                               long? PensHome, long? PensAway, long ExtraHome = 0, long ExtraAway = 0)
    {
        public ContMatchView View(Dictionary<long, string> names) => new((int)Grp, (int)Matchday, (int)Tie, (int)Leg, Date,
            HomeId, names.GetValueOrDefault(HomeId, "?"), AwayId, names.GetValueOrDefault(AwayId, "?"),
            (int?)HomeGoals, (int?)AwayGoals, WinnerId, DecidedBy,
            // a level pair is no shoot-out: a tie settled in extra time used to be written down as 0–0
            PensHome != PensAway ? (int?)PensHome : null, PensHome != PensAway ? (int?)PensAway : null,
            (int)ExtraHome, (int)ExtraAway);
    }
}

public sealed record ContStandingRow(int Group, int Position, long ClubId, string Club, int Played, int Won, int Drawn, int Lost,
                                     int GoalsFor, int GoalsAgainst, int Points);

/// <param name="PensHome">The shoot-out, when the tie came to one; null when it didn't.</param>
public sealed record ContMatchView(int Group, int Matchday, int Tie, int Leg, string Date, long HomeId, string Home,
                                   long AwayId, string Away, int? HomeGoals, int? AwayGoals, long? WinnerId, string? DecidedBy,
                                   int? PensHome = null, int? PensAway = null, int ExtraHome = 0, int ExtraAway = 0);

/// <param name="Bracketed">
/// Whether this stage keeps the board the stage before it left: its ties are that stage's winners,
/// paired in its own order, so a club that wins stays on its side of the bracket. False for a round
/// drawn afresh, which is every round others also enter.
/// </param>
public sealed record ContStageView(string Id, string Name, string Kind, string? From, string? To, int Legs, int Groups,
                                   IReadOnlyList<ContMatchView> Matches, IReadOnlyList<ContStandingRow> Table,
                                   bool Bracketed = false, IReadOnlyList<ContPlaceZone>? Zones = null,
                                   // which way through a round split in two belongs to: UEFA's "champions",
                                   // "league" or "main" path; null for a round everybody plays
                                   string? Path = null,
                                   // one place of every group ranked against the others, where the
                                   // stage sends only the best or the worst of it on (RankingsOf)
                                   IReadOnlyList<ContRankingView>? Rankings = null,
                                   // a stage not drawn yet: the day it is expected to be drawn, and
                                   // the round it waits for, if any (ExpectedDraw)
                                   string? DrawDate = null, string? DrawAfter = null);

/// <param name="Place">The place in each group being ranked: 2 for the runners-up.</param>
/// <param name="Note">How the ranking is counted, where it is not simply the group tables' points.</param>
public sealed record ContRankingView(int Place, string Title, string? Note, IReadOnlyList<ContRankedRow> Rows);

/// <param name="Leads">Where the rank took the team, as the table's zones say it; Kind is the zone's.</param>
public sealed record ContRankedRow(int Rank, int Group, long ClubId, string Club, int Played, int Won, int Drawn, int Lost,
                                   int GoalsFor, int GoalsAgainst, int Points, string? Leads, string? Kind);

/// <summary>
/// What a run of places in a table is worth: where those clubs go when the stage ends. It is the
/// stage's own <c>out</c> rules read for the screen, so a group table can say that its top two
/// reach the last sixteen and its third drops into another competition — which is the whole of
/// what a group is for, and the one thing the table never said.
/// </summary>
/// <param name="From">The first place of the run, and <paramref name="To"/> the last, in each group.</param>
/// <param name="Leads">Where they go, named: "Last 16", "Knockout play-off", "Europa League".</param>
/// <param name="Kind">
/// through (on in this competition), playoff (on, but by a further round), or drop (into another
/// competition). Places no rule mentions are out, which the screen says for itself.
/// </param>
/// <param name="Best">Only the best this many across the groups, where the rule says so.</param>
public sealed record ContPlaceZone(int From, int To, string Leads, string Kind, int? Best = null, int? Worst = null);

/// <param name="Countries">The countries whose clubs take part, with those clubs; empty for a competition of national teams.</param>
/// <param name="Year">The edition being read, as the career counts them.</param>
/// <param name="Editions">Every edition this save holds, newest first, for looking back.</param>
public sealed record ContinentalView(string Id, string Name, string Body, string Edition, IReadOnlyList<ContStageView> Stages, string? Winner,
                                     IReadOnlyList<ContCountry> Countries, int Year = 0, IReadOnlyList<ContEdition>? Editions = null);

/// <summary>One edition of a competition: the year the career counts it by, and what it is called.</summary>
public sealed record ContEdition(int Year, string Label);

/// <summary>A country in a continental competition: our nation id (for the flag), its name, and its clubs taking part.</summary>
public sealed record ContCountry(long NationId, string Name, IReadOnlyList<long> Clubs);
