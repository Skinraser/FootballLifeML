using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Api;

/// <summary>
/// What the confederations say about one country's places, for its continental editor
/// (docs/continental-places.md): every place a body's access rows can give it — at any rank, since
/// a rank moves — with the ones its rank in the body's file gives it now marked, and the body's
/// own meaning for each name.
/// </summary>
static class ContinentalInfo
{
    sealed record Seat(string Competition, string CompetitionName, string Slot, string Stage, string StageName, int Count,
                       string When, bool Now);

    public static List<object> Of(string? code, IReadOnlyList<BodyStructure> bodies)
    {
        var list = new List<object>();
        if (code == null) return list;
        foreach (var body in bodies.Where(b => b.Kind == "confederation"))
        {
            // one row per place name in each competition: the one the country holds now when it
            // does, otherwise the first row that names it
            var seats = new List<Seat>();
            int? rankNow = null;
            foreach (var c in body.Competitions.Where(c => c.Kind == "club"))
            {
                var ranking = body.Rankings.FirstOrDefault(r => r.Id == c.Entry.Ranking);
                foreach (var row in c.Entry.Rows)
                {
                    bool member = row.Members.Contains(code, StringComparer.OrdinalIgnoreCase);
                    int? rank = null;
                    if (!member && row.Ranks.Count > 0 && ranking != null)
                    {
                        var ranked = RankingTable.Ranked(ranking)
                            .Where(r => row.Region == null || body.Regions.FirstOrDefault(x => x.Id == row.Region)?.Members
                                .Contains(r.Row.Code, StringComparer.OrdinalIgnoreCase) != false)
                            .Select(r => r.Row.Code).ToList();
                        var at = ranked.FindIndex(x => string.Equals(x, code, StringComparison.OrdinalIgnoreCase));
                        if (at < 0) continue;
                        rank = at + 1;
                        rankNow ??= rank;
                    }
                    else if (!member) continue;
                    var from = row.Ranks.Count > 0 ? row.Ranks[0] : 0;
                    var to = row.Ranks.Count > 1 ? row.Ranks[^1] : from;
                    var now = member || rank >= from && rank <= to;
                    var when = member ? "member" : from == to ? $"rank {from}" : $"ranks {from}–{to}";
                    foreach (var p in row.Places.Where(p => p.Slot != "all"))
                    {
                        var seat = new Seat(c.Id, c.Name, p.Slot, p.Stage,
                            c.Stages.FirstOrDefault(s => s.Id == p.Stage)?.Name ?? p.Stage, Math.Max(1, p.Count), when, now);
                        var at = seats.FindIndex(x => x.Competition == c.Id && x.Slot == p.Slot);
                        if (at < 0) seats.Add(seat);
                        else if (now && !seats[at].Now) seats[at] = seat;
                    }
                }
            }
            if (seats.Count == 0) continue;
            list.Add(new
            {
                id = body.Id, name = body.Name, rank = rankNow, seats,
                // a ranked body's places mean what it says, whichever country holds them
                byRank = BodyPlaces.ByRank(body),
                slots = body.Slots, passDown = body.PassDown, exclude = body.Exclude,
                competitions = body.Competitions.Where(c => c.Kind == "club")
                    .Select(c => new { id = c.Id, name = c.Name, stages = c.Stages.Select(s => new { id = s.Id, name = s.Name }) }),
            });
        }
        return list;
    }
}
