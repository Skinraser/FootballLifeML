using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Tests;

/// <summary>Growing old the way footballers do (docs/youth.md, part 6).</summary>
public class AgeingTests
{
    /// <summary>What a man of these abilities' kinds loses in a season, on average.</summary>
    static double Season(string[] columns, int age, double pace) =>
        columns.Average(col => Enumerable.Range(0, 400).Average(i => 2 * Ageing.Loss(col, age, pace, i / 400.0)));

    static readonly string[] Winger = ["speed", "acceleration", "dribbling", "ball_control", "stamina", "finishing"];
    static readonly string[] CentreBack = ["defensive_awareness", "ball_winning", "heading", "physical_contact", "aggression", "low_pass"];
    static readonly string[] Keeper = ["gk_awareness", "gk_catching", "gk_clearing", "gk_reflexes", "gk_reach"];

    [Fact]
    public void Legs_go_first_and_the_reading_of_the_game_last()
    {
        Assert.True(Season(Winger, 33, 1) > Season(CentreBack, 33, 1) + 0.5,
            $"winger {Season(Winger, 33, 1):0.0}, centre-back {Season(CentreBack, 33, 1):0.0}");
        Assert.True(Season(Keeper, 33, 1) < Season(CentreBack, 33, 1));
        // nobody's touch goes at 28, and his pace barely does
        Assert.Equal(0, Season(["ball_control", "defensive_awareness"], 28, 1));
        Assert.InRange(Season(["speed"], 28, 1), 0.5, 1.1);
    }

    [Fact]
    public void Playing_and_looking_after_himself_keep_a_man_young()
    {
        var model = Ageing.Pace(playing: 1.0, professionalism: 1.0);
        var careless = Ageing.Pace(playing: 0.25, professionalism: 0.0);
        Assert.True(model < 0.6 && careless > 1.4, $"model {model:0.00}, careless {careless:0.00}");
        Assert.True(Season(Winger, 33, careless) > 2 * Season(Winger, 33, model));
    }

    [Fact]
    public void Nobody_stops_before_thirty_two_and_nobody_plays_past_forty_two()
    {
        Assert.False(Ageing.Retires(31, 60, 75, 0.25, 0, 6).Retires);
        Assert.True(Ageing.Retires(42, 85, 85, 1, 1, 0).Retires);
    }

    [Fact]
    public void A_wanted_fit_man_with_drive_plays_on()
    {
        // still one of the better players, playing every week, and wants it
        Assert.False(Ageing.Retires(36, 80, 84, 1.0, 0.8, 0).Retires);
        // the same man at 35 with no drive left and nothing much to play for stops while still decent
        var (stops, why) = Ageing.Retires(35, 66, 68, 0.6, 0.0, 0);
        Assert.True(stops);
        Assert.Equal("he has had enough", why);
    }

    [Fact]
    public void Falling_off_and_a_long_injury_end_careers()
    {
        var fine = Ageing.Retires(34, 70, 71, 0.9, 0.55, 0);
        var fallen = Ageing.Retires(34, 70, 79, 0.3, 0.55, 0);
        var injured = Ageing.Retires(34, 70, 71, 0.9, 0.55, 8);
        Assert.False(fine.Retires);
        Assert.True(fallen.Retires);
        Assert.True(injured.Retires);
        Assert.Equal("an injury", injured.Why);
    }

    [Fact]
    public void An_ordinary_man_stops_at_thirty_eight_and_a_keeper_later()
    {
        Assert.False(Ageing.Retires(37, 68, 68, 0.6, 0.5, 0).Retires);
        Assert.True(Ageing.Retires(38, 68, 68, 0.6, 0.5, 0).Retires);
        Assert.False(Ageing.Retires(40, 68, 68, 0.6, 0.5, 0, keeper: true).Retires);
        Assert.True(Ageing.Retires(41, 68, 68, 0.6, 0.5, 0, keeper: true).Retires);
        // an ordinary man at 33 to 34 plays on, however little drive he has
        Assert.False(Ageing.Retires(34, 68, 68, 0.6, 0.0, 0).Retires);
        // a driven, good keeper plays past 42
        Assert.False(Ageing.Retires(43, 78, 80, 1.0, 0.9, 0, keeper: true).Retires);
    }

    [Fact]
    public void A_man_nobody_signs_stops()
    {
        Assert.False(Ageing.UnsignedRetires(31, 3));
        Assert.False(Ageing.UnsignedRetires(31, 8));
        Assert.True(Ageing.UnsignedRetires(31, 13));
        Assert.True(Ageing.UnsignedRetires(35, 8));
        Assert.False(Ageing.UnsignedRetires(24, 12));
        Assert.True(Ageing.UnsignedRetires(24, 25));
    }
}
