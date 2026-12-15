using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// The confederations' competitions for countries: the Asian Cup, the Africa Cup of Nations and
// the qualifying that fills it (docs/national-teams.md).
//
// Almost none of this is new. A national team is a row of the club table, so the draws, the
// groups, the knockout ties, the tables and the flow from one stage to the next are the very same
// code the Champions League goes through, down to the tables it is kept in. Three things differ,
// and only these three are written here:
//
//   the field, which comes from the ranking or from qualifying rather than from leagues and cups;
//   the dates, which are the tournament's own and not moved to midweek, because a tournament
//   plays every few days and has no league to keep clear of;
//   and the ranking, which every match moves.

public sealed partial class CareerGame
{
    /// <summary>
    /// The competitions played by countries: a confederation's, and FIFA's own — the World Cup is
    /// one of these, not one of the club competitions, which is why it is read here.
    /// </summary>
    internal IEnumerable<(BodyStructure Body, CompetitionDef Competition)> NationalCompetitions() =>
        Bodies().SelectMany(b => b.Competitions.Where(c => c.Kind == "national_team" && c.Stages.Count > 0).Select(c => (b, c)));

    /// <summary>
    /// A competition that fills another one rather than ending in a trophy: its stages send teams
    /// on to a stage that is not its own. That is what makes it qualifying, and what makes its
    /// matches worth less to the ranking than a finals match.
    /// </summary>
    static bool IsQualifying(CompetitionDef competition)
    {
        var own = competition.Stages.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        return competition.Stages.SelectMany(s => s.Out).Any(f => f.To.Length > 0 && !own.Contains(f.To));
    }

    /// <summary>What a match of this competition is worth to the ranking, by FIFA's own weights.</summary>
    static double ImportanceOf(CompetitionDef competition) =>
        IsQualifying(competition) ? MatchImportance.Qualifier : MatchImportance.ConfederationFinals;

    /// <summary>
    /// A tournament's stages on the days its file gives them. Unlike a club competition these are
    /// not moved on to midweek nights: a finals tournament is played straight through, and its
    /// countries have no league to be kept clear of.
    /// </summary>
    static Dictionary<string, List<DateOnly>> TournamentSchedule(CompetitionDef competition, int shift) =>
        competition.Stages
            .Select(s => (s.Id, Dates: StageDates(s, shift)))
            .Where(x => x.Dates.Count > 0)
            .ToDictionary(x => x.Id, x => x.Dates);

    /// <summary>The year the competition's file is written for.</summary>
    static int? TournamentYear(CompetitionDef competition)
    {
        var dates = competition.Stages.SelectMany(s => StageDates(s, 0)).ToList();
        return dates.Count == 0 ? null : dates.Min().Year;
    }

    // ---- who is in it ----

    /// <summary>The national teams of a body's confederation, best in the ranking first.</summary>
    internal List<long> NationalTeamsOf(BodyStructure body)
    {
        var index = Array.FindIndex(Schemas.Confederations, c => string.Equals(c, body.Confederation, StringComparison.OrdinalIgnoreCase));
        // FIFA has no confederation of its own: its members are the whole world
        return index <= 0 && body.Kind != "world"
            ? []
            : _conn.Rows<long>($"""
                SELECT c.id FROM club c JOIN nation n ON n.id = c.nation_id
                LEFT JOIN career_nation_rating r ON r.club_id = c.id
                WHERE c.kind = @kind {(index > 0 ? "AND n.confederation = @index" : "")}
                ORDER BY coalesce(r.points, 0) DESC, c.name
                """, new { kind = Schemas.ClubKindNation, index });
    }

    /// <summary>
    /// Settles a tournament's field. A place goes either to a country the file names (the hosts),
    /// to every member of the confederation (qualifying), to the best of the ranking still
    /// unplaced, or ("lowest") to the worst of it — and a competition whose file lists no places at all is filled entirely by the
    /// qualifying that flows into it. A row marked first is for the file's own edition only.
    /// </summary>
    /// <summary>The stage an edition begins with: the first to be played, the file's first of those on the same day.</summary>
    static string? FirstStage(Dictionary<string, List<DateOnly>> schedule) =>
        schedule.OrderBy(x => x.Value[0]).Select(x => x.Key).FirstOrDefault();

    internal void BeginNationalEdition(BodyStructure body, CompetitionDef competition, int edition)
    {
        var rows = PlannedField(body, competition, edition);
        if (rows.Count == 0) return;
        _conn.Execute("""
            INSERT OR IGNORE INTO career_cont_entry (edition, competition, stage, club_id) VALUES (@edition, @competition, @stage, @club)
            """, rows.Select(x => new { edition, competition = competition.Id, stage = x.Stage, club = x.Club }));
    }

    /// <summary>
    /// Who an edition will start with, and at which stage, by the rules <see cref="BeginNationalEdition"/>
    /// enters them by — worked out without entering anyone, so an association can say what it
    /// expects of its country before the campaign begins (CareerGame.NationBoard). Countries that
    /// qualifying will send in later are not in it: they are entered when they get there.
    /// </summary>
    internal List<(string Stage, long Club)> PlannedField(BodyStructure body, CompetitionDef competition, int edition)
    {
        // a competition played in tiers keeps them from edition to edition, so what happened last
        // time decides who is in which league this time
        // — unless its leagues are entered already (set by hand in a save: docs/structures-next-format.md),
        // which are kept as they are
        if (competition.Tiers && _conn.ExecuteScalar<long>(
                "SELECT count(*) FROM career_cont_entry WHERE competition = @id AND edition = @edition AND stage IN @tiers",
                new { id = competition.Id, edition, tiers = TiersOf(competition) }) > 0)
            return [];
        if (competition.Tiers && TiersFromLastEdition(body, competition, edition) is { Count: > 0 } kept)
            return WithByes(body, competition, kept.SelectMany(t => t.Value.Select(club => (Stage: t.Key, Club: club))).ToList());
        var codes = _conn.Rows<(long Club, string Code)>("""
            SELECT c.id, n.code FROM club c JOIN nation n ON n.id = c.nation_id
            WHERE c.kind = @kind AND n.code IS NOT NULL
            """, new { kind = Schemas.ClubKindNation })
            .ToDictionary(x => x.Code, x => x.Club, StringComparer.OrdinalIgnoreCase);
        var order = NationalTeamsOf(body);
        // countries the competition leaves out (non-FIFA members in World Cup qualifying) count as
        // placed already, so no rule picks them
        var taken = competition.Entry.Exclude.Where(codes.ContainsKey).Select(code => codes[code]).ToHashSet();
        // and so do those another competition has sent in already (the Nations League's to the
        // Gold Cup's prelims), so its own places go to somebody else
        taken.UnionWith(_conn.Rows<long>("SELECT club_id FROM career_cont_entry WHERE edition = @edition AND competition = @competition",
            new { edition, competition = competition.Id }));
        var rows = new List<(string Stage, long Club)>();

        // rows for the file's own edition only (the 2027 Asian Cup's real qualifiers) are left out
        // of every other one
        var own = TournamentYear(competition) == edition;
        // an edition the file names rows for (the 2026 World Cup's real 48) is filled by them alone
        var named = competition.Entry.Rows.Where(r => r.Edition == edition).ToList();
        var use = named.Count > 0 ? named : competition.Entry.Rows.Where(r => r.Edition == null && (own || !r.First)).ToList();
        foreach (var row in use)
            foreach (var place in row.Places)
            {
                if (row.Members.Count > 0)
                {
                    foreach (var member in row.Members)
                    {
                        // a whole confederation, for a tournament that invites guests from one
                        // (the Copa América's six from CONCACAF), or one country by its code
                        if (GuestsFrom(member, Math.Max(1, place.Count), taken) is { Count: > 0 } guests)
                        {
                            foreach (var guest in guests.Where(g => taken.Add(g)))
                                rows.Add((place.Stage, guest));
                        }
                        else if (codes.TryGetValue(member, out var team) && taken.Add(team))
                            rows.Add((place.Stage, team));
                    }
                    continue;
                }
                // everyone, the best of the ranking who are not in yet, or — "lowest" — the worst
                // (the Oceania Nations Cup's qualifying, for the four teams ranked last)
                var wanted = place.Slot == "all" ? order.Count : Math.Max(0, place.Count);
                var from = place.Slot == "lowest" ? Enumerable.Reverse(order) : order;
                foreach (var team in from.Where(t => !taken.Contains(t)).Take(wanted))
                {
                    taken.Add(team);
                    rows.Add((place.Stage, team));
                }
            }
        // places the file gives by a rule of its own (the Nations League's part in the Euro
        // play-offs): the best of the body who are not in yet stand in for them
        // (those another competition's results fill are filled when their stage is drawn: FillExtraPlaces)
        foreach (var extra in competition.Entry.Extra.Where(x => x.From is not { Length: > 0 }))
            foreach (var team in order.Where(t => !taken.Contains(t)).Take(Math.Max(0, extra.Count)))
            {
                taken.Add(team);
                rows.Add((extra.Stage, team));
            }
        return rows.Count == 0 ? rows : WithByes(body, competition, rows);
    }

    /// <summary>
    /// A league's best in the ranking moved past its group stage (<see cref="CompetitionDef.Byes"/>):
    /// they are entered in the later stage instead, and count as the league's members all the same
    /// (<see cref="TiersFromLastEdition"/>).
    /// </summary>
    List<(string Stage, long Club)> WithByes(BodyStructure body, CompetitionDef competition, List<(string Stage, long Club)> placed)
    {
        if (competition.Byes.Count == 0) return placed;
        var rank = NationalTeamsOf(body).Select((t, i) => (t, i)).ToDictionary(p => p.t, p => p.i);
        foreach (var bye in competition.Byes.Where(b => b.Count > 0))
        {
            var best = placed.Where(x => x.Stage == bye.Stage)
                .OrderBy(x => rank.GetValueOrDefault(x.Club, int.MaxValue)).Take(bye.Count).Select(x => x.Club).ToHashSet();
            placed = placed.Select(x => x.Stage == bye.Stage && best.Contains(x.Club) ? (bye.To, x.Club) : x).ToList();
        }
        return placed;
    }

    /// <summary>
    /// The best countries of another confederation, for a tournament that invites them. Null when
    /// the name is not a confederation's, which means it is one country's own code.
    /// </summary>
    List<long>? GuestsFrom(string member, int count, HashSet<long> taken)
    {
        var index = Array.FindIndex(Schemas.Confederations, c => string.Equals(c, member, StringComparison.OrdinalIgnoreCase));
        if (index <= 0) return null;
        return _conn.Rows<long>("""
            SELECT c.id FROM club c JOIN nation n ON n.id = c.nation_id
            LEFT JOIN career_nation_rating r ON r.club_id = c.id
            WHERE c.kind = @kind AND n.confederation = @index
            ORDER BY coalesce(r.points, 0) DESC, c.name
            """, new { kind = Schemas.ClubKindNation, index })
            .Where(t => !taken.Contains(t)).Take(count).ToList();
    }

    /// <summary>The stages a tiered competition's entry rows name, best league first.</summary>
    static List<string> TiersOf(CompetitionDef competition) =>
        competition.Entry.Rows.Where(r => r.Edition == null).SelectMany(r => r.Places).Select(p => p.Stage).Distinct().ToList();

    /// <summary>
    /// Who plays in which league this time, from how last time went: each league's group winners
    /// go up and each league's bottom clubs come down, as many either way as the smaller of the
    /// two leagues has groups. Null before there is a previous edition to go on — the first one a
    /// career plays is split by the ranking instead.
    /// </summary>
    internal Dictionary<string, List<long>>? TiersFromLastEdition(BodyStructure body, CompetitionDef competition, int edition)
    {
        var now = TiersOf(competition);
        if (now.Count < 2) return null;
        // the leagues of every format the competition has had: the last edition may have been the old one's
        var all = new List<string>(now);
        for (var f = competition.Before; f != null; f = f.Before) all.AddRange(TiersOf(f).Where(t => !all.Contains(t)));
        var last = _conn.ExecuteScalar<long?>("""
            SELECT max(edition) FROM career_cont_entry WHERE competition = @competition AND edition < @edition AND stage IN @all
            """, new { competition = competition.Id, edition, all });
        if (last is not { } previous) return null;
        // what happened last time is read by the rules it was played under: the 2026-27 Nations
        // League's own promotions and relegations fill the three leagues of 2028-29 (CareerGame.NextFormat)
        var played = FormatOf(competition, (int)previous);
        var tiers = TiersOf(played);
        if (tiers.Count < 2) return null;

        var members = tiers.ToDictionary(t => t, t => _conn.Rows<long>("""
            SELECT club_id FROM career_cont_entry WHERE edition = @previous AND competition = @competition AND stage = @stage
            """, new { previous, competition = competition.Id, stage = t }).ToList());
        // a league's byes were entered in a later stage, which the teams who came through its
        // groups joined too: those of that stage in no league are the byes
        foreach (var bye in played.Byes.Where(b => members.ContainsKey(b.Stage)))
        {
            var inAny = members.Values.SelectMany(m => m).ToHashSet();
            members[bye.Stage].AddRange(_conn.Rows<long>("""
                SELECT club_id FROM career_cont_entry WHERE edition = @previous AND competition = @competition AND stage = @stage
                """, new { previous, competition = competition.Id, stage = bye.To }).Where(c => !inAny.Contains(c)));
        }
        if (members.Values.All(m => m.Count == 0)) return null;

        if (played.Movements.Count > 0) Move(played, (int)previous, members);
        else Swap(played, (int)previous, tiers, members);

        // into this format's leagues: a league it no longer has sends whoever is left in it to the bottom one
        if (!ReferenceEquals(played, competition))
        {
            var into = now.ToDictionary(t => t, t => members.GetValueOrDefault(t) ?? []);
            foreach (var (tier, teams) in members.Where(m => !into.ContainsKey(m.Key)))
                into[now[^1]] = into[now[^1]].Concat(teams).ToList();
            members = into;
            tiers = now;
        }

        // a country that played no part last time starts at the bottom
        var placed = members.Values.SelectMany(m => m).ToHashSet();
        var newcomers = NationalTeamsOf(body).Where(t => !placed.Contains(t)).ToList();
        if (newcomers.Count > 0) members[tiers[^1]] = members[tiers[^1]].Concat(newcomers).ToList();
        return members;
    }

    /// <summary>
    /// The rules as the body writes them: each movement takes a position of every group, or a
    /// play-off's winners or losers, out of one league and puts them in another. Anyone no
    /// movement touches stays where they were.
    /// </summary>
    void Move(CompetitionDef competition, int previous, Dictionary<string, List<long>> members)
    {
        foreach (var move in competition.Movements)
        {
            if (!members.ContainsKey(move.To)) continue;
            var moving = Moving(competition, previous, move);
            if (moving.Count == 0) continue;
            foreach (var tier in members.Keys.ToList()) members[tier] = members[tier].Except(moving).ToList();
            members[move.To] = members[move.To].Concat(moving).ToList();
        }
    }

    /// <summary>Who one movement takes.</summary>
    List<long> Moving(CompetitionDef competition, int previous, TierMove move)
    {
        if (move.Who is "winners" or "losers")
        {
            var ties = _conn.Rows<(long Home, long Away, long? Winner)>("""
                SELECT home_club_id, away_club_id, winner_club_id FROM career_cont_match
                WHERE edition = @previous AND competition = @competition AND stage = @stage AND leg = 1
                """, new { previous, competition = competition.Id, stage = move.From });
            return ties.Where(t => t.Winner != null)
                .Select(t => move.Who == "winners" ? t.Winner!.Value : t.Winner == t.Home ? t.Away : t.Home)
                .ToList();
        }
        // a position in every group, and then, where the rules say so, only the best or worst of
        // those — ranked against each other by points, goal difference and goals, as UEFA does
        var from = move.Places.Count > 0 ? move.Places[0] : 1;
        var to = move.Places.Count > 1 ? move.Places[^1] : from;
        var rows = ContinentalStandings(previous, competition.Id, move.From)
            .Where(r => r.Position >= from && r.Position <= to)
            .OrderByDescending(r => r.Points).ThenByDescending(r => r.GoalsFor - r.GoalsAgainst).ThenByDescending(r => r.GoalsFor)
            .ToList();
        if (move.Best is { } best) rows = rows.Take(best).ToList();
        else if (move.Worst is { } worst) rows = rows.TakeLast(worst).ToList();
        return rows.Select(r => r.ClubId).ToList();
    }

    /// <summary>
    /// The plain rule for a tiered competition whose file names no movements: each group's winner
    /// goes up and each group's bottom club comes down.
    /// </summary>
    void Swap(CompetitionDef competition, int previous, List<string> tiers, Dictionary<string, List<long>> members)
    {
        var standings = tiers.ToDictionary(t => t, t => StandingsOf(previous, competition.Id, t));
        for (var i = 0; i + 1 < tiers.Count; i++)
        {
            var (above, below) = (tiers[i], tiers[i + 1]);
            var moves = Math.Min(standings[above].Count, standings[below].Count);
            if (moves == 0) continue;
            var down = standings[above].OrderBy(g => g.Key).Take(moves).Select(g => g.Value[^1]).ToList();
            var up = standings[below].OrderBy(g => g.Key).Take(moves).Select(g => g.Value[0]).ToList();
            members[above] = members[above].Except(down).Concat(up).ToList();
            members[below] = members[below].Except(up).Concat(down).ToList();
        }
    }

    // ---- the day ----

    /// <summary>
    /// Every national-team stage that begins today is drawn and laid out, and every match of one
    /// dated today is played and rated.
    /// </summary>
    internal int PlayNationalCupDay(DateOnly day)
    {
        var competitions = NationalCompetitions().ToList();
        if (competitions.Count == 0) return 0;
        EnsureNationalTeamsOnce();
        SeedRatings();

        foreach (var (body, competition) in competitions)
        {
            if (TournamentYear(competition) is not { } fileYear) continue;
            // an edition can run over several calendar years (South American qualifying: three),
            // so every one still under way today is looked at
            foreach (var edition in Enumerable.Range(day.Year - Math.Max(1, Cycle.Span(competition)), Math.Max(1, Cycle.Span(competition)) + 1).Reverse())
            {
                // a Euro is played every four years, not every summer: the years between have none
                if (!Cycle.Plays(competition, edition)) continue;
                var shift = edition - fileYear;
                var schedule = TournamentSchedule(competition, shift);
                foreach (var stage in competition.Stages)
                {
                    if (!schedule.TryGetValue(stage.Id, out var dates) || dates[0] != day
                        || StageDrawn(edition, competition.Id, stage.Id)) continue;
                    if (!EditionStarted(edition, competition.Id))
                    {
                        // a tournament or qualifying under way before the career began isn't joined half-way
                        if (BeganBeforeTheCareer(schedule)) continue;
                        BeginNationalEdition(body, competition, edition);
                    }
                    // an edition another competition has started already, by sending teams in
                    // before its own first day (the Nations League to the Gold Cup's prelims),
                    // still gets the places its own rules give (hosts, guests, ranking places) on that day
                    else if (stage.Id == FirstStage(schedule) && !BeganBeforeTheCareer(schedule))
                        BeginNationalEdition(body, competition, edition);
                    Draw(body, competition, stage, dates, edition);
                }
            }
        }

        // the ranking moves with the results, so what is still to play is noted before the day is
        // played and read back after
        var due = _conn.Rows<(long Id, string Competition, long Home, long Away)>("""
            SELECT m.id, m.competition, m.home_club_id, m.away_club_id FROM career_cont_match m
            JOIN club h ON h.id = m.home_club_id
            WHERE m.date = @day AND m.home_goals IS NULL AND h.kind = @kind
            """, new { day = Iso(day), kind = Schemas.ClubKindNation });
        var played = PlayContinentalMatches(day);
        // a knockout round whose field the day has just decided is drawn now, for its own days,
        // rather than on the first of them — as the clubs' are (CareerGame.Continental, CareerGame.Draws)
        DrawStagesAhead(day, competitions, TournamentYear,
            (competition, edition, fileYear) => TournamentSchedule(competition, edition - fileYear),
            competition => Enumerable.Range(day.Year - Math.Max(1, Cycle.Span(competition)), Math.Max(1, Cycle.Span(competition)) + 1));
        // the groups of a campaign still to begin are drawn months ahead, as the real draws are, so
        // its matches are in the calendar long before the first of them (rather than on its day)
        DrawOpeningStagesAhead(day, competitions, TournamentYear,
            (competition, edition, fileYear) => TournamentSchedule(competition, edition - fileYear),
            _ => [day.Year, day.Year + 1], club: false,
            (body, competition, stage, edition, schedule) =>
            {
                // as on the first day: the edition's places, even when another competition has sent
                // teams in already (the Nations League to the Gold Cup's prelims)
                if (!EditionStarted(edition, competition.Id) || stage.Id == FirstStage(schedule))
                    BeginNationalEdition(body, competition, edition);
            });
        // a tournament's squads are picked when its first match comes round, not in a window
        if (Calendar().Tournaments.FirstOrDefault(t =>
                string.CompareOrdinal(t.From, Iso(day)) <= 0 && string.CompareOrdinal(Iso(day), t.To) <= 0) is { } tournament)
            TellTheManagerAboutCallUps(tournament.Id, $"the {tournament.Name}", day);
        if (due.Count == 0) return played;

        // every confederation runs a "wcq", so a competition id is not unique across the bodies;
        // a match records the bare id, and what these ids are worth is the same either way
        var importance = competitions
            .GroupBy(x => x.Competition.Id, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.Max(x => ImportanceOf(x.Competition)), StringComparer.Ordinal);
        foreach (var m in due)
        {
            var score = _conn.Rows<(long? Home, long? Away)>(
                "SELECT home_goals, away_goals FROM career_cont_match WHERE id = @id", new { id = m.Id }).FirstOrDefault();
            if (score.Home is not { } h || score.Away is not { } a) continue;
            RateResult(m.Home, m.Away, (int)h, (int)a, importance.GetValueOrDefault(m.Competition, MatchImportance.Friendly));
        }
        return played;
    }
}
