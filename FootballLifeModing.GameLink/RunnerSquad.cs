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

    // The game gives each place of a formation to a fixed squad slot of the club, whoever is in it: its own lineup order, as the
    // world's PlayerAssignment table holds it (the same for both slot clubs). Place 0 is the keeper's. What stands in each
    // place is written into the world's TacticsFormation table before the game starts (set_formations.ps1).
    public static readonly int[] StartSlots = [0, 8, 10, 6, 16, 23, 19, 22, 14, 24, 27];

    /// <summary>A place of a formation as the game's table holds it: its position, how far up the pitch and how far across (52 the middle, more is further right).</summary>
    public sealed record GamePlace(int Position, int Depth, int Width);

    // the game's own usual depth for each position (GK CB LB RB DMF CMF LMF RMF AMF LWF RWF SS CF)
    static readonly int[] DepthOf = [3, 10, 12, 12, 18, 25, 31, 31, 32, 36, 36, 39, 43];

    /// <summary>The career's formation as the game's eleven places, keeper first.</summary>
    public static GamePlace[] PlacesOf(string formation) =>
        (Formations.All.FirstOrDefault(f => f.Name == formation) ?? Formations.ByName(Formations.Default)).Slots
            .Select(s => new GamePlace(s.Position, DepthOf[s.Position], Math.Clamp(s.X + 2, 8, 94))).ToArray();
    // the slots of the game's twelve substitutes, in the order its lineup screen lists them (the same for both slot clubs,
    // read off that screen on 2026-12-10); the career's nine go first, in its order, the best of the reserves after them
    public static readonly int[] BenchSlots = [2, 3, 4, 5, 12, 13, 15, 20, 21, 9, 17, 25];
    // where each position stands (x across, y up the pitch), by position number: how far a man is moved
    static readonly (int X, int Y)[] Spots =
        [(50, 6), (50, 24), (14, 28), (86, 28), (50, 44), (50, 54), (16, 60), (84, 60), (50, 66), (16, 78), (84, 78), (50, 76), (50, 84)];

    /// <summary>
    /// Which of a club's slots each man goes into, so that the eleven we start are the eleven the
    /// game starts, each in his own place of the formation; then the bench and the rest. A slot
    /// with nobody for it is null.
    /// </summary>
    public static MatchSquadPlayer?[] Arrange(MatchSquad squad, int size)
    {
        var Lineup = PlacesOf(squad.Formation).Select((place, k) => (Slot: StartSlots[k], place.Position)).ToArray();
        var slots = new MatchSquadPlayer?[size];
        var men = squad.Players.Take(size).ToList();
        if (size <= StartSlots.Max())
        {
            men.CopyTo(slots!);
            return slots;
        }

        var eleven = men.Take(Lineup.Length).ToList();
        // the eleven come in the formation's own order, each named for his place: left stays left
        if (eleven.Count == Lineup.Length && eleven.Select((p, i) => p.Position == Positions.Names[Lineup[i].Position]).All(same => same))
        {
            for (var i = 0; i < eleven.Count; i++) slots[Lineup[i].Slot] = eleven[i];
        }
        else
        {
            // a place was left empty: the keeper to the keeper's, the others to the places nearest their own
            var keeper = eleven.FirstOrDefault(p => p.Position == Positions.Names[Positions.GK]) ?? eleven.FirstOrDefault();
            if (keeper != null) slots[Lineup[0].Slot] = keeper;
            var outfield = eleven.Where(p => p != keeper).ToList();
            var places = Nearest(outfield, Lineup);
            for (var i = 0; i < outfield.Count; i++) slots[Lineup[1 + places[i]].Slot] = outfield[i];
        }

        var starting = StartSlots.ToHashSet();
        var free = new Queue<int>(BenchSlots.Concat(Enumerable.Range(0, size).Where(i => !starting.Contains(i) && !BenchSlots.Contains(i))));
        foreach (var p in men.Skip(Lineup.Length)) slots[free.Dequeue()] = p;
        return slots;
    }
    /// <summary>
    /// The other side's outfield starters with the place each stands in (1-10, as the game numbers them): who can be marked.
    /// </summary>
    public static IReadOnlyList<(int Place, MatchSquadPlayer Player)> Markable(MatchSquad opponent, int size = SideSize)
    {
        var slots = Arrange(opponent, size);
        return Enumerable.Range(1, StartSlots.Length - 1)
            .Where(place => StartSlots[place] < slots.Length && slots[StartSlots[place]] != null)
            .Select(place => (place, slots[StartSlots[place]]!)).ToList();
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

    /// <param name="crestOf">A club's crest picture (a png) by its id and name, when there is one that fits, for the runner to put on its slot.</param>
    /// <param name="mark">The opponent to put tight marking on, by our player id; ignored when he does not start.</param>
    public static string Write(long fixtureId, GameLinkConfig config, MatchPlan plan, Func<long, string, string?>? crestOf = null, long? mark = null)
    {
        // marking is the user's side's alone: whom, and the place the game knows him by
        var (own, other, otherSlots) = plan.UserIsHome ? (plan.Home, plan.Away, config.AwayPlayers) : (plan.Away, plan.Home, config.HomePlayers);
        var target = Markable(other, Math.Min(SideSize, otherSlots.Count)).Where(x => x.Player.PlayerId == mark).Select(x => new { place = x.Place, name = x.Player.Name }).FirstOrDefault();

        object Side(MatchSquad squad, List<uint> slots)
        {
            var size = Math.Min(SideSize, slots.Count);
            // the runner's clubs start fixed slots; the link's own slot clubs take the squad in order
            var men = config.Runner != null ? Arrange(squad, size)
                : Enumerable.Range(0, size).Select(i => i < squad.Players.Count ? squad.Players[i] : null).ToArray();
            return new
            {
                club_id = squad.ClubId,         // the app's club id (the runner's stadium lookup for the home side)
                name = squad.Club,
                code = Code(squad.ShortName),
                crest = crestOf?.Invoke(squad.ClubId, squad.Club),
                // the kit folder the world has for the club (League\Club in the kit library); the runner checks it exists
                kit = squad.KitFolder,
                // the formation the game has to play: its places, written into the world before the game starts (row 0: nothing to set in the menus)
                formation = new { name = squad.Formation, row = 0, career = squad.Formation, places = PlacesOf(squad.Formation).Select(p => new[] { p.Position, p.Depth, p.Width }) },
                // the instructions in the game's own terms; null when the career gave none
                game_plan = squad.Instructions == null ? null
                    : GamePlan.Of(squad.Instructions, (plan.UserIsHome ? plan.Home : plan.Away) == squad ? "user" : "manager", squad.ManagerStyle),
                // tight marking on one of the other side, set at the match menu (set_marking.ps1)
                mark = squad == own ? target : null,
                // a slot left unwritten keeps whoever the game had in it, so a short squad is
                // filled out with stand-ins
                players = men.Select((p, i) =>
                {
                    var name = p?.Name ?? "Reserve";
                    var position = p == null ? Positions.CMF : Array.IndexOf(Positions.Names, p.Position);
                    return new { id = slots[i], name, @short = ShortName(name), pos = position, abil = Abilities(position, p?.Level ?? Unused, p?.Abilities),
                                 // his fitness in the career on the day (0-100), for information only: nothing in the game is changed by it
                                 fitness = (int)Math.Round(p?.Fitness ?? 100) };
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
    /// otherwise what a player of his position and level usually has. His fitness is never taken
    /// off them: the game tires its players itself, and its lineup screen shows the level the career
    /// gives him. The fitness goes along beside them, for the record (<see cref="Write"/>).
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
