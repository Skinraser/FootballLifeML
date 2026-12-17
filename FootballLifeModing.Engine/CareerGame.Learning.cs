using System.Data;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What a player learns on the training ground (docs/facilities-plan.md, part 3): a skill that suits
// him, or a position a grade better. Yours are set from the Development page and come on a little
// on the 1st of every month; the world's players pick skills up at their clubs' grounds every half
// season. How long it takes comes from the man; the training ground only makes it faster or slower
// (Sim.Learning). What is learned is written into the player's own skill and position columns, as
// the game file holds them.
public sealed partial class CareerGame
{
    static readonly string[] LearningAbilities =
        Learning.Skills.SelectMany(s => s.Needs.Select(n => n.Ability)).Distinct().ToArray();

    /// <summary>What a player has, as the learning reads it: his abilities, his skills and his positions.</summary>
    internal sealed record Learner(long Id, string Name, long ClubId, int Position, int Age, Dictionary<string, int> Abilities,
                                   HashSet<string> Skills, int[] Positions);

    IEnumerable<Learner> Learners(string where, object args, DateOnly day)
    {
        var abilities = string.Join(", ", LearningAbilities.Select(a => "p." + a));
        var skills = string.Join(", ", Learning.Skills.Select(s => "p." + s.Column));
        var positions = string.Join(", ", Schemas.Positions.Select(p => "p." + Schemas.PositionColumn(p)));
        foreach (IDictionary<string, object> r in _conn.Query($"""
                     SELECT p.id, p.name, p.club_id, p.registered_position, p.birth_date, {abilities}, {skills}, {positions}
                     FROM player p WHERE {where}
                     """, args))
        {
            static int I(object? v) => v is null or DBNull ? 0 : Convert.ToInt32(v);
            yield return new Learner(Convert.ToInt64(r["id"]), r["name"] as string ?? "", r["club_id"] is null or DBNull ? 0 : Convert.ToInt64(r["club_id"]),
                I(r["registered_position"]), PlayerItem.AgeAt(r["birth_date"] as string ?? "", day),
                LearningAbilities.ToDictionary(a => a, a => I(r[a])),
                Learning.Skills.Where(s => I(r[s.Column]) != 0).Select(s => s.Name).ToHashSet(),
                Schemas.Positions.Select(p => I(r[Schemas.PositionColumn(p)])).ToArray());
        }
    }

    /// <summary>The coach whose quality counts for what a man learns: the goalkeeping coach for a keeper.</summary>
    int LearningCoach(long club, int position) =>
        StaffAt(club).With(position == Positions.GK ? StaffRole.Goalkeeping : StaffRole.Coach);

    // ---- yours ----

    /// <summary>What one of your players is learning, and what he could learn, for the Development page.</summary>
    public LearningView LearningOf(long playerId)
    {
        var c = Require();
        var club = AtWork(c);
        WarmStaff();
        WarmFacilities();
        var p = Learners("p.id = @playerId", new { playerId }, c.Date).FirstOrDefault()
                ?? throw new InvalidOperationException("no such player");
        var row = _conn.Rows<(string? Skill, double SkillDone, long? Position, double PositionDone)>(
            "SELECT skill, skill_done, position, position_done FROM player_learning WHERE player_id = @playerId", new { playerId }).FirstOrDefault();
        var coach = LearningCoach(club, p.Position);
        var pro = Personality.Of(c.Seed, p.Id).ProfessionalismShare;
        var pace = LearningPace(club);
        var skills = Learning.Skills.Where(s => !p.Skills.Contains(s.Name))
            .Select(s =>
            {
                var missing = Learning.Missing(s, p.Position, p.Abilities);
                var months = missing == null ? Learning.SkillTime(s, p.Abilities, p.Age, coach, pro, pace) : null;
                return new SkillOptionView(s.Name, Learning.Effort(s.Effort), missing ?? (months == null ? "too old to learn it" : null),
                    months == null ? null : (int)Math.Max(1, Math.Round(months.Value)));
            })
            // the ones that suit him first, quickest first; then the rest, with what is missing
            .OrderBy(s => s.Missing != null).ThenBy(s => s.Months ?? 99).ThenBy(s => s.Name).ToList();
        var positions = Schemas.Positions.Select((name, i) => (name, i))
            .Where(x => x.i != p.Position && p.Positions[x.i] < 2 && Learning.Steps(p.Position, x.i) != null)
            .Select(x =>
            {
                var steps = Learning.Steps(p.Position, x.i)!.Value;
                var months = Learning.PositionTime(p.Position, x.i, p.Age, coach, pro, pace);
                return new PositionOptionView(x.i, x.name, p.Positions[x.i] == 1 ? "B to A" : "new", Learning.Distance(steps),
                    months == null ? null : (int)Math.Max(1, Math.Round(months.Value)));
            })
            .OrderBy(x => x.Months ?? 99).ToList();
        return new LearningView(p.Id, row.Skill, Math.Round(row.SkillDone * 100), row.Position is { } at ? (int)at : null,
            row.Position is { } pos ? Schemas.Positions[pos] : null, Math.Round(row.PositionDone * 100),
            Math.Round((pace - 1) * 100), LevelOf(club, Sim.Facilities.Training), skills, positions);
    }

    /// <summary>Sets what one of your players learns: a skill and a position, either of them none. Changing one starts it again.</summary>
    public LearningView SetLearning(long playerId, string? skill, int? position)
    {
        var c = Require();
        AtWork(c);
        if (!Player(playerId).Yours) throw new InvalidOperationException("only your own players train with you");
        var options = LearningOf(playerId);
        if (skill != null && options.Skills.FirstOrDefault(s => s.Name == skill) is not { Missing: null })
            throw new InvalidOperationException($"{skill} is not a skill he can learn");
        if (position != null && options.Positions.FirstOrDefault(x => x.Index == position) is not { Months: not null })
            throw new InvalidOperationException("not a position he can learn");
        _conn.Execute("""
            INSERT INTO player_learning (player_id, skill, skill_done, position, position_done) VALUES (@playerId, @skill, 0, @position, 0)
            ON CONFLICT(player_id) DO UPDATE SET
                skill_done = CASE WHEN coalesce(skill, '') = coalesce(excluded.skill, '') THEN skill_done ELSE 0 END,
                position_done = CASE WHEN coalesce(position, -1) = coalesce(excluded.position, -1) THEN position_done ELSE 0 END,
                skill = excluded.skill, position = excluded.position
            """, new { playerId, skill, position });
        return LearningOf(playerId);
    }

    /// <summary>
    /// The 1st of the month: each of your players comes on a month in what he is learning, and what
    /// he has learned in full is his — a skill, or a position a grade better.
    /// </summary>
    internal void LearnMonth(DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return;
        var plans = _conn.Rows<(long Player, string? Skill, double SkillDone, long? Position, double PositionDone)>("""
            SELECT l.player_id, l.skill, l.skill_done, l.position, l.position_done FROM player_learning l
            JOIN player p ON p.id = l.player_id WHERE p.club_id = @club AND (l.skill IS NOT NULL OR l.position IS NOT NULL)
            """, new { club }).ToDictionary(x => x.Player);
        if (plans.Count == 0) return;
        WarmStaff();
        WarmFacilities();
        var pace = LearningPace(club);
        var learned = new List<(long Id, string Name, string What)>();
        var updates = new List<object>();
        var sets = new List<string>();
        foreach (var p in Learners("p.id IN @ids", new { ids = plans.Keys.ToList() }, d))
        {
            var plan = plans[p.Id];
            var coach = LearningCoach(club, p.Position);
            var pro = Personality.Of(c.Seed, p.Id).ProfessionalismShare;
            string? skill = plan.Skill;
            var skillDone = plan.SkillDone;
            if (skill != null && Learning.SkillNamed(skill) is { } s
                && Learning.Missing(s, p.Position, p.Abilities) == null
                && Learning.SkillTime(s, p.Abilities, p.Age, coach, pro, pace) is { } months && !p.Skills.Contains(skill))
            {
                skillDone += 1 / months;
                if (skillDone >= 1)
                {
                    sets.Add($"UPDATE player SET {s.Column} = 1 WHERE id = {p.Id}");
                    learned.Add((p.Id, p.Name, s.Name));
                    skill = null;
                    skillDone = 0;
                }
            }
            long? position = plan.Position;
            var positionDone = plan.PositionDone;
            if (position is { } to && p.Positions[(int)to] < 2
                && Learning.PositionTime(p.Position, (int)to, p.Age, coach, pro, pace) is { } posMonths)
            {
                positionDone += 1 / posMonths;
                if (positionDone >= 1)
                {
                    var grade = p.Positions[(int)to] + 1;
                    sets.Add($"UPDATE player SET {Schemas.PositionColumn(Schemas.Positions[to])} = {grade} WHERE id = {p.Id}");
                    learned.Add((p.Id, p.Name, $"{Schemas.Positions[to]} ({(grade == 2 ? "A" : "B")})"));
                    position = null;
                    positionDone = 0;
                }
            }
            updates.Add(new { id = p.Id, skill, skillDone, position, positionDone });
        }
        using (var tx = _conn.BeginTransaction())
        {
            _conn.Execute("""
                UPDATE player_learning SET skill = @skill, skill_done = @skillDone, position = @position, position_done = @positionDone
                WHERE player_id = @id
                """, updates, tx);
            foreach (var sql in sets) _conn.Execute(sql, transaction: tx);
            tx.Commit();
        }
        if (learned.Count > 0)
            Send(d, "development", learned.Count == 1 ? $"{learned[0].Name} has learned {learned[0].What}" : $"{learned.Count} players have learned something new",
                string.Join(" ", learned.Select(l => $"{l.Name}: {l.What}.")),
                data: PeopleCard("dev", learned.Select(l => (l.Id, (long?)null, (string?)l.What, (int?)null)), d));
    }

    // ---- the world ----

    /// <summary>A man learns nothing more past this many skills: the real game's best carry about a dozen.</summary>
    const int MostSkills = 12;

    /// <summary>
    /// Half a season at every club but yours: a man of 17 to 31 may pick up the skill that suits him
    /// best, the sooner the quicker it is for him at his club's ground. A few a season at a club, more
    /// where the ground is good, so a top club's players gather skills and the market reads them.
    /// </summary>
    internal void WorldSkills(DateOnly d)
    {
        var c = Require();
        var mine = MyClub(c) ?? 0;
        WarmStaff();
        WarmFacilities();
        var learned = new List<(long Id, string Column)>();
        foreach (var p in Learners("""
                     p.club_id IS NOT NULL AND p.club_id <> @mine AND p.birth_date > @oldest AND p.birth_date <= @youngest
                     AND p.club_id IN (SELECT id FROM club WHERE kind = 0)
                     """, new { mine, oldest = Iso(d.AddYears(-Learning.TooOld - 1)), youngest = Iso(d.AddYears(-17)) }, d))
        {
            if (p.Skills.Count >= MostSkills) continue;
            var coach = LearningCoach(p.ClubId, p.Position);
            var pro = Personality.Of(c.Seed, p.Id).ProfessionalismShare;
            var pace = LearningPace(p.ClubId);
            var best = Learning.Skills
                .Where(s => !p.Skills.Contains(s.Name) && Learning.Missing(s, p.Position, p.Abilities) == null)
                .Select(s => (Skill: s, Months: Learning.SkillTime(s, p.Abilities, p.Age, coach, pro, pace)))
                .Where(x => x.Months != null).OrderBy(x => x.Months).FirstOrDefault();
            if (best.Skill == null) continue;
            // six months on it, against what it takes him: the share of men who would have it by now
            var chance = 6 / best.Months!.Value * WorldLearning;
            if (Seeded.Rng(c.Seed, 77, p.Id * 100_000 + d.DayNumber).NextDouble() < chance) learned.Add((p.Id, best.Skill.Column));
        }
        if (learned.Count == 0) return;
        using var tx = _conn.BeginTransaction();
        foreach (var g in learned.GroupBy(l => l.Column))
            _conn.Execute($"UPDATE player SET {g.Key} = 1 WHERE id IN @ids", new { ids = g.Select(x => x.Id).ToList() }, tx);
        tx.Commit();
    }

    /// <summary>How much of the skill a man would learn in six months the world's players actually take up: most work on none.</summary>
    const double WorldLearning = 0.06;
}

/// <param name="Missing">What he lacks for it, when it does not suit him.</param>
/// <param name="Months">How long it would take him here, when it does.</param>
public sealed record SkillOptionView(string Name, string Effort, string? Missing, int? Months);

/// <param name="Grade">"new" to play there at all, "B to A" to play there well.</param>
/// <param name="Distance">next door, two steps away, far.</param>
public sealed record PositionOptionView(int Index, string Name, string Grade, string Distance, int? Months);

/// <param name="SkillDone">Percent of the skill he is working on that is done.</param>
/// <param name="GroundPc">How much faster than at an average ground he learns at yours, in percent.</param>
public sealed record LearningView(long PlayerId, string? Skill, double SkillDone, int? Position, string? PositionName, double PositionDone,
                                  double GroundPc, int GroundLevel, IReadOnlyList<SkillOptionView> Skills,
                                  IReadOnlyList<PositionOptionView> Positions);
