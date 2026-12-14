using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>
/// Match day (docs/match-engine.md): the captain and set-piece takers a manager names, and how well
/// a side knows the shape it plays.
/// </summary>
public class MatchDayTests
{
    /// <summary>Two sides of a league in the world file, and the career that read them.</summary>
    static (TempDir Tmp, WorldDb Db, CareerGame Game, List<long> Clubs, Dictionary<long, List<SquadPlayer>> Squads) World()
    {
        var (tmp, db, structures, clubs) = ContinentalTests.Continent(WorldSeasonTests.Season);
        var game = new CareerGame(db, structures);
        game.Start("Manager", clubs[0], seed: 3);
        var squads = clubs.Take(3).ToDictionary(c => c, c => game.Squad(c, game.Current!.Date));
        return (tmp, db, game, clubs, squads);
    }

    static Side SideOf(IReadOnlyList<SquadPlayer> squad) => new(Selection.BestEleven(Formations.ByName("4-4-2"), squad), []);

    /// <summary>Plays a match and hands back everything that happened in it.</summary>
    static MatchState Play(Side home, Side away, int seed)
    {
        var players = MatchSim.PlayersOf(home, away);
        var s = MatchEngine.Start(0, home, away);
        var rng = new Random(seed);
        MatchEngine.Play(s, MatchEngine.FullTime, players, _ => rng);
        return s;
    }

    [Fact]
    public void A_man_named_for_the_penalties_takes_them_while_he_is_on_the_pitch()
    {
        var (tmp, db, _, clubs, squads) = World();
        using var _t = tmp;
        using var _d = db;
        var home = SideOf(squads[clubs[1]]);
        var away = SideOf(squads[clubs[2]]);
        // the worst kicker of the outfield, whom nobody would pick
        var worst = home.Lineup.Filled.Where(x => x.Slot.Position != Positions.GK)
            .OrderBy(x => new Playing(x.Player.Abilities ?? PlayerAbilities.Typical(x.Player.Position, x.Player.Level), 0).SetPiece)
            .First().Player.Id;
        var named = home with { Named = new SetPieces(Penalties: worst) };

        int Taken(Side side, long who, bool named)
        {
            var (his, all) = (0, 0);
            for (var i = 0; i < 400; i++)
            {
                var s = Play(side, away, i);
                foreach (var c in s.Chances.Where(c => c.Home && c.Kind == "penalty"))
                {
                    all++;
                    // he takes it unless he has gone off: injured or sent off
                    var on = s.Lines.FirstOrDefault(l => l.PlayerId == who && l.Home);
                    if (c.Scorer == who) his++;
                    else if (named) Assert.True(on == null || on.MinuteOff <= c.Minute || !on.OnPitch,
                        $"a named man on the pitch left the penalty to somebody else: minute {c.Minute}, taker {c.Scorer}, named {who} on {on?.OnPitch} off {on?.MinuteOff} pos {on?.Position}");
                }
            }
            Assert.True(all > 20, $"only {all} penalties in 400 matches");
            return his;
        }

        Assert.True(Taken(named, worst, true) > 20);
        Assert.Equal(0, Taken(home, worst, false));
    }

    [Fact]
    public void A_shape_the_side_does_not_know_costs_it()
    {
        var (tmp, db, _, clubs, squads) = World();
        using var _t = tmp;
        using var _d = db;
        var home = SideOf(squads[clubs[1]]);
        var away = SideOf(squads[clubs[2]]);
        double Difference(Side side) => Enumerable.Range(0, 500).Select(i => Play(side, away, i)).Average(s => s.HomeGoals - s.AwayGoals);

        var drilled = Difference(home);
        var lost = Difference(home with { Drill = 0 });
        Assert.True(drilled - lost > 0.15, $"goal difference {drilled:0.00} drilled against {lost:0.00} with a shape nobody knows");
        // and it is a cost, not a collapse: a side that has not learned its shape is still itself
        Assert.True(drilled - lost < 1.3, $"goal difference {drilled:0.00} drilled against {lost:0.00}");
    }

    [Fact]
    public void A_captain_with_the_skill_steadies_his_side()
    {
        var (tmp, db, _, clubs, squads) = World();
        using var _t = tmp;
        using var _d = db;
        // the same eleven, once with nobody who has the skill and once with their captain given it
        var plain = squads[clubs[1]].Select(p => p with { Captaincy = false }).ToList();
        var captain = plain.OrderByDescending(p => p.Level).First().Id;
        var steady = plain.Select(p => p.Id == captain ? p with { Captaincy = true } : p).ToList();
        var away = SideOf(squads[clubs[2]].Select(p => p with { Captaincy = false }).ToList());
        double Fouls(IReadOnlyList<SquadPlayer> squad) =>
            Enumerable.Range(0, 400).Select(i => Play(SideOf(squad) with { Named = new SetPieces(Captain: captain) }, away, i)).Average(s => s.HomeTally.Fouls);

        var without = Fouls(plain);
        var with = Fouls(steady);
        Assert.True(with < without, $"{with:0.00} fouls a match with a captain who has the skill, {without:0.00} without");
    }

    [Fact]
    public void Shapes_share_what_their_places_have_in_common()
    {
        Assert.Equal(1, CareerGame.Similarity("4-4-2", "4-4-2"));
        var near = CareerGame.Similarity("4-2-3-1", "4-3-3");
        var far = CareerGame.Similarity("4-4-2", "3-5-2");
        Assert.InRange(near, 0.3, 0.95);
        Assert.True(far < 1);
    }

    [Fact]
    public void Taking_the_armband_from_a_man_costs_him_and_the_new_captain_is_glad_of_it()
    {
        var (tmp, db, game, clubs, _) = World();
        using var _t = tmp;
        using var _d = db;
        var choice = game.TakerChoice("captain");
        Assert.Equal(11, choice.Eleven.Count);
        var wore = choice.Auto!.Value;
        var next = choice.Eleven.First(e => e.Id != wore).Id;
        double Morale(long id) => db.Connection.ExecuteScalar<double?>("SELECT morale FROM player_state WHERE player_id = @id", new { id }) ?? Morale0;

        var before = (Wore: Morale(wore), Next: Morale(next));
        var view = game.SetTaker("captain", next);
        Assert.True(Morale(wore) < before.Wore);
        Assert.True(Morale(next) > before.Next);
        var line = view.SetPieces!.Lines.Single(l => l.Job == "captain");
        Assert.Equal(next, line.PlayerId);
        Assert.True(line.Chosen);

        // and nobody named again: the job goes back to the best man for it
        var back = game.SetTaker("captain", null).SetPieces!.Lines.Single(l => l.Job == "captain");
        Assert.False(back.Chosen);
        Assert.Equal(wore, back.PlayerId);
    }

    const double Morale0 = Morale.Settled;

    [Fact]
    public void Your_side_learns_the_shape_it_plays_and_a_new_one_starts_from_what_it_shares()
    {
        var (tmp, db, game, clubs, _) = World();
        using var _t = tmp;
        using var _d = db;
        // a career begins in the shape the club played, which its players know
        var shape = game.Tactics()!.Formation;
        Assert.Equal(game.ShapeOfClub(clubs[0]), shape);
        var other = game.Tactics()!.Formations.OrderBy(f => CareerGame.Similarity(f, shape)).First();
        var start = game.Tactics()!.Drill!;
        Assert.Equal(100, start[shape]);
        Assert.True(start[other] < 100, $"{other} at {start[other]}%");

        // a new shape, played for a few weeks, is learned
        game.AutoPick(other);
        var learning = game.Tactics()!.Drill![other];
        for (var i = 0; i < 400 && game.Current!.Date < new DateOnly(game.Current.Date.Year, 10, 1); i++)
        {
            var r = game.Continue();
            if (r.Stopped == "match" && game.NextToPlay(clubs[0]) is { } f) game.Simulate(f);
            if (r.Stopped == "season-end") break;
        }
        Assert.True(game.Tactics()!.Drill![other] > learning, $"{other} stayed at {learning}%");
    }
}
