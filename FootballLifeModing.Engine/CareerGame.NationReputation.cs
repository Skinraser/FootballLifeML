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
        var order = competition.Stages.Select((s, i) => (s.Id, i)).ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);
        var played = matches.SelectMany(m => new[] { (Team: m.Home, m.Stage), (Team: m.Away, m.Stage) })
            .Where(x => order.ContainsKey(x.Stage)).ToList();
        // a competition in tiers (a Nations League) is weighed within the league you were in:
        // topping League C is not the same as reaching the finals of League A
        var field = played.Select(x => x.Team).ToHashSet();
        if (competition.Tiers && played.Where(x => x.Team == team).Select(x => order[x.Stage]).DefaultIfEmpty(-1).Min() is var tier and >= 0)
            field = played.Where(x => order[x.Stage] == tier).Select(x => x.Team).ToHashSet();
        var winner = _conn.ExecuteScalar<long?>(
            "SELECT club_id FROM career_cont_won WHERE competition = @id AND edition = @edition AND club_id IN @field",
            new { id = competition.Id, edition, field });

        // how far each country got: the furthest stage it played, then whether it won, then its
        // place in that stage's group where the stage was played in groups
        var furthest = field.ToDictionary(t => t, t => played.Where(x => x.Team == t).Select(x => order[x.Stage]).Max());
        var positions = new Dictionary<long, int>();
        foreach (var stage in furthest.Values.Distinct())
            foreach (var row in ContinentalStandings(edition, competition.Id, competition.Stages[stage].Id).Where(r => field.Contains(r.ClubId)))
                positions[row.ClubId] = row.Position;
        (int Stage, int Won, int Place) Key(long t) => (furthest[t], t == winner ? 1 : 0, -positions.GetValueOrDefault(t, 0));
        var mine = Key(team);
        var better = field.Count(t => t != team && Key(t).CompareTo(mine) > 0);
        var level = field.Count(t => t != team && Key(t).CompareTo(mine) == 0);
        var n = field.Count;
        var achieved = Math.Clamp(1 + better + level / 2, 1, Math.Max(1, n));

        // seeded by the ranking: where your country stood among this field going in
        var points = _conn.Rows<(long Club, double Points)>("SELECT club_id, points FROM career_nation_rating WHERE club_id IN @field", new { field })
            .ToDictionary(x => x.Club, x => x.Points);
        var seed = 1 + field.Count(t => t != team && points.GetValueOrDefault(t) > points.GetValueOrDefault(team));

        var ladder = field.Select(NationReputationOf).OrderByDescending(x => x).ToList();
        var anchor = ladder.Count == 0 ? NationReputationOf(team) : ladder[Math.Clamp(achieved - 1, 0, ladder.Count - 1)];
        var stageName = competition.Stages[furthest[team]].Name.ToLowerInvariant();
        var qualifying = IsQualifying(competition);
        var parts = new List<string>();
        if (team == winner) parts.Add($"you won it, seeded {Ordinal(seed)} of {n}");
        else parts.Add($"you went out in the {stageName}, about {Ordinal(achieved)} of {n} as seeded {Ordinal(seed)}");
        parts.Add($"countries of about {anchor} get that far");
        if (qualifying) parts.Add(Qualified(competition, furthest[team], positions.GetValueOrDefault(team, 0), team, edition)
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
    /// Whether your country came through a qualifying campaign: its place in its last stage, or
    /// the tie it won there, is one the stage sends on to another competition's finals.
    /// </summary>
    bool Qualified(CompetitionDef competition, int stage, int position, long team, int edition)
    {
        var own = competition.Stages.Select(s => s.Id).ToHashSet(StringComparer.Ordinal);
        var def = competition.Stages[stage];
        foreach (var flow in def.Out.Where(f => f.To.Length > 0 && !own.Contains(f.To)))
        {
            if (flow.Who == "places" && position > 0 && flow.Places.Count > 0
                && position >= flow.Places[0] && position <= flow.Places[^1]) return true;
            if (flow.Who == "winners" && _conn.ExecuteScalar<long>("""
                    SELECT count(*) FROM career_cont_match WHERE competition = @id AND edition = @edition AND stage = @stage
                      AND winner_club_id = @team
                    """, new { id = competition.Id, edition, stage = def.Id, team }) > 0) return true;
        }
        return false;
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
