using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Each club's plan for a window (docs/world-market-plan.md, item 2).
//
// A club of the world used to go into the market on a Monday one time in four, whatever its squad
// looked like — the roll decided, not the club. Now every club has its assistant's list for the
// window, read off its own squad: a line short of starters, too few keepers, too few senior men, a
// starter who is leaving (his deal runs out, he has asked to go, or he is old enough that he soon
// will), a starter playing poorly, a side grown old, and a place in the eleven far below the rest.
// A club with nothing on the list stays out; a club with something works through it at a pace set
// by the trading days left, one deal a day it trades, two when it has more to do than days to do it
// in. January is quieter for one reason only: it is shorter. Nothing is capped — a club with eight
// things to fix makes eight signings if it can find and pay for them.
//
// Each country trades on two fixed weekdays and on deadline day, a country at a time as before.
// From 1 May and 1 December the clubs agree deals ahead of the window, which move the day it opens
// (CareerGame.Agreed).
public sealed partial class CareerGame
{
    /// <summary>A starter averaging under this over a season is playing poorly: the worst tenth of the world's regulars.</summary>
    internal const double PoorRating = 6.0;

    /// <summary>How many rated matches it takes before a man's average says anything.</summary>
    const int PoorFormRated = 10;

    /// <summary>The average age of a club's eleven from which it looks for younger men.</summary>
    internal const double OldSide = 30.0;

    /// <summary>The oldest a man brought in to make an old side younger may be.</summary>
    const int YoungerThan = 27;

    /// <summary>
    /// How far below its eleven the weakest starting place has to be before a club looks to fill it
    /// with someone better: a real hole, not any man who would improve the side. A club with the money
    /// and no hole has no reason to sign.
    /// </summary>
    internal const double WeakSpotGap = 5.0;

    /// <summary>What a club has to do this window, read off its squad: one item a deal.</summary>
    /// <param name="Money">
    /// Room in its wage budget: the one reason that is a chance rather than a need. A club with it
    /// takes a man who is a clear step up on the starter he would replace (<see cref="UpgradeGain"/>)
    /// when one is to be had, and it is not counted among the things it has to get done.
    /// </param>
    internal sealed record WindowReasons(bool ShortLine, bool Keepers, bool ShortSquad, Going? Departing, Going? PoorForm,
                                         bool OldSide, bool WeakSpot, bool Money = false)
    {
        public int Count => (ShortLine ? 1 : 0) + (Keepers ? 1 : 0) + (ShortSquad ? 1 : 0) + (Departing != null ? 1 : 0)
                          + (PoorForm != null ? 1 : 0) + (OldSide ? 1 : 0) + (WeakSpot ? 1 : 0);
        public bool Any => Count > 0 || Money;
    }

    /// <summary>
    /// Whether the clubs of a country trade today: on two fixed weekdays of the week, two days
    /// apart and set by the country, and on deadline day, when everybody does.
    /// </summary>
    internal static bool Trades(long nation, DateOnly d)
    {
        if (SeasonCalendar.WindowEnds(d) == d) return true;
        var day = ((int)d.DayOfWeek + 6) % 7;
        if (day > 4) return false;
        var first = (int)(Math.Abs(nation) % 5);
        return day == first || day == (first + 2) % 5;
    }

    /// <summary>
    /// Whether the world's clubs do business today: every day of a window, and from 1 May and
    /// 1 December, when the deals are agreed that move the day the window opens.
    /// </summary>
    internal static bool MarketOpen(DateOnly d) => SeasonCalendar.Window(d) != null || d.Month is 5 or 12;

    /// <summary>How many days a country still trades on before the window shuts, today included.</summary>
    internal static int TradingDaysLeft(long nation, DateOnly d)
    {
        var shuts = SeasonCalendar.ShutsNext(d);
        var n = 0;
        for (var x = d; x <= shuts; x = x.AddDays(1))
            if (Trades(nation, x)) n++;
        return n;
    }

    /// <summary>How many deals a club goes for today: one, or two when it has more to do than days left to do it in.</summary>
    internal static int DealsToday(WindowReasons plan, int daysLeft) => plan.Count > daysLeft ? 2 : plan.Any ? 1 : 0;

    /// <summary>The men playing poorly this season (or the last, early in one), and their average, read once a day.</summary>
    Dictionary<long, double> _poorForm = [];

    void ReadPoorForm(DateOnly d)
    {
        var season = d.Month >= 7 ? d.Year : d.Year - 1;
        // early in a season there is nothing to go on yet: the one just finished is what a club remembers
        _poorForm = _conn.Rows<(long Player, long Season, double Sum, long Rated)>("""
                SELECT player_id, season, sum(rating_sum), sum(rated) FROM player_season
                WHERE season IN (@season, @before) GROUP BY player_id, season
                """, new { season, before = season - 1 })
            .GroupBy(x => x.Player)
            .Select(g => g.OrderByDescending(x => x.Season).FirstOrDefault(x => x.Rated >= PoorFormRated))
            .Where(x => x.Rated >= PoorFormRated && x.Sum / x.Rated < PoorRating)
            .ToDictionary(x => x.Player, x => x.Sum / x.Rated);
    }

    /// <summary>
    /// A club's list for the window, as its assistant would draw it up. The leaving starter comes
    /// from <see cref="Successor"/>; a starter playing poorly is one of its eleven averaging under
    /// <see cref="PoorRating"/>, replaced by a man at least as good as he is.
    /// </summary>
    WindowReasons PlanFor(Trader club, Shelf shelf, int seniors)
    {
        var cover = Cover(club);
        var shortLine = cover.Short().Count > 0;
        var keepers = cover.Keepers < MinKeepers;
        var going = shortLine || keepers ? null : Successor(club, shelf);
        var starting = Best(club).Men;
        Going? poor = null;
        foreach (var p in club.Squad.Where(p => starting.Contains(p.Id) && _poorForm.ContainsKey(p.Id)).OrderBy(p => _poorForm[p.Id]))
        {
            poor = new Going(LineCover.Of(p.Position), p.Level + SuccessorBelow);
            break;
        }
        var eleven = club.Squad.Where(p => starting.Contains(p.Id)).ToList();
        var old = eleven.Count >= 11 && eleven.Average(p => p.Age) >= OldSide;
        var squadLines = club.Squad.Select(x => (x.Position, x.Level)).ToList();
        var shape = Formations.ByName(ShapeOf(club.Club));
        var weak = !shortLine && WeakestGap(squadLines, shape, Eleven(club)) >= WeakSpotGap;
        var money = club.Bill < club.Wage;
        return new WindowReasons(shortLine, keepers, seniors < WorldShortSquad, going, poor, old, weak, money);
    }

    /// <summary>Fewer starts than this over a season, and a man is not getting a game: the reason a club lends him out.</summary>
    internal const int NotPlaying = 5;

    /// <summary>
    /// How many times each man started, in the season being played, or in the one just finished
    /// while a new one has barely begun (June to September): what a club reads to see who is not
    /// getting a game.
    /// </summary>
    internal Dictionary<long, int> Starts(DateOnly d)
    {
        // July to September the season just finished; any other day the one being played
        var season = d.Month is >= 7 and <= 9 ? d.Year - 1 : d.Month >= 10 ? d.Year : d.Year - 1;
        return _conn.Rows<(long Player, long Starts)>(
                "SELECT player_id, sum(starts) FROM player_season WHERE season = @season GROUP BY player_id", new { season })
            .ToDictionary(x => x.Player, x => (int)x.Starts);
    }

    /// <summary>How much better than the man he would replace a player has to be for a club to come in for him unasked.</summary>
    internal const int UpgradeGain = 3;

    /// <summary>How much better a man is than the weakest starter of his line in this shape (negative when he is not).</summary>
    internal static int StepUp(List<(int Position, int Level)> squad, Formation shape, int position, int level)
    {
        var line = LineCover.Of(position);
        if (!LineCover.Wanted(shape).TryGetValue(line, out var wanted)) return int.MinValue;
        var men = squad.Where(p => LineCover.Of(p.Position) == line).Select(p => p.Level).OrderDescending().Take(wanted).ToList();
        return men.Count < wanted ? level : level - men[^1];
    }

    /// <summary>How far the weakest starter of the shape stands below the eleven.</summary>
    static double WeakestGap(List<(int Position, int Level)> squad, Formation shape, double eleven)
    {
        var l = LineCover.Weakest(squad, shape);
        var wanted = LineCover.Wanted(shape).GetValueOrDefault(l);
        var men = squad.Where(p => LineCover.Of(p.Position) == l).Select(p => p.Level).OrderDescending().Take(Math.Max(1, wanted)).ToList();
        return men.Count == 0 ? eleven : eleven - men.Min();
    }
}
