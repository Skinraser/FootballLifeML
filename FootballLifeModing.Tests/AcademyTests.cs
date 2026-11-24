using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;

namespace FootballLifeModing.Tests;

/// <summary>
/// The academy as a squad of its own (docs/youth-and-potential.md). FL26 ships one list of
/// players per club with the youth team written into it, so until the split a club carried its
/// fifteen-year-olds in the same squad it picked its eleven from.
/// </summary>
public class AcademyTests
{
    static (TempDir Tmp, WorldDb Db, List<long> Clubs, CareerGame Game) Career(int club = 3)
    {
        var (tmp, db, clubs) = CareerTests.League();
        var game = new CareerGame(db);
        game.Start("Test Manager", clubs[club], season: 2026, seed: 7);
        return (tmp, db, clubs, game);
    }

    [Fact]
    public void Every_player_starts_in_his_club_s_one_squad()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            // FL26 ships one list per club and no column saying who is a youth-team player, so an
            // academy could only ever be reconstructed from age and ability — and a reconstruction
            // that cannot be checked against anything put real squad players in the youth team.
            // Nothing derives it now. A club's squad is the men it has, as the source has them.
            Assert.Empty(db.Connection.Query<string>("SELECT name FROM player WHERE youth <> 0"));
            var club = clubs[3];
            Assert.Equal(
                db.Connection.QuerySingleLong($"SELECT count(*) FROM player WHERE club_id = {club}"),
                db.Connection.QuerySingleLong($"SELECT count(*) FROM player WHERE club_id = {club} AND youth = 0"));
        }
    }

    [Fact]
    public void A_boy_in_the_academy_is_not_picked_and_is_not_paid_like_a_footballer()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var club = clubs[3];
            // put the whole squad bar the best eighteen into the academy, as the world's clubs are
            db.Connection.Execute($"UPDATE player SET youth = 0 WHERE club_id = {club}");
            var academy = db.Connection.Query<long>($"""
                SELECT id FROM player WHERE club_id = {club} ORDER BY level DESC LIMIT 5 OFFSET 11
                """).ToList();
            if (academy.Count == 0) return;      // a squad too small to have anyone spare
            db.Connection.Execute("UPDATE player SET youth = 1 WHERE id IN @academy", new { academy });

            // the squad the career works from is the senior one, everywhere: who is listed, who is
            // picked, what the club is worth and what it pays
            var squad = game.SquadList();
            Assert.DoesNotContain(squad, p => academy.Contains(p.Id));
            var bill = game.Finance(club).WageBill;
            game.PlanFinances(new DateOnly(2026, 7, 1));
            Assert.True(game.Finance(club).WageBill <= bill + 1,
                "a club does not pay first-team wages to its under-23s");
        }
    }

    [Fact]
    public void Bringing_a_boy_through_puts_him_in_the_squad_on_his_first_contract()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var club = clubs[3];
            // a boy of the club's own, below the side
            var boy = db.Connection.Query<long>($"""
                SELECT id FROM player WHERE club_id = {club} ORDER BY level ASC LIMIT 1
                """).Single();
            db.Connection.Execute("UPDATE player SET youth = 1 WHERE id = @boy", new { boy });
            // the board allows the wage, as it does for any signing
            db.Connection.Execute($"UPDATE career_club SET wage_budget = wage_bill * 4 WHERE club_id = {club}");

            var before = game.SquadList().Count;
            Assert.Contains(game.Academy()!.Players, p => p.Id == boy);
            game.Promote(boy);

            // he is a footballer from that moment: in the squad, under contract, on the wage bill
            Assert.Equal(before + 1, game.SquadList().Count);
            Assert.DoesNotContain(game.Academy()!.Players, p => p.Id == boy);
            Assert.Equal(1, db.Connection.QuerySingleLong($"SELECT count(*) FROM contract WHERE player_id = {boy}"));
            Assert.True(db.Connection.QuerySingleLong($"SELECT wage FROM contract WHERE player_id = {boy}") > 0);
            // and promoting him twice is not a thing anybody can do
            Assert.Throws<InvalidOperationException>(() => game.Promote(boy));
        }
    }

    [Fact]
    public void A_boy_the_club_cannot_pay_is_not_promoted_by_accident()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var club = clubs[3];
            var boy = db.Connection.Query<long>($"SELECT id FROM player WHERE club_id = {club} ORDER BY level DESC LIMIT 1").Single();
            db.Connection.Execute("UPDATE player SET youth = 1 WHERE id = @boy", new { boy });
            // the board's wage budget is the same wall a signing or a coach runs into, and a boy
            // coming up is a wage like any other: a club at its limit cannot promote its way past it
            // (the bill, that is, without the senior contract he had: he is in the academy now)
            db.Connection.Execute($"""
                UPDATE career_club SET wage_budget = wage_bill - coalesce((SELECT wage FROM contract WHERE player_id = {boy}), 0)
                WHERE club_id = {club}
                """);
            Assert.Throws<InvalidOperationException>(() => game.Promote(boy));
            Assert.Contains(game.Academy()!.Players, p => p.Id == boy);
        }
    }

    [Fact]
    public void Letting_a_boy_go_costs_nothing_and_leaves_him_free()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var club = clubs[3];
            var boy = db.Connection.Query<long>($"SELECT id FROM player WHERE club_id = {club} ORDER BY level ASC LIMIT 1").Single();
            db.Connection.Execute("UPDATE player SET youth = 1 WHERE id = @boy", new { boy });
            var money = game.Finance(club).Balance;

            game.ReleaseYouth(boy);
            // he had no professional contract, so there is nothing to pay off — being released at
            // nineteen means leaving with nothing, not being bought out
            Assert.Equal(money, game.Finance(club).Balance);
            Assert.Null(db.Connection.Query<long?>($"SELECT club_id FROM player WHERE id = {boy}").Single());
        }
    }

    [Fact]
    public void A_boy_in_the_academy_still_comes_on_while_he_waits()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var club = clubs[3];
            // the youngest man at the club, put in the academy with room to grow into
            var boy = db.Connection.Query<(long Id, long Level)>($"""
                SELECT id, level FROM player WHERE club_id = {club} ORDER BY birth_date DESC LIMIT 1
                """).Single();
            db.Connection.Execute("UPDATE player SET youth = 1 WHERE id = @id", new { id = boy.Id });
            db.Connection.Execute("""
                INSERT INTO player_growth (player_id, potential, season_start_level) VALUES (@id, @potential, @level)
                ON CONFLICT(player_id) DO UPDATE SET potential = excluded.potential
                """, new { id = boy.Id, potential = boy.Level + 15, level = boy.Level });

            // half a season of it. He is not in the first team and plays none of its football, but
            // he plays the youth team's: a boy who stood still until somebody promoted him would
            // make the academy a waiting room and promotion a guess
            for (var i = 0; i < 6; i++) game.GrowthStep(new DateOnly(2026, 8, 1).AddDays(i * 30));

            var now = db.Connection.QuerySingleLong($"SELECT level FROM player WHERE id = {boy.Id}");
            Assert.True(now >= boy.Level, $"he went backwards, {boy.Level} to {now}");
            // and his ceiling is not eaten away for not playing first-team football, which is what
            // would happen to a senior player left out this long
            Assert.True(db.Connection.QuerySingleLong($"SELECT potential FROM player_growth WHERE player_id = {boy.Id}")
                        >= boy.Level + 15, "the academy wasted his ceiling");
        }
    }

    [Fact]
    public void A_club_too_thin_to_play_brings_its_own_boys_up_before_anyone_is_invented()
    {
        var (tmp, db, clubs, game) = Career();
        using (tmp)
        using (db)
        {
            var club = clubs[2];
            // a club left with a handful of footballers and a full academy: the real shape of the
            // world after the split, and the one the career must not answer with made-up players
            var all = db.Connection.Query<long>($"SELECT id FROM player WHERE club_id = {club} ORDER BY level DESC").ToList();
            if (all.Count < 12) return;
            var keep = all.Take(5).ToList();
            db.Connection.Execute($"UPDATE player SET youth = 1 WHERE club_id = {club} AND id NOT IN @keep", new { keep });
            var made = db.Connection.QuerySingleLong("SELECT count(*) FROM player WHERE generated <> 0");

            var up = game.PromoteToFillSquads(new DateOnly(2026, 7, 1));

            Assert.True(up > 0, "the club had boys of its own and promoted none of them");
            var senior = db.Connection.QuerySingleLong($"SELECT count(*) FROM player WHERE club_id = {club} AND youth = 0");
            Assert.True(senior >= Math.Min(all.Count, CareerGame.MinSquad), $"{senior} men to field a side");
            // and nobody had to be invented to do it: the players were there all along
            Assert.Equal(made, db.Connection.QuerySingleLong("SELECT count(*) FROM player WHERE generated <> 0"));
        }
    }
}
