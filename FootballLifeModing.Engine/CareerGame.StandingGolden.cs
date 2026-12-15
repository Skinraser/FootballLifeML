using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// Every reading of you in one object, for a test to write out off a real save before and after a
// change that should move none of them (docs/manager-standing.md, step 1).
public sealed partial class CareerGame
{
    internal object StandingReadings()
    {
        var c = Require();
        var me = CaseFor(c);
        var jobs = Vacancies().OrderBy(v => v.ClubId).Select(v =>
        {
            var j = Weigh(c, me, v, c.Date);
            var length = v.Kind == "club" ? ReadContractLength(c, v.ClubId, c.Date, first: true) : (0, "");
            var range = v.Kind == "club" ? LengthRange(c, v.ClubId, c.Date, wantsBadly: false) : default;
            return new
            {
                v.ClubId, v.Kind, j.Score, j.Bar, j.Need,
                Factors = j.Factors.Select(f => $"{f.Label} [{f.Tone}/{f.Weight}] {f.Read}").ToList(),
                Rivals = j.Rivals.Select(r => $"{r.Name} {r.Score} {r.Line}").ToList(),
                Length = length.Item1, LengthSaid = length.Item2, range.Up, range.Down,
            };
        }).ToList();
        var own = Managing(c) ? ReadContractLength(c, c.ClubId, c.Date, first: false) : (0, "");
        return new
        {
            Known = WhereKnown().Select(k => $"{k.Country} {k.Level} {k.Why}").ToList(),
            Labels = LabelsOf(c).Select(l => $"{l.Key} {l.Title} {l.Tone} {l.Size} {l.Fading} {l.Why}").ToList(),
            Record = RecordOf().Select(r => $"{r.Season} {r.Job} {r.League} {r.Asked} {r.Finished} {r.Verdict} {r.Tone} {r.Beyond} {r.Kind}").ToList(),
            Changed = ChangedSince(c, c.Date.AddYears(-1)),
            Case = new
            {
                me.Form, me.FormRead, me.Trophies, me.Against, me.RecordRead, me.Biggest, me.StepFrom, me.Availability,
                me.AvailabilityRead, me.Crowd, me.CrowdRead,
                History = $"{me.History.Survivals} {me.History.Promotions} {me.History.ContinentalSeasons} {me.History.LongestDays} {me.History.CountryJobs} "
                          + $"{string.Join(",", me.History.Countries.Order())} {string.Join(",", me.History.Confederations.Order())}",
                Fame = me.Fame.Country.OrderBy(x => x.Key).Select(x => $"{x.Key}:{x.Value:0.0000}").ToList(),
                Continent = me.Fame.Continent.OrderBy(x => x.Key).Select(x => $"{x.Key}:{x.Value:0.0000}").ToList(),
                World = $"{me.Fame.World:0.0000}",
            },
            OwnLength = own.Item1, OwnSaid = own.Item2,
            Jobs = jobs,
        };
    }

    /// <summary>A sample of the world's managers read the way you are, for a look at what the readings make of them.</summary>
    internal object WorldReadings(int limit)
    {
        var c = Require();
        var men = _conn.Rows<WorldManager>($"SELECT {ManagerColumns} FROM career_manager WHERE status <> 'retired' ORDER BY id LIMIT @limit",
            new { limit });
        return men.Select(m =>
        {
            var k = ManagerCaseFor(m, c.Date);
            return new
            {
                m.Name, m.Status, Club = m.ClubId is { } club ? ClubName(club) : null, k.Biggest, k.StepFrom, k.Form, k.FormRead,
                k.Against, k.RecordRead, k.Trophies, k.AvailabilityRead,
                Known = k.Fame.Country.OrderByDescending(x => x.Value).Take(3).Select(x => $"{Nation(x.Key).Name} {FameWords[FameLevel(x.Value)]}").ToList(),
                Labels = k.Labels.Select(l => $"{l.Title} ({l.Size}) {l.Why}").ToList(),
            };
        }).ToList();
    }
}
