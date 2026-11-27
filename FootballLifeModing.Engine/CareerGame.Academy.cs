using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using Microsoft.Data.Sqlite;

namespace FootballLifeModing.Engine;

// The academy, and bringing a boy out of it (docs/youth-and-potential.md).
//
// FL26 ships one list of players per club with no column saying which of them is a footballer and
// which is a fifteen-year-old, so until now every club in the world carried its academy in its
// first team: the average squad was thirty-four names where a real one is twenty-three, and Vélez
// Sarsfield fielded a "squad" of ninety-seven, eighty of them under twenty-one.
//
// They are two squads now. A boy in the academy is not picked, not sold, not scouted by anybody
// else and not paid a first-team wage; what he is, is a decision waiting to be made. Bringing him
// through is that decision, and it costs what it costs in real football: a professional contract,
// against the same wage budget everything else is paid from. A club that promotes nobody ages out.
public sealed partial class CareerGame
{
    /// <summary>
    /// How long a first professional contract runs. Three years is what a club gives a boy it
    /// believes in: long enough that it is not handing him to somebody else next summer, short
    /// enough that it is not stuck with him if he never comes on.
    /// </summary>
    const int FirstContractYears = 3;

    /// <summary>Your academy: who is in it, and what bringing each of them through would cost.</summary>
    public AcademyScreen? Academy()
    {
        var c = Require();
        if (MyClub(c) is not { } club) return null;
        var boys = Academy(club, c.Date);
        var senior = Squad(club, c.Date);
        // what his own staff can tell you about a boy: a good assistant all but names the number,
        // and with nobody at the job it is a guess either side of the truth
        var spread = TrainingRules.PotentialSpread(StaffAt(club));
        var growth = boys.Count == 0
            ? []
            : _conn.Rows<(long Id, long Potential)>(
                    "SELECT player_id, potential FROM player_growth WHERE player_id IN @ids", new { ids = boys.Select(b => b.Id).ToList() })
                .ToDictionary(g => g.Id, g => (int)g.Potential);
        // the eighteen who would be on the teamsheet: a boy better than the worst of them is ready
        var side = SquadAges.FirstTeam(senior);
        var weakest = side.Count == 0 ? 0 : side.Min(p => p.Level);
        var money = Finance(club);
        // what each of them could become, from his own row where he has one and worked out the
        // same way where he has not: it is what the list is ordered by, because the question a
        // manager brings to this screen is which of them is worth a contract, not who is best now
        var ceiling = boys.ToDictionary(p => p.Id,
            p => growth.TryGetValue(p.Id, out var pot) ? pot : PotentialOf(p.Id, p.Level, p.Age, club));
        var players = boys
            .OrderByDescending(p => ceiling[p.Id])
            .ThenByDescending(p => p.Level)
            .Select(p => new AcademyPlayer(p.Id, p.Name, Positions.Names[p.Position], Positions.Line(p.Position), p.Age, p.Level,
                // a boy who has not been through a growth step yet has no row of his own, and on
                // the first day of a career that is every one of them. His ceiling is worked out
                // the same way and from the same seed, so what the screen shows now is what he
                // turns out to have: the one judgement this screen exists for cannot be "?".
                Growth.Range(ceiling[p.Id], p.Level, spread),
                FirstWage(p.Level, p.Age, club), p.Level >= weakest))
            .ToList();
        var plan = _conn.QueryFirstOrDefault<(long Spend, string? Focus)>("SELECT spend, focus FROM career_academy WHERE club_id = @club", new { club });
        var running = _conn.ExecuteScalar<long?>("SELECT (running_cost + operating_cost) * 52 FROM career_club WHERE club_id = @club", new { club }) ?? 0;
        return new AcademyScreen(players, senior.Count, money.WageBill, money.WageBudget, FirstContractYears,
            AcademyRatingOf(club), AcademyOf(club), plan.Spend, Intake.AiSpend(running, 1), plan.Focus, AcademyFocuses);
    }

    /// <summary>
    /// What a boy's first professional contract pays: what any player of his ability and age is
    /// worth. He is not cheap because he is young — he is cheap because he is not very good yet,
    /// and the day he is good he is paid for it like everybody else (docs/economy.md). Never less
    /// than his club's floor (Sim.Pay): a first professional contract at a professional club pays
    /// a professional's wage — France's least is €2,800 a month in Ligue 1 for exactly this contract.
    /// </summary>
    internal long FirstWage(int level, int age, long club)
    {
        var value = Economy.Value(level, age);
        return Math.Max(Economy.Wage(value), PayScale(club).Floor(value));
    }

    /// <summary>
    /// Brings a boy through: he joins the senior squad on his first professional contract, and is
    /// a footballer from that moment — pickable, sellable, and on the wage bill.
    /// </summary>
    public AcademyScreen Promote(long playerId)
    {
        var c = Require();
        var club = AtWork(c);
        var boy = Academy(club, c.Date).FirstOrDefault(p => p.Id == playerId)
                  ?? throw new InvalidOperationException("he is not in your academy");
        var wage = FirstWage(boy.Level, boy.Age, club);
        var money = Finance(club);
        if (money.WageBill + wage > money.WageBudget)
            throw new InvalidOperationException($"€{Money(wage)} a week for {boy.Name} would take you over your wage budget");
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("UPDATE player SET youth = 0 WHERE id = @playerId", new { playerId }, tx);
            SignContract(playerId, club, wage, FirstContractYears, SquadStatus.Youth, c.SeasonYear, c.Date, null, tx);
            AddToWageBill(club, wage, tx);
            tx.Commit();
        }
        Send(c.Date, "squad", $"{boy.Name} signs his first professional contract",
            $"{boy.Name} ({boy.Age}) comes up from the academy on €{Money(wage)} a week for {FirstContractYears} years.",
            data: MoveCard("promoted", playerId, null, club, c.Date, wage: wage));
        return Academy()!;
    }

    /// <summary>
    /// What you put into the academy each season and what your head of youth looks for
    /// (docs/youth.md, parts 3 and 7). The money is paid each summer and moves the academy a few
    /// points a season at most (Intake.Move); the focus changes who arrives, not how good they are.
    /// </summary>
    public AcademyScreen SetAcademyPlan(long spend, string? focus)
    {
        var c = Require();
        var club = AtWork(c);
        if (spend < 0) throw new InvalidOperationException("the academy cannot be paid less than nothing");
        if (focus is { Length: > 0 } && !AcademyFocuses.Contains(focus))
            throw new InvalidOperationException($"a head of youth can look for {string.Join(", ", AcademyFocuses)}");
        _conn.Execute("""
            INSERT INTO career_academy (club_id, rating, spend, focus) VALUES (@club, @rating, @spend, @focus)
            ON CONFLICT(club_id) DO UPDATE SET spend = excluded.spend, focus = excluded.focus
            """, new { club, rating = (double)AcademyRatingOf(club), spend, focus = focus is { Length: > 0 } ? focus : null });
        return Academy()!;
    }

    /// <summary>
    /// Lets a boy go. It costs nothing — he has no professional contract to pay off — and he
    /// leaves as a free agent, which is what being released at nineteen means.
    /// </summary>
    public AcademyScreen ReleaseYouth(long playerId)
    {
        var c = Require();
        var club = AtWork(c);
        var boy = Academy(club, c.Date).FirstOrDefault(p => p.Id == playerId)
                  ?? throw new InvalidOperationException("he is not in your academy");
        _conn.Execute("UPDATE player SET club_id = NULL, youth = 0 WHERE id = @playerId", new { playerId });
        Send(c.Date, "squad", $"{boy.Name} is released",
            $"{boy.Name} ({boy.Age}) has been let go without a professional contract.",
            data: MoveCard("youthReleased", playerId, club, null, c.Date));
        return Academy()!;
    }

    /// <summary>
    /// The rest of the world brings its own boys through. A club short of men to field a side
    /// looks in its own academy first, which is both what a real club does and cheaper than
    /// inventing somebody: the player already exists, with a history and a nationality and an
    /// ability his club earned. Only when the academy is empty too is anybody made up
    /// (<see cref="FillThinSquads"/>).
    /// <para>
    /// Without this the split would quietly ruin the world: four thousand clubs would wake up
    /// with eighteen players, no way to replace one, and a made-up teenager every time somebody
    /// got hurt.
    /// </para>
    /// </summary>
    /// <returns>How many were brought through.</returns>
    internal int PromoteToFillSquads(DateOnly on, long? inCompetition = null)
    {
        var thin = _conn.Rows<(long Club, long Have)>($"""
            SELECT c.id, count(p.id)
            FROM club c LEFT JOIN player p ON p.club_id = c.id AND p.youth = 0
            WHERE c.competition_id IS NOT NULL {(inCompetition == null ? "" : "AND c.competition_id = @inCompetition")}
            GROUP BY c.id HAVING count(p.id) < @min
            """, new { min = MinSquad, inCompetition }).Where(t => Turning(t.Club)).ToList();
        if (thin.Count == 0) return 0;
        var promoted = 0;
        using var tx = _conn.BeginTransaction();
        foreach (var (club, have) in thin)
        {
            // its best boys, as many as it is short: a club promotes who it needs, not everybody
            var want = (int)(MinSquad - have);
            var ids = _conn.Rows<long>("""
                SELECT p.id FROM player p LEFT JOIN player_growth g ON g.player_id = p.id
                WHERE p.club_id = @club AND p.youth = 1
                ORDER BY coalesce(g.potential, p.level) DESC, p.level DESC LIMIT @want
                """, new { club, want }, tx);
            if (ids.Count == 0) continue;
            _conn.Execute("UPDATE player SET youth = 0 WHERE id IN @ids", new { ids }, tx);
            promoted += ids.Count;
        }
        tx.Commit();
        return promoted;
    }
}
