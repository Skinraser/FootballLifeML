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

    // The game puts the same slots of a test club on the pitch whoever is in them, in its own formation: the keeper's slot
    // first, then the ten outfield ones, and the slots its substitutes came from. WHICH slots depends on the world the league was
    // built in. These are the ones the game started in App Test League (built 2026-12-02), read from the minutes of the matches
    // played in it (fixtures 5, 14, 23: the same eleven slots in both clubs), and each one's role is the registered position the
    // placeholder had before it was written over (the writer logs them: 0=GK 16=LB 8=CB 10=CB 6=RB 22=CMF 23=CMF 19=AMF 24=SS
    // 27=LWF 14=CF), so the game's 4-2-3-1 gets a defender where it wants one. The bench slots were GK 3, CMF 9, LB 15, DMF 17.
    static readonly (int Slot, int Position)[] Lineup =
    [
        (0, Positions.GK), (16, Positions.LB), (8, Positions.CB), (10, Positions.CB), (6, Positions.RB), (22, Positions.CMF),
        (19, Positions.CMF), (23, Positions.DMF), (24, Positions.LWF), (27, Positions.CF), (14, Positions.RWF),
    ];
    // 2026-12-07: the game's tactics screen for the fixed clubs (Epitsentr, Chornomorets) shows 4-3-3 and puts these same eleven slots
    // in these places (read off the screen, the slots from the placeholder names FL P000nn): 0 GK, 16 LB, 8+10 CB, 6 RB, 22+19 CMF,
    // 23 DMF, 24 LWF, 27 CF, 14 RWF. Another formation picked by hand in the game moves the slots to other places.
    // the slots the game's substitutes came from, first: the second keeper goes in the first
    static readonly int[] BenchSlots = [3, 9, 15, 17];
    // where each position stands (x across, y up the pitch), by position number: how far a man is moved
    static readonly (int X, int Y)[] Spots =
        [(50, 6), (50, 24), (14, 28), (86, 28), (50, 44), (50, 54), (16, 60), (84, 60), (50, 66), (16, 78), (84, 78), (50, 76), (50, 84)];

    /// <summary>
    /// Which of a club's slots each man goes into, so that the eleven we start are the eleven the
    /// game starts: our keeper in its keeper's slot, the other ten in the places nearest their
    /// own, then the bench and the rest. A slot with nobody for it is null.
    /// </summary>
    public static MatchSquadPlayer?[] Arrange(MatchSquad squad, int size)
    {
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
        var places = Nearest(outfield);
        for (var i = 0; i < outfield.Count; i++) slots[Lineup[1 + places[i]].Slot] = outfield[i];

        var starting = Lineup.Select(l => l.Slot).ToHashSet();
        var free = new Queue<int>(BenchSlots.Concat(Enumerable.Range(0, size).Where(i => !starting.Contains(i) && !BenchSlots.Contains(i))));
        foreach (var p in men.Skip(Lineup.Length)) slots[free.Dequeue()] = p;
        return slots;
    }

    /// <summary>An outfield place for each man, none shared, with the least movement in all.</summary>
    static int[] Nearest(List<MatchSquadPlayer> men)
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
            var men = config.Runner != null ? Arrange(squad, size)
                : Enumerable.Range(0, size).Select(i => i < squad.Players.Count ? squad.Players[i] : null).ToArray();
            return new
            {
                club_id = squad.ClubId,         // the app's club id (the runner's stadium lookup for the home side)
                name = squad.Club,
                code = Code(squad.ShortName),
                crest = crestOf?.Invoke(squad.ClubId),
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
        return OurAbilityInSlot.Select(a => Math.Clamp(ours[a], Unused, 99)).ToArray();
    }
}
