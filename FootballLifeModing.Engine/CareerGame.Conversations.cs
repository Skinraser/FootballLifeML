using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What is said to you, and what you say back (docs/conversations.md): the press, the board and your
// own players.
//
// A question comes out of something that actually happened — a defeat and who had the worst of it,
// a bid for one of your men, the wage bill, a player left out for a month — and the answers you are
// offered are the ones that situation allows. What an answer does is read off the people who hear
// it: the man you named and his temperament, the supporters and how often you have kept your word
// to them, the board and how much money there is. Nothing is a fixed number and nothing is shown
// as one: before you answer your assistant says what he thinks will happen, as well as he knows the
// people involved, and afterwards you are told who took it how.
//
// And what you say is held against you. A promise to the supporters, a finish you told the board
// to expect, a player you said was not for sale — each is written down with a day it falls due and
// judged on that day (CareerGame.Pledges), and keeping or breaking it is worth more than anything
// the answer bought you at the time.
public sealed partial class CareerGame
{
    /// <summary>A question put to you, open or answered.</summary>
    /// <param name="Who">The press, the board or a player (<see cref="Speaker"/>).</param>
    /// <param name="From">Who is asking, as a person: "The press", "The board", or the player's name.</param>
    /// <param name="Choices">What you can say, each with your assistant's read of it. Empty once answered.</param>
    /// <param name="Said">What you said, once you have said it.</param>
    /// <param name="Reactions">Who took it how, once you have said it.</param>
    /// <param name="Pledge">What you are now held to, if anything.</param>
    /// <param name="Lapsed">Never answered: they stopped waiting.</param>
    public sealed record ConversationView(long Id, string Date, string Who, string From, string Topic, string Question,
                                          string? About, long? AboutPlayerId, IReadOnlyList<ConversationChoiceView> Choices,
                                          string? Said, string? Printed, IReadOnlyList<string> Reactions, string? Pledge,
                                          bool Lapsed, string? Assistant, string? Quote = null, string? QuoteMade = null,
                                          long? FixtureId = null);

    /// <param name="Read">What your assistant thinks will come of it, in words.</param>
    public sealed record ConversationChoiceView(string Key, string Text, string Read);

    /// <summary>What has been put to you lately and what you are still held to.</summary>
    public sealed record ConversationsView(IReadOnlyList<ConversationView> Open, IReadOnlyList<ConversationView> Recent,
                                           IReadOnlyList<PledgeView> Pledges);

    /// <summary>Something you said that has a day by which it has to be true.</summary>
    /// <param name="To">Who you said it to (<see cref="Audience"/>).</param>
    public sealed record PledgeView(long Id, string To, string Detail, string Made, string Due, string Status);

    /// <summary>One thing you could say, and everything it would do.</summary>
    /// <param name="Printed">What the papers make of it, or how the meeting is minuted.</param>
    /// <param name="Holds">What it holds you to, as the end of a sentence: "beat Rivals on 12 Oct".</param>
    /// <param name="Then">Whatever else it sets in motion: a player listed, a budget moved, a promise made.</param>
    sealed record Choice(string Key, string Text, List<Effect> Effects, string Printed,
                         PledgeSpec? Pledge = null, string? Holds = null, Action<Row, DateOnly>? Then = null);

    /// <summary>What a choice writes down to be judged later (CareerGame.Pledges).</summary>
    sealed record PledgeSpec(string To, string Kind, string Detail, DateOnly Due, List<Effect> Kept, List<Effect> Broken,
                             long? PlayerId = null, long? ClubId = null, long? FixtureId = null,
                             long Target = 0, int Span = 0, int Season = 0);

    sealed record ConversationRow(long Id, string Date, string Who, string Topic, long ClubId, long? AboutPlayerId,
                                  long? AboutClubId, long? FixtureId, string Question, string? Facts, string? Answer,
                                  string? Answered, string? AnswerText, string? Printed, string? Reactions, string? Pledge, long Lapsed);

    const string ConversationColumns = """
        id AS Id, date AS Date, who AS Who, topic AS Topic, club_id AS ClubId, about_player_id AS AboutPlayerId,
        about_club_id AS AboutClubId, fixture_id AS FixtureId, question AS Question, facts AS Facts, answer AS Answer,
        answered AS Answered, answer_text AS AnswerText, printed AS Printed, reactions AS Reactions, pledge AS Pledge, lapsed AS Lapsed
        """;

    static readonly JsonSerializerOptions TalkJson = new(JsonSerializerDefaults.Web);

    /// <summary>How long each of them waits for an answer before giving up on you.</summary>
    static int WaitsFor(string who) => who switch { Speaker.Press => 7, Speaker.Board => 14, _ => 10 };

    // ---- being asked ----

    /// <summary>
    /// The week's questions, if the week gave anybody something to ask: a reporter at most once a
    /// week, the board at most once a month, one of your players at most once a fortnight. Run on a
    /// Monday with everything else weekly.
    /// </summary>
    internal void ConversationsFor(DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return;
        LapseConversations(c, d, club);
        if (!AskedWithin(Speaker.Press, d, 6)) PressAsks(c, d, club);
        if (!AskedWithin(Speaker.Board, d, 27)) BoardAsks(c, d, club);
        if (!AskedWithin(Speaker.Player, d, 13)) PlayerAsks(c, d, club);
    }

    bool AskedWithin(string who, DateOnly d, int days) =>
        _conn.ExecuteScalar<long>("SELECT count(*) FROM career_conversation WHERE who = @who AND date > @since",
            new { who, since = Iso(d.AddDays(-days)) }) > 0;

    /// <summary>
    /// Whether this has been asked lately — about this man or club, or, given nobody, about anybody —
    /// so nobody asks it three weeks running.
    /// </summary>
    bool AskedLately(string topic, long? about, DateOnly d, int days) =>
        _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_conversation
            WHERE topic = @topic AND date > @since
              AND (@about IS NULL OR coalesce(about_player_id, about_club_id, 0) = @about)
            """, new { topic, about, since = Iso(d.AddDays(-days)) }) > 0;

    /// <summary>Puts a question to you, and tells you so in the inbox.</summary>
    long Ask(Row c, DateOnly d, long club, string who, string topic, string question,
             long? player = null, long? aboutClub = null, long? fixture = null, Dictionary<string, long>? facts = null,
             string? importance = null)
    {
        var id = _conn.ExecuteScalar<long>("""
            INSERT INTO career_conversation (date, who, topic, club_id, about_player_id, about_club_id, fixture_id, question, facts)
            VALUES (@day, @who, @topic, @club, @player, @aboutClub, @fixture, @question, @facts)
            RETURNING id
            """, new { day = Iso(d), who, topic, club, player, aboutClub, fixture, question,
                       facts = facts == null ? null : JsonSerializer.Serialize(facts, TalkJson) });
        var from = FromOf(who, player);
        var subject = who switch
        {
            Speaker.Press => "The press want a word",
            Speaker.Board => "The board want a word",
            _ => $"{from} wants a word",
        };
        Send(d, who == Speaker.Player ? "dressing-room" : who == Speaker.Board ? "board" : "news", subject, question,
            player is { } p && who == Speaker.Player ? "player" : null, who == Speaker.Player ? player : null,
            // the board and the press stop the calendar, as a reporter always did; a player's word
            // waits in the inbox, or a squad would stop it every week
            importance ?? (who == Speaker.Player ? Importance.Normal : Importance.Stop), data: TalkCard(id));
        return id;
    }

    string FromOf(string who, long? player) => who switch
    {
        Speaker.Press => "The press",
        Speaker.Board => "The board",
        _ => player is { } p ? PlayerName(p) : "A player",
    };

    /// <summary>
    /// The questions nobody answered. A reporter shrugs and prints something without you; the
    /// board and a player who came to your door notice that you never got back to them.
    /// </summary>
    void LapseConversations(Row c, DateOnly d, long club)
    {
        var old = _conn.Rows<ConversationRow>($"""
            SELECT {ConversationColumns} FROM career_conversation WHERE answer IS NULL AND lapsed = 0
            """).Where(r => DateOnly.Parse(r.Date).AddDays(WaitsFor(r.Who)) <= d).ToList();
        foreach (var r in old)
        {
            var reactions = new List<string>();
            if (r.ClubId == club)
            {
                var silence = r.Who switch
                {
                    Speaker.Board => new List<Effect> { new(Audience.Board, -1, "it put a question to you and never heard back") },
                    Speaker.Player when r.AboutPlayerId is { } p && PlayerAt(p) == club =>
                        new List<Effect> { new(Audience.Player, -2, "he came to your door and you never got back to him", p) },
                    _ => new List<Effect>(),
                };
                reactions = ApplyEffects(c, d, club, silence, r.AboutPlayerId);
            }
            _conn.Execute("UPDATE career_conversation SET lapsed = 1, answered = @day, reactions = @reactions WHERE id = @id",
                new { id = r.Id, day = Iso(d), reactions = JsonSerializer.Serialize(reactions, TalkJson) });
        }
    }

    long? PlayerAt(long player) => _conn.ExecuteScalar<long?>("SELECT club_id FROM player WHERE id = @player", new { player });

    // ---- reading them ----

    /// <summary>What is open, the last few that are not, and every promise you are still held to.</summary>
    public ConversationsView Conversations()
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return new ConversationsView([], [], []);
        var rows = _conn.Rows<ConversationRow>($"""
            SELECT {ConversationColumns} FROM career_conversation ORDER BY id DESC LIMIT 12
            """);
        var open = rows.Where(r => r.Answer == null && r.Lapsed == 0 && r.ClubId == club).Select(r => ViewOf(c, club, r)).ToList();
        var recent = rows.Where(r => r.Answer != null || r.Lapsed != 0).Take(6).Select(r => ViewOf(c, club, r)).ToList();
        return new ConversationsView(open, recent, Pledges(club));
    }

    /// <summary>One question, as it stands now.</summary>
    public ConversationView? Conversation(long id)
    {
        var c = Current;
        if (c == null) return null;
        var row = _conn.Rows<ConversationRow>($"SELECT {ConversationColumns} FROM career_conversation WHERE id = @id", new { id })
            .FirstOrDefault();
        return row == null ? null : ViewOf(c, MyClub(c) ?? 0, row);
    }

    ConversationView ViewOf(Row c, long club, ConversationRow r)
    {
        var open = r.Answer == null && r.Lapsed == 0 && r.ClubId == club;
        var staff = open ? StaffAt(club) : null;
        var choices = open
            ? ChoicesFor(c, club, r).Select(ch => new ConversationChoiceView(ch.Key, ch.Text, Read(c, club, r, ch, staff!.Assistant))).ToList()
            : [];
        var about = r.AboutPlayerId is { } p ? PlayerName(p) : r.AboutClubId is { } cl ? ClubName(cl) : null;
        var quoted = r.Topic == PressTopics.StandBy ? QuotedIn(r.Id) : (null, null);
        return new ConversationView(r.Id, r.Date, r.Who, FromOf(r.Who, r.AboutPlayerId), r.Topic, r.Question, about, r.AboutPlayerId,
            choices, r.AnswerText, r.Printed,
            r.Reactions == null ? [] : JsonSerializer.Deserialize<List<string>>(r.Reactions, TalkJson) ?? [],
            r.Pledge, r.Lapsed != 0, open ? AssistantName(club) : null,
            // a stand-by question carries the line of yours it quotes (CareerGame.Press)
            quoted.Quote, quoted.Said, r.FixtureId);
    }

    string AssistantName(long club) =>
        _conn.ExecuteScalar<string?>("SELECT name FROM staff WHERE club_id = @club AND role = @role ORDER BY quality DESC LIMIT 1",
            new { club, role = StaffRole.Assistant }) ?? "Your assistant";

    /// <summary>What the inbox card carries: the question, and once it is answered, what came of it.</summary>
    object TalkCard(long id)
    {
        var r = _conn.Rows<ConversationRow>($"SELECT {ConversationColumns} FROM career_conversation WHERE id = @id", new { id }).First();
        return new
        {
            card = "talk", talkId = id, who = r.Who, from = FromOf(r.Who, r.AboutPlayerId), question = r.Question,
            about = r.AboutPlayerId is { } p ? PlayerName(p) : r.AboutClubId is { } cl ? ClubName(cl) : null,
            said = r.AnswerText, printed = r.Printed,
            reactions = r.Reactions == null ? [] : JsonSerializer.Deserialize<List<string>>(r.Reactions, TalkJson) ?? [],
            pledge = r.Pledge,
        };
    }

    // ---- answering ----

    /// <summary>Says it. Everybody who was listening hears it their own way, and some of it is held against you.</summary>
    public ConversationView Answer(long id, string key)
    {
        var c = Require();
        var club = AtWork(c);
        var r = _conn.Rows<ConversationRow>($"SELECT {ConversationColumns} FROM career_conversation WHERE id = @id", new { id })
                    .FirstOrDefault() ?? throw new KeyNotFoundException($"nobody asked you question {id}");
        if (r.Lapsed != 0) throw new InvalidOperationException("that one has gone; they stopped waiting for an answer");
        if (r.Answer != null) throw new InvalidOperationException("you have already answered that");
        if (r.ClubId != club) throw new InvalidOperationException("that was asked of you at another club");
        var choice = ChoicesFor(c, club, r).FirstOrDefault(ch => ch.Key == key)
                     ?? throw new ArgumentException($"'{key}' isn't one of the things you can say to that");

        var reactions = ApplyEffects(c, c.Date, club, choice.Effects, r.AboutPlayerId);
        choice.Then?.Invoke(c, c.Date);
        string? pledge = null;
        if (choice.Pledge is { } spec)
        {
            WritePledge(c, club, id, spec);
            pledge = $"{Capital(spec.Detail)}, by {Day(spec.Due)}.";
        }
        else if (choice.Holds != null) pledge = $"{Capital(choice.Holds)}.";

        _conn.Execute("""
            UPDATE career_conversation SET answer = @key, answered = @day, answer_text = @text, printed = @printed,
                                           reactions = @reactions, pledge = @pledge
            WHERE id = @id
            """, new { id, key, day = Iso(c.Date), text = choice.Text, printed = choice.Printed,
                       reactions = JsonSerializer.Serialize(reactions, TalkJson), pledge });
        // the card in the inbox is the question; once it is answered it says what came of it
        _conn.Execute("""
            UPDATE message SET data = @data WHERE data IS NOT NULL AND json_extract(data, '$.card') = 'talk'
              AND json_extract(data, '$.talkId') = @id
            """, new { id, data = JsonSerializer.Serialize(TalkCard(id), CardJson) });
        return Conversation(id)!;
    }

    /// <summary>
    /// Does what an answer does, to the people it does it to, and says how each of them took it.
    /// The squad is moved man by man — a word to the whole room lands on each according to what he
    /// is — and the men who took it hardest, or best, are named.
    /// </summary>
    /// <param name="named">The man the question was about, who gets his own reaction and is left out of the room's.</param>
    List<string> ApplyEffects(Row c, DateOnly d, long club, IEnumerable<Effect> effects, long? named)
    {
        var lines = new List<string>();
        foreach (var e in effects)
        {
            switch (e.Who)
            {
                case Audience.Fans:
                    if (Math.Abs(e.By) < 0.05) break;
                    SetConfidence(club, Fans.Clamp(Confidence(club) + e.By), d, "word", UpperFirst(e.Why));
                    lines.Add($"{Words.Who(e.Who)} {Words.Verb(e.By, false, true)} — {e.Why}.");
                    break;
                case Audience.Board:
                    if (Math.Abs(e.By) < 0.05) break;
                    BoardBy(d, (int)Math.Round(e.By, MidpointRounding.AwayFromZero), UpperFirst(e.Why), "what you said to the board");
                    lines.Add($"{Words.Who(e.Who)} {Words.Verb(e.By, false, false)} — {e.Why}.");
                    break;
                case Audience.Player when e.PlayerId is { } p:
                    if (PlayerAt(p) != club) break;
                    var was = _conn.ExecuteScalar<double?>("SELECT morale FROM player_state WHERE player_id = @p", new { p }) ?? Morale.Settled;
                    MoraleWord(p, e.By);
                    var now = _conn.ExecuteScalar<double?>("SELECT morale FROM player_state WHERE player_id = @p", new { p }) ?? was;
                    lines.Add($"{PlayerName(p)} {Words.Verb(now - was, false, false)} — {e.Why}.");
                    break;
                case Audience.Squad:
                    lines.AddRange(MoveRoom(club, d, e, named));
                    break;
            }
        }
        if (lines.Count == 0) lines.Add("Nobody made much of it either way.");
        return lines;
    }

    /// <summary>A word to the whole dressing room, felt man by man.</summary>
    List<string> MoveRoom(long club, DateOnly d, Effect e, long? named)
    {
        var moods = MoraleAt(club);
        var squad = Squad(club, d).Where(p => p.Id != named).ToList();
        if (squad.Count == 0) return [];
        var next = new Dictionary<long, double>();
        var moved = new List<(string Name, double By)>();
        foreach (var p in squad)
        {
            var who = PersonOf(p.Id);
            var was = moods.GetValueOrDefault(p.Id, Morale.Settled);
            var now = Morale.AfterWord(was, who, e.By * Words.Leaning(who, e.Lean));
            next[p.Id] = now;
            moved.Add((p.Name, now - was));
        }
        WriteMorale(next);
        var mean = moved.Average(m => m.By);
        var lines = new List<string>();
        var up = moved.Where(m => m.By >= 2.5).OrderByDescending(m => m.By).Select(m => m.Name).Take(3).ToList();
        var down = moved.Where(m => m.By <= -2.5).OrderBy(m => m.By).Select(m => m.Name).Take(3).ToList();
        lines.Add(up.Count > 0 && down.Count > 0
            ? $"It split the dressing room — {e.Why}."
            : $"{Words.Who(Audience.Squad)} {Words.Verb(mean, false, false)} — {e.Why}.");
        if (up.Count > 0) lines.Add($"Lifted most: {string.Join(", ", up)}.");
        if (down.Count > 0) lines.Add($"Took it worst: {string.Join(", ", down)}.");
        return lines;
    }

    // ---- what your assistant thinks ----

    /// <summary>
    /// Your assistant's read of an answer before you give it: the one or two things that will
    /// matter most, who will feel them and why, what it would hold you to, and how much your word
    /// is worth to the people you would be giving it to. A man who does not know the players well
    /// says so rather than guess how one of them will take it.
    /// </summary>
    string Read(Row c, long club, ConversationRow r, Choice ch, int assistant)
    {
        var knows = assistant >= Words.KnowsThePlayers;
        var squad = ch.Effects.Any(e => e.Who == Audience.Squad) ? Squad(club, c.Date).Where(p => p.Id != r.AboutPlayerId).ToList() : [];
        var weighed = new List<(double Size, string Text)>();
        foreach (var e in ch.Effects)
        {
            switch (e.Who)
            {
                case Audience.Player when e.PlayerId is { } p:
                {
                    var name = PlayerName(p);
                    if (e.Personal && !knows)
                    {
                        weighed.Add((3, $"I couldn't tell you how {name} would take it — I don't know him well enough yet"));
                        break;
                    }
                    var by = e.By * PersonOf(p).Swing;
                    var person = e.Personal ? $"{name} is {PersonOf(p).Read()}; he" : name;
                    weighed.Add((Math.Abs(by), $"{person} {Words.Verb(by, true, false)} — {e.Why}"));
                    break;
                }
                case Audience.Squad when squad.Count > 0:
                {
                    var each = squad.Select(p => e.By * Words.Leaning(PersonOf(p.Id), e.Lean) * PersonOf(p.Id).Swing).ToList();
                    var mean = each.Average();
                    var split = each.Count(x => x >= 2.5) > 0 && each.Count(x => x <= -2.5) > 0;
                    if (e.Lean != null && !knows)
                        weighed.Add((Math.Abs(mean) + 1, $"the dressing room would {(e.By >= 0 ? "probably take it well" : "probably not like it")} — {e.Why}, though some more than others"));
                    else if (split)
                        weighed.Add((Math.Max(Math.Abs(mean), 2.5), $"it would split the dressing room — {e.Why}"));
                    else
                        weighed.Add((Math.Abs(mean), $"the dressing room {Words.Verb(mean, true, true)} — {e.Why}"));
                    break;
                }
                case Audience.Fans or Audience.Board:
                    weighed.Add((Math.Abs(e.By), $"{LowerFirst(Words.Who(e.Who))} {Words.Verb(e.By, true, e.Who == Audience.Fans)} — {e.Why}"));
                    break;
            }
        }
        var top = weighed.Where(w => w.Size >= 1).OrderByDescending(w => w.Size).Take(2).Select(w => w.Text).ToList();
        var said = top.Count == 0 ? "Nobody would make much of it either way." : Capital(string.Join("; and ", top)) + ".";
        if (ch.Pledge is { } spec)
        {
            said += $" You would be held to it: {spec.Detail}, by {Day(spec.Due)}.";
            if (spec.To is Audience.Fans or Audience.Board)
            {
                var (kept, broken) = Record(spec.To);
                if (kept + broken > 0)
                    said += $" {Words.Who(spec.To)} have had your word before — kept {kept} time{(kept == 1 ? "" : "s")}, broken {broken}.";
            }
        }
        else if (ch.Holds != null) said += $" You would be held to it: {ch.Holds}.";
        return said;
    }

    // ---- small things ----

    /// <summary>How often you have kept your word to these people, and how often not.</summary>
    (int Kept, int Broken) Record(string audience)
    {
        var rows = _conn.Rows<(string Status, long N)>(
            "SELECT status, count(*) FROM career_pledge WHERE audience = @audience GROUP BY status", new { audience });
        return ((int)rows.Where(x => x.Status == PromiseStatus.Kept).Sum(x => x.N),
                (int)rows.Where(x => x.Status == PromiseStatus.Broken).Sum(x => x.N));
    }

    /// <summary>What your word is worth to these people now (<see cref="Words.Credit"/>).</summary>
    double CreditWith(string audience)
    {
        var (kept, broken) = Record(audience);
        return Words.Credit(kept, broken);
    }

    /// <summary>What your word is worth to one man: the promises you have made him.</summary>
    double CreditWithPlayer(long player)
    {
        var rows = _conn.Rows<(string Status, long N)>(
            "SELECT status, count(*) FROM career_promise WHERE player_id = @player GROUP BY status", new { player });
        return Words.Credit((int)rows.Where(x => x.Status == PromiseStatus.Kept).Sum(x => x.N),
                           (int)rows.Where(x => x.Status == PromiseStatus.Broken).Sum(x => x.N));
    }


    static string Day(DateOnly d) => d.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);

    Dictionary<string, long> FactsOf(ConversationRow r) =>
        r.Facts == null ? [] : JsonSerializer.Deserialize<Dictionary<string, long>>(r.Facts, TalkJson) ?? [];
}
