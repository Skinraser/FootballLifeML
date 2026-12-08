using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What a level match does. A league match is drawn and that is that; a knockout tie has to send
// one of the two through, so when the ninety minutes leave it level it goes to extra time and
// then to penalties — the competition's own rule (a cup round's "if level", a European knockout
// stage) says which. The rules come from here for every way a match is played: watched, simulated,
// played in FL26 (where they are exported with the match), and for the ties the world plays.

public sealed partial class CareerGame
{
    /// <summary>
    /// What this match of yours does if it is level at the end: nothing (a league match, a group
    /// match, a first leg), or extra time and a shoot-out.
    /// </summary>
    public TieRules RulesFor(long fixtureId)
    {
        var f = _conn.Rows<(string? Cup, string? Round, long? Tie, long? Leg, long? Cont)>("""
            SELECT cup, cup_round, cup_tie_id, leg, cont_match_id FROM fixture WHERE id = @fixtureId
            """, new { fixtureId }).FirstOrDefault();
        if (f.Cont is { } cont) return ContinentalRules(cont);
        if (f.Cup is { } cup && f.Round is { } round) return CupRules(cup, round, f.Tie, (int)(f.Leg ?? 1));
        return TieRules.Draw;
    }

    /// <summary>A cup tie: the round's file says what a level tie does, and a first leg decides nothing.</summary>
    TieRules CupRules(string cup, string round, long? tie, int leg)
    {
        var r = AllCups().FirstOrDefault(w => w.Cup.Id == cup)?.Cup.Rounds.FirstOrDefault(x => x.Id == round);
        if (r == null) return TieRules.Draw;
        if (r.Legs == 2 && leg < 2) return TieRules.Draw;
        var carry = 0;
        if (leg == 2 && tie is { } id)
        {
            // the second leg is the other way round, so the first leg's away goals are this home side's
            var first = _conn.Rows<(long? Hg, long? Ag)>(
                "SELECT home_goals, away_goals FROM career_cup_tie WHERE id = @id", new { id }).FirstOrDefault();
            carry = (int)first.Ag.GetValueOrDefault() - (int)first.Hg.GetValueOrDefault();
        }
        return Level(r.IfLevel, carry);
    }

    /// <summary>A European night: a knockout tie is settled on its last leg, a group match never is.</summary>
    TieRules ContinentalRules(long contMatchId)
    {
        var m = _conn.Rows<(long Edition, string Competition, string Stage, long Tie, long Leg)>("""
            SELECT edition, competition, stage, tie, leg FROM career_cont_match WHERE id = @id
            """, new { id = contMatchId }).FirstOrDefault();
        if (m.Competition == null) return TieRules.Draw;
        var def = ContinentalCompetitions().FirstOrDefault(x => x.Competition.Id == m.Competition)
            .Competition?.Stages.FirstOrDefault(s => s.Id == m.Stage);
        if (def == null || def.Kind is not ("knockout" or "final")) return TieRules.Draw;
        var legs = _conn.ExecuteScalar<long>("""
            SELECT max(leg) FROM career_cont_match
            WHERE edition = @edition AND competition = @competition AND stage = @stage AND tie = @tie
            """, new { edition = m.Edition, competition = m.Competition, stage = m.Stage, tie = m.Tie });
        if (m.Leg < legs) return TieRules.Draw;
        var carry = 0;
        if (m.Leg == 2)
        {
            var first = _conn.Rows<(long? Hg, long? Ag)>("""
                SELECT home_goals, away_goals FROM career_cont_match
                WHERE edition = @edition AND competition = @competition AND stage = @stage AND tie = @tie AND leg = 1
                """, new { edition = m.Edition, competition = m.Competition, stage = m.Stage, tie = m.Tie }).FirstOrDefault();
            carry = (int)first.Ag.GetValueOrDefault() - (int)first.Hg.GetValueOrDefault();
        }
        // the stage's own file says what a level tie does (CONMEBOL and CAF go straight to penalties)
        var rules = def.ExtraTime ? TieRules.ExtraTimeThenPenalties
            : def.Penalties ? TieRules.StraightToPenalties
            : TieRules.Draw;
        return rules with { Carry = carry };
    }

    /// <summary>A round's "if level" rule as the match plays it.</summary>
    static TieRules Level(string ifLevel, int carry) => ifLevel switch
    {
        // a replayed tie is played again another day, so the match itself simply ends level
        CupLevelRules.Replay => TieRules.Draw with { Carry = carry },
        CupLevelRules.Penalties => TieRules.StraightToPenalties with { Carry = carry },
        _ => TieRules.ExtraTimeThenPenalties with { Carry = carry },
    };

    // ---- the ties the world plays ----

    /// <summary>
    /// A match of a world tie and what came of it, in the match's own home and away: the ninety
    /// minutes, what extra time added, the shoot-out, and, when it settled the tie, who went through.
    /// </summary>
    sealed record TieMatch(SimResult Result, int Home, int Away, int ExtraHome, int ExtraAway, int PensHome, int PensAway,
                           bool? HomeWent, string? Decided);

    /// <summary>
    /// A match of a world tie, played by the engine. A first leg is just a match. A match that
    /// settles the tie (a single match, a second leg) is played under the round's rule for a level
    /// tie, with the first leg counted in (<paramref name="carry"/>, from this match's home side):
    /// extra time and a shoot-out on the pitch, or, for a round that is replayed, the replay at
    /// the other ground.
    /// </summary>
    TieMatch PlayTieMatch(long home, long away, Dictionary<long, List<SquadPlayer>> squads, Random rng, string ifLevel,
                          bool settles, int carry = 0, bool neutral = false)
    {
        var rules = settles ? Level(ifLevel, carry) : TieRules.Draw;
        var r = PlayWorld(new WorldGame(home, away, rng, rules, neutral), squads);
        var extraHome = r.Goals.Count(g => g.Home && g.Minute > MatchEngine.FullTime);
        var extraAway = r.Goals.Count(g => !g.Home && g.Minute > MatchEngine.FullTime);
        var (h, a) = (r.HomeGoals - extraHome, r.AwayGoals - extraAway);
        if (!settles) return new TieMatch(r, h, a, 0, 0, 0, 0, null, null);
        if (!rules.Level(r.HomeGoals, r.AwayGoals))
            return new TieMatch(r, h, a, extraHome, extraAway, 0, 0, r.HomeGoals + carry > r.AwayGoals,
                rules.Level(h, a) ? "extra time" : null);
        if (r.HomePens != r.AwayPens)
            return new TieMatch(r, h, a, extraHome, extraAway, r.HomePens, r.AwayPens, r.HomePens > r.AwayPens, "penalties");
        // still level, and nothing more today: the round is replayed
        var played = PlayOut(home, away, squads, rng, ifLevel);
        return new TieMatch(r, h, a, extraHome, extraAway, 0, 0, played.Winner == home, played.Decided);
    }

    /// <summary>
    /// A tie that is level when its matches are over and that nothing on the pitch has settled
    /// yet (a replayed round, a score of yours entered by hand). What is left of it is played by
    /// the engine: the replay at the other ground, or extra time and penalties, or only the shoot-out.
    /// </summary>
    (long Winner, string Decided, int ExtraHome, int ExtraAway, int PensHome, int PensAway)
        PlayOut(long home, long away, Dictionary<long, List<SquadPlayer>> squads, Random rng, string ifLevel)
    {
        if (ifLevel == CupLevelRules.Replay)
        {
            // the career doesn't put a replay in the calendar: the tie is settled as the replay
            // would have settled it, and the replay too has to produce a winner
            var again = PlayWorld(new WorldGame(away, home, rng, TieRules.ExtraTimeThenPenalties), squads);
            return (again.Winner == true ? away : home, "replay", 0, 0, 0, 0);
        }
        var you = Require().ClubId;
        var r = MatchSim.Settle(WorldSide(home, squads, you), WorldSide(away, squads, you), rng,
            extraTime: ifLevel != CupLevelRules.Penalties);
        if (r.HomeGoals != r.AwayGoals) return (r.HomeGoals > r.AwayGoals ? home : away, "extra time", r.HomeGoals, r.AwayGoals, 0, 0);
        return (r.HomePens > r.AwayPens ? home : away, "penalties", r.HomeGoals, r.AwayGoals, r.HomePens, r.AwayPens);
    }

    /// <summary><see cref="PlayOut(long, long, Dictionary{long, List{SquadPlayer}}, Random, string)"/> with the two clubs' squads of today.</summary>
    (long Winner, string Decided, int ExtraHome, int ExtraAway, int PensHome, int PensAway)
        PlayOut(long home, long away, Random rng, string ifLevel) =>
        PlayOut(home, away, SquadsOf([home, away], Require().Date), rng, ifLevel);

    // ---- where it is played ----

    /// <summary>
    /// Whether a continental match is played at a neutral ground, where neither side has a crowd
    /// behind it: a stage its file gives a venue (a European or a South American final, the
    /// Intercontinental's matches in Qatar), and every match of a country's tournament — the
    /// World Cup, the Euros, the Cup of Nations — played inside the days the calendar gives it.
    /// A tournament's hosts are only named in its notes, so they play it at a neutral ground too.
    /// </summary>
    internal bool NeutralGround(string competition, string stage, DateOnly date)
    {
        foreach (var (body, def) in ContinentalCompetitions().Concat(NationalCompetitions()).Where(x => x.Competition.Id == competition))
        {
            if (def.Stages.FirstOrDefault(s => s.Id == stage)?.Venue is { Length: > 0 }) return true;
            if (!NationalCompetitions().Any(x => x.Body.Id == body.Id && x.Competition.Id == competition)) continue;
            var iso = Iso(date);
            if (Calendar().Tournaments.Any(t =>
                    string.Equals(t.Confederation ?? "fifa", body.Id, StringComparison.OrdinalIgnoreCase)
                    && string.CompareOrdinal(t.From, iso) <= 0 && string.CompareOrdinal(iso, t.To) <= 0))
                return true;
        }
        return false;
    }

    /// <summary>
    /// Whether a match of yours is played at a neutral ground: a continental one as above, or a
    /// domestic cup round its file plays at a neutral venue (a final at the national stadium), as
    /// the world's own ties of that round are.
    /// </summary>
    internal bool NeutralGround(long fixtureId)
    {
        var f = _conn.Rows<(string? Cup, string? Round, long? Cont, string Date)>(
            "SELECT cup, cup_round, cont_match_id, date FROM fixture WHERE id = @fixtureId", new { fixtureId }).FirstOrDefault();
        if (f.Date == null) return false;
        if (f.Cont is { } cont)
        {
            var m = _conn.Rows<(string Competition, string Stage)>(
                "SELECT competition, stage FROM career_cont_match WHERE id = @cont", new { cont }).FirstOrDefault();
            return m.Competition != null && NeutralGround(m.Competition, m.Stage, DateOnly.Parse(f.Date));
        }
        if (f.Cup is { } cup && f.Round is { } round)
            return AllCups().FirstOrDefault(w => w.Cup.Id == cup)?.Cup.Rounds.FirstOrDefault(r => r.Id == round)?.Venue == "neutral";
        return false;
    }
}
