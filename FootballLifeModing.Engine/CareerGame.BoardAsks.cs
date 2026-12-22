using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What a board asks for because of what it is like (docs/board.md).
//
// Every club is asked about the league, the cups, Europe and the books. On top of those a board
// asks for what it cares about: minutes for its young players if it develops its own, money from
// sales if it lives on selling them, a share of minutes for its own country's players if it is a
// local club, finishing above its neighbours, a wage bill kept down if the bank is thin. Each is
// written once, with the league, and judged as written, like every other objective; each carries
// the weight this board gives it; and each is worded the way this board talks, which is how you
// learn what it is like. Nothing here is drawn.
public sealed partial class CareerGame
{
    /// <summary>The asks this season's board makes of you on top of the four every club has.</summary>
    void SetBoardAsks(Row c, DateOnly on, int season)
    {
        if (BoardCharacterOf(c.ClubId, season) is not { } b) return;
        var club = c.ClubId;
        var f = Finance(club);
        var income = Math.Max(1, SeasonIncome(club, f));
        var opens = YourSeasonOpens(c, season);
        var matches = LeagueMatches(c, season);

        if (b.Develops >= 0.45) AskForYouth(c, on, season, b, opens, matches);
        if (b.Develops >= 0.5 && b.Careful >= 0.4) AskForSales(c, on, season, b, income);
        if (b.Local >= 0.6) AskForHomePlayers(c, on, season, b, opens);
        AskToFinishAboveTheRival(c, on, season, b);
        if (b.Careful >= 0.7 && f.WageBill * 52 > income * 0.6) AskToHoldTheWages(c, on, season, f);
        if (b.Develops >= 0.45) AskToKeepTheBTeamUp(c, on, season, b);
        _askRanks = null;
    }

    /// <summary>The club's league matches this season: its fixtures if drawn, otherwise every side twice.</summary>
    int LeagueMatches(Row c, int season)
    {
        var drawn = (int)_conn.ExecuteScalar<long>("""
            SELECT count(*) FROM fixture WHERE season = @season AND competition_id = @competition
              AND (home_club_id = @club OR away_club_id = @club)
            """, new { season, competition = c.CompetitionId, club = c.ClubId });
        if (drawn > 0) return drawn;
        var clubs = (int)_conn.ExecuteScalar<long>("SELECT count(*) FROM club WHERE competition_id = @competition",
            new { competition = c.CompetitionId });
        return Math.Max(2, (clubs - 1) * 2);
    }

    // ---- young players ----

    /// <summary>
    /// A young player of the club's own: 21 or under when the season opened, and not bought — the
    /// academy's boys and the ones who came for nothing. Read for a club and the day its season opened.
    /// </summary>
    const string YoungAndOurs = """
        p.youth = 0 AND p.birth_date > @cutoff
        AND NOT EXISTS (SELECT 1 FROM transfer t WHERE t.player_id = p.id AND t.to_club_id = @club AND t.fee > 0)
        """;

    static string Cutoff(DateOnly opens) => Iso(opens.AddYears(-22));

    void AskForYouth(Row c, DateOnly on, int season, BoardCharacter b, DateOnly opens, int matches)
    {
        var club = c.ClubId;
        var squad = (int)_conn.ExecuteScalar<long>($"SELECT count(*) FROM player p WHERE p.club_id = @club AND {YoungAndOurs}",
            new { club, cutoff = Cutoff(opens) });
        // nobody to give the minutes to: a board does not ask for what the squad cannot give it
        if (squad < 2) return;
        var last = (int)YoungMinutes(club, season - 1, YourSeasonOpens(c, season - 1));
        var side = matches * 90 * 11;
        var target = Math.Clamp(last * 1.25, side * 0.04, side * 0.12);
        // and no more than these boys could play between them if each had a little over half the season
        target = Math.Min(target, squad * matches * 90 * 0.6);
        var minutes = (long)(Math.Round(target / 50) * 50);
        if (minutes < 90) return;
        var weight = b.Develops >= 0.75 ? ObjectiveWeights.Must : ObjectiveWeights.Should;
        var said = b.Develops >= 0.75
            ? "The academy is what this club is built on, and the board wants to see it on the pitch."
            : "The board pays for an academy and wants something back from it.";
        var before = last > 0 ? $"Last season they played {last:N0} minutes." : "Last season they hardly played.";
        Objective(c, on, season, ObjectiveKinds.Youth, "youth", "Young players", minutes,
            $"Give young players {minutes:N0} minutes",
            $"{said} {before} A young player is one of yours who was 21 or under when the season opened and was not bought: "
            + $"there are {squad} in the squad.", weight: weight);
    }

    /// <summary>Minutes the club's own young players played in a season, every competition counted.</summary>
    long YoungMinutes(long club, int season, DateOnly opens) => _conn.ExecuteScalar<long>($"""
        SELECT coalesce(sum(s.minutes), 0) FROM player_season s JOIN player p ON p.id = s.player_id
        WHERE s.club_id = @club AND s.season = @season AND {YoungAndOurs}
        """, new { club, season, cutoff = Cutoff(opens) });

    // ---- money from sales ----

    void AskForSales(Row c, DateOnly on, int season, BoardCharacter b, long income)
    {
        var target = Economy.Round(income * 0.10);
        if (target <= 0) return;
        var said = b.Careful >= 0.7
            ? "The bank needs it: a club like this one stays afloat by selling, and the board expects a sale or two this year."
            : "The board expects the clubs that watch your players to pay properly for them.";
        Objective(c, on, season, ObjectiveKinds.Sales, "sales", "Sales", target,
            $"Bring in €{Money(target)} from sales",
            $"{said} About a tenth of a season's income, from fees received over the season, both windows.",
            weight: ObjectiveWeights.Should);
    }

    // ---- home players ----

    void AskForHomePlayers(Row c, DateOnly on, int season, BoardCharacter b, DateOnly opens)
    {
        var club = c.ClubId;
        var country = _conn.ExecuteScalar<string?>(
            "SELECT n.name FROM club k JOIN nation n ON n.id = k.nation_id WHERE k.id = @club", new { club });
        if (country == null) return;
        var share = HomeShare(club, season - 1) ?? SquadHomeShare(club);
        if (share is not { } was) return;
        var target = (long)Math.Clamp(Math.Round(was * 100 - 5), 50, 95);
        var weight = b.Local >= 0.8 ? ObjectiveWeights.Must : ObjectiveWeights.Should;
        var said = b.Local >= 0.8
            ? "This club is its own people, and the board will not watch it become anybody's."
            : "The board likes a side the town recognises.";
        Objective(c, on, season, ObjectiveKinds.HomeGrown, "home", "Home players", target,
            $"Players from {country}: {target}% of the minutes",
            $"{said} Last season {Math.Round(was * 100):0}% of the side's minutes went to players from {country}; "
            + "every competition counts.", weight: weight);
    }

    /// <summary>The share of a club's minutes in a season played by players from its own country; null with none played.</summary>
    double? HomeShare(long club, int season)
    {
        var (home, all) = _conn.Rows<(long Home, long All)>("""
            SELECT coalesce(sum(CASE WHEN p.nation_id = k.nation_id THEN s.minutes ELSE 0 END), 0), coalesce(sum(s.minutes), 0)
            FROM player_season s JOIN player p ON p.id = s.player_id JOIN club k ON k.id = s.club_id
            WHERE s.club_id = @club AND s.season = @season
            """, new { club, season }).FirstOrDefault();
        return all > 0 ? (double)home / all : null;
    }

    double? SquadHomeShare(long club)
    {
        var (home, all) = _conn.Rows<(long Home, long All)>("""
            SELECT coalesce(sum(CASE WHEN p.nation_id = k.nation_id THEN 1 ELSE 0 END), 0), count(*)
            FROM player p JOIN club k ON k.id = p.club_id WHERE p.club_id = @club AND p.youth = 0
            """, new { club }).FirstOrDefault();
        return all > 0 ? (double)home / all : null;
    }

    // ---- the neighbours ----

    /// <summary>
    /// Finish above the derby rival, where there is one in the same league and it is near enough
    /// in strength for the question to mean something: four places either way. Kept as the rival's
    /// club in the target, the league in the competition.
    /// </summary>
    void AskToFinishAboveTheRival(Row c, DateOnly on, int season, BoardCharacter b)
    {
        if (RivalOf(c.ClubId) is not { } rival || _askRanks is not { } ranks) return;
        if (!ranks.TryGetValue(rival, out var theirs) || !ranks.TryGetValue(c.ClubId, out var ours)) return;
        if (Math.Abs(theirs - ours) > 4) return;
        var name = ClubName(rival);
        var weight = theirs < ours ? ObjectiveWeights.Like : b.Local >= 0.5 ? ObjectiveWeights.Must : ObjectiveWeights.Should;
        var said = theirs < ours
            ? $"{name} have the stronger squad this year, and nobody here expects miracles. But it would be noticed."
            : theirs == ours ? $"There is nothing between the squads, which is exactly why the town will talk about nothing else."
            : $"Your squad is the stronger, and the town knows it.";
        Objective(c, on, season, ObjectiveKinds.Rival, c.CompetitionId.ToString(CultureInfo.InvariantCulture), "The derby",
            rival, $"Finish above {name}", $"{said} Judged on the final table.", weight: weight);
    }

    // ---- the wage bill ----

    void AskToHoldTheWages(Row c, DateOnly on, int season, FinanceView f)
    {
        var cap = Economy.Round(f.WageBill * 1.05);
        Objective(c, on, season, ObjectiveKinds.Wages, "wages", "The wage bill", cap,
            $"Keep the wage bill under €{Money(cap)} a week",
            $"It is €{Money(f.WageBill)} a week now, and the bank cannot carry more. Judged on the bill the day the season is written up.",
            weight: ObjectiveWeights.Should);
    }

    // ---- the B team ----

    /// <summary>
    /// Keep the B team in its league (docs/b-team-plan.md, More from real life 2): asked only where
    /// it means something — a board that develops its own, a B team in a league that sends clubs
    /// down, and either a level below the first team, where the young men are closest to it, or
    /// with a squad that would be in a fight. Judged on the B team's place in its table.
    /// </summary>
    void AskToKeepTheBTeamUp(Row c, DateOnly on, int season, BoardCharacter b)
    {
        if (LowerSides(c.ClubId).FirstOrDefault() is not (> 0 and var side)) return;
        if (_conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @side", new { side }) is not { } league) return;
        var drop = DropFrom(league);
        if (drop <= 1) return;
        var levels = LeagueTiers();
        var gap = levels.GetValueOrDefault(league, 2) - levels.GetValueOrDefault(c.CompetitionId, 1);
        var squads = Squads(league, on);
        var ranks = StrengthRanks(squads);
        var rank = ranks.GetValueOrDefault(side, squads.Count);
        var fight = rank >= drop - 3;
        if (gap != 1 && !fight) return;
        var name = ClubName(side);
        var said = gap == 1
            ? $"{name} a division below the first team is where the club's young men learn the game, and the board wants it kept there."
            : $"{name}'s squad would be in a fight this year, and the board would rather the young men played at this level than the one below.";
        Objective(c, on, season, ObjectiveKinds.Reserves, league.ToString(CultureInfo.InvariantCulture), "The B team", 1,
            $"Keep {name} up", $"{said} Judged on its final table: above the places that go down.",
            weight: b.Develops >= 0.75 && fight ? ObjectiveWeights.Should : ObjectiveWeights.Like);
    }

    // ---- judging them ----

    /// <summary>Where one of these asks stands at the season's write-up, and what to say about it.</summary>
    (long? Reached, string What) AskReached(Row c, int season, ObjectiveRow o)
    {
        var club = c.ClubId;
        switch (o.Kind)
        {
            case ObjectiveKinds.Youth:
            {
                var played = YoungMinutes(club, season, YourSeasonOpens(c, season));
                return (played, $"gave them {played:N0} minutes");
            }
            case ObjectiveKinds.Sales:
            {
                var sold = Finance(club).Season.TransfersIn;
                return (sold, $"brought in €{Money(sold)}");
            }
            case ObjectiveKinds.HomeGrown:
            {
                if (HomeShare(club, season) is not { } share) return (null, "");
                var pct = (long)Math.Round(share * 100);
                return (pct, $"gave them {pct}% of the minutes");
            }
            case ObjectiveKinds.Rival:
            {
                if (!long.TryParse(o.Competition, NumberStyles.Integer, CultureInfo.InvariantCulture, out var league)) return (null, "");
                // the whole league's table for both of you, whatever group either ended in: a split
                // league still has one order from first to last
                var table = Table(league, season: season);
                var theirs = table.FirstOrDefault(r => r.ClubId == o.Target);
                var ours = table.FirstOrDefault(r => r.ClubId == club);
                if (theirs == null || ours == null) return (null, "");
                var above = ours.Position < theirs.Position;
                return (above ? 1 : 0, $"finished {Ordinal(ours.Position)} to {theirs.Club}'s {Ordinal(theirs.Position)}");
            }
            case ObjectiveKinds.Wages:
            {
                var bill = Finance(club).WageBill;
                return (bill, $"finished with a wage bill of €{Money(bill)} a week");
            }
            case ObjectiveKinds.Reserves:
            {
                if (!long.TryParse(o.Competition, NumberStyles.Integer, CultureInfo.InvariantCulture, out var league)) return (null, "");
                var side = LowerSides(club).FirstOrDefault();
                var row = Table(league, season: season).FirstOrDefault(r => r.ClubId == side);
                var drop = DropFrom(league);
                if (row == null || drop <= 1) return (null, "");
                return (row.Position < drop ? 1 : 0, $"{row.Club} finished {Ordinal(row.Position)}");
            }
            default:
                return (null, "");
        }
    }

    /// <summary>
    /// Whether an ask was met: most by reaching their number, the wage bill by staying under it, the
    /// derby by having finished above (its answer is 1 when you did).
    /// </summary>
    static bool AskMet(ObjectiveRow o, long reached) => o.Kind switch
    {
        ObjectiveKinds.Wages => reached <= o.Target,
        ObjectiveKinds.Rival => reached == 1,
        _ => reached >= o.Target,
    };
}
