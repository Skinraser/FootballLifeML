using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What you say to them before kick-off (docs/dressing-room.md).
//
// The rules are in Sim/Dressing.cs, Talks; this is where the career gathers what they need — who
// you are playing, whether anybody fancies you, how the last five went, and what each man already
// feels — and what it does with the answer.
//
// It also answers the question before it is asked: TalkOptions says, for each thing you could
// say, how the room would take it. A talk is given once and cannot be taken back, so choosing one
// blind was a guess rather than a decision, and a guess is not a thing to build a feature on.
public sealed partial class CareerGame
{
    /// <summary>How many matches back a club's form is read for the dressing room.</summary>
    const int FormMatches = 5;

    /// <param name="Took">How he took it: "lifted", "unmoved" or "stung".</param>
    public sealed record TalkReaction(long PlayerId, string Player, string Person, string Took);

    public sealed record TalkView(long FixtureId, string Tone, string Title, IReadOnlyList<TalkReaction> Reactions);

    /// <param name="What">When this one works, in the words a coach would use.</param>
    /// <param name="Lifted">How many of the side it would lift, and <paramref name="Stung"/> how many it would sting.</param>
    /// <param name="Read">Your assistant's read of it, by name: who it would lift, who would take it badly.</param>
    public sealed record TalkOption(string Tone, string Title, string What, int Lifted, int Unmoved, int Stung, string Read);

    /// <param name="Said">What you have already said, when you have; then the options are only there to read.</param>
    /// <param name="Opponent">Who they are playing, and whether anybody fancies them.</param>
    /// <param name="InTheRoom">How many are there to hear it: the eleven and the bench.</param>
    public sealed record TalkOptionsView(long FixtureId, string Opponent, bool Underdog, bool Home, string Form,
                                         int InTheRoom, IReadOnlyList<TalkOption> Options, TalkView? Said);

    /// <summary>What you have already said about a match, if anything. A talk is given once.</summary>
    public TalkView? TalkFor(long fixtureId)
    {
        var said = _conn.Rows<(string Tone, string Said)>(
            "SELECT tone, said FROM career_talk WHERE fixture_id = @fixtureId", new { fixtureId }).FirstOrDefault();
        return said.Tone == null ? null : new TalkView(fixtureId, said.Tone, Talks.Title(said.Tone), []);
    }

    /// <summary>The fixture, checked to be yours and still to be played.</summary>
    (long Them, bool Home) YourFixture(Row c, long club, long fixtureId)
    {
        var f = _conn.Rows<(long Home, long Away, long? Goals)>(
            "SELECT home_club_id, away_club_id, home_goals FROM fixture WHERE id = @fixtureId", new { fixtureId }).FirstOrDefault();
        if (f.Home == 0) throw new KeyNotFoundException($"no fixture {fixtureId}");
        if (f.Home != club && f.Away != club) throw new InvalidOperationException("that isn't your match");
        if (f.Goals != null) throw new InvalidOperationException("that match has been played");
        return (f.Home == club ? f.Away : f.Home, f.Home == club);
    }

    /// <summary>
    /// The room as it is this week: whether anybody fancies them, whether they are at home, and
    /// how the last five went. It is the same reading for every man in it; what differs is what
    /// each of them makes of it.
    /// </summary>
    TalkRoom RoomFor(Row c, long club, long them, bool home)
    {
        if (club == c.NationClubId) return CountryRoomFor(c, club, them, home);
        var squad = Squad(club, c.Date);
        var underdog = BestXi(club, squad).Strength < BestXi(them, Squad(them, c.Date)).Strength;
        var last = _conn.Rows<(long Home, long Away, long Hg, long Ag)>($"""
            SELECT home_club_id, away_club_id, home_goals, away_goals FROM fixture f
            WHERE season = @season AND home_goals IS NOT NULL AND (home_club_id = @club OR away_club_id = @club) AND {NotFriendly("f")}
            ORDER BY date DESC, id DESC LIMIT @n
            """, new { season = YourSeason(c), club, n = FormMatches }).ToList();
        // +1 having won the lot, -1 having lost it; a draw is worth nothing either way
        var form = last.Count == 0 ? 0 : last.Average(m =>
        {
            var (ours, theirs) = m.Home == club ? (m.Hg, m.Ag) : (m.Ag, m.Hg);
            return ours > theirs ? 1.0 : ours == theirs ? 0.0 : -1.0;
        });
        // and how far below the table their strength says they belong they actually are. This is
        // the one thing a manager has a right to lose his temper about: a weak side losing is a
        // weak side, but a side eight places below where it ought to be is a side not trying.
        // It is read the way the board reads it (CareerGame.Club, BoardOf).
        var squads = Squads(c.CompetitionId, c.Date);
        var rank = StrengthRanks(squads).GetValueOrDefault(club, squads.Count);
        var position = Table().FirstOrDefault(r => r.Yours && r.Played > 0)?.Position;
        var behind = position is { } at ? at - rank : 0;
        return new TalkRoom(underdog, home, form, behind);
    }

    /// <summary>Form as the screen says it: "WWDLW", newest first, or nothing at all before a ball is kicked.</summary>
    string FormLine(Row c, long club) => club == c.NationClubId ? CountryForm(club) : string.Concat(_conn.Rows<(long Home, long Away, long Hg, long Ag)>($"""
        SELECT home_club_id, away_club_id, home_goals, away_goals FROM fixture f
        WHERE season = @season AND home_goals IS NOT NULL AND (home_club_id = @club OR away_club_id = @club) AND {NotFriendly("f")}
        ORDER BY date DESC, id DESC LIMIT @n
        """, new { season = YourSeason(c), club, n = FormMatches })
        .Select(m =>
        {
            var (ours, theirs) = m.Home == club ? (m.Hg, m.Ag) : (m.Ag, m.Hg);
            return ours > theirs ? 'W' : ours == theirs ? 'D' : 'L';
        }));

    /// <summary>
    /// Who is in the dressing room before a match: the eleven you have picked and the men on the
    /// bench, and nobody else. A talk is given to the side that is about to play, not to a squad
    /// of thirty-odd — telling a reserve who is not at the ground that you picked him for a
    /// reason is not a thing a manager can do, and the rest of them are not there to hear any of
    /// it either. They are the men the result will be felt by, so they are the men it moves.
    /// </summary>
    internal List<SquadPlayer> MatchdaySquad(long club, DateOnly at)
    {
        // a country's room is the players its window called up
        var squad = NationsAmong([club]).Any() ? NationalSquadOn(club, at) : Squad(club, at);
        if (squad.Count == 0) return [];
        var side = SideOf(club, squad);
        return [.. side.Lineup.Filled.Select(f => f.Player), .. side.Bench];
    }

    /// <summary>
    /// How much each of them has been playing, as a talk should read it. Before a season has got
    /// going nobody has been left out of anything, so nobody is short — read the other way, in
    /// week one every man alive is on nothing and being told you picked him lifts the entire
    /// room, which is a free win and so not a choice at all.
    /// </summary>
    Dictionary<long, double> SharesForTalk(long club, long season, IReadOnlyCollection<long> players) =>
        Current?.NationClubId == club ? CountryShares(club, players)
        : MatchesPlayed(club, season) < MatchesBeforeItCounts
            ? players.ToDictionary(id => id, _ => 1.0)
            : PlayingShares(club, season, players);

    /// <summary>A little seeded noise per man per match, so two alike players are not always identical.</summary>
    double JitterFor(Row c, long fixtureId, long playerId) =>
        Seeded.Rng(c.Seed, 79, fixtureId * 100_000 + playerId).NextDouble() * 2 - 1;

    /// <summary>
    /// Everything you could say, and how the side would take each of it. Nothing is written: this
    /// is the dressing room read rather than spoken to, so that choosing what to say is a
    /// decision and not a guess.
    /// </summary>
    public TalkOptionsView TalkOptions(long fixtureId)
    {
        var c = Require();
        var club = TalkingTo(c, fixtureId);
        var (them, home) = YourFixture(c, club, fixtureId);
        var room = RoomFor(c, club, them, home);
        var squad = MatchdaySquad(club, c.Date);
        var moods = MoraleOf(squad);
        var shares = SharesForTalk(club, YourSeason(c), squad.Select(p => p.Id).ToList());

        var options = Talks.All.Select(tone =>
        {
            var took = squad.Select(p => Talks.Took(Talks.Reaction(tone, PersonOf(p.Id), room,
                moods.GetValueOrDefault(p.Id, Morale.Settled), shares.GetValueOrDefault(p.Id),
                JitterFor(c, fixtureId, p.Id)))).ToList();
            var named = squad.Zip(took, (p, t) => (p.Name, Took: t)).ToList();
            return new TalkOption(tone, Talks.Title(tone), Talks.What(tone),
                took.Count(t => t == "lifted"), took.Count(t => t == "unmoved"), took.Count(t => t == "stung"),
                AssistantRead(named.Where(n => n.Took == "lifted").Select(n => n.Name).ToList(),
                              named.Where(n => n.Took == "stung").Select(n => n.Name).ToList(),
                              took.Count(t => t == "unmoved")));
        }).ToList();

        return new TalkOptionsView(fixtureId, ClubName(them), room.Underdog, home, FormLine(c, club),
            squad.Count, options, TalkFor(fixtureId));
    }

    /// <summary>
    /// How a talk would land, as your assistant would put it: the men it lifts and the men it
    /// stings, by name, and the rest left as they were. Read off the same reactions as the counts.
    /// </summary>
    static string AssistantRead(List<string> lifted, List<string> stung, int unmoved)
    {
        static string Names(List<string> names)
        {
            var shown = names.Take(5).Select(n => n.Split(' ', StringSplitOptions.RemoveEmptyEntries).LastOrDefault() ?? n).ToList();
            if (names.Count > 5) return string.Join(", ", shown) + $" and {names.Count - 5} more";
            return shown.Count == 1 ? shown[0] : string.Join(", ", shown.Take(shown.Count - 1)) + " and " + shown[^1];
        }
        if (lifted.Count == 0 && stung.Count == 0) return "Nobody will notice it either way.";
        var parts = new List<string>();
        parts.Add(lifted.Count > 0 ? $"Lifts {Names(lifted)}." : "It lifts nobody.");
        parts.Add(stung.Count > 0 ? $"{Names(stung)} would take it badly." : "Nobody takes it badly.");
        if (unmoved > 0) parts.Add(unmoved == 1 ? "The other one has heard it before." : $"The other {unmoved} have heard it before.");
        return string.Join(" ", parts);
    }

    /// <summary>
    /// Says your piece, once. It is worth a point or two of mood either way, and which way depends
    /// on the man and on the week: the young need telling they are good enough, a professional
    /// hears a standard where anybody else hears a complaint, tearing into them only works on a
    /// squad built to take it and only when they have it coming, and saying nothing is safe until
    /// a bad run makes it look like having no answers (<see cref="Talks"/>).
    /// </summary>
    public TalkView TeamTalk(long fixtureId, string tone)
    {
        var c = Require();
        var club = TalkingTo(c, fixtureId);
        if (!Talks.All.Contains(tone)) throw new ArgumentException($"'{tone}' isn't something to say to them");
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_talk WHERE fixture_id = @fixtureId", new { fixtureId }) > 0)
            throw new InvalidOperationException("you have already spoken to them about this match");
        var (them, home) = YourFixture(c, club, fixtureId);
        var room = RoomFor(c, club, them, home);

        var squad = MatchdaySquad(club, c.Date);
        var now = MoraleOf(squad);
        var shares = SharesForTalk(club, YourSeason(c), squad.Select(p => p.Id).ToList());
        var next = new Dictionary<long, double>();
        var reactions = new List<TalkReaction>();
        foreach (var p in squad)
        {
            var who = PersonOf(p.Id);
            var morale = now.GetValueOrDefault(p.Id, Morale.Settled);
            var move = Talks.Reaction(tone, who, room, morale, shares.GetValueOrDefault(p.Id), JitterFor(c, fixtureId, p.Id));
            next[p.Id] = Morale.AfterWord(morale, who, move);
            reactions.Add(new TalkReaction(p.Id, p.Name, who.Read(), Talks.Took(move)));
        }
        WriteMorale(next);
        _conn.Execute("INSERT INTO career_talk (fixture_id, tone, said) VALUES (@fixtureId, @tone, @said)",
            new { fixtureId, tone, said = Iso(c.Date) });
        return new TalkView(fixtureId, tone, Talks.Title(tone),
            reactions.OrderBy(r => r.Took == "lifted" ? 0 : r.Took == "stung" ? 1 : 2).ThenBy(r => r.Player).ToList());
    }

    // ---- the country's dressing room ----

    /// <summary>
    /// Whose dressing room a match is: the country's for one of its matches — a qualifier, a
    /// tournament game, a friendly — and otherwise your club's.
    /// </summary>
    long TalkingTo(Row c, long fixtureId)
    {
        if (c.NationClubId is { } team && _conn.ExecuteScalar<long>(
                "SELECT count(*) FROM fixture WHERE id = @fixtureId AND (home_club_id = @team OR away_club_id = @team)",
                new { fixtureId, team }) > 0)
            return team;
        return AtWork(c);
    }

    /// <summary>What each man in the room feels now. A mood is the man's own, so a word in the country's camp goes back to his club with him.</summary>
    Dictionary<long, double> MoraleOf(IReadOnlyCollection<SquadPlayer> squad)
    {
        if (squad.Count == 0) return [];
        return _conn.Rows<(long Id, double Morale)>("SELECT player_id, morale FROM player_state WHERE player_id IN @ids",
                new { ids = squad.Select(p => p.Id).ToList() })
            .ToDictionary(r => r.Id, r => r.Morale);
    }

    /// <summary>
    /// The country's room: whether the other side is stronger, whether it is at home, how its last
    /// five went (qualifiers, tournaments and friendlies alike) and how far below its squad the
    /// ranking has it. A country ranked well under what its players are worth has it coming, as a
    /// club sitting below where its squad belongs in the table does.
    /// </summary>
    TalkRoom CountryRoomFor(Row c, long team, long them, bool home)
    {
        var underdog = BestXi(team, NationalSquadOn(team, c.Date)).Strength < BestXi(them, NationalSquadOn(them, c.Date)).Strength;
        var last = CountryResults(team).Take(FormMatches).ToList();
        var form = last.Count == 0 ? 0 : last.Average(r => r switch { 'W' => 1.0, 'D' => 0.0, _ => -1.0 });
        return new TalkRoom(underdog, home, form, CountryBehind(team));
    }

    /// <summary>The country's results, newest first: W, D or L.</summary>
    IEnumerable<char> CountryResults(long team) => NationFixtures()
        .Where(f => f.HomeGoals != null && f.AwayGoals != null)
        .OrderByDescending(f => f.Date, StringComparer.Ordinal).ThenByDescending(f => f.Id)
        .Select(f =>
        {
            var (ours, theirs) = f.HomeId == team ? (f.HomeGoals!.Value, f.AwayGoals!.Value) : (f.AwayGoals!.Value, f.HomeGoals!.Value);
            return ours > theirs ? 'W' : ours == theirs ? 'D' : 'L';
        });

    /// <summary>The country's form as the screen says it, newest first.</summary>
    string CountryForm(long team) => string.Concat(CountryResults(team).Take(FormMatches));

    /// <summary>
    /// How many places below its squad the ranking puts the country, among its own confederation
    /// and scaled to a league of twenty, so "three places too low" means what it means for a club.
    /// The squad is read the way the ratings were first seeded: the average of its best eleven.
    /// </summary>
    int CountryBehind(long team)
    {
        var rows = _conn.Rows<(long Team, double Points, double Level)>("""
            SELECT r.club_id, r.points, coalesce(s.level, 0) FROM career_nation_rating r
            JOIN club c ON c.id = r.club_id JOIN nation n ON n.id = c.nation_id
            LEFT JOIN (
                SELECT team, avg(level) AS level FROM (
                    SELECT c2.id AS team, p.level, row_number() OVER (PARTITION BY c2.id ORDER BY p.level DESC) AS rn
                    FROM club c2 JOIN player p ON p.nation_id = c2.nation_id
                    LEFT JOIN player_growth g ON g.player_id = p.id
                    WHERE c2.kind = @kind AND coalesce(g.retired, 0) = 0
                      AND c2.nation_id IN (SELECT id FROM nation WHERE confederation = (
                          SELECT n2.confederation FROM club c3 JOIN nation n2 ON n2.id = c3.nation_id WHERE c3.id = @team))
                ) WHERE rn <= 11 GROUP BY team
            ) s ON s.team = r.club_id
            WHERE n.confederation = (SELECT n2.confederation FROM club c3 JOIN nation n2 ON n2.id = c3.nation_id WHERE c3.id = @team)
            """, new { team, kind = FootballLifeModing.Domain.Schema.Schemas.ClubKindNation });
        if (rows.Count < 2 || rows.All(r => r.Team != team)) return 0;
        var ranked = rows.OrderByDescending(r => r.Points).Select(r => r.Team).ToList().IndexOf(team);
        var deserved = rows.OrderByDescending(r => r.Level).Select(r => r.Team).ToList().IndexOf(team);
        return (int)Math.Round((ranked - deserved) * 20.0 / rows.Count);
    }

    /// <summary>
    /// How much each man has played for the country lately: his minutes in its last few matches
    /// against all there were. Before it has played a few, nobody has been left out of anything.
    /// </summary>
    Dictionary<long, double> CountryShares(long team, IReadOnlyCollection<long> players)
    {
        var dates = _conn.Rows<string>(
            "SELECT DISTINCT date FROM career_national_cap WHERE club_id = @team ORDER BY date DESC LIMIT @n",
            new { team, n = RecentMatches }).ToList();
        if (dates.Count < MatchesBeforeItCounts) return players.ToDictionary(id => id, _ => 1.0);
        var minutes = _conn.Rows<(long Player, long Minutes)>("""
            SELECT player_id, sum(minutes) FROM career_national_cap
            WHERE club_id = @team AND date IN @dates AND player_id IN @players GROUP BY player_id
            """, new { team, dates, players = players.ToList() }).ToDictionary(r => r.Player, r => r.Minutes);
        return players.ToDictionary(id => id, id => Math.Min(1.0, minutes.GetValueOrDefault(id) / (90.0 * dates.Count)));
    }
}
