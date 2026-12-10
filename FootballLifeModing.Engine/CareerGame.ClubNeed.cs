using System.Globalization;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// What a club wants from its next manager.
//
// Every board used to weigh the same five things the same way, so a club fighting relegation and
// one chasing the title looked for the same man. A club's need is read off its situation on the
// day the job opens — where it stands against the drop, whether it came down last season or is
// built to go up, whether it is built for honours or plays on a continent, whether it is a small
// club in the lower half — and kept with the job, so the need a manager reads is the one the board
// acts on. Nothing in it is drawn: the same situation always makes the same need.
//
// The need does two things. It weighs the five common factors differently — a club in a relegation
// fight cares more that you can start tomorrow and have managed at this level than about the size
// of your name — and it adds what only that kind of club asks: seasons you kept a side up,
// promotions, continental nights, how long you stay. A club job also asks whether you know the
// country, and a club in a lower division asks it harder.
public sealed partial class CareerGame
{
    /// <summary>What clubs want, by the key kept on the job.</summary>
    public static class ClubNeeds
    {
        public const string Survival = "survival", Promotion = "promotion", Honours = "honours",
                            Build = "build", Steady = "steady", Country = "country";
    }

    /// <summary>How much each common factor counts for a need, and the need's own factor.</summary>
    sealed record NeedWeights(string Title, double Reputation, double Form, double Record, double Experience,
                              double Availability, double Own);

    static readonly Dictionary<string, NeedWeights> NeedTable = new()
    {
        [ClubNeeds.Survival] = new("Keep us up", 0.5, 1.0, 0.5, 1.5, 1.5, 1.5),
        [ClubNeeds.Promotion] = new("Get us up", 0.75, 1.5, 1.0, 1.0, 1.0, 1.5),
        [ClubNeeds.Honours] = new("Win now", 1.5, 1.0, 1.5, 1.0, 0.5, 1.0),
        [ClubNeeds.Build] = new("Build something", 0.75, 1.5, 0.5, 0.75, 1.0, 1.5),
        [ClubNeeds.Steady] = new("A steady hand", 1.0, 1.0, 1.0, 1.0, 1.0, 1.0),
        [ClubNeeds.Country] = new("A country's job", 1.25, 0.75, 1.25, 1.0, 0.5, 1.5),
    };

    /// <summary>
    /// What you have done that a particular kind of club asks about, read once a day: the same
    /// for every club looking at you.
    /// </summary>
    /// <param name="Countries">Every country you have managed in, club or national team.</param>
    /// <param name="Confederations">The confederations those countries play in.</param>
    /// <param name="LongestDays">Your longest spell at a club, the one you are in included.</param>
    internal sealed record ManagerHistory(int Survivals, int Promotions, int ContinentalSeasons, int LongestDays,
                                          int CountryJobs, IReadOnlySet<long> Countries, IReadOnlySet<long> Confederations);

    internal ManagerHistory HistoryFor(Row c)
    {
        var survivals = (int)_conn.ExecuteScalar<long>(
            "SELECT count(*) FROM career_objective WHERE kind = @league AND outcome = 'met' AND text LIKE 'Stay up%'",
            new { league = ObjectiveKinds.League });
        // a promotion is yours when you saw the season out at the club that went up
        var promotions = (int)_conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_division_move m
            JOIN career_season s ON s.season = m.season AND s.club_id = m.club_id AND s.left_on IS NULL
            WHERE m.up = 1
            """);
        var spells = _conn.Rows<(long Club, string Started, string? Ended, string Kind)>(
            "SELECT club_id, started, ended, kind FROM career_job").ToList();
        var today = c.Date;
        DateOnly Day(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd", CultureInfo.InvariantCulture);
        var clubSpells = spells.Where(s => s.Kind == "club").ToList();
        var longest = clubSpells.Select(s => (s.Ended is { } e ? Day(e) : today).DayNumber - Day(s.Started).DayNumber)
            .DefaultIfEmpty(0).Max();
        // a continental edition counts when one of your clubs was in it while you were there
        var continental = clubSpells.Sum(s => (int)_conn.ExecuteScalar<long>("""
            SELECT count(DISTINCT edition) FROM career_cont_entry
            WHERE club_id = @club AND edition BETWEEN @from AND @to
            """, new { club = s.Club, from = Day(s.Started).Year, to = (s.Ended is { } e ? Day(e) : today).Year }));
        var clubs = spells.Select(s => s.Club).Distinct().ToList();
        var places = _conn.Rows<(long? Nation, long? Confederation)>("""
            SELECT n.id, n.confederation FROM club cl JOIN nation n ON n.id = cl.nation_id WHERE cl.id IN @clubs
            """, new { clubs }).ToList();
        return new ManagerHistory(survivals, promotions, continental, Math.Max(0, longest),
            spells.Count(s => s.Kind == "nation"),
            places.Where(p => p.Nation != null).Select(p => p.Nation!.Value).ToHashSet(),
            places.Where(p => p.Confederation is > 0).Select(p => p.Confederation!.Value).ToHashSet());
    }

    /// <summary>
    /// A club's need, read off its situation today. Asked once, when the job opens, and kept with
    /// it (<see cref="FillNeeds"/>).
    /// </summary>
    internal string NeedOf(Row c, VacancyRow v)
    {
        if (v.Kind == "nation") return ClubNeeds.Country;
        if (v.CompetitionId is not { } competition) return ClubNeeds.Steady;
        var table = Table(competition, season: c.SeasonYear);
        var clubs = table.Count;
        if (clubs < 2) return ClubNeeds.Steady;
        var strengths = Strengths(table.Select(r => r.ClubId));
        var expected = table.Select(r => r.ClubId).OrderByDescending(x => strengths.GetValueOrDefault(x))
            .Select((x, i) => (x, rank: i + 1)).FirstOrDefault(x => x.x == v.ClubId).rank;
        if (expected == 0) expected = clubs;
        var row = table.FirstOrDefault(r => r.ClubId == v.ClubId);
        // where the club stands: its place once the season has said something, its squad before
        var standing = row is { Played: >= 6 } ? row.Position : expected;
        var league = WorldLeagues().FirstOrDefault(l => l.CompetitionId == competition)?.League;
        // the first place that goes down; where the league's file names none, the bottom two are
        // still where no club wants to be
        var drop = DropFrom(competition);
        if (drop <= 1) drop = clubs - 1;
        if (standing >= drop - 2) return ClubNeeds.Survival;
        var cameDown = _conn.ExecuteScalar<long>(
            "SELECT count(*) FROM career_division_move WHERE club_id = @club AND up = 0 AND season >= @from",
            new { club = v.ClubId, from = c.SeasonYear - 1 }) > 0;
        var upPlaces = league?.Promotion.SelectMany(m => m.Places).DefaultIfEmpty(0).Max() ?? 0;
        if (cameDown || (upPlaces > 0 && expected <= upPlaces + 1)) return ClubNeeds.Promotion;
        var top = (league?.Level ?? 1) == 1;
        var continental = _conn.ExecuteScalar<long>(
            "SELECT count(*) FROM career_cont_entry WHERE club_id = @club AND edition >= @from",
            new { club = v.ClubId, from = c.Date.Year - 1 }) > 0;
        if (continental || (top && expected <= Math.Max(2, clubs / 6))) return ClubNeeds.Honours;
        if (expected > clubs / 2) return ClubNeeds.Build;
        return ClubNeeds.Steady;
    }

    /// <summary>Gives every open job that has no need yet the one its situation asks for today.</summary>
    void FillNeeds(Row c, List<VacancyRow> vacancies)
    {
        for (var i = 0; i < vacancies.Count; i++)
        {
            if (vacancies[i].Need != null) continue;
            var need = NeedOf(c, vacancies[i]);
            _conn.Execute("UPDATE career_vacancy SET need = @need WHERE club_id = @club", new { need, club = vacancies[i].ClubId });
            vacancies[i] = vacancies[i] with { Need = need };
        }
    }

    /// <summary>The need's name and the sentence that says what the club is after.</summary>
    internal static (string Title, string Wants) NeedWords(string? need) => (need ?? ClubNeeds.Steady) switch
    {
        ClubNeeds.Survival => ("Keep us up",
            "They are fighting the drop: they want someone who can start at once and has kept a side up before. Your name matters less than that."),
        ClubNeeds.Promotion => ("Get us up",
            "They are built to go up: they want a side that wins now and a manager who has taken one up before."),
        ClubNeeds.Honours => ("Win now",
            "They are built to win: they want a name, trophies and nights on the continent. Whether you can start tomorrow matters little."),
        ClubNeeds.Build => ("Build something",
            "A smaller club looking to grow: they want a manager who stays and gets more out of a squad than it promised."),
        ClubNeeds.Country => ("A country's job",
            "A national team: they want a name, a record, and somebody who knows their part of the world."),
        _ => ("A steady hand",
            "No crisis and no great ambition: they weigh everything about you evenly, and like a manager who stays."),
    };

    /// <summary>How much a weight counts, as the screen says it.</summary>
    static string WeightWord(double w) => w >= 1.25 ? "most" : w >= 0.9 ? "some" : "little";

    /// <summary>The need's own factor: what only that kind of club asks about.</summary>
    static (string Label, int Points, string Read) OwnFactor(string need, ManagerHistory h, VacancyRow v) => need switch
    {
        ClubNeeds.Survival => ("Fights won",
            h.Survivals == 0 ? -2 : Math.Min(6, 2 * h.Survivals + 1),
            h.Survivals == 0 ? "You have never been asked to keep a side up and done it"
            : h.Survivals == 1 ? "You have kept a side up once" : $"You have kept a side up {h.Survivals} times"),
        ClubNeeds.Promotion => ("Promotions",
            h.Promotions == 0 ? -1 : Math.Min(6, 3 * h.Promotions),
            h.Promotions == 0 ? "You have not taken a side up yet"
            : h.Promotions == 1 ? "You have taken a side up once" : $"You have taken a side up {h.Promotions} times"),
        ClubNeeds.Honours => ("Continental nights",
            h.ContinentalSeasons == 0 ? -2 : Math.Min(6, 2 * h.ContinentalSeasons),
            h.ContinentalSeasons == 0 ? "You have never had a side in a continental competition"
            : h.ContinentalSeasons == 1 ? "One season of continental football" : $"{h.ContinentalSeasons} seasons of continental football"),
        ClubNeeds.Country => ("International",
            h.CountryJobs > 0 ? 3 : -1,
            h.CountryJobs > 0 ? "You have managed a national team before" : "You have never managed a national team"),
        _ => ("Staying power", StayingPoints(h.LongestDays), StayingRead(h.LongestDays)),
    };

    static int StayingPoints(int days) => days < 365 ? -2 : days < 730 ? 0 : days < 1460 ? 2 : 4;

    static string StayingRead(int days)
    {
        var years = days / 365;
        return days < 365 ? "You have never lasted a full year anywhere"
             : years < 2 ? "Your longest spell is a year"
             : $"Your longest spell is {years} years";
    }

    /// <summary>Whether you know the job's country, or at least its part of the world.</summary>
    (int Points, string Read) LocalFactor(ManagerHistory h, long club)
    {
        var (nation, conf, name) = _conn.Rows<(long? Nation, long? Conf, string? Name)>(
            "SELECT n.id, n.confederation, n.name FROM club cl LEFT JOIN nation n ON n.id = cl.nation_id WHERE cl.id = @club",
            new { club }).FirstOrDefault();
        if (nation is { } n && h.Countries.Contains(n)) return (3, $"You have managed in {name} before");
        if (conf is { } k && h.Confederations.Contains(k)) return (1, $"New to {name ?? "the country"}, but you know its part of the world");
        return (-1, $"You have never worked in {name ?? "the country"} or anywhere near it");
    }
}
