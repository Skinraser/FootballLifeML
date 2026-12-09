using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// A country's board: its association, and what it asks of its manager (docs/manager-market.md,
// "A country's board").
//
// The same rule as a club's objectives (CareerGame.Objectives): an ask is WRITTEN DOWN, once,
// before the campaign it is for, and the campaign is judged against it as written. A country has
// no season, so there is no 1 July to write them on: each campaign — a qualifying campaign, a
// finals tournament, a Nations League — gets its ask a month before its first match, for every
// country in it, from where the ranking puts that country in the field on that day:
//
//   qualifying      go through, when the ranking has it among the countries that will; a bonus otherwise
//   a finals        the round its seed reaches: the top seed to win it, the second to the final...
//   Nations League  its place in its group, from where it stands in its league
//
// When the campaign is over each ask is closed — met or missed, and by how much, in the
// disappointments an association adds up against its manager. Those, faded with time, are its
// confidence in him, and the day they pass its patience it changes him.
public sealed partial class CareerGame
{
    /// <summary>Days before a campaign's first match that its association says what it expects.</summary>
    internal const int NationNoticeDays = 30;

    public static class NationObjectiveKinds
    {
        public const string Qualifying = "qualifying";
        public const string Finals = "finals";
        public const string NationsLeague = "nations-league";
    }

    internal sealed record NationObjectiveRow(long Id, long Team, string Tag, string Body, string Competition, long Edition,
                                              string Kind, string? Stage, string Name, long Seed, long Field, long Target,
                                              string Text, string Detail, string? Misses, string SetOn, string? Outcome, string? ResultText,
                                              double? Points, string? LastMatch, string? ClosedOn);

    const string NationObjectiveColumns =
        "id AS Id, team AS Team, tag AS Tag, body AS Body, competition AS Competition, edition AS Edition, kind AS Kind, " +
        "stage AS Stage, name AS Name, seed AS Seed, field AS Field, target AS Target, text AS Text, detail AS Detail, misses AS Misses, " +
        "set_on AS SetOn, outcome AS Outcome, result_text AS ResultText, points AS Points, last_match AS LastMatch, " +
        "closed_on AS ClosedOn";

    static string CampaignTag(BodyStructure body, CompetitionDef competition, int edition) => $"{body.Id}/{competition.Id}:{edition}";

    // ---- what is asked ----

    /// <summary>
    /// Writes the ask of every country in every campaign whose first match is a month away or
    /// nearer, where it has not been written yet. A country that joins a campaign once it is under
    /// way — a qualifier entered in the finals, a side entered in a later round — is asked the day
    /// it is entered. Run each day; cheap when there is nothing to write.
    /// </summary>
    internal void SetNationalObjectives(DateOnly day)
    {
        var c = Current;
        if (c == null) return;
        foreach (var (body, competition) in NationalCompetitions())
        {
            // Oceania is left out of the career's football (docs/national-teams.md), and nobody is judged on it
            if (string.Equals(body.Id, "ofc", StringComparison.OrdinalIgnoreCase)) continue;
            if (TournamentYear(competition) is not { } fileYear) continue;
            var span = Math.Max(1, Cycle.Span(competition));
            for (var edition = day.Year - span; edition <= day.Year + 1; edition++)
            {
                if (!Cycle.Plays(competition, edition)) continue;
                var schedule = TournamentSchedule(competition, edition - fileYear);
                if (schedule.Count == 0) continue;
                var days = schedule.Values.SelectMany(d => d).ToList();
                if (day < days.Min().AddDays(-NationNoticeDays) || day > days.Max()) continue;
                if (BeganBeforeTheCareer(schedule)) continue;
                var tag = CampaignTag(body, competition, edition);
                var asked = _conn.Rows<long>("SELECT team FROM career_nation_ask WHERE tag = @tag", new { tag }).ToHashSet();
                var started = EditionStarted(edition, competition.Id);
                // before the edition starts its whole field is known from its rules and is asked
                // at once; after, only whoever has been entered since
                if (!started && asked.Count > 0) continue;
                var members = body.Kind == "world" ? null : NationalTeamsOf(body).ToHashSet();
                var field = _conn.Rows<(string Stage, long Club)>(
                        "SELECT stage, club_id FROM career_cont_entry WHERE competition = @id AND edition = @edition",
                        new { id = competition.Id, edition })
                    .Concat(started ? [] : PlannedField(body, competition, edition))
                    .Where(x => members == null || members.Contains(x.Club))
                    .GroupBy(x => x.Club)
                    // a country entered at more than one stage (a later round after a bye) entered at the first
                    .Select(g => (Stage: g.OrderBy(x => competition.Stages.FindIndex(s => s.Id == x.Stage)).First().Stage, Club: g.Key))
                    .ToList();
                if (field.Count == 0 || field.All(x => asked.Contains(x.Club))) continue;
                var name = NationCampaignName(body, competition, edition, days.Max());
                var points = _conn.Rows<(long Club, double Points)>("SELECT club_id, points FROM career_nation_rating WHERE club_id IN @ids",
                    new { ids = field.Select(x => x.Club).ToList() }).ToDictionary(x => x.Club, x => x.Points);
                foreach (var (stage, team) in field.Where(x => !asked.Contains(x.Club)))
                {
                    var ask = competition.Tiers ? LeagueAsk(competition, field, points, stage, team)
                        : IsQualifying(competition) ? QualifyingAsk(body, competition, field, points, team, name)
                        : FinalsAsk(competition, field, points, team, name);
                    if (ask == null) continue;
                    var a = ask.Value;
                    var country = ClubName(team);
                    var detail = a.Detail.Replace("{country}", country);
                    _conn.Execute("""
                        INSERT OR IGNORE INTO career_nation_ask
                            (team, tag, body, competition, edition, kind, stage, name, seed, field, target, text, detail, misses, set_on)
                        VALUES (@team, @tag, @body, @competition, @edition, @kind, @stage, @name, @seed, @field, @target, @text, @detail, @misses, @on)
                        """, new Dictionary<string, object?>
                    {
                        ["team"] = team, ["tag"] = tag, ["body"] = body.Id, ["competition"] = competition.Id, ["edition"] = edition,
                        ["kind"] = a.Kind, ["stage"] = a.Stage, ["name"] = name, ["seed"] = a.Seed, ["field"] = a.Field,
                        ["target"] = a.Target, ["text"] = a.Text, ["detail"] = detail, ["on"] = Iso(day),
                        ["misses"] = System.Text.Json.JsonSerializer.Serialize(a.Misses),
                    });
                    if (team == c.NationClubId)
                        Send(day, "board", $"Your {name} objective: {a.Text}",
                             $"The association has said what it expects of {country} in {name}: {LowerFirst(a.Text)}. {detail} " +
                             $"{Stakes(a.Misses, c)} It will judge the campaign against this once it is over.",
                             importance: Importance.Stop,
                             data: new { card = "objectives", stage = "added", label = name, transferBudget = (long?)null,
                                         items = new[] { new { name, kind = a.Kind, text = a.Text, detail } } });
                }
            }
        }
    }

    /// <summary>What an association asks of one country in one campaign, before the country's name is put in.</summary>
    internal readonly record struct NationAsk(string Kind, string? Stage, int Seed, int Field, int Target, string Text, string Detail,
                                              IReadOnlyList<NationMiss> Misses);

    /// <summary>
    /// One way of falling short of an ask, and the disappointments it would cost by the same
    /// measure the campaign will be judged by: "missing out", "going out in the group stage".
    /// Kept with the ask, so what is at stake can be read against the manager in charge.
    /// </summary>
    internal sealed record NationMiss(string What, double Cost);

    /// <summary>Where the ranking puts a country among a field, 1 the best.</summary>
    static int SeedAmong(IEnumerable<long> field, Dictionary<long, double> points, long team) =>
        1 + field.Count(t => t != team && points.GetValueOrDefault(t) > points.GetValueOrDefault(team));

    /// <summary>
    /// A qualifying campaign: go through, if the ranking says the country will. How firmly it is
    /// asked is how sure it was — <see cref="Favoured"/>, the same measure the campaign is judged by.
    /// </summary>
    internal NationAsk? QualifyingAsk(BodyStructure body, CompetitionDef competition, List<(string Stage, long Club)> field,
                             Dictionary<long, double> points, long team, string name)
    {
        var places = FinalsPlacesCount(body, competition);
        if (places <= 0) return null;
        var finals = FinalsFor(body, competition)?.Competition.Name ?? "finals";
        var n = field.Count;
        var seed = SeedAmong(field.Select(x => x.Club), points, team);
        var standing = $"The ranking puts {{country}} {Ordinal(seed)} of the {n} in it, and {places} go through.";
        if (seed > places)
            return new NationAsk(NationObjectiveKinds.Qualifying, null, seed, n, places, $"Going to the {finals} would be a bonus",
                $"{standing} Nobody expects it, and going through anyway would earn its manager credit.", []);
        return new NationAsk(NationObjectiveKinds.Qualifying, null, seed, n, places, $"Qualify for the {finals}", standing,
            [new NationMiss("missing out", QualifyingVerdict(seed, places, false, "").Points)]);
    }

    /// <summary>
    /// A finals tournament: the round its seed reaches — the stages a winner plays through, from
    /// the biggest of them, each the size its file gives it, and the furthest of them that still
    /// holds that many countries. The top seed is asked to win it.
    /// </summary>
    internal NationAsk? FinalsAsk(CompetitionDef competition, List<(string Stage, long Club)> field, Dictionary<long, double> points,
                         long team, string name)
    {
        var path = WinnersPath(competition);
        if (path.Count == 0) return null;
        var n = Math.Max(field.Count, competition.Stages[path[0]].Clubs ?? 0);
        var seed = SeedAmong(field.Select(x => x.Club), points, team);
        var sizes = StageSizes(competition, path);
        var reach = path.Where((_, i) => sizes[i] >= seed).DefaultIfEmpty(path[0]).Last();
        var standing = $"{{country}} go in {Ordinal(seed)} of {n} by the ranking.";
        // where a country going out at a stage finishes: in the middle of the places that stage's losers share
        double OutAt(int i) => i + 1 < sizes.Count ? (sizes[i + 1] + 1 + sizes[i]) / 2.0 : 2;
        double Cost(int i) => FinalsVerdict(seed, (int)Math.Round(OutAt(i)), n, false, "", "").Points;
        string OutIn(int i) => i == path.Count - 1 ? "losing the final" : $"going out in the {competition.Stages[path[i]].Name.ToLowerInvariant()}";
        var at = path.IndexOf(reach);
        if (seed == 1)
        {
            var misses = new List<NationMiss> { new(OutIn(0), Cost(0)) };
            if (path.Count > 1) misses.Add(new(OutIn(path.Count - 1), Cost(path.Count - 1)));
            return new NationAsk(NationObjectiveKinds.Finals, null, seed, n, competition.Stages.Count, $"Win the {competition.Name}",
                standing, misses);
        }
        var stage = competition.Stages[reach];
        if (at <= 0)
            return new NationAsk(NationObjectiveKinds.Finals, null, seed, n, reach, $"Do yourselves justice in the {stage.Name.ToLowerInvariant()}",
                $"{standing} Nobody expects more than taking part; getting further would earn its manager credit.", []);
        var words = reach == path[^1] ? "Reach the final" : $"Reach the {stage.Name.ToLowerInvariant()}";
        // the worst of it, going out at the first stage, and the nearest, one round short
        var falls = new List<NationMiss> { new(OutIn(0), Cost(0)) };
        if (at - 1 > 0) falls.Add(new(OutIn(at - 1), Cost(at - 1)));
        return new NationAsk(NationObjectiveKinds.Finals, null, seed, n, reach, words, standing, falls);
    }

    /// <summary>
    /// A Nations League: a place in the country's group. Its league is drawn into groups from pots
    /// by the ranking, so the strongest of a league are expected to win their groups, the next to
    /// finish second, and so on — and the ask says what each place leads to.
    /// </summary>
    NationAsk? LeagueAsk(CompetitionDef competition, List<(string Stage, long Club)> field, Dictionary<long, double> points,
                         string stage, long team)
    {
        var def = competition.Stages.FirstOrDefault(s => s.Id == stage);
        if (def == null || def.Kind != "groups") return null;
        var league = field.Where(x => x.Stage == stage).Select(x => x.Club).ToList();
        var groups = Math.Max(1, def.Groups ?? 1);
        var size = (int)Math.Ceiling(league.Count / (double)groups);
        if (size < 2) return null;
        var seed = SeedAmong(league, points, team);
        var place = Math.Min(size, (seed - 1) / groups + 1);
        var text = place == 1 ? "Win your group" : place == size ? "Avoid finishing bottom of your group" : $"Finish {Ordinal(place)} or better in your group";
        if (place == size) place = size - 1;
        var leads = string.Join("; ", def.Out.Where(f => f.Who == "places" && f.Places.Count > 0).Select(f =>
        {
            var to = competition.Stages.FirstOrDefault(s => s.Id == f.To)?.Name ?? f.To;
            var range = f.Places[0] == f.Places[^1] ? Ordinal(f.Places[0]) : $"{Ordinal(f.Places[0])} and {Ordinal(f.Places[^1])}";
            var some = f.Best is { } b ? $" (the best {b})" : f.Worst is { } w ? $" (the worst {w})" : "";
            return $"{range}{some} go to the {to.ToLowerInvariant()}";
        }));
        var misses = new List<NationMiss> { new("finishing bottom", NationsLeagueVerdict(place, size, size, "").Points) };
        if (place + 1 < size) misses.Add(new($"finishing {Ordinal(place + 1)}", NationsLeagueVerdict(place, place + 1, size, "").Points));
        return new NationAsk(NationObjectiveKinds.NationsLeague, stage, seed, size, place, text,
            $"{{country}} are the {Ordinal(seed)} strongest of the {league.Count} in {def.Name}, drawn into groups of {size}." +
            (leads.Length > 0 ? $" {char.ToUpperInvariant(leads[0])}{leads[1..]}." : ""), misses);
    }

    /// <summary>The stages a finals winner plays through, from the biggest (the group stage) to the final.</summary>
    static List<int> WinnersPath(CompetitionDef competition)
    {
        if (competition.Stages.Count == 0) return [];
        var index = competition.Stages.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);
        var start = competition.Stages.Select((s, i) => (s, i)).OrderByDescending(x => x.s.Clubs ?? 0).ThenBy(x => x.i).First().i;
        var path = new List<int> { start };
        while (competition.Stages[path[^1]].Out.FirstOrDefault(f => f.Who is "winners" or "places" && index.ContainsKey(f.To)) is { } next
               && !path.Contains(index[next.To]))
            path.Add(index[next.To]);
        return path;
    }

    /// <summary>How many countries play each stage of a path: its file's size, or half the stage before a knockout.</summary>
    static List<int> StageSizes(CompetitionDef competition, List<int> path)
    {
        var sizes = new List<int>();
        foreach (var i in path)
            sizes.Add(competition.Stages[i].Clubs ?? (sizes.Count == 0 ? 2 : Math.Max(1, sizes[^1] / 2)));
        return sizes;
    }

    /// <summary>
    /// "FIFA World Cup 2030 qualifying": a qualifying campaign is named for the finals it is for,
    /// not for the year it happened to end in; a play-off keeps its own name.
    /// </summary>
    string NationCampaignName(BodyStructure body, CompetitionDef competition, int edition, DateOnly ended)
    {
        var own = CampaignName(competition, edition - (TournamentYear(competition) ?? edition), ended);
        if (!IsQualifying(competition) || competition.Name.Contains("play-off", StringComparison.OrdinalIgnoreCase)
            || FinalsFor(body, competition) is not { } fin || TournamentYear(fin.Competition) is not { } finYear)
            return own;
        var into = Enumerable.Range(edition, 5).FirstOrDefault(e => Cycle.Plays(fin.Competition, e), edition);
        return $"{CampaignName(fin.Competition, into - finYear, new DateOnly(into, 7, 1))} qualifying";
    }

    // ---- what became of it ----

    /// <summary>
    /// Closes every ask of a campaign that is over: met or missed, and what it costs the manager
    /// in disappointments. A campaign is over the day after its last day, once every match of it
    /// has been played. Returns the countries judged today.
    /// </summary>
    internal List<long> JudgeNationalCampaigns(DateOnly day)
    {
        var judged = new List<long>();
        var c = Current;
        var open = _conn.Rows<NationObjectiveRow>($"SELECT {NationObjectiveColumns} FROM career_nation_ask WHERE outcome IS NULL")
            .GroupBy(r => r.Tag).ToList();
        if (open.Count == 0) return judged;
        var competitions = NationalCompetitions().ToList();
        foreach (var campaign in open)
        {
            var first = campaign.First();
            var found = competitions.FirstOrDefault(x => x.Body.Id == first.Body && x.Competition.Id == first.Competition);
            if (found.Competition == null || TournamentYear(found.Competition) is not { } fileYear) continue;
            var (body, competition) = found;
            var edition = (int)first.Edition;
            var days = TournamentSchedule(competition, edition - fileYear).Values.SelectMany(d => d).ToList();
            if (days.Count == 0 || days.Max() >= day) continue;
            var members = body.Kind == "world" ? null : NationalTeamsOf(body).ToHashSet();
            var matches = _conn.Rows<(long Home, long Away, string Stage, long? HomeGoals, string Date)>("""
                SELECT home_club_id, away_club_id, stage, home_goals, date FROM career_cont_match
                WHERE competition = @id AND edition = @edition
                """, new { id = competition.Id, edition })
                .Where(m => members == null || members.Contains(m.Home) || members.Contains(m.Away)).ToList();
            if (matches.Any(m => m.HomeGoals == null)) continue;
            var f = matches.Count == 0 ? null : FieldOf(competition, edition, matches);
            foreach (var o in campaign)
            {
                var team = o.Team;
                var mine = matches.Where(m => m.Home == team || m.Away == team).ToList();
                if (f == null || mine.Count == 0 || !f.Teams.Contains(team))
                {
                    // entered and never played (withdrawn, or the campaign never happened): nothing to judge
                    _conn.Execute("UPDATE career_nation_ask SET outcome = 'void', points = 0, closed_on = @day WHERE id = @id",
                        new { day = Iso(day), id = o.Id });
                    continue;
                }
                var (points, line, met) = Verdict(body, competition, edition, f, o);
                _conn.Execute("""
                    UPDATE career_nation_ask
                    SET outcome = @outcome, result_text = @line, points = @points, last_match = @last, closed_on = @day
                    WHERE id = @id
                    """, new { outcome = met ? "met" : "missed", line, points, last = mine.Max(m => m.Date), day = Iso(day), id = o.Id });
                judged.Add(team);
                if (c != null && team == c.NationClubId && string.CompareOrdinal(mine.Max(m => m.Date), NationSince() ?? "") > 0)
                {
                    var total = NationVerdicts(day, c).FirstOrDefault(r => r.Team == team).Total;
                    var confidence = NationConfidence(total, NationPatience(c, team));
                    Send(day, "board", met ? $"{o.Name}: the association is satisfied" : $"{o.Name}: the association is disappointed",
                         $"It asked: {LowerFirst(o.Text)}. {ClubName(team)} {line}. " +
                         $"Its confidence in you is {confidence}% — {Board.Mood(confidence).ToLowerInvariant()}.",
                         importance: met ? Importance.Normal : Importance.Stop);
                }
            }
        }
        return judged;
    }

    /// <summary>One country's campaign against its ask: the disappointments it costs, the line that says so, and whether it was met.</summary>
    (double Points, string Line, bool Met) Verdict(BodyStructure body, CompetitionDef competition, int edition, CampaignField f,
                                                   NationObjectiveRow o)
    {
        var team = o.Team;
        var seed = (int)o.Seed;
        switch (o.Kind)
        {
            case NationObjectiveKinds.Qualifying:
            {
                var through = Qualified(body, competition, edition, team);
                var (points, line) = QualifyingVerdict(seed, (int)o.Target, through, o.Name);
                return (points, line, through || seed > o.Target);
            }
            case NationObjectiveKinds.NationsLeague:
            {
                var place = ContinentalStandings(edition, competition.Id, o.Stage ?? "").FirstOrDefault(r => r.ClubId == team)?.Position ?? 0;
                if (place == 0) return (0, $"played in {o.Name}", true);
                var (points, line) = NationsLeagueVerdict((int)o.Target, place, (int)o.Field, o.Name);
                return (points, line, place <= o.Target);
            }
            default:
            {
                var won = team == f.Winner;
                var furthest = f.Furthest[team];
                var stage = competition.Stages[furthest];
                // the losing semi-finalists' match for third is not a round they went out in
                var stageName = stage.Name.Contains("third", StringComparison.OrdinalIgnoreCase) ? "semi-finals" : stage.Name.ToLowerInvariant();
                var (points, line) = FinalsVerdict(seed, f.Achieved(team), Math.Max((int)o.Field, f.Teams.Count), won, stageName, o.Name);
                var met = won || (o.Target < competition.Stages.Count && furthest >= o.Target);
                return (points, line, met);
            }
        }
    }

    /// <summary>
    /// A Nations League group, to an association: places below the one it asked for, against the
    /// size of the group, weighed by how much was expected — a third of what a finals tournament
    /// costs, because a Nations League is the least of a country's campaigns.
    /// </summary>
    internal static (double Points, string Line) NationsLeagueVerdict(int asked, int place, int group, string name)
    {
        var short_ = (place - asked) / (double)Math.Max(2, group);
        var points = short_ > 0 ? short_ * 1.5 * Favoured(asked, group) * 0.35 : Math.Max(-0.5, short_);
        return (points, $"finished {Ordinal(place)} of {group} in its {name} group, asked for {Ordinal(asked)}");
    }

    /// <summary>
    /// Every country's disappointments under its present manager: its closed campaigns from the
    /// last three years whose last match came after he did, each faded by half a year on.
    /// </summary>
    internal List<(long Team, double Total, string Latest)> NationVerdicts(DateOnly day, Row c)
    {
        var changes = _conn.Rows<(long Club, string Date)>("SELECT club_id, date FROM career_manager_change")
            .ToDictionary(x => x.Club, x => x.Date);
        if (c.NationClubId is { } mine && NationSince() is { } started) changes[mine] = started;
        var rows = _conn.Rows<(long Team, string Date, string Last, double Points, string Line)>("""
            SELECT team, closed_on, last_match, points, result_text FROM career_nation_ask
            WHERE points IS NOT NULL AND outcome IN ('met', 'missed') AND closed_on >= @from AND closed_on <= @day
            """, new { from = Iso(day.AddYears(-3)), day = Iso(day) });
        return rows
            .Where(r => !changes.TryGetValue(r.Team, out var since) || string.CompareOrdinal(r.Last, since) > 0)
            .GroupBy(r => r.Team)
            .Select(g => (g.Key, g.Sum(r => Faded(r.Points, r.Date, day)), g.OrderByDescending(r => r.Date).First().Line))
            .ToList();
    }

    static double Faded(double points, string closed, DateOnly day) =>
        points * Math.Pow(0.5, (day.DayNumber - DateOnly.ParseExact(closed, "yyyy-MM-dd", CultureInfo.InvariantCulture).DayNumber) / 365.0);

    /// <summary>
    /// An association's confidence in its manager, on the club board's 0-100 scale: 60 with nothing
    /// held against him, rising with credit, and down to 10 the day his disappointments reach its
    /// patience — which is the day it changes him.
    /// </summary>
    internal static int NationConfidence(double disappointments, double patience) =>
        Math.Clamp((int)Math.Round(Board.StartConfidence - 50 * disappointments / Math.Max(0.01, patience)), 0, 100);

    string? NationSince() => _conn.ExecuteScalar<string?>(
        "SELECT started FROM career_job WHERE kind = 'nation' AND ended IS NULL ORDER BY id DESC LIMIT 1");

    // ---- what is at stake ----

    /// <summary>
    /// What falling short of an ask would do to you, as things stand today: read against what your
    /// association already holds against you and what it will stand. The ask itself was written
    /// once and does not move; this reading does, because it is about you, not the campaign — a
    /// good tournament before it buys you room, a bad one takes it away.
    /// </summary>
    internal string Stakes(IReadOnlyList<NationMiss> misses, Row c)
    {
        if (c.NationClubId is not { } team) return "";
        var held = NationVerdicts(c.Date, c).FirstOrDefault(r => r.Team == team).Total;
        return StakesFor(misses, held, NationPatience(c, team));
    }

    internal static string StakesFor(IReadOnlyList<NationMiss> misses, double held, double patience)
    {
        if (misses.Count == 0) return "Nobody would hold it against you if it does not happen.";
        var parts = misses.Select(m =>
        {
            var after = NationConfidence(held + m.Cost, patience);
            var words = held + m.Cost >= patience ? "would cost you the job"
                : after < Board.WarningBelow ? "would leave your job hanging by a thread"
                : m.Cost >= 0.05 ? "would be held against you"
                : "would hardly be held against you";
            return $"{m.What} {words}";
        }).ToList();
        return $"As things stand, {string.Join("; ", parts)}.";
    }

    static IReadOnlyList<NationMiss> MissesOf(string? json) =>
        string.IsNullOrEmpty(json) ? [] : System.Text.Json.JsonSerializer.Deserialize<List<NationMiss>>(json) ?? [];

    // ---- the screen ----

    /// <summary>
    /// Your country's board: its confidence in you, what it has asked of you for the campaigns
    /// ahead, and what became of what it asked since you came.
    /// </summary>
    public NationBoardView? NationBoard()
    {
        var c = Require();
        if (c.NationClubId is not { } team) return null;
        SetNationalObjectives(c.Date);
        var since = NationSince() ?? c.GameDate;
        var patience = NationPatience(c, team);
        var counted = _conn.Rows<(long Id, string Closed, string Last, double Points)>("""
            SELECT id, closed_on, last_match, points FROM career_nation_ask
            WHERE team = @team AND outcome IN ('met', 'missed') AND closed_on >= @from
            """, new { team, from = Iso(c.Date.AddYears(-3)) })
            .Where(r => string.CompareOrdinal(r.Last, since) > 0)
            .ToDictionary(r => r.Id, r => Faded(r.Points, r.Closed, c.Date));
        var total = counted.Values.Sum();
        var confidence = NationConfidence(total, patience);
        var asks = _conn.Rows<NationObjectiveRow>($"""
            SELECT {NationObjectiveColumns} FROM career_nation_ask
            WHERE team = @team AND (outcome IS NULL OR (outcome <> 'void' AND closed_on >= @since))
            ORDER BY outcome IS NOT NULL, CASE WHEN outcome IS NULL THEN set_on END, closed_on DESC, id
            """, new { team, since = since[..Math.Min(10, since.Length)] })
            .Select(o => new NationObjectiveView(o.Id, o.Kind, o.Name, o.Text, o.Detail, o.SetOn, o.Outcome, o.ResultText,
                counted.TryGetValue(o.Id, out var w) ? Math.Round(w, 2) : null,
                o.Outcome == null ? StakesFor(MissesOf(o.Misses), total, patience) : null))
            .ToList();
        return new NationBoardView(team, ClubName(team), confidence, Board.Mood(confidence), Math.Round(total, 2), patience, since, asks);
    }
}

/// <param name="Weight">What it still counts against you, in disappointments, faded with time;
/// below 0 a credit. Null for an ask still open.</param>
/// <param name="Stakes">For an ask still open: what falling short would do to you, as things stand today.</param>
public sealed record NationObjectiveView(long Id, string Kind, string Name, string Text, string Detail, string SetOn,
                                         string? Outcome, string? ResultText, double? Weight, string? Stakes = null);

/// <param name="Disappointment">The campaigns held against you, faded, in disappointments.</param>
/// <param name="Patience">How many it will stand before it changes you.</param>
public sealed record NationBoardView(long Team, string Name, int Confidence, string Mood, double Disappointment, double Patience,
                                     string Since, IReadOnlyList<NationObjectiveView> Objectives);
