using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.GameLink;

/// <summary>
/// SiderAddons\career\squad.json: the exported match for the match runner (tools/game-bridge),
/// which writes the squads into the running game and brings the result back. Player ids are the
/// slot ids, so the result file it delivers maps back to ours like the Sider module's would.
/// </summary>
public static class RunnerSquad
{
    /// <summary>The runner writes this many players a side.</summary>
    public const int SideSize = 30;

    // The game puts the same slots of a fixed club on the pitch whoever is in them: the keeper's slot first, then ten outfield ones.
    // These are the slots of the Epitsentr / Chornomorets slot clubs, read off the game's own lineup screen on 2026-12-07 (the slot of
    // each placeholder name "FL P000nn" is nn - 1, minus 30 for the second club).
    // WHAT STANDS IN EACH SLOT DEPENDS ON THE FORMATION: the runner sets the career's formation in the game's own menu
    // (select_formation.ps1), and this table says where the game then puts each slot.
    static readonly int[] OutfieldSlots = [6, 8, 10, 14, 16, 19, 22, 23, 24, 27];
    const int GkSlot = 0;

    /// <summary>One row of the game's tactical scheme list: its row, its name, and the position each outfield slot (6 8 10 14 16 19 22 23 24 27) takes in it.</summary>
    public sealed record GameFormation(int Row, string Name, int[] Positions);

    static GameFormation F(int row, string name, params int[] p) => new(row, name, p);
    public static readonly IReadOnlyList<GameFormation> GameFormations =
    [
        F(0, "4-3-3", Positions.RB, Positions.CB, Positions.CB, Positions.RWF, Positions.LB, Positions.CMF, Positions.CMF, Positions.DMF, Positions.LWF, Positions.CF),
        F(1, "4-2-3-1", Positions.RB, Positions.CB, Positions.CB, Positions.LMF, Positions.LB, Positions.DMF, Positions.RMF, Positions.DMF, Positions.AMF, Positions.CF),
        F(2, "4-1-4-1", Positions.RB, Positions.CB, Positions.CB, Positions.AMF, Positions.LB, Positions.RMF, Positions.LMF, Positions.DMF, Positions.AMF, Positions.CF),
        F(3, "4-3-2-1", Positions.RB, Positions.CB, Positions.CB, Positions.AMF, Positions.LB, Positions.CMF, Positions.CMF, Positions.DMF, Positions.AMF, Positions.CF),
        F(4, "4-2-2-2", Positions.RB, Positions.CB, Positions.CB, Positions.LMF, Positions.LB, Positions.CMF, Positions.RMF, Positions.CMF, Positions.SS, Positions.CF),
        F(5, "4-3-1-2", Positions.RB, Positions.CB, Positions.CB, Positions.AMF, Positions.LB, Positions.CMF, Positions.CMF, Positions.DMF, Positions.SS, Positions.CF),
        F(6, "4-2-1-3", Positions.RB, Positions.CB, Positions.CB, Positions.RWF, Positions.LB, Positions.DMF, Positions.AMF, Positions.DMF, Positions.LWF, Positions.CF),
        F(7, "4-1-2-3", Positions.RB, Positions.CB, Positions.CB, Positions.RWF, Positions.LB, Positions.AMF, Positions.AMF, Positions.DMF, Positions.LWF, Positions.CF),
        F(8, "3-2-4-1", Positions.CB, Positions.CB, Positions.CB, Positions.AMF, Positions.DMF, Positions.RMF, Positions.LMF, Positions.DMF, Positions.AMF, Positions.CF),
        F(9, "3-2-3-2", Positions.CB, Positions.CB, Positions.CB, Positions.AMF, Positions.DMF, Positions.RMF, Positions.LMF, Positions.DMF, Positions.SS, Positions.CF),
        F(10, "3-3-2-2", Positions.CB, Positions.CB, Positions.CB, Positions.LMF, Positions.DMF, Positions.CMF, Positions.RMF, Positions.CMF, Positions.SS, Positions.CF),
        F(11, "3-2-2-3", Positions.CB, Positions.CB, Positions.CB, Positions.RWF, Positions.CMF, Positions.RMF, Positions.LMF, Positions.CMF, Positions.LWF, Positions.CF),
        F(12, "5-2-2-1", Positions.CB, Positions.CB, Positions.CB, Positions.RMF, Positions.RB, Positions.DMF, Positions.DMF, Positions.LB, Positions.LMF, Positions.CF),
        F(13, "5-2-1-2", Positions.CB, Positions.CB, Positions.CB, Positions.AMF, Positions.RB, Positions.DMF, Positions.DMF, Positions.LB, Positions.SS, Positions.CF),
        F(14, "5-3-2", Positions.CB, Positions.CB, Positions.CB, Positions.CMF, Positions.RB, Positions.DMF, Positions.CMF, Positions.LB, Positions.SS, Positions.CF),
    ];

    /// <summary>The game formation a career formation is played as (the game has no flat 4-4-2 and no 4-1-2-1-2: the nearest are used).</summary>
    public static GameFormation GameFormationFor(string careerFormation) => GameFormations[careerFormation switch
    {
        "4-4-2" => 4,        // 4-2-2-2
        "4-2-3-1" => 1,
        "4-1-2-1-2" => 5,    // 4-3-1-2
        "3-5-2" => 9,        // 3-2-3-2
        "5-3-2" => 14,
        _ => 0,              // 4-3-3
    }];

    /// <summary>The formation the game plays for a side: the career's for the side the pad is given to (only that one can be set in the menu), the game's own 4-3-3 for the other.</summary>
    public static GameFormation FormationOf(MatchPlan plan, MatchSquad squad) =>
        (plan.UserIsHome ? plan.Home : plan.Away) == squad ? GameFormationFor(squad.Formation) : GameFormations[0];

    static (int Slot, int Position)[] LineupOf(GameFormation f) =>
        [(GkSlot, Positions.GK), .. OutfieldSlots.Select((s, i) => (s, f.Positions[i]))];
    // the slots of the game's twelve substitutes, in the order its lineup screen lists them (the same for both slot clubs,
    // read off that screen on 2026-12-10); the career's nine go first, in its order, the best of the reserves after them
    public static readonly int[] BenchSlots = [2, 3, 4, 5, 12, 13, 15, 20, 21, 9, 17, 25];
    // where each position stands (x across, y up the pitch), by position number: how far a man is moved
    static readonly (int X, int Y)[] Spots =
        [(50, 6), (50, 24), (14, 28), (86, 28), (50, 44), (50, 54), (16, 60), (84, 60), (50, 66), (16, 78), (84, 78), (50, 76), (50, 84)];

    /// <summary>
    /// Which of a club's slots each man goes into, so that the eleven we start are the eleven the
    /// game starts: our keeper in its keeper's slot, the other ten in the places nearest their
    /// own, then the bench and the rest. A slot with nobody for it is null.
    /// </summary>
    public static MatchSquadPlayer?[] Arrange(MatchSquad squad, int size, GameFormation? formation = null)
    {
        var Lineup = LineupOf(formation ?? GameFormations[0]);
        var slots = new MatchSquadPlayer?[size];
        var men = squad.Players.Take(size).ToList();
        if (size <= Lineup.Max(l => l.Slot))
        {
            men.CopyTo(slots!);
            return slots;
        }

        var eleven = men.Take(Lineup.Length).ToList();
        var keeper = eleven.FirstOrDefault(p => p.Position == Positions.Names[Positions.GK]) ?? eleven.FirstOrDefault();
        if (keeper != null) slots[Lineup[0].Slot] = keeper;
        var outfield = eleven.Where(p => p != keeper).ToList();
        var places = Nearest(outfield, Lineup);
        for (var i = 0; i < outfield.Count; i++) slots[Lineup[1 + places[i]].Slot] = outfield[i];

        var starting = Lineup.Select(l => l.Slot).ToHashSet();
        var free = new Queue<int>(BenchSlots.Concat(Enumerable.Range(0, size).Where(i => !starting.Contains(i) && !BenchSlots.Contains(i))));
        foreach (var p in men.Skip(Lineup.Length)) slots[free.Dequeue()] = p;
        return slots;
    }

    /// <summary>An outfield place for each man, none shared, with the least movement in all.</summary>
    static int[] Nearest(List<MatchSquadPlayer> men, (int Slot, int Position)[] Lineup)
    {
        var places = Lineup.Length - 1;
        // best[taken] = the least it costs to give the first men (as many as places taken) exactly those places
        var best = Enumerable.Repeat(int.MaxValue, 1 << places).ToArray();
        var from = new int[1 << places];
        best[0] = 0;
        var end = 0;
        for (var taken = 0; taken < best.Length; taken++)
        {
            var next = int.PopCount(taken);
            if (best[taken] == int.MaxValue) continue;
            if (next == men.Count)
            {
                if (int.PopCount(end) != men.Count || best[taken] < best[end]) end = taken;
                continue;
            }
            var own = Spots[Array.IndexOf(Positions.Names, men[next].Position)];
            for (var place = 0; place < places; place++)
            {
                if ((taken & (1 << place)) != 0) continue;
                var spot = Spots[Lineup[1 + place].Position];
                var cost = best[taken] + (own.X - spot.X) * (own.X - spot.X) + (own.Y - spot.Y) * (own.Y - spot.Y);
                var with = taken | (1 << place);
                if (cost >= best[with]) continue;
                best[with] = cost;
                from[with] = place;
            }
        }
        var result = new int[men.Count];
        for (var i = men.Count - 1; i >= 0; i--)
        {
            result[i] = from[end];
            end &= ~(1 << from[end]);
        }
        return result;
    }

    /// <summary>
    /// Which of our abilities (the order of Schemas.Abilities) each of the game's 25 memory slots
    /// holds. Checked on 2026-12-02 against the career database (its real players' abilities):
    /// the 60 real Chornomorets and Polissia players read from the game's memory matched it
    /// exactly, 59 of 60 on every one of the 25 slots (the 60th isn't in the database as he is in the game).
    /// </summary>
    public static readonly int[] OurAbilityInSlot =
    [
        0, 17, 20, 2, 1, 3, 6, 4, 5, 7, 18, 19, 8, 9,   // 0-13: offensive and defensive awareness, goalkeeping awareness, the ball skills
        21, 22, 23, 24,                                  // 14-17: the other four goalkeeping abilities
        10, 14, 15, 12, 11, 13, 16,                      // 18-24: speed, physical contact, balance, kicking power, acceleration, jump, stamina
    ];
    const int AbilitySlots = 25, Unused = 40;

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <param name="crestOf">A club's crest picture (a png), when there is one, for the runner to put on its slot.</param>
    public static string Write(long fixtureId, GameLinkConfig config, MatchPlan plan, Func<long, string?>? crestOf = null)
    {
        object Side(MatchSquad squad, List<uint> slots)
        {
            var size = Math.Min(SideSize, slots.Count);
            // the runner's clubs start fixed slots; the link's own slot clubs take the squad in order
            var formation = FormationOf(plan, squad);
            var men = config.Runner != null ? Arrange(squad, size, formation)
                : Enumerable.Range(0, size).Select(i => i < squad.Players.Count ? squad.Players[i] : null).ToArray();
            return new
            {
                club_id = squad.ClubId,         // the app's club id (the runner's stadium lookup for the home side)
                name = squad.Club,
                code = Code(squad.ShortName),
                crest = crestOf?.Invoke(squad.ClubId),
                // the kit folder the world has for the club (League\Club in the kit library); the runner checks it exists
                kit = squad.KitFolder,
                // the formation the game has to play (its row in the tactical scheme list, 0 = its own 4-3-3, left alone); the runner sets it in the menu
                formation = new { name = formation.Name, row = formation.Row, career = squad.Formation },
                // the instructions in the game's own terms; null when the career gave none
                game_plan = squad.Instructions == null ? null
                    : GamePlan.Of(squad.Instructions, (plan.UserIsHome ? plan.Home : plan.Away) == squad ? "user" : "manager", squad.ManagerStyle),
                // a slot left unwritten keeps whoever the game had in it, so a short squad is
                // filled out with stand-ins
                players = men.Select((p, i) =>
                {
                    var name = p?.Name ?? "Reserve";
                    var position = p == null ? Positions.CMF : Array.IndexOf(Positions.Names, p.Position);
                    return new { id = slots[i], name, @short = ShortName(name), pos = position, abil = Abilities(position, p?.Level ?? Unused, p?.Abilities) };
                }).ToList(),
            };
        }

        var json = JsonSerializer.Serialize(new
        {
            version = 1,
            fixture = fixtureId.ToString(CultureInfo.InvariantCulture),
            home_team = config.HomeTeam,
            away_team = config.AwayTeam,
            user_side = plan.UserIsHome ? "home" : "away",      // the side the pad is given to at the controller screen
            results_dir = config.ResultsDir,
            // what the match is a match of, so the runner can dress the game for it (name, logo, scoreboard); absent when unknown
            competition = plan.Competition == null ? null
                : new { id = plan.Competition.Id, name = plan.Competition.Name, kind = plan.Competition.Kind, code = plan.Competition.Code },
            // what a level match does here: the runner sets the game's match settings from it. A first leg, a league or group match
            // never goes on (extra_time and penalties false); a second leg counts the first leg in (aggregate_carry = the home side's
            // first-leg deficit: the tie is level when home goals + carry = away goals)
            rules = new { minutes = plan.MatchMinutes, extra_time = plan.ExtraTime, penalties = plan.Penalties, leg = plan.Leg, aggregate_carry = plan.Carry },
            written_at = DateTimeOffset.Now.ToString("o", CultureInfo.InvariantCulture),
            home = Side(plan.Home, config.HomePlayers),
            away = Side(plan.Away, config.AwayPlayers),
        }, Json);
        File.WriteAllText(config.SquadFile, json);
        return config.SquadFile;
    }

    static string ShortName(string name) => name.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault()?.ToUpperInvariant() ?? name;

    /// <summary>The three letters the scoreboard shows for a club.</summary>
    static string Code(string shortName)
    {
        var letters = new string(shortName.Where(char.IsLetterOrDigit).Take(3).ToArray()).ToUpperInvariant();
        return letters.Length == 3 ? letters : letters.PadRight(3, 'X');
    }

    /// <summary>
    /// The 25 values for the game's slots: the player's own abilities where the career has them,
    /// otherwise what a player of his position and level usually has.
    /// </summary>
    public static int[] Abilities(int position, int level, PlayerAbilities? known)
    {
        var ours = (known ?? PlayerAbilities.Typical(position, Math.Clamp(level, Unused, 99))).ToArray();
        var slots = OurAbilityInSlot.Select(a => Math.Clamp(ours[a], Unused, 99)).ToArray();
        return position == 0 ? slots : CalibratedOutfield(slots, level);
    }

    /// <summary>
    /// The game's overall of an outfield player, as it shows on its lineup screen, from his 20 outfield abilities: fitted on the 42 outfield
    /// players of one match (2026-12-08, game overall against the mean of their outfield slots, rmse 1.4). A player the app rates 70 showed 63-68.
    /// Goalkeepers needed nothing: the app's level (goalkeeping mean minus 8) and the game's overall agree within a point.
    /// </summary>
    public static double GameOverall(IEnumerable<int> outfieldAbilities) => GameIntercept + GameSlope * outfieldAbilities.Average();
    // intercept -47.1: checked on the lineup screen after the first lift (2026-12-08), where the game showed on average one point over the level
    const double GameSlope = 1.72, GameIntercept = -47.1;

    /// <summary>
    /// The outfield abilities lifted together until the game's overall for them is the level the career shows, so a 70 in the app is a 70 in
    /// the game. Capped at 99, so the best players come out a little under their level.
    /// </summary>
    static int[] CalibratedOutfield(int[] slots, int level)
    {
        var outfield = Enumerable.Range(0, slots.Length).Where(i => OurAbilityInSlot[i] < 20).ToArray();
        var result = (int[])slots.Clone();
        var target = Math.Clamp(level, Unused, 99);
        for (var pass = 0; pass < 4; pass++)
        {
            var lift = (int)Math.Round((target - GameOverall(outfield.Select(i => result[i]))) / GameSlope);
            if (lift <= 0) break;
            foreach (var i in outfield) result[i] = Math.Min(99, result[i] + lift);
        }
        return result;
    }
}
