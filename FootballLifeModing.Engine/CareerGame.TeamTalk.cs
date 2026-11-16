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
    public sealed record TalkOptionsView(long FixtureId, string Opponent, bool Underdog, bool Home, string Form,
                                         IReadOnlyList<TalkOption> Options, TalkView? Said);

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
            """, new { season = c.Season, club, n = FormMatches }).ToList();
        // +1 having won the lot, -1 having lost it; a draw is worth nothing either way
        var form = last.Count == 0 ? 0 : last.Average(m =>
        {
            var (ours, theirs) = m.Home == club ? (m.Hg, m.Ag) : (m.Ag, m.Hg);
            return ours > theirs ? 1.0 : ours == theirs ? 0.0 : -1.0;
        });
        return new TalkRoom(underdog, home, form);
    }

    /// <summary>Form as the screen says it: "WWDLW", newest first, or nothing at all before a ball is kicked.</summary>
    string FormLine(Row c, long club) => string.Concat(_conn.Rows<(long Home, long Away, long Hg, long Ag)>("""
        SELECT home_club_id, away_club_id, home_goals, away_goals FROM fixture
        WHERE season = @season AND home_goals IS NOT NULL AND (home_club_id = @club OR away_club_id = @club)
        ORDER BY date DESC, id DESC LIMIT @n
        """, new { season = c.Season, club, n = FormMatches })
        .Select(m =>
        {
            var (ours, theirs) = m.Home == club ? (m.Hg, m.Ag) : (m.Ag, m.Hg);
            return ours > theirs ? 'W' : ours == theirs ? 'D' : 'L';
        }));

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
        var squad = Squad(club, c.Date).Where(p => p.Available).ToList();
        var moods = MoraleAt(club);
        var shares = PlayingShares(club, c.Season, squad.Select(p => p.Id).ToList());

        var options = Talks.All.Select(tone =>
        {
            var took = squad.Select(p => Talks.Took(Talks.Reaction(tone, PersonOf(p.Id), room,
                moods.GetValueOrDefault(p.Id, Morale.Settled), shares.GetValueOrDefault(p.Id),
                JitterFor(c, fixtureId, p.Id)))).ToList();
            return new TalkOption(tone, Talks.Title(tone), Talks.What(tone),
                took.Count(t => t == "lifted"), took.Count(t => t == "unmoved"), took.Count(t => t == "stung"));
        }).ToList();

        return new TalkOptionsView(fixtureId, ClubName(them), room.Underdog, home, FormLine(c, club), options, TalkFor(fixtureId));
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

        var squad = Squad(club, c.Date).Where(p => p.Available).ToList();
        var now = MoraleAt(club);
        var shares = PlayingShares(club, c.Season, squad.Select(p => p.Id).ToList());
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
