using System.Text.RegularExpressions;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Engine;

// What managing a country does to your reputation (docs/reputation.md, "A country's campaigns").
//
// A country has no season. Its football is a run of campaigns — a qualifying group, a finals
// tournament, a Nations League — that start and finish on their own dates, so each is written up
// on the day it is over rather than on 30 June. A campaign is weighed the way a club season is:
// it is worth a STANDING, the reputation of a manager who had exactly that campaign, and yours
// moves part of the way toward it. Only a smaller part: a country plays a dozen matches a year to
// a club's fifty, and the market reads a club season as the truer test of a manager.
public sealed partial class CareerGame
{
    /// <summary>How much of the gap to a campaign's standing your reputation closes: half a club season's.</summary>
    const double NationPull = 0.2;

    /// <summary>The most one campaign can move it, either way.</summary>
    const int NationStep = 4;

    /// <summary>Winning a finals tournament may move it further: a World Cup has to be able to stand out.</summary>
    const int NationTitleStep = 6;

    /// <summary>
    /// Writes up every campaign of your country's that has finished. Run each day: a campaign is
    /// over when the last of its days has gone and every match of it has been played, which can be
    /// a day after its final when your own match was the one left. Each is written once.
    /// </summary>
    internal void SettleNationalCampaigns(DateOnly day)
    {
        var c = Require();
        if (c.NationClubId is not { } team) return;
        var started = _conn.ExecuteScalar<string?>(
            "SELECT started FROM career_job WHERE kind = 'nation' AND ended IS NULL ORDER BY id DESC LIMIT 1");
        if (started == null) return;

        foreach (var (body, competition) in NationalCompetitions())
        {
            if (TournamentYear(competition) is not { } fileYear) continue;
            // the editions your country has played in lately; a qualifying campaign runs over
            // two or three years, so the look-back is long enough for one
            var editions = _conn.Rows<long>("""
                SELECT DISTINCT edition FROM career_cont_match
                WHERE competition = @id AND edition >= @from AND (home_club_id = @team OR away_club_id = @team)
                """, new { id = competition.Id, from = day.Year - 3, team });
            foreach (var edition in editions)
            {
                var tag = $"nation:{body.Id}/{competition.Id}:{edition}";
                if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_reputation WHERE tag = @tag", new { tag }) > 0) continue;
                var days = TournamentSchedule(competition, (int)edition - fileYear).Values.SelectMany(d => d).ToList();
                if (days.Count == 0 || days.Max() > day) continue;
                // every confederation runs a "wcq", so a competition id is shared across bodies:
                // this body's campaign is the one played by its own members
                var members = body.Kind == "world" ? null : NationalTeamsOf(body).ToHashSet();
                if (members != null && !members.Contains(team)) continue;
                var matches = _conn.Rows<(long Home, long Away, string Stage, long? HomeGoals, string Date)>("""
                    SELECT home_club_id, away_club_id, stage, home_goals, date FROM career_cont_match
                    WHERE competition = @id AND edition = @edition
                    """, new { id = competition.Id, edition })
                    .Where(m => members == null || members.Contains(m.Home) || members.Contains(m.Away)).ToList();
                if (matches.Any(m => m.HomeGoals == null)) continue;
                // a campaign you were there for: your country played under you at least once
                var yours = matches.Where(m => m.Home == team || m.Away == team).ToList();
                if (yours.Count == 0 || string.CompareOrdinal(yours.Max(m => m.Date), started) < 0) continue;
                var worth = WeighCampaign(c, team, body, competition, (int)edition, matches);
                var cap = worth.WonFinals ? NationTitleStep : NationStep;
                var delta = Math.Clamp((int)Math.Round((worth.Standing - (int)c.Reputation) * NationPull), -NationStep, cap);
                var name = CampaignName(competition, (int)edition - fileYear, days.Max());
                var after = MoveReputation(c, day, c.SeasonYear, delta, tag, $"{name} with {ClubName(team)}",
                    $"{worth.Detail} That is a campaign for a manager of about {worth.Standing}; you were {c.Reputation}. " +
                    "A country's campaign counts for half what a club season does.");
                var moved = after - (int)c.Reputation;
                Send(day, "news", $"{name}: {(moved > 0 ? $"your reputation rises to {after}" : moved < 0 ? $"your reputation falls to {after}" : "your reputation holds")}",
                    $"{worth.Detail} " + (moved == 0
                        ? $"Your reputation stays at {after}: about what a campaign like this is worth to a manager of your standing."
                        : $"Your reputation {(moved > 0 ? "rises" : "falls")} by {Math.Abs(moved)} to {after}."),
                    data: new { card = "reputation", campaign = name, team = CardClubOf(team), from = (int)c.Reputation, to = after, standing = worth.Standing });
                c = Require();
            }
        }
    }

    /// <summary>What a campaign was worth, and whether it ended with a finals tournament won.</summary>
    internal sealed record CampaignWorth(int Standing, string Detail, bool WonFinals);

    /// <summary>
    /// How big a campaign this was. The anchor is the standing of the country that GETS AS FAR AS
    /// YOU GOT when nothing surprising happens — the field sorted by how big its countries are,
    /// taken at the place you finished in — the same as a club season's anchor. On top of it:
    /// how far you outran or fell short of your seeding, and the silverware of a finals tournament.
    /// </summary>
    CampaignWorth WeighCampaign(Row c, long team, BodyStructure body, CompetitionDef competition, int edition,
                                List<(long Home, long Away, string Stage, long? HomeGoals, string Date)> matches)
    {
        // a competition in tiers (a Nations League) is weighed within the league you were in:
        // topping League C is not the same as reaching the finals of League A
        var f = FieldOf(competition, edition, matches, competition.Tiers ? team : null);
        var (field, furthest, positions, winner) = (f.Teams, f.Furthest, f.Positions, f.Winner);
        var n = field.Count;
        var achieved = f.Achieved(team);
        var seed = f.Seed(team);

        var ladder = field.Select(NationReputationOf).OrderByDescending(x => x).ToList();
        var anchor = ladder.Count == 0 ? NationReputationOf(team) : ladder[Math.Clamp(achieved - 1, 0, ladder.Count - 1)];
        var stageName = competition.Stages[furthest[team]].Name.ToLowerInvariant();
        var qualifying = IsQualifying(competition);
        var parts = new List<string>();
        if (team == winner) parts.Add($"you won it, seeded {Ordinal(seed)} of {n}");
        else parts.Add($"you went out in the {stageName}, about {Ordinal(achieved)} of {n} as seeded {Ordinal(seed)}");
        parts.Add($"countries of about {anchor} get that far");
        if (qualifying) parts.Add(Qualified(body, competition, edition, team)
            ? "you qualified" : "you did not qualify");

        // outrunning the ranking is worth something, as beating the board's target is for a club
        var beat = n < 2 ? 0 : Math.Clamp((int)Math.Round((seed - achieved) * 20.0 / n), -10, 10);
        if (beat > 0) parts.Add("better than the ranking said");
        else if (beat < 0) parts.Add("worse than the ranking said");

        // silverware, for a finals tournament: the clubs' scale, priced off the countries in it,
        // and a Nations League at half of that
        var silver = 0;
        var wonFinals = false;
        if (!qualifying)
        {
            var last = competition.Stages.Count - 1;
            var (what, worth) = team == winner ? ("the trophy", 14)
                : furthest[team] == last ? ("the final", 8)
                : furthest[team] == last - 1 && competition.Stages[furthest[team]].Kind != "group" ? ("the semi-finals", 4)
                : ("", 0);
            if (worth > 0)
            {
                var size = (int)Math.Round(ladder.DefaultIfEmpty(50).Average());
                silver = Math.Max(1, (int)Math.Round(worth * (0.4 + size / 100.0) * (competition.Tiers ? 0.5 : 1)));
                parts.Add(team == winner ? $"a trophy worth {silver}" : $"{what} worth {silver}");
                wonFinals = team == winner && !competition.Tiers;
            }
        }
        var standing = Math.Clamp(anchor + beat + Math.Min(silver, 20), 0, 100);
        var detail = string.Join(", ", parts);
        return new CampaignWorth(standing, char.ToUpperInvariant(detail[0]) + detail[1..] + ".", wonFinals);
    }

    /// <summary>
    /// The countries of one campaign and how far each got: the furthest stage it played, whether it
    /// won, its place in that stage's group; and where the ranking seeded each going in.
    /// </summary>
    internal sealed record CampaignField(HashSet<long> Teams, Dictionary<long, int> Furthest, Dictionary<long, int> Positions,
                                         long? Winner, Dictionary<long, double> Points)
    {
        (int Stage, int Won, int Place) Key(long t) => (Furthest[t], t == Winner ? 1 : 0, -Positions.GetValueOrDefault(t, 0));

        /// <summary>Where a country finished among the field, 1 the winner; level countries share the middle of their places.</summary>
        public int Achieved(long team)
        {
            var mine = Key(team);
            var better = Teams.Count(t => t != team && Key(t).CompareTo(mine) > 0);
            var level = Teams.Count(t => t != team && Key(t).CompareTo(mine) == 0);
            return Math.Clamp(1 + better + level / 2, 1, Math.Max(1, Teams.Count));
        }

        /// <summary>Where the ranking put a country among the field going in, 1 the best.</summary>
        public int Seed(long team) => 1 + Teams.Count(t => t != team && Points.GetValueOrDefault(t) > Points.GetValueOrDefault(team));
    }

    /// <summary>
    /// The field of a campaign. <paramref name="tierOf"/> narrows a competition in tiers to the
    /// tier that country played in.
    /// </summary>
    CampaignField FieldOf(CompetitionDef competition, int edition,
                          List<(long Home, long Away, string Stage, long? HomeGoals, string Date)> matches, long? tierOf = null)
    {
        var order = competition.Stages.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);
        var played = matches.SelectMany(m => new[] { (Team: m.Home, m.Stage), (Team: m.Away, m.Stage) })
            .Where(x => order.ContainsKey(x.Stage)).ToList();
        var field = played.Select(x => x.Team).ToHashSet();
        if (tierOf is { } who && played.Where(x => x.Team == who).Select(x => order[x.Stage]).DefaultIfEmpty(-1).Min() is var tier and >= 0)
            field = played.Where(x => order[x.Stage] == tier).Select(x => x.Team).ToHashSet();
        var winner = _conn.ExecuteScalar<long?>(
            "SELECT club_id FROM career_cont_won WHERE competition = @id AND edition = @edition AND club_id IN @field",
            new { id = competition.Id, edition, field });
        var furthest = field.ToDictionary(t => t, t => played.Where(x => x.Team == t).Select(x => order[x.Stage]).Max());
        var positions = new Dictionary<long, int>();
        foreach (var stage in furthest.Values.Distinct())
            foreach (var row in ContinentalStandings(edition, competition.Id, competition.Stages[stage].Id).Where(r => field.Contains(r.ClubId)))
                positions[row.ClubId] = row.Position;
        var points = _conn.Rows<(long Club, double Points)>("SELECT club_id, points FROM career_nation_rating WHERE club_id IN @field", new { field })
            .ToDictionary(x => x.Club, x => x.Points);
        return new CampaignField(field, furthest, positions, winner, points);
    }

    // ---- what an association makes of a campaign (its objectives are CareerGame.NationBoard) ----

    /// <summary>
    /// How sure a country was to do well, by where the ranking put it among <paramref name="of"/>:
    /// 2 for the top seed, falling evenly to next to nothing for the last of them.
    /// </summary>
    static double Favoured(int seed, int of) => 2.0 * Math.Max(0, of - seed + 1) / Math.Max(1, of);

    /// <summary>
    /// A qualifying campaign, to an association: a country the ranking had among the ones going
    /// through that did not go has failed, by as much as it was sure to go — two disappointments
    /// for the top seed, next to nothing for the last of the places, which was a coin toss — and an
    /// outsider that did go through has earned some credit.
    /// </summary>
    internal static (double Points, string Line) QualifyingVerdict(int seed, int places, bool qualified, string name)
    {
        var expected = seed <= places;
        if (!qualified && expected)
            return (Favoured(seed, places),
                    $"failed to qualify from {name}, seeded {Ordinal(seed)} with {places} going through");
        if (qualified && !expected)
            return (-0.5, $"qualified from {name} against the odds, seeded {Ordinal(seed)} with {places} going through");
        return (0, qualified ? $"qualified from {name} as expected" : $"did not qualify from {name}, as the ranking said");
    }

    /// <summary>
    /// A finals tournament, to an association: how far below its seeding the country went out,
    /// against the size of the field, weighed by how much was expected of it — a top seed out in
    /// the groups is two disappointments, a middling side out a little early a fraction of one —
    /// and going further than seeded earns some credit back.
    /// </summary>
    internal static (double Points, string Line) FinalsVerdict(int seed, int achieved, int field, bool won, string stage, string name)
    {
        var short_ = (achieved - seed) / (double)Math.Max(2, field);
        var points = short_ > 0
            ? Math.Min(2.0, short_ * 1.5 * Favoured(seed, field))
            : Math.Max(-1.0, short_ * 3.0);
        var line = won ? $"won {name}, seeded {Ordinal(seed)} of {field}"
                       : $"went out of {name} in the {stage}, seeded {Ordinal(seed)} of {field}";
        return (points, line);
    }

    /// <summary>
    /// Whether a country came through a qualifying campaign: it has been entered in the finals the
    /// campaign is for, at one of the stages its qualifiers go to (<see cref="FinalsPlaces"/>).
    /// Read off the entries rather than off its place in the table, because a place may be shared
    /// out by more than position — the Euro's eight best runners-up go through and its four worst
    /// go to the play-offs. Going on to another qualifying competition (the Asian Cup's qualifiers
    /// out of a World Cup group, the Euro play-offs) is not qualifying, and nor is a play-off stage
    /// of the finals themselves, which still has to be won.
    /// </summary>
    bool Qualified(BodyStructure body, CompetitionDef competition, int edition, long team)
    {
        if (FinalsFor(body, competition) is not { } fin) return false;
        var places = FinalsPlaces(body, competition).Select(BareStage).ToList();
        if (places.Count == 0) return false;
        // the finals edition this campaign fills: the first one played from its own year on
        var into = Enumerable.Range(edition, 5).FirstOrDefault(e => Cycle.Plays(fin.Competition, e), edition);
        return _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_cont_entry WHERE competition = @competition AND edition = @into
              AND stage IN @places AND club_id = @team
            """, new { competition = fin.Competition.Id, into, places, team }) > 0;
    }

    static string BareStage(string to) => to.Contains('/') ? to[(to.IndexOf('/') + 1)..] : to;

    /// <summary>
    /// How many countries a qualifying campaign sends to its finals, by its own file: a range of
    /// group places times the groups (no more than the best or worst it names), and a tie's winner
    /// for each tie of a knockout stage. Known before a ball is kicked, which is what lets an
    /// association say beforehand whether it expects its country to go through.
    /// </summary>
    internal int FinalsPlacesCount(BodyStructure body, CompetitionDef competition)
    {
        var places = FinalsPlaces(body, competition);
        var count = 0;
        foreach (var stage in competition.Stages)
            foreach (var flow in stage.Out.Where(f => places.Contains(f.To)))
            {
                if (flow.Who == "places" && flow.Places.Count > 0)
                {
                    var n = (flow.Places[^1] - flow.Places[0] + 1) * Math.Max(1, stage.Groups ?? 1);
                    count += (flow.Best ?? flow.Worst) is { } cap ? Math.Min(n, cap) : n;
                }
                else if (flow.Who == "winners") count += Math.Max(1, (stage.Clubs ?? 2) / 2);
            }
        return count;
    }

    /// <summary>The finals a qualifying campaign is for: the competition, not itself qualifying, that its latest stage feeds.</summary>
    (BodyStructure Body, CompetitionDef Competition)? FinalsFor(BodyStructure body, CompetitionDef competition)
    {
        var own = competition.Stages.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        return competition.Stages
            .Select(st => st.Out.Where(f => f.To.Length > 0 && !own.Contains(f.To))
                .Select(f => OwnerOfStage(body, f.To)).Where(o => o is { } x && !IsQualifying(x.Competition)).ToList())
            .LastOrDefault(x => x.Count > 0)?.First();
    }

    /// <summary>
    /// The stages a qualifying competition sends its qualifiers to, as its flows name them. The
    /// finals it is for are the competition — not itself a qualifying one — that its latest stage
    /// sends teams to: the World Cup for a World Cup qualifying campaign, though an early round of
    /// it also feeds the Asian Cup. Of that competition's stages, the ones a play-off leads into
    /// are the places; a stage whose winners go on to one of those is the play-off, not a place.
    /// </summary>
    internal HashSet<string> FinalsPlaces(BodyStructure body, CompetitionDef competition)
    {
        var own = competition.Stages.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        if (FinalsFor(body, competition) is not { } fin) return [];
        var targets = competition.Stages.SelectMany(st => st.Out).Where(f => f.To.Length > 0 && !own.Contains(f.To))
            .Where(f => OwnerOfStage(body, f.To) is { } o && o.Competition.Id == fin.Competition.Id && o.Body.Id == fin.Body.Id)
            .Select(f => f.To).ToHashSet(StringComparer.Ordinal);
        string Bare(string to) => to.Contains('/') ? to[(to.IndexOf('/') + 1)..] : to;
        var direct = targets.Select(Bare).ToHashSet(StringComparer.Ordinal);
        bool PlayOff(string stage)
        {
            // follow the winners through the finals' own stages: a play-off ends where a direct place does
            var seen = new HashSet<string>(StringComparer.Ordinal) { stage };
            var at = stage;
            while (fin.Competition.Stages.FirstOrDefault(x => x.Id == at)?.Out.FirstOrDefault(f => f.Who == "winners") is { } next
                   && seen.Add(next.To))
            {
                if (direct.Contains(next.To)) return true;
                at = next.To;
            }
            return false;
        }
        return targets.Where(t => !PlayOff(Bare(t))).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>The national competition a flow's stage belongs to: "fifa/wc-gs" names its body, a bare id is the same body's.</summary>
    (BodyStructure Body, CompetitionDef Competition)? OwnerOfStage(BodyStructure from, string to)
    {
        var body = to.Contains('/') ? to[..to.IndexOf('/')] : from.Id;
        var stage = to.Contains('/') ? to[(to.IndexOf('/') + 1)..] : to;
        foreach (var x in NationalCompetitions())
            if (x.Body.Id == body && x.Competition.Stages.Any(st => st.Id == stage)) return x;
        return null;
    }

    /// <summary>
    /// "AFCON 2029": the competition's name for this edition. A file is written for one year and
    /// played again in later ones, so a year in its name moves with the edition; a name with no
    /// year gets the one the campaign ended in.
    /// </summary>
    static string CampaignName(CompetitionDef competition, int shift, DateOnly ended) =>
        Regex.IsMatch(competition.Name, @"\b(19|20)\d\d\b")
            ? Regex.Replace(competition.Name, @"\b(19|20)\d\d\b", m => (int.Parse(m.Value) + shift).ToString())
            : $"{competition.Name} {ended.Year}";

    /// <summary>An association's patience running out costs half what a club's does.</summary>
    internal void ReputationSackedByNation(Row c, DateOnly day, string country) => MoveReputation(c, day, c.SeasonYear, -3,
        $"nation-sacked-{Iso(day)}", $"Sacked by {country}",
        "An association that ran out of patience is heard of too, if not as loudly as a club board.");
}
