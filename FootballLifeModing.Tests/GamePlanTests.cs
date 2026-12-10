using FootballLifeModing.Engine.Sim;
using FootballLifeModing.GameLink;
using Xunit;

namespace FootballLifeModing.Tests;

/// <summary>The career's instructions in FL26's terms (HANDOFF_GAME_PLAN.md, section 5): one case per manager style.</summary>
public class GamePlanTests
{
    // attacking style, build-up, area, positioning, support, defensive style, containment, pressuring, line, compactness | attack | defence
    [Theory]
    [InlineData("Possession", "possession short wide - 4 frontline_pressure wings aggressive 8 4|tiki_taka|")]
    [InlineData("Gegenpress", "possession short - flexible 3 frontline_pressure - aggressive 8 6||gegenpress")]
    [InlineData("Counter-attack", "counter long centre - 6 all_out_defence middle conservative 3 8||deep_line,counter_target")]
    [InlineData("Low block", "possession short centre - 4 all_out_defence middle - 3 8||deep_line")]
    [InlineData("Direct", "counter long wide - 8 - wings - 5 3||")]
    [InlineData("Wing play", "possession short wide - 6 - wings - 5 3|wing_rotation|")]
    [InlineData("Youth project", "possession short - - 5 frontline_pressure - aggressive 5 6||")]
    [InlineData("Pragmatist", "possession short - - 5 - - - 5 5||")]
    public void EveryManagerStyleBecomesAGamePlan(string style, string expected)
    {
        var plan = GamePlan.Of(ManagerStyles.All.Single(s => s.Name == style).Plan, "manager", style);
        var settings = string.Join(' ', plan.AttackingStyle, plan.BuildUp, plan.AttackingArea ?? "-", plan.Positioning ?? "-", plan.SupportRange,
            plan.DefensiveStyle ?? "-", plan.ContainmentArea ?? "-", plan.Pressuring ?? "-", plan.DefensiveLine, plan.Compactness);
        Assert.Equal(expected, $"{settings}|{string.Join(',', plan.Advanced.Attack)}|{string.Join(',', plan.Advanced.Defence)}");
        Assert.Equal(("manager", style), (plan.Source, plan.Style));
    }

    [Fact]
    public void NoMoreThanTwoAdvancedInstructionsASideOfTheBall()
    {
        var everything = new TeamPlan(Mentality.VeryAttacking, Pressing.High, DefensiveLine.High, Tempo.Slow, TeamWidth.Wide, PassingStyle.Short, Counter: true);
        var plan = GamePlan.Of(everything, "user", null);
        Assert.Equal(["tiki_taka", "wing_rotation"], plan.Advanced.Attack);
        Assert.Equal(["gegenpress", "counter_target"], plan.Advanced.Defence);
        Assert.Equal(9, plan.DefensiveLine);
        Assert.Equal("flexible", plan.Positioning);
    }
}
