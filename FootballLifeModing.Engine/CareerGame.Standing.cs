using System.Globalization;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// How the football world sees you, without a number for it (docs/manager-market.md).
//
// A reputation from 0 to 100 was one figure for something that is not one thing. A board deciding
// whether to hire you reads three: what you have done (your record, season by season, against what
// was asked), whether anybody in its country has heard of you (where you are known), and what you
// are known for — the promotion specialist, the man who was sacked by a country. All three are read
// off the career's own history every time they are asked for, so nothing drifts and an old save has
// them the moment it is opened.
//
// Being known is not being liked: a country that sacked you knows you very well. Whether what it
// knows is good is what the labels and the record say.
public sealed partial class CareerGame
{
    /// <summary>A country, or the rest of a continent, and how well it knows you, in words.</summary>
    /// <param name="Level">0 unknown, 1 heard of, 2 getting known, 3 known, 4 well known.</param>
    public sealed record KnownView(long NationId, string Country, int Level, string Words, string Why, bool Continent = false);

    /// <summary>Something the game says you are, earned from what you did; a bad one fades.</summary>
    /// <param name="Tone">"good", "bad" or "even".</param>
    /// <param name="Size">
    /// The biggest job it was earned in, on the job-size scale: a title won in Georgia says less to
    /// a club four rungs above Georgia than one won in Germany does (CareerGame.JobCase). 0 when it
    /// is not tied to a club, which a board takes at its word.
    /// </param>
    public sealed record ManagerLabel(string Key, string Title, string Why, string Tone, bool Fading = false, int Size = 0);

    /// <summary>One season of your record, or one country's campaign, as a board reads it.</summary>
    /// <param name="Tone">"good", "bad", "even", or "now" for the season under way.</param>
    /// <param name="NationId">The country the club plays in, or the country itself: what Where you are known lists it under.</param>
    public sealed record RecordLine(string Season, long ClubId, string Job, string League, string Asked, string Finished,
                                    string Beyond, string Verdict, string Tone, string Kind = "club", long NationId = 0);

    static readonly string[] FameWords = ["Unknown", "Heard of", "Getting known", "Known", "Well known"];

    /// <summary>One spell of a manager's: a club or a country, from when to when, and how it ended.</summary>
    /// <param name="Kind">"club" or "nation".</param>
    internal sealed record PastSpell(long Club, string Kind, string Started, string? Ended, string? Why);

    /// <summary>
    /// A manager's past, as every reading of him takes it (docs/manager-standing.md): his spells, his
    /// league seasons with what was asked or expected of each, and the seasons his side went up. Yours
    /// comes from your own tables; a manager of the world's from his spells and the world's tables. The
    /// same readings — where he is known, what for, his record — come out of either.
    /// </summary>
    internal sealed record ManagerPast(IReadOnlyList<PastSpell> Spells, IReadOnlyList<SeasonAsk> Seasons,
                                       IReadOnlySet<(long Season, long Club)> Ups)
    {
        /// <summary>The seasons over by <paramref name="day"/>, in the order they ended.</summary>
        public List<SeasonAsk> SeasonsTo(DateOnly day) => Seasons
            .Where(s => SeasonOver((int)s.Season, s.Closed, s.Left) <= day)
            .OrderBy(s => SeasonOver((int)s.Season, s.Closed, s.Left)).ToList();
    }

    /// <summary>How long a spell has to last before a board reads it as a career at that level, not one move that came off.</summary>
    const int StatureDays = 365;

    /// <summary>How far below a job's size a board reads a manager who has not yet lasted a season in it.</summary>
    const int StatureShort = 10;

    /// <summary>
    /// The size of job a board reads a manager at, from his past and not from a number: the biggest
    /// job he has held, in full once he has seen a season through in it, and somewhat below it while
    /// it is one move that has not yet lasted. Nothing at all for a man who has never managed.
    /// </summary>
    internal int StatureOf(ManagerPast past, DateOnly day) => past.Spells
        .Where(s => string.CompareOrdinal(s.Started, Iso(day)) <= 0)
        .Select(s =>
        {
            var size = StandingOf(s.Club, s.Kind);
            var end = s.Ended is { } e && OnDay(e) <= day ? OnDay(e) : day;
            return end.DayNumber - OnDay(s.Started).DayNumber >= StatureDays ? size : size - StatureShort;
        })
        .DefaultIfEmpty(0).Max();

    /// <summary>Your past: your jobs, the seasons written up at your clubs, and the ones that went up.</summary>
    internal ManagerPast PastOfYou() => new(
        _conn.Rows<PastSpell>("SELECT club_id AS Club, kind AS Kind, started AS Started, ended AS Ended, why AS Why FROM career_job ORDER BY id").ToList(),
        YourSeasons(),
        _conn.Rows<(long Season, long Club)>("SELECT season, club_id FROM career_division_move WHERE up = 1").ToHashSet());

    /// <summary>The level a country's points come to: a title and a few seasons make you well known.</summary>
    static int FameLevel(double points) => points >= 6 ? 4 : points >= 3.5 ? 3 : points >= 1.5 ? 2 : points >= 0.4 ? 1 : 0;

    /// <summary>What happened three years ago counts half: a name nobody hears any more is forgotten.</summary>
    static double FameFade(DateOnly when, DateOnly asOf) =>
        when > asOf ? 0 : Math.Pow(0.5, (asOf.DayNumber - when.DayNumber) / 365.0 / 3);

    /// <summary>How well each country, and each continent beyond them, knows you on a day.</summary>
    internal sealed class Fame
    {
        public readonly Dictionary<long, double> Country = [];
        public readonly Dictionary<long, double> Continent = [];
        /// <summary>What each country has seen of you, to say why.</summary>
        public readonly Dictionary<long, FameFacts> Facts = [];
        public readonly Dictionary<long, FameFacts> ContinentFacts = [];
        /// <summary>
        /// How strong the football was where each country saw you, on the world's 0–100 club scale:
        /// the strongest league you managed in there, or the national team's own standing.
        /// </summary>
        public readonly Dictionary<long, double> Football = [];
        /// <summary>What the whole world has seen: continental titles and the FIFA club competitions.</summary>
        public double World;
        public readonly List<string> WorldFacts = [];
    }

    internal sealed class FameFacts
    {
        public readonly Dictionary<string, int> Seasons = [];
        public readonly List<string> Titles = [];
        public int Cups, Promotions, Europe, MainStage, Campaigns;
        public bool National, Sacked;
    }

    Dictionary<long, (long Nation, long Confederation, string Country)>? _nationOf;

    /// <summary>Every club's nation, its confederation and the country's name.</summary>
    (long Nation, long Confederation, string Country) NationOfClub(long club)
    {
        _nationOf ??= [];
        if (_nationOf.TryGetValue(club, out var known)) return known;
        var row = _conn.Rows<(long? Nation, long? Conf, string? Name)>(
            "SELECT n.id, n.confederation, n.name FROM club cl LEFT JOIN nation n ON n.id = cl.nation_id WHERE cl.id = @club",
            new { club }).FirstOrDefault();
        return _nationOf[club] = (row.Nation ?? 0, row.Conf ?? 0, row.Name ?? "");
    }

    Dictionary<long, (long Confederation, string Name)>? _nations;

    (long Confederation, string Name) Nation(long id)
    {
        _nations ??= _conn.Rows<(long Id, long? Conf, string Name)>("SELECT id, confederation, name FROM nation")
            .ToDictionary(x => x.Id, x => (x.Conf ?? 0, x.Name));
        return _nations.GetValueOrDefault(id, (0, ""));
    }

    /// <summary>The day a season of a league was over, or as near as the career wrote it down.</summary>
    static DateOnly SeasonOver(int season, string? closed, string? left)
    {
        var iso = left ?? closed;
        return iso is { Length: >= 10 }
            ? DateOnly.ParseExact(iso[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture)
            : new DateOnly(season + 1, 6, 30);
    }

    static DateOnly OnDay(string iso) => DateOnly.ParseExact(iso[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>
    /// Where you are known, read off everything you have done up to <paramref name="asOf"/>: every
    /// season you managed in a country (more for a bigger club, more for a title, a cup, going up),
    /// a national team, and every continental tie, which shows you to the clubs you played and, past
    /// the qualifying rounds, to the whole continent.
    /// </summary>
    internal Fame FameOf(Row c, DateOnly? asOf = null) =>
        FameOf(PastOfYou(), asOf ?? c.Date, asOf == null && Managing(c) ? c : null);

    /// <summary>
    /// Where a manager is known on <paramref name="day"/>, read off his past: you or a manager of the
    /// world, the same way. <paramref name="live"/> is your career when the season under way at your
    /// club counts for as much of it as has been played.
    /// </summary>
    internal Fame FameOf(ManagerPast past, DateOnly day, Row? live)
    {
        var fame = new Fame();
        FameFacts FactsOf(long nation) => fame.Facts.TryGetValue(nation, out var f) ? f : fame.Facts[nation] = new FameFacts();
        void Add(long nation, double points, DateOnly when)
        {
            if (nation == 0) return;
            fame.Country[nation] = fame.Country.GetValueOrDefault(nation) + points * FameFade(when, day);
        }
        void AddContinent(long conf, double points, DateOnly when, Action<FameFacts>? fact = null)
        {
            if (conf == 0) return;
            fame.Continent[conf] = fame.Continent.GetValueOrDefault(conf) + points * FameFade(when, day);
            if (fact != null)
            {
                if (!fame.ContinentFacts.TryGetValue(conf, out var f)) fame.ContinentFacts[conf] = f = new FameFacts();
                fact(f);
            }
        }
        double Size(long club) => ReputationOf(club) / 100.0;
        void Saw(long nation, double standing)
        {
            if (nation != 0) fame.Football[nation] = Math.Max(fame.Football.GetValueOrDefault(nation), standing);
        }

        // every season written up at a club of his, the ones he left early at a share
        var seasons = past.Seasons;
        var ups = past.Ups;
        foreach (var s in seasons)
        {
            var when = SeasonOver((int)s.Season, s.Closed, s.Left);
            if (when > day) continue;
            var (nation, _, _) = NationOfClub(s.Club);
            var size = Size(s.Club);
            var points = 0.6 + 3.5 * size * size;
            if (s.Left != null) points *= 0.6;
            var facts = FactsOf(nation);
            var league = s.League.Length == 0 ? "league" : s.League;
            Saw(nation, LeagueStanding(s.Competition));
            facts.Seasons[league] = facts.Seasons.GetValueOrDefault(league) + 1;
            if (s.Left == null && s.Position == 1)
            {
                points += 1.5 * (0.6 + size);
                facts.Titles.Add(league);
            }
            if (s.Left == null && ups.Contains((s.Season, s.Club)))
            {
                points += 0.8;
                facts.Promotions++;
            }
            Add(nation, points, when);
        }

        // the season under way at the club you manage, for as much of it as has been played
        if (live is { } c && c.CompetitionId != 0)
        {
            var ys = YourSeason(c);
            if (!seasons.Any(s => s.Season == ys && s.Club == c.ClubId))
            {
                var table = Table(c.CompetitionId, season: ys);
                var mine = table.FirstOrDefault(r => r.ClubId == c.ClubId);
                var rounds = Math.Max(1, 2 * (table.Count - 1));
                if (mine is { Played: > 0 })
                {
                    var size = Size(c.ClubId);
                    var (nation, _, _) = NationOfClub(c.ClubId);
                    Add(nation, (0.6 + 3.5 * size * size) * Math.Min(1.0, mine.Played / (double)rounds), day);
                    Saw(nation, LeagueStanding(c.CompetitionId));
                }
            }
        }

        // the cups his clubs won while they were his
        var spells = past.Spells;
        foreach (var spell in spells.Where(s => s.Kind == "club"))
        {
            var from = OnDay(spell.Started);
            var to = spell.Ended is { } e ? OnDay(e) : day;
            foreach (var (season, _) in _conn.Rows<(long Season, string Cup)>(
                         "SELECT season, cup FROM career_cup_won WHERE club_id = @club AND season BETWEEN @from AND @to",
                         new { club = spell.Club, from = from.Year, to = to.Year }))
            {
                var when = new DateOnly((int)season + 1, 1, 1);
                if (when > day) continue;
                var (nation, _, _) = NationOfClub(spell.Club);
                Add(nation, 0.8 * (0.6 + Size(spell.Club)), when);
                FactsOf(nation).Cups++;
            }
        }

        // a national team is a country's whole football looking at you
        foreach (var spell in spells.Where(s => s.Kind == "nation"))
        {
            var from = OnDay(spell.Started);
            if (from > day) continue;
            var (nation, conf, _) = NationOfClub(spell.Club);
            var facts = FactsOf(nation);
            facts.National = true;
            Saw(nation, NationReputationOf(spell.Club));
            facts.Sacked |= spell.Why == "sacked" && spell.Ended is { } ended && OnDay(ended) <= day;
            // the bigger the country, the more of it is watching: England's manager is a name all
            // of England knows, Andorra's is heard of
            var big = NationReputationOf(spell.Club) / 100.0;
            Add(nation, 1.5 + 3 * big * big, from);
            var campaigns = _conn.Rows<string>(
                "SELECT closed_on FROM career_nation_ask WHERE team = @team AND closed_on IS NOT NULL AND closed_on >= @from AND closed_on <= @to",
                new { team = spell.Club, from = spell.Started, to = Iso(spell.Ended is { } en ? OnDay(en) : day) });
            foreach (var closed in campaigns)
            {
                Add(nation, 0.4 + 1.2 * big * big, OnDay(closed));
                facts.Campaigns++;
            }
            AddContinent(conf, 0.3, from);
        }

        // continental nights: the clubs you played see you, and past qualifying the whole continent does
        foreach (var spell in spells)
        {
            var from = spell.Started;
            var to = Iso(spell.Ended is { } en ? OnDay(en) : day);
            var mine = NationOfClub(spell.Club);
            var matches = _conn.Rows<(long Edition, string Stage, long Home, long Away, long Hg, long Ag, string Date, string Competition)>("""
                SELECT edition, stage, home_club_id, away_club_id, home_goals, away_goals, date, competition FROM career_cont_match
                WHERE (home_club_id = @club OR away_club_id = @club) AND home_goals IS NOT NULL AND date > @from AND date <= @to
                """, new { club = spell.Club, from, to });
            var editions = new HashSet<long>();
            var main = new HashSet<long>();
            foreach (var m in matches)
            {
                var when = OnDay(m.Date);
                var home = m.Home == spell.Club;
                var opponent = NationOfClub(home ? m.Away : m.Home);
                var won = home ? m.Hg > m.Ag : m.Ag > m.Hg;
                if (opponent.Nation != mine.Nation)
                {
                    Add(opponent.Nation, won ? 0.25 : 0.12, when);
                    FactsOf(opponent.Nation).Europe++;
                }
                editions.Add(m.Edition);
                var qualifying = m.Stage.Contains("-q", StringComparison.Ordinal) || m.Stage.Contains("-po", StringComparison.Ordinal)
                                 || m.Stage.Contains("prelim", StringComparison.Ordinal);
                if (!qualifying && WorldStage(m.Competition))
                    // the club game's world stage: every continent watches it
                    fame.World += (won ? 0.3 : 0.15) * FameFade(when, day);
                if (!qualifying)
                {
                    AddContinent(mine.Confederation, won ? 0.15 : 0.08, when);
                    main.Add(m.Edition);
                }
            }
            // the trophies themselves: a continent's title is known well beyond it, by how strong the
            // clubs were that you beat to it; the world's club title is known everywhere
            foreach (var (edition, competition) in _conn.Rows<(long Edition, string Competition)>(
                         "SELECT edition, competition FROM career_cont_won WHERE club_id = @club", new { club = spell.Club }))
            {
                var final = _conn.ExecuteScalar<string?>("""
                    SELECT max(date) FROM career_cont_match WHERE edition = @edition AND competition = @competition
                      AND (home_club_id = @club OR away_club_id = @club) AND home_goals IS NOT NULL
                    """, new { edition, competition, club = spell.Club });
                if (final is null || string.CompareOrdinal(final, spell.Started) <= 0 || string.CompareOrdinal(final, to) > 0) continue;
                var when = OnDay(final);
                var name = ContinentalCompetitions().FirstOrDefault(x => x.Competition.Id == competition).Competition?.Name ?? competition;
                if (WorldStage(competition))
                    fame.World += 3 * FameFade(when, day);
                else
                {
                    var field = EditionStanding(edition, competition);
                    fame.World += Math.Clamp(2 * Math.Pow((field - 40) / 45, 2), 0, 2.5) * FameFade(when, day);
                    AddContinent(mine.Confederation, 1.5, when);
                }
                fame.WorldFacts.Add($"won the {name} with {ClubName(spell.Club)}, {when.Year}");
            }
            if (editions.Count > 0)
                AddContinent(mine.Confederation, 0, day, f =>
                {
                    f.Europe += editions.Count;
                    f.MainStage += main.Count;
                });
        }
        return fame;
    }

    /// <summary>
    /// How well a country knows you, as a board there would: what it has seen itself, or a good part
    /// of how well its neighbours know you, and what you have done on its continent.
    /// </summary>
    internal double FameIn(Fame fame, long nation)
    {
        var conf = Nation(nation).Confederation;
        var own = fame.Country.GetValueOrDefault(nation);
        return Math.Max(own, Math.Max(NearFame(fame, nation, conf), TravelFame(fame))) + fame.Continent.GetValueOrDefault(conf) + fame.World;
    }

    /// <summary>
    /// What a country hears from its neighbours: a good part of how well each knows you, more when
    /// their football is stronger than its own and much less when it is weaker — a title in Georgia
    /// is not a title in the Netherlands, and the Dutch know it.
    /// </summary>
    internal double NearFame(Fame fame, long nation, long conf)
    {
        if (conf == 0) return 0;
        var here = NationStanding(nation);
        return fame.Country.Where(x => x.Key != nation && Nation(x.Key).Confederation == conf)
            .Select(x => x.Value * 0.35 * Math.Clamp(1 + (FootballOf(fame, x.Key) - here) / 25, 0.3, 1.5))
            .DefaultIfEmpty(0).Max();
    }

    /// <summary>
    /// What reaches the other side of the world: a share of how well the country that knows you
    /// best knows you, a larger share the stronger the football you did it in. The Premier League
    /// is watched everywhere; the Georgian league is not.
    /// </summary>
    internal double TravelFame(Fame fame) =>
        fame.Country.Select(x => x.Value * TravelShare(FootballOf(fame, x.Key))).DefaultIfEmpty(0).Max();

    static double TravelShare(double standing) => Math.Clamp(0.02 + 0.33 * (standing - 50) / 38, 0.02, 0.4);

    double FootballOf(Fame fame, long nation) =>
        fame.Football.TryGetValue(nation, out var f) ? f : NationStanding(nation);

    Dictionary<long, double>? _leagueStanding;
    Dictionary<long, double>? _nationStanding;

    /// <summary>How strong a league is: its clubs' average standing on the world's 0–100 scale.</summary>
    internal double LeagueStanding(long competition)
    {
        LoadStandings();
        return _leagueStanding!.GetValueOrDefault(competition, 40);
    }

    /// <summary>How strong a country's football is: its strongest league.</summary>
    internal double NationStanding(long nation)
    {
        LoadStandings();
        return _nationStanding!.GetValueOrDefault(nation, 40);
    }

    void LoadStandings()
    {
        if (_leagueStanding != null) return;
        var standings = ClubStandings();
        var clubs = _conn.Rows<(long Id, long Competition, long? Nation)>(
            "SELECT id, competition_id, nation_id FROM club WHERE kind = 0 AND competition_id IS NOT NULL").ToList();
        _leagueStanding = clubs.GroupBy(x => x.Competition)
            .ToDictionary(g => g.Key, g => g.Average(x => (double)standings.GetValueOrDefault(x.Id, 40)));
        _nationStanding = clubs.Where(x => x.Nation != null).GroupBy(x => (x.Nation!.Value, x.Competition))
            .Where(g => g.Count() >= 6)
            .GroupBy(g => g.Key.Value)
            .ToDictionary(n => n.Key, n => n.Max(g => _leagueStanding[g.Key.Competition]));
    }

    /// <summary>How strong the clubs in an edition of a continental competition were, past qualifying.</summary>
    double EditionStanding(long edition, string competition)
    {
        var standings = ClubStandings();
        var clubs = _conn.Rows<long>("""
            SELECT home_club_id FROM career_cont_match WHERE edition = @edition AND competition = @competition
            UNION SELECT away_club_id FROM career_cont_match WHERE edition = @edition AND competition = @competition
            """, new { edition, competition });
        return clubs.Select(x => (double)standings.GetValueOrDefault(x, 40)).DefaultIfEmpty(40).Average();
    }

    /// <summary>A continent's middling football: the median of its countries' strongest leagues.</summary>
    double ContinentStanding(long conf)
    {
        LoadStandings();
        var xs = _nationStanding!.Where(x => Nation(x.Key).Confederation == conf).Select(x => x.Value).OrderBy(x => x).ToList();
        return xs.Count == 0 ? 60 : xs[xs.Count / 2];
    }

    /// <summary>The FIFA club competitions, played between continents: the world watches them.</summary>
    static bool WorldStage(string competition) => competition is "cwc" or "ic";

    /// <summary>What a country has seen of you, in a few words.</summary>
    static string FameWhy(FameFacts? f, string country)
    {
        if (f == null) return "";
        var parts = new List<string>();
        foreach (var title in f.Titles.Distinct())
        {
            var n = f.Titles.Count(t => t == title);
            parts.Add(n == 1 ? $"won the {title}" : $"won the {title} {n} times");
        }
        if (f.Cups > 0) parts.Add(f.Cups == 1 ? "a cup" : $"{Counted(f.Cups)} cups");
        if (f.Promotions > 0) parts.Add(f.Promotions == 1 ? "took a side up" : $"took sides up {f.Promotions} times");
        if (parts.Count == 0)
            foreach (var (league, n) in f.Seasons.OrderByDescending(x => x.Value).Take(2))
                parts.Add(n == 1 ? $"a season in the {league}" : $"{Counted(n)} seasons in the {league}");
        else if (f.Seasons.Values.Sum() is var total and > 1) parts.Add($"{Counted(total)} seasons");
        if (f.National) parts.Add(f.Sacked ? $"managed {country}, and was sacked" : $"managed {country}");
        if (parts.Count == 0 && f.Europe > 0) parts.Add(f.Europe == 1 ? "played one of their clubs" : "played their clubs on the continent");
        var text = string.Join(", ", parts);
        return text.Length == 0 ? "" : char.ToUpperInvariant(text[0]) + text[1..] + ".";
    }

    static string Cap(string s) => s.Length == 0 ? s : char.ToUpperInvariant(s[0]) + s[1..];

    static string Times(int n) => n switch { 2 => "twice", _ => $"{Counted(n)} times" };

    static string Counted(int n) => n switch
    {
        1 => "one", 2 => "two", 3 => "three", 4 => "four", 5 => "five", 6 => "six", 7 => "seven", 8 => "eight", 9 => "nine",
        _ => n.ToString(CultureInfo.InvariantCulture),
    };

    /// <summary>The name a continent goes by beyond the countries that know you themselves.</summary>
    string ContinentName(long confederation) => ConfederationName(confederation) switch
    {
        "UEFA" => "Europe",
        "CONMEBOL" => "South America",
        "CONCACAF" => "North and Central America",
        "CAF" => "Africa",
        "AFC" => "Asia",
        var other => other,
    };

    /// <summary>Where you are known, best known first, and how far beyond them each continent has heard.</summary>
    public List<KnownView> WhereKnown()
    {
        var c = Require();
        var fame = FameOf(c);
        var list = fame.Country
            .Select(x => (x.Key, Points: x.Value, Level: FameLevel(x.Value)))
            .Where(x => x.Level > 0)
            .OrderByDescending(x => x.Points)
            .Select(x => new KnownView(x.Key, Nation(x.Key).Name, x.Level, FameWords[x.Level],
                FameWhy(fame.Facts.GetValueOrDefault(x.Key), Nation(x.Key).Name)))
            .ToList();
        // the rest of each continent you have worked on, as a club there that has not seen you would put it
        var confs = fame.Country.Keys.Select(n => Nation(n).Confederation).Concat(fame.Continent.Keys).Where(x => x != 0).Distinct();
        foreach (var conf in confs)
        {
            // as a country of that continent you have not worked in, of middling football for it, would put it
            var points = Math.Max(fame.Country.Where(x => Nation(x.Key).Confederation == conf)
                    .Select(x => x.Value * 0.35 * Math.Clamp(1 + (FootballOf(fame, x.Key) - ContinentStanding(conf)) / 25, 0.3, 1.5))
                    .DefaultIfEmpty(0).Max(), TravelFame(fame))
                + fame.Continent.GetValueOrDefault(conf) + fame.World;
            var facts = fame.ContinentFacts.GetValueOrDefault(conf);
            var why = facts is { Europe: > 0 }
                ? facts.MainStage > 0
                    ? facts.MainStage == 1 ? "One continental campaign past the qualifying rounds." : $"{Counted(facts.MainStage)} continental campaigns past the qualifying rounds."
                    : "Qualifying rounds only: barely."
                : "Only what it hears from the countries that know you.";
            var level = FameLevel(points);
            list.Add(new KnownView(-conf, $"The rest of {ContinentName(conf)}", level, FameWords[level], why, Continent: true));
        }
        // and every continent you have never worked on
        var world = TravelFame(fame) + fame.World;
        var worldLevel = FameLevel(world);
        var best = fame.Country.OrderByDescending(x => x.Value * TravelShare(FootballOf(fame, x.Key))).Select(x => x.Key).FirstOrDefault();
        list.Add(new KnownView(0, "The rest of the world", worldLevel, FameWords[worldLevel],
            fame.WorldFacts.Count > 0 ? Cap(string.Join("; ", fame.WorldFacts.Distinct())) + "."
            : best != 0 && TravelShare(FootballOf(fame, best)) >= 0.2 ? $"What you did in {InSentenceCountry(Nation(best).Name)}: football watched far beyond it."
            : best != 0 ? $"Only what drifts out of {InSentenceCountry(Nation(best).Name)}: football few watch from far away."
            : "Nothing has reached it yet.", Continent: true));
        return list;
    }

    // ---- what you are known for ----

    /// <summary>
    /// What you are known for, read off your record: every one earned by something that happened,
    /// the bad ones fading two years on. A board reads them against what it wants (CareerGame.JobCase).
    /// </summary>
    internal List<ManagerLabel> LabelsOf(Row c, DateOnly? asOf = null) => LabelsOf(PastOfYou(), asOf ?? c.Date);

    /// <summary>What a manager is known for on <paramref name="day"/>, read off his past: you or a manager of the world.</summary>
    internal List<ManagerLabel> LabelsOf(ManagerPast past, DateOnly day)
    {
        var labels = new List<ManagerLabel>();
        var seasons = past.SeasonsTo(day);
        var done = seasons.Where(s => s.Left == null).ToList();

        var titles = done.Where(s => s.Position == 1).ToList();
        if (titles.Count > 0)
            labels.Add(new("title", titles.Count == 1 ? "Title winner" : "Wins titles",
                string.Join(", ", titles.Select(t => $"{t.League} {LeagueSeasonLabel(t.Competition, (int)t.Season)}")) + ".", "good",
                Size: titles.Max(t => ReputationOf(t.Club))));

        var cups = CupsWon(past, day);
        if (cups.Count > 0)
            labels.Add(new("cups", cups.Count == 1 ? "Cup winner" : "Cup manager",
                cups.Count == 1 ? $"Won the {cups[0].Name}."
                : $"{Cap(Counted(cups.Count))} cups: {string.Join(", ", cups.GroupBy(x => x.Name).Select(g => g.Count() == 1 ? g.Key : $"{g.Key} {Times(g.Count())}"))}.",
                "good", Size: cups.Max(x => ReputationOf(x.Club))));

        var promoted = done.Where(s => past.Ups.Contains((s.Season, s.Club))).Select(s => s.Club).ToList();
        var promotions = promoted.Count;
        if (promotions > 0)
            labels.Add(new("promotion", promotions == 1 ? "Took a side up" : "Promotion specialist",
                promotions == 1 ? "One promotion." : $"{Cap(Counted(promotions))} promotions.", "good",
                Size: promoted.Max(ReputationOf)));

        var stayedUp = done.Where(s => s.Asked?.StartsWith("Stay up", StringComparison.Ordinal) == true && s.Met == true).ToList();
        var survivals = stayedUp.Count;
        if (survivals > 0)
            labels.Add(new("survival", "Keeps sides up",
                survivals == 1 ? "Kept a side up when it was in danger." : $"Kept sides up {Counted(survivals)} times.", "good",
                Size: stayedUp.Max(s => ReputationOf(s.Club))));

        var above = done.Where(s => s.Target is { } t && s.Position <= t - 2).ToList();
        if (above.Count >= 2 || above.Count == 1 && done.Count <= 2)
            labels.Add(new("above", "Does more than asked",
                string.Join(", ", above.Select(s => $"{Ordinal((int)s.Position)} when {Ordinal((int)s.Target!.Value)} was asked ({LeagueSeasonLabel(s.Competition, (int)s.Season)})")) + ".",
                "good", Size: above.Max(s => ReputationOf(s.Club))));

        var abroad = past.Spells.Where(j => j.Kind == "club")
            .SelectMany(j => _conn.Rows<long>("""
                SELECT DISTINCT edition FROM career_cont_entry WHERE club_id = @club AND edition BETWEEN @from AND @to AND edition <= @year
                """, new { club = j.Club, from = OnDay(j.Started).Year, to = int.Parse((j.Ended ?? Iso(day))[..4], CultureInfo.InvariantCulture), year = day.Year })
                .Select(e => (Edition: e, j.Club)))
            .Distinct().ToList();
        var europe = abroad.Count;
        if (europe >= 2)
            labels.Add(new("continental", "Continental nights", $"{Cap(Counted(europe))} seasons with a side on the continent.", "good",
                Size: abroad.Max(x => ReputationOf(x.Club))));

        var spells = past.Spells.Where(s => string.CompareOrdinal(s.Started, Iso(day)) <= 0).OrderBy(s => s.Started).ToList();
        var clubSpells = spells.Where(s => s.Kind == "club").ToList();
        var lengths = clubSpells.Select(s => (s.Club, Days: (s.Ended is { } e && OnDay(e) <= day ? OnDay(e) : day).DayNumber - OnDay(s.Started).DayNumber)).ToList();
        var longest = lengths.Select(x => x.Days).DefaultIfEmpty(0).Max();
        if (longest >= 3 * 365)
            labels.Add(new("stays", "Stays", $"{Cap(Counted(longest / 365))} years at one club.", "good",
                Size: lengths.Where(x => x.Days >= 3 * 365).Max(x => ReputationOf(x.Club))));
        var short_ = clubSpells.Count(s => s.Ended is { } e && OnDay(e) <= day && OnDay(e).DayNumber - OnDay(s.Started).DayNumber < 365);
        if (short_ >= 2)
            labels.Add(new("moves", "Moves on quickly", $"{Cap(Counted(short_))} clubs left inside a year.", "bad"));

        if (spells.Any(s => s.Kind == "nation"))
        {
            var countries = spells.Where(s => s.Kind == "nation").Select(s => ClubName(s.Club)).Distinct().ToList();
            labels.Add(new("international", "International manager", $"Managed {string.Join(" and ", countries)}.", "even",
                Size: spells.Where(s => s.Kind == "nation").Max(s => StandingOf(s.Club, "nation"))));
        }

        var falls = done.Where(s => s.Target is { } t && s.Position >= t + 2 && SeasonOver((int)s.Season, s.Closed, null) >= day.AddYears(-3)).ToList();
        if (falls.Count >= 2)
            labels.Add(new("short", "Falls short",
                string.Join(", ", falls.Select(s => $"{Ordinal((int)s.Position)} when {Ordinal((int)s.Target!.Value)} was asked")) + ".", "bad", Fading: true));

        // leaving in the middle of a season, and being sacked: what a board remembers for two years
        var walked = seasons.Where(s => s.Left is { } l && OnDay(l) <= day && OnDay(l) >= day.AddYears(-2)
                                        && s.Why?.StartsWith("left for", StringComparison.Ordinal) == true).ToList();
        if (walked.Count > 0)
            labels.Add(new("walked", "Walked out mid-season",
                $"Left {string.Join(" and ", walked.Select(w => ClubName(w.Club)))} while the season was on.", "bad", Fading: true));
        foreach (var sacked in spells.Where(s => s.Why == "sacked" && s.Ended is { } e && OnDay(e) <= day && OnDay(e) >= day.AddYears(-2)))
            labels.Add(new($"sacked-{sacked.Club}", sacked.Kind == "nation" ? "Sacked by a country" : "Sacked",
                $"{ClubName(sacked.Club)}, {OnDay(sacked.Ended!).ToString("MMMM yyyy", CultureInfo.InvariantCulture)}. Forgotten two years on.",
                "bad", Fading: true));
        return labels;
    }

    internal sealed record SeasonAsk(long Season, long Club, long Competition, string League, long Position, string? Closed,
                                     string? Left, string? Why, long? Target, string? Asked, long? MetFlag)
    {
        public bool? Met => MetFlag is { } m ? m == 1 : null;
    }

    // The row as the query hands it over: no NULLs ('' and -1 stand for "none"), because SQLite gives a computed
    // column that is NULL the type of a blob, which Dapper then cannot map.
    sealed record SeasonAskRow(long Season, long Club, long Competition, string League, long Position, string Closed,
                               string Left, string Why, long Target, string Asked, long MetFlag);

    /// <summary>Every season written up at a club of yours, with what the board asked for it, over by <paramref name="day"/>.</summary>
    List<SeasonAsk> SeasonsWithAsks(DateOnly day) => YourSeasons()
        .Where(s => SeasonOver((int)s.Season, s.Closed, s.Left) <= day)
        .OrderBy(s => SeasonOver((int)s.Season, s.Closed, s.Left)).ToList();

    /// <summary>Every season written up at a club of yours, with what the board asked for it.</summary>
    List<SeasonAsk> YourSeasons() => _conn.Rows<SeasonAskRow>($"""
        SELECT s.season AS Season, s.club_id AS Club, s.competition_id AS Competition, coalesce(co.name, '') AS League,
               s.position AS Position, coalesce(cs.settled_on, s.closed_on, cs.ends, '') AS Closed,
               coalesce(s.left_on, '') AS Left, coalesce(s.why, '') AS Why, coalesce(o.target, -1) AS Target, coalesce(o.text, '') AS Asked,
               CASE o.outcome WHEN 'met' THEN 1 WHEN 'missed' THEN 0 ELSE -1 END AS MetFlag
        FROM career_season s
        LEFT JOIN competition co ON co.id = s.competition_id
        LEFT JOIN career_competition_season cs ON cs.competition_id = s.competition_id AND cs.season = s.season
        LEFT JOIN career_objective o ON o.id = (SELECT id FROM career_objective
            WHERE season = s.season AND club_id = s.club_id AND kind = '{ObjectiveKinds.League}'
              AND outcome IS NOT '{ObjectiveOutcomes.Superseded}' ORDER BY id DESC LIMIT 1)
        ORDER BY s.season
        """).Select(r => new SeasonAsk(r.Season, r.Club, r.Competition, r.League, r.Position, r.Closed == "" ? null : r.Closed,
            r.Left == "" ? null : r.Left, r.Why == "" ? null : r.Why, r.Target < 0 ? null : r.Target, r.Asked == "" ? null : r.Asked,
            r.MetFlag < 0 ? null : r.MetFlag))
        .ToList();

    /// <summary>The cups a manager's clubs won while they were his, by name, with the club that won each.</summary>
    List<(string Name, long Club)> CupsWon(ManagerPast past, DateOnly day)
    {
        var names = new List<(string Name, long Club)>();
        foreach (var spell in past.Spells.Where(s => s.Kind == "club"))
        {
            var to = spell.Ended is { } e ? OnDay(e) : day;
            foreach (var (season, cup) in _conn.Rows<(long Season, string Cup)>(
                         "SELECT season, cup FROM career_cup_won WHERE club_id = @club AND season BETWEEN @from AND @to",
                         new { club = spell.Club, from = OnDay(spell.Started).Year, to = to.Year }))
            {
                // a cup is won at the end of its season: by New Year for a calendar-year league, in May for the rest
                if (new DateOnly((int)season + 1, 1, 1) > day) continue;
                names.Add((AllCups().FirstOrDefault(w => w.Cup.Id == cup)?.Cup.Name ?? cup, spell.Club));
            }
        }
        return names;
    }

    // ---- your record ----

    /// <summary>Every season you managed, newest first, and every campaign of a country you managed.</summary>
    public List<RecordLine> RecordOf()
    {
        var c = Require();
        var lines = new List<(DateOnly When, RecordLine Line)>();
        var moves = _conn.Rows<(long Season, long Club, long Up)>("SELECT season, club_id, up FROM career_division_move")
            .ToDictionary(x => (x.Season, x.Club), x => x.Up == 1);

        foreach (var s in SeasonsWithAsks(c.Date))
        {
            var label = LeagueSeasonLabel(s.Competition, (int)s.Season);
            var asked = s.Target is { } t ? t == 1 ? "win it" : Ordinal((int)t) : "—";
            var finished = Ordinal((int)s.Position);
            var (verdict, tone) = SeasonVerdict(s, moves.TryGetValue((s.Season, s.Club), out var up) ? up : null);
            var beyond = Beyond((int)s.Season, s.Club);
            if (s.Left != null)
            {
                var why = s.Why switch { "sacked" => "Sacked", "resigned" => "Resigned", null => "Left", var w => char.ToUpperInvariant(w[0]) + w[1..] };
                beyond = $"{why} on {OnDay(s.Left).ToString("d MMMM", CultureInfo.InvariantCulture)}" + (beyond.Length > 0 ? $" · {beyond}" : "");
            }
            lines.Add((SeasonOver((int)s.Season, s.Closed, s.Left),
                new RecordLine(label, s.Club, ClubName(s.Club), s.League, asked, finished, beyond, verdict, tone)));
        }

        // the season under way
        if (Managing(c) && c.CompetitionId != 0)
        {
            var ys = YourSeason(c);
            if (!lines.Any(l => l.Line.ClubId == c.ClubId && l.Line.Season == LeagueSeasonLabel(c.CompetitionId, ys)))
            {
                var table = Table(c.CompetitionId, season: ys);
                var mine = table.FirstOrDefault(r => r.ClubId == c.ClubId);
                var target = _conn.ExecuteScalar<long?>(
                    $"SELECT target FROM career_objective WHERE season = @ys AND club_id = @club AND kind = '{ObjectiveKinds.League}' " +
                    $"AND outcome IS NOT '{ObjectiveOutcomes.Superseded}' ORDER BY id DESC LIMIT 1", new { ys, club = c.ClubId });
                var league = _conn.ExecuteScalar<string?>("SELECT name FROM competition WHERE id = @id", new { id = c.CompetitionId }) ?? "";
                lines.Add((c.Date.AddYears(1), new RecordLine(LeagueSeasonLabel(c.CompetitionId, ys), c.ClubId, ClubName(c.ClubId), league,
                    target is { } t ? t == 1 ? "win it" : Ordinal((int)t) : "—",
                    mine is { Played: > 0 } ? $"{Ordinal(mine.Position)} so far" : "—",
                    mine is { Played: > 0 } ? $"{mine.Played} games played" : "The season has not started", "Under way", "now")));
            }
        }

        // a country's campaigns, and how the job ended
        foreach (var spell in _conn.Rows<(long Team, string Started, string? Ended, string? Why)>(
                     "SELECT club_id, started, ended, why FROM career_job WHERE kind = 'nation'"))
        {
            var country = ClubName(spell.Team);
            var asks = _conn.Rows<(string Name, string Text, string? Outcome, string? Result, string? Closed, long Edition)>("""
                SELECT name, text, outcome, result_text, closed_on, edition FROM career_nation_ask
                WHERE team = @team AND set_on >= @from AND (@to IS NULL OR set_on <= @to) AND outcome IS NOT NULL AND outcome <> 'void'
                """, new { team = spell.Team, from = spell.Started, to = spell.Ended });
            foreach (var a in asks)
                lines.Add((a.Closed is { } cl ? OnDay(cl) : c.Date, new RecordLine(
                    a.Edition.ToString(CultureInfo.InvariantCulture), spell.Team, country, a.Name, Short(a.Text), a.Result ?? "—", "",
                    a.Outcome == "met" ? "Did the job" : "Fell short", a.Outcome == "met" ? "good" : "bad", "nation")));
            if (spell.Why == "sacked" && spell.Ended is { } ended)
                lines.Add((OnDay(ended), new RecordLine(OnDay(ended).Year.ToString(CultureInfo.InvariantCulture), spell.Team, country, "National team",
                    "—", "—", $"Sacked on {OnDay(ended).ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}", "Sacked", "bad", "nation")));
        }
        var nations = new Dictionary<long, long>();
        long NationOfTeam(long team)
        {
            if (!nations.TryGetValue(team, out var n))
                nations[team] = n = _conn.ExecuteScalar<long?>("SELECT nation_id FROM club WHERE id = @team", new { team }) ?? 0;
            return n;
        }
        return lines.OrderByDescending(l => l.When).Select(l => l.Line with { NationId = NationOfTeam(l.Line.ClubId) }).ToList();
    }

    static string Short(string asked) => asked.Length > 40 ? asked[..40].TrimEnd() + "…" : asked;

    /// <summary>How a board reads a season: what became of the club, then the place against the ask.</summary>
    static (string Verdict, string Tone) SeasonVerdict(SeasonAsk s, bool? moved)
    {
        if (s.Left != null)
            return s.Why switch
            {
                "sacked" => ("Sacked", "bad"),
                var w when w?.StartsWith("left for", StringComparison.Ordinal) == true => ("Left mid-season", "even"),
                _ => ("Walked out", "bad"),
            };
        if (moved == true) return ("Went up", "good");
        if (moved == false) return ("Went down", "bad");
        if (s.Position == 1) return ("Champions", "good");
        if (s.Target is not { } t) return ("—", "even");
        return s.Position <= t - 2 ? ("Far above", "good")
             : s.Position <= t ? ("Did the job", "good")
             : s.Position == t + 1 ? ("Just short", "even")
             : ("Fell short", "bad");
    }

    /// <summary>The cups and the continent in one season, as the board's objectives closed them.</summary>
    string Beyond(int season, long club)
    {
        var rows = _conn.Rows<(string Name, string? Result)>($"""
            SELECT name, result_text FROM career_objective
            WHERE season = @season AND club_id = @club AND kind IN ('{ObjectiveKinds.Cup}', '{ObjectiveKinds.Continental}')
              AND outcome IS NOT '{ObjectiveOutcomes.Superseded}' AND result_text IS NOT NULL
            ORDER BY id
            """, new { season, club });
        return string.Join(" · ", rows.Select(r => r.Result!.StartsWith("won the", StringComparison.Ordinal)
            ? char.ToUpperInvariant(r.Result[0]) + r.Result[1..]
            : $"{r.Name}: {r.Result!.Replace("went out in the ", "out in the ", StringComparison.Ordinal)}"));
    }

    // ---- what changed ----

    /// <summary>
    /// What a stretch of your career changed in how you are seen, in sentences: countries that know
    /// you better or have started to forget you, and what you are now known for or no longer are.
    /// </summary>
    internal List<string> ChangedSince(Row c, DateOnly since)
    {
        var before = FameOf(c, since);
        var now = FameOf(c);
        var said = new List<string>();
        foreach (var nation in now.Country.Keys.Union(before.Country.Keys))
        {
            var was = FameLevel(before.Country.GetValueOrDefault(nation));
            var @is = FameLevel(now.Country.GetValueOrDefault(nation));
            if (was == @is) continue;
            var name = Nation(nation).Name;
            // a country you only met on a continental night does not count as forgetting you
            if (@is < was && now.Facts.GetValueOrDefault(nation) is not { Seasons.Count: > 0 } and not { National: true }) continue;
            said.Add(@is > was
                ? @is switch
                {
                    4 => $"You are well known in {name} now.",
                    3 => $"{name} knows you now.",
                    2 => $"{name} has started to know you.",
                    _ => $"{name} has heard of you.",
                }
                : @is == 0 ? $"{name} has forgotten you." : $"{name} is starting to forget you.");
        }
        var had = LabelsOf(c, since).Select(l => l.Key).ToHashSet();
        var has = LabelsOf(c);
        foreach (var l in has.Where(l => !had.Contains(l.Key)))
            said.Add(l.Tone == "bad" ? $"Now held against you: {l.Title.ToLowerInvariant()}." : $"Now known for: {l.Title.ToLowerInvariant()}.");
        var keys = has.Select(l => l.Key).ToHashSet();
        foreach (var gone in LabelsOf(c, since).Where(l => !keys.Contains(l.Key) && l.Tone == "bad"))
            said.Add($"No longer held against you: {gone.Title.ToLowerInvariant()}.");
        return said;
    }
}
