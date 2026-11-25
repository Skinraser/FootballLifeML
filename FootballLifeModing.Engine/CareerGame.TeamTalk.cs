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
    public sealed record TalkOption(string Tone, string Title, string What, int Lifted, int Unmoved, int Stung);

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
        var squad = Squad(club, c.Date);
        var underdog = BestXi(club, squad).Strength < BestXi(them, Squad(them, c.Date)).Strength;
        var last = _conn.Rows<(long Home, long Away, long Hg, long Ag)>("""
            SELECT home_club_id, away_club_id, home_goals, away_goals FROM fixture
            WHERE season = @season AND home_goals IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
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
    string FormLine(Row c, long club) => string.Concat(_conn.Rows<(long Home, long Away, long Hg, long Ag)>("""
        SELECT home_club_id, away_club_id, home_goals, away_goals FROM fixture
        WHERE season = @season AND home_goals IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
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
        var squad = Squad(club, at);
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
        MatchesPlayed(club, season) < MatchesBeforeItCounts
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
        var club = AtWork(c);
        var (them, home) = YourFixture(c, club, fixtureId);
        var room = RoomFor(c, club, them, home);
        var squad = MatchdaySquad(club, c.Date);
        var moods = MoraleAt(club);
        var shares = SharesForTalk(club, YourSeason(c), squad.Select(p => p.Id).ToList());

        var options = Talks.All.Select(tone =>
        {
            var took = squad.Select(p => Talks.Took(Talks.Reaction(tone, PersonOf(p.Id), room,
                moods.GetValueOrDefault(p.Id, Morale.Settled), shares.GetValueOrDefault(p.Id),
                JitterFor(c, fixtureId, p.Id)))).ToList();
            return new TalkOption(tone, Talks.Title(tone), Talks.What(tone),
                took.Count(t => t == "lifted"), took.Count(t => t == "unmoved"), took.Count(t => t == "stung"));
        }).ToList();

        return new TalkOptionsView(fixtureId, ClubName(them), room.Underdog, home, FormLine(c, club),
            squad.Count, options, TalkFor(fixtureId));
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
        var club = AtWork(c);
        if (!Talks.All.Contains(tone)) throw new ArgumentException($"'{tone}' isn't something to say to them");
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_talk WHERE fixture_id = @fixtureId", new { fixtureId }) > 0)
            throw new InvalidOperationException("you have already spoken to them about this match");
        var (them, home) = YourFixture(c, club, fixtureId);
        var room = RoomFor(c, club, them, home);

        var squad = MatchdaySquad(club, c.Date);
        var now = MoraleAt(club);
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
}
