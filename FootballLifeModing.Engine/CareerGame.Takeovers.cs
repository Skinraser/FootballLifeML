using System.Globalization;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// Clubs changing hands (docs/club-and-money-plan.md, item 5). Each summer, before the money for the
// season ahead is planned, every club of a top or second division whose season it is (Oceania
// aside) is looked at: one whose owner wants out and that a buyer wants in is sold (Sim.Takeover).
// The new owner acts only through money — what he clears, what he puts in, what he takes out — and
// the board's character, read from the club's facts, follows on its own. Nothing sets it.
public sealed partial class CareerGame
{
    internal sealed record OwnerRow(long ClubId, string Since, string Kind, string Name, long Backing, long BackingUntil,
                                    long LoanLeft, long LoanMonthly);

    OwnerRow? OwnerOf(long club) => _conn.Rows<OwnerRow>("""
        SELECT club_id AS ClubId, since AS Since, kind AS Kind, name AS Name, backing AS Backing, backing_until AS BackingUntil,
               loan_left AS LoanLeft, loan_monthly AS LoanMonthly FROM career_owner WHERE club_id = @club
        """, new { club }).FirstOrDefault();

    /// <summary>The summer: the clubs whose owners want out and that somebody wants in are sold.</summary>
    /// <param name="season">The season that has just ended.</param>
    internal void Takeovers(DateOnly d, int season)
    {
        var c = Current;
        var tiers = LeagueTiers();
        var oceania = Array.IndexOf(Schemas.Confederations, "OFC");
        var clubs = _conn.Rows<(long Club, long Competition, long Nation, long Conf, string? City, long Balance)>("""
            SELECT c.id, c.competition_id, co.nation_id, coalesce(n.confederation, 0), c.city, cc.balance
            FROM club c JOIN competition co ON co.id = c.competition_id JOIN career_club cc ON cc.club_id = c.id
            LEFT JOIN nation n ON n.id = co.nation_id
            WHERE c.kind = 0 AND coalesce(c.parent_club_id, 0) = 0 AND co.nation_id IS NOT NULL
            """).Where(x => tiers.GetValueOrDefault(x.Competition, 1) <= 2 && x.Conf != oceania && Turning(x.Club)).ToList();
        if (clubs.Count == 0) return;
        var books = _conn.Rows<(long Club, long Season, long In, long Out)>("""
            SELECT club_id, season, gate + tv + commercial + prize + transfers_out, wages + running + transfers_in
            FROM career_club_finance WHERE season IN (@season, @before)
            """, new { season, before = season - 1 }).ToLookup(x => x.Club);
        var relegated = _conn.Rows<long>("SELECT club_id FROM career_division_move WHERE season = @season AND up = 0", new { season }).ToHashSet();
        var finals = _conn.Rows<(long Club, long Position, long? Expected, long Competition)>(
            "SELECT club_id, position, expected, competition_id FROM career_league_final WHERE season = @season", new { season })
            // a league that splits keeps a club's table twice, the season's and its group's: the last word is the group's
            .GroupBy(x => x.Club).ToDictionary(g => g.Key, g => g.Last());
        var sizes = finals.Values.GroupBy(f => f.Competition).ToDictionary(g => g.Key, g => g.Count());
        // how rich each league's football is, against the richest: a club's last season's income, averaged
        var income = books.ToDictionary(g => g.Key, g => g.Where(x => x.Season == season).Sum(x => x.In));
        var leagueIncome = clubs.GroupBy(x => x.Competition).ToDictionary(g => g.Key, g => g.Average(x => (double)income.GetValueOrDefault(x.Club)));
        var richest = Math.Max(1, leagueIncome.Values.DefaultIfEmpty(1).Max());
        var cities = clubs.Where(x => !string.IsNullOrWhiteSpace(x.City)).GroupBy(x => (x.Nation, x.City)).ToDictionary(g => g.Key, g => g.Count());
        var owned = _conn.Rows<(long Club, string Since)>("SELECT club_id, since FROM career_owner").ToDictionary(x => x.Club, x => x.Since);

        var sold = new List<(long Club, long Competition, long Nation, string Kind, double Score, double Appeal, long Income, long Balance)>();
        foreach (var x in clubs)
        {
            var seasonIncome = Math.Max(1, income.GetValueOrDefault(x.Club));
            if (seasonIncome <= 1) continue;
            // a new owner is not selling up the summer after he came
            if (owned.TryGetValue(x.Club, out var since) && string.CompareOrdinal(since, Iso(d.AddYears(-3))) > 0) continue;
            var two = books[x.Club].ToList();
            var lost = two.Count == 2 && two.All(b => b.In < b.Out);
            var debt = Math.Max(0, -x.Balance) / (double)seasonIncome;
            var wantsOut = Takeover.WantsOut(lost, debt, relegated.Contains(x.Club));
            if (wantsOut <= 0) continue;
            var rich = Math.Sqrt(leagueIncome.GetValueOrDefault(x.Competition) / richest);
            var under = finals.TryGetValue(x.Club, out var f) && f.Expected is { } expected && sizes.GetValueOrDefault(f.Competition) > 0
                ? Math.Max(0, f.Position - expected) / (double)sizes[f.Competition] : 0;
            var bigCity = x.City is { Length: > 0 } city && cities.GetValueOrDefault((x.Nation, city)) > 1;
            var appeal = Takeover.Appeal(rich, bigCity, under, debt);
            var score = wantsOut * appeal;
            if (score < Takeover.Threshold) continue;
            var local = LocalShare(x.Club, x.Nation);
            sold.Add((x.Club, x.Competition, x.Nation, Takeover.OwnerKind(rich, appeal, debt, local), score, appeal, seasonIncome, x.Balance));
        }
        // a country sells at most one club a division in a summer: the one that most wants selling
        var seed = c?.Seed ?? 0;
        var chosen = sold.GroupBy(s => s.Competition)
            .Select(g => g.OrderByDescending(s => s.Score).ThenBy(s => Seeded.Rng(seed, 0x7A4E, s.Club).Next()).First()).ToList();
        foreach (var s in chosen) Sell(d, season, s.Club, s.Kind, s.Appeal, s.Income, s.Balance, s.Nation);
    }

    /// <summary>The share of a club's squad from its own country.</summary>
    double LocalShare(long club, long nation)
    {
        var (all, own) = _conn.Rows<(long All, long Own)>("""
            SELECT count(*), coalesce(sum(CASE WHEN p.nation_id = @nation THEN 1 ELSE 0 END), 0)
            FROM player p WHERE p.club_id = @club AND p.youth = 0
            """, new { club, nation }).FirstOrDefault();
        return all == 0 ? 0 : own / (double)all;
    }

    /// <summary>The sale itself: the money moves, the owner is written down, and the club's manager is told.</summary>
    void Sell(DateOnly d, int season, long club, string kind, double appeal, long income, long balance, long nation)
    {
        var debt = Math.Max(0, -balance);
        var name = Takeover.NameOf(kind, NationName(nation), (int)(club % 997));
        long cleared = 0, putIn = 0, backing = 0, loan = 0;
        switch (kind)
        {
            case Takeover.Investor:
                cleared = debt;
                putIn = Economy.Round(income * Takeover.PutIn(appeal));
                backing = Economy.Round(income * Takeover.Backing(appeal));
                break;
            case Takeover.Consortium:
                cleared = debt / 2;
                break;
            default:
                // the debt is cleared by loading it on the club, to be paid back out of it
                cleared = debt;
                loan = debt;
                break;
        }
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("UPDATE career_club SET balance = balance + @money WHERE club_id = @club", new { club, money = cleared + putIn }, tx);
            if (kind == Takeover.Consortium)
                _conn.Execute("UPDATE career_club SET running_cost = CAST(round(running_cost * @keep) AS INTEGER) WHERE club_id = @club",
                    new { club, keep = 1 - Takeover.ConsortiumSaving }, tx);
            _conn.Execute("""
                INSERT INTO career_owner (club_id, since, kind, name, backing, backing_until, loan_left, loan_monthly)
                VALUES (@club, @since, @kind, @name, @backing, @until, @loan, @monthly)
                ON CONFLICT(club_id) DO UPDATE SET since = excluded.since, kind = excluded.kind, name = excluded.name, backing = excluded.backing,
                    backing_until = excluded.backing_until, loan_left = excluded.loan_left, loan_monthly = excluded.loan_monthly
                """, new { club, since = Iso(d), kind, name, backing, until = season + Takeover.BackingSeasons, loan,
                           monthly = Economy.Round(loan / (Takeover.BackingSeasons * 12.0)) }, tx);
            _conn.Execute("INSERT INTO career_takeover (season, club_id, date, kind, name, cleared, put_in) VALUES (@season, @club, @day, @kind, @name, @cleared, @putIn)",
                new { season, club, day = Iso(d), kind, name, cleared, putIn }, tx);
            tx.Commit();
        }
        TellAboutTakeover(d, club, kind, name, cleared, putIn, backing, loan);
    }

    void TellAboutTakeover(DateOnly d, long club, string kind, string name, long cleared, long putIn, long backing, long loan)
    {
        if (Current is not { } c) return;
        var clubName = ClubName(club);
        var what = kind switch
        {
            Takeover.Investor => $"{UpperFirst(name)} have bought {clubName}. They have cleared €{Money(cleared)} of debt, put €{Money(putIn)} in, "
                                 + $"and will back the club with about €{Money(backing)} a season.",
            Takeover.Consortium => $"{UpperFirst(name)} have bought {clubName}. Half the debt is cleared, the running costs are cut, and nobody is promising money.",
            _ => $"{UpperFirst(name)} have bought {clubName}. The €{Money(loan)} of debt is now owed to the new owner, and the club pays it back month by month.",
        };
        if (MyClub(c) == club)
        {
            // the new board reads you afresh: an investor wants a name, a town's own people want one of
            // theirs to do well, and a man taking money out wants nobody asking for any
            var before = (int)c.BoardConfidence;
            var to = kind switch
            {
                Takeover.Investor => Math.Clamp(before - 10, 30, 60),
                Takeover.Consortium => Math.Clamp(before, 40, 70),
                _ => Math.Clamp(before - 5, 30, 60),
            };
            BoardTo(d, to, "The club has been sold", "A new board, and it makes up its own mind about you.");
            if (kind == Takeover.Stripper)
                foreach (var p in _conn.Rows<BoardPromiseRow>($"{PromiseColumns} WHERE club_id = @club AND status NOT IN ('kept', 'broken')", new { club }).ToList())
                    BreakPromise(c, p, d, "The new owner does not hold himself to what the old board promised.");
            Send(d, "board", "The club has been sold", what
                + (kind == Takeover.Investor ? " The new board want to see where that money gets them."
                    : kind == Takeover.Consortium ? " The new board are people from the town. They want the club run within its means, and its own players given a chance."
                    : " The new board will want players sold before anybody is bought."),
                importance: Importance.Alert);
            return;
        }
        // a club of your league changing hands is news worth stopping for; the rest of the world's are kept on its page
        if (c.CompetitionId == _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club }))
            Send(d, "news", $"{clubName} have been sold", what, importance: Importance.Stop);
    }

    /// <summary>The 1st of the month: an investor's backing paid in, and an owner's loan paid back out.</summary>
    internal void OwnersMonth(DateOnly d)
    {
        var season = Current is { } c ? (int)c.Season : d.Year;
        _conn.Execute("""
            UPDATE career_club SET balance = balance + (SELECT o.backing / 12 FROM career_owner o WHERE o.club_id = career_club.club_id),
                                   in_tv = in_tv + (SELECT o.backing / 12 FROM career_owner o WHERE o.club_id = career_club.club_id)
            WHERE club_id IN (SELECT club_id FROM career_owner WHERE backing > 0 AND backing_until >= @season)
            """, new { season });
        _conn.Execute("""
            UPDATE career_club SET balance = balance - (SELECT min(o.loan_monthly, o.loan_left) FROM career_owner o WHERE o.club_id = career_club.club_id),
                                   out_running = out_running + (SELECT min(o.loan_monthly, o.loan_left) FROM career_owner o WHERE o.club_id = career_club.club_id)
            WHERE club_id IN (SELECT club_id FROM career_owner WHERE loan_left > 0)
            """);
        _conn.Execute("UPDATE career_owner SET loan_left = max(0, loan_left - loan_monthly) WHERE loan_left > 0");
    }

    /// <summary>Who owns a club, in words, for its page; null where it has never changed hands.</summary>
    internal string? OwnerWords(long club) => OwnerOf(club) is { } o
        ? $"Owned by {o.Name} since {DateOnly.ParseExact(o.Since, "yyyy-MM-dd", CultureInfo.InvariantCulture).ToString("MMMM yyyy", CultureInfo.InvariantCulture)}"
        : null;
}
