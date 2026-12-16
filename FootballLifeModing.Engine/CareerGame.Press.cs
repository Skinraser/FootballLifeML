using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The press beyond the weekly question (docs/news-and-stories.md): a question after a match that
// gave them something to ask, your own words quoted back when the facts turn against them, and the
// paper printing what you said and what came of it. Every answer is one of the set ones; the line
// the paper prints is the one each answer already carries.
public sealed partial class CareerGame
{
    /// <summary>The topics the press add to the week's.</summary>
    public static class PressTopics
    {
        /// <summary>A promise of yours the facts have turned against: do you stand by it?</summary>
        public const string StandBy = "standby";

        /// <summary>A match with something to ask about that was not a defeat.</summary>
        public const string Result = "result";
    }

    /// <summary>A question asked straight after a match, in the facts; it can always be met with no comment.</summary>
    const string AfterMatchFact = "after";

    // ---- after the match ----

    /// <summary>
    /// The evening of a match of yours, if it gave the press something to ask: a defeat, a win over
    /// a stronger side, a red card, a record or a run, the game of the week. One a week at most
    /// (the press's weekly question counts), and it does not stop the calendar: it waits on the
    /// match report and in the inbox until it lapses.
    /// </summary>
    internal void AfterMatchQuestion(Row c, long fixtureId, long home, long away, int ours, int theirs, List<HistoryNote> notes)
    {
        var club = c.ClubId;
        var d = c.Date;
        if (AskedWithin(Speaker.Press, d, 3)) return;
        var them = home == club ? away : home;
        var red = _conn.ExecuteScalar<long>("SELECT count(*) FROM player_match WHERE fixture_id = @fixtureId AND club_id = @club AND red > 0",
            new { fixtureId, club });
        var gotw = GamesOfWeek().Contains(fixtureId);
        var stronger = ClubStrength(them) > ClubStrength(club) + 1.5;
        var news = notes.FirstOrDefault(n => n.News);
        var facts = new Dictionary<string, long> { ["ours"] = ours, ["theirs"] = theirs, ["red"] = red, [AfterMatchFact] = 1 };
        if (ours < theirs)
        {
            var worst = _conn.Rows<(long Player, double Rating)>("""
                SELECT player_id, rating FROM player_match
                WHERE fixture_id = @fixtureId AND club_id = @club AND started = 1 AND rating IS NOT NULL ORDER BY rating LIMIT 1
                """, new { fixtureId, club }).FirstOrDefault();
            if (worst.Player != 0 && worst.Rating < 6.2) facts["worst"] = worst.Player;
            Ask(c, d, club, Speaker.Press, Topics.Defeat, $"{ours}–{theirs} against {ClubName(them)}. What went wrong out there?",
                aboutClub: them, fixture: fixtureId, facts: facts, importance: Importance.Normal);
            return;
        }
        string? question =
            ours > theirs && stronger ? $"Not many gave you a chance against {ClubName(them)}. How did you do it?"
            : news != null ? $"{news.Text.TrimEnd('.')}. What does that mean to you?"
            : red > 0 ? $"{(ours > theirs ? "A win" : "A point")} with ten men against {ClubName(them)}. Where did that come from?"
            : gotw ? $"The game of the week, and {(ours > theirs ? "a win" : "a draw")} against {ClubName(them)}. Your verdict?"
            : null;
        if (question == null) return;
        facts["stronger"] = stronger ? 1 : 0;
        Ask(c, d, club, Speaker.Press, PressTopics.Result, question, aboutClub: them, fixture: fixtureId, facts: facts,
            importance: Importance.Normal);
    }

    /// <summary>The question the press put to you after a match, for its report.</summary>
    public ConversationView? PressAfter(long fixtureId)
    {
        var c = Current;
        if (c == null) return null;
        var id = _conn.ExecuteScalar<long?>("""
            SELECT id FROM career_conversation WHERE fixture_id = @fixtureId AND who = @press AND topic IN (@defeat, @result)
              AND json_extract(facts, '$.after') = 1 ORDER BY id DESC LIMIT 1
            """, new { fixtureId, press = Speaker.Press, defeat = Topics.Defeat, result = PressTopics.Result });
        return id is { } i ? Conversation(i) : null;
    }

    List<Choice> ResultChoices(Row c, long club, ConversationRow r, Dictionary<string, long> f)
    {
        var me = c.ManagerName;
        var them = r.AboutClubId is { } o ? ClubName(o) : "them";
        var won = f.GetValueOrDefault("ours") > f.GetValueOrDefault("theirs");
        var stronger = f.GetValueOrDefault("stronger") == 1;
        var list = new List<Choice>
        {
            new("credit", won ? "The players deserve all the credit." : "A point the players earned.",
                [new(Audience.Squad, 2.5, "being given the credit in public", Lean: Lean.Loyalty),
                 new(Audience.Fans, 0.5, "a manager who talks up their side")],
                $"“All credit to the players,” says {me}"),
            new("plan", "We had a plan and they stuck to it.",
                [new(Audience.Board, 1.5, "a manager who knows what he is doing"),
                 new(Audience.Squad, 1, "the professionals like being told the work paid off", Lean: Lean.Standard)],
                $"{me}: the plan worked"),
        };
        if (won)
            list.Add(new("more", stronger ? $"If we can beat {them}, we can beat anybody." : "There is more to come from this side.",
                [new(Audience.Fans, 3 * CreditWith(Audience.Fans), "a manager who lets them dream"),
                 new(Audience.Squad, 1.5, "the level-headed grow with it; the nervy feel the weight", Lean: Lean.Temper),
                 new(Audience.Board, -0.5, "it would rather nobody got carried away")],
                stronger ? $"“We can beat anybody,” says {me}" : $"“More to come,” promises {me}"));
        return list;
    }

    /// <summary>No comment: always there after a match, and nobody is pleased by it.</summary>
    Choice NoComment(Row c, long club) =>
        new("quiet", "No comment.",
            [Confidence(club) < 50
                ? new(Audience.Fans, -1.5, "they wanted to hear something from you")
                : new(Audience.Fans, -0.5, "it was not much of an answer")],
            $"{c.ManagerName} declines to comment");

    // ---- do you stand by it? ----

    /// <summary>
    /// Monday, before the week's questions: an open promise of yours that the facts have turned
    /// against is quoted back to you, once. A finish you said you would reach that is four places
    /// off with a third of the season left; a man you said was not for sale with a bid in for him.
    /// </summary>
    internal void StandByQuestions(DateOnly d)
    {
        var c = Current;
        if (c == null || MyClub(c) is not { } club) return;
        if (AskedWithin(Speaker.Press, d, 6)) return;
        var asked = _conn.Rows<long>("SELECT pledge_id FROM career_conversation WHERE pledge_id IS NOT NULL").ToHashSet();
        var open = _conn.Rows<(long Id, long Conversation, string Kind, long? Player, long Target, long Season, string Detail, string Made)>("""
            SELECT id, conversation_id, kind, player_id, target, season, detail, made FROM career_pledge
            WHERE status = 'open' AND club_id = @club AND conversation_id IS NOT NULL ORDER BY id
            """, new { club });
        foreach (var p in open.Where(p => !asked.Contains(p.Id)))
        {
            var printed = _conn.ExecuteScalar<string?>("SELECT printed FROM career_conversation WHERE id = @id", new { id = p.Conversation });
            if (printed == null) continue;
            string? now = null;
            if (p.Kind == PledgeKinds.Finish && TablePlace(club) is { } at)
            {
                var played = MatchesPlayed(club, p.Season);
                var total = Math.Max(1, (Table(c.CompetitionId).Count - 1) * 2);
                if (at >= p.Target + 4 && played * 3 >= total * 2) now = $"You are {Ordinal(at)} with {total - played} games left.";
            }
            else if (p.Kind == PledgeKinds.Keep && p.Player is { } man && PlayerAt(man) == club)
            {
                var bid = _conn.Rows<(long Buyer, long Fee)>(
                    "SELECT buyer_club_id, fee FROM transfer_offer WHERE player_id = @man AND status = 'pending' ORDER BY fee DESC LIMIT 1",
                    new { man }).FirstOrDefault();
                if (bid.Buyer != 0) now = $"{ClubName(bid.Buyer)} have bid €{Money(bid.Fee)} for {PlayerName(man)}.";
                else if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_saga WHERE player_id = @man AND closed IS NULL", new { man }) > 0)
                    now = $"{PlayerName(man)} is in the papers every week.";
            }
            if (now == null) continue;
            var said = DateOnly.Parse(p.Made).ToString("MMMM", System.Globalization.CultureInfo.InvariantCulture);
            var id = Ask(c, d, club, Speaker.Press, PressTopics.StandBy,
                $"In {said} you said: “{QuoteOf(p.Conversation)}”. {now} Do you stand by it?",
                player: p.Player, facts: new Dictionary<string, long> { ["pledge"] = p.Id });
            _conn.Execute("UPDATE career_conversation SET pledge_id = @pledge, quoted = @printed WHERE id = @id",
                new { id, pledge = p.Id, printed });
            return;
        }
    }

    /// <summary>What you said, word for word, in the question that made the promise.</summary>
    string QuoteOf(long conversation) =>
        (_conn.ExecuteScalar<string?>("SELECT answer_text FROM career_conversation WHERE id = @conversation", new { conversation }) ?? "").TrimEnd('.');

    List<Choice> StandByChoices(Row c, long club, ConversationRow r, Dictionary<string, long> f)
    {
        var me = c.ManagerName;
        var pledge = f.GetValueOrDefault("pledge");
        var p = _conn.Rows<(string Status, string OnBroken, string Detail, string Audience)>(
            "SELECT status, on_broken, detail, audience FROM career_pledge WHERE id = @pledge", new { pledge }).FirstOrDefault();
        if (p.Status != "open") return [NoComment(c, club)];
        var broken = JsonSerializer.Deserialize<List<Effect>>(p.OnBroken, TalkJson) ?? [];
        var halved = broken.Select(e => e with { By = Math.Round(e.By / 2, 1), Why = $"you went back on it: {e.Why}" }).ToList();
        return
        [
            new("stand", "I stand by every word.",
                [new(Audience.Fans, 2 * CreditWith(Audience.Fans), "a manager who does not back down"),
                 new(Audience.Squad, 1, "being backed in public", Lean: Lean.Loyalty)],
                $"“I stand by every word,” says {me}",
                Holds: $"{p.Detail}, with more riding on it now",
                Then: (_, _) => _conn.Execute("UPDATE career_pledge SET stakes = 1.5 WHERE id = @pledge", new { pledge })),
            new("back", "Things have changed. I got that one wrong.",
                [.. halved, new(Audience.Board, 0.5, "at least it is honest")],
                $"{me} goes back on his word",
                Then: (_, day) => _conn.Execute("UPDATE career_pledge SET status = 'withdrawn', judged = @day WHERE id = @pledge",
                    new { pledge, day = Iso(day) })),
            new("blame", "Injuries and bad luck have gone against us.",
                [new(Audience.Fans, -1, "it sounds like an excuse being got in early"),
                 new(Audience.Board, -1, "it does not want excuses")],
                $"{me} blames bad luck"),
        ];
    }

    /// <summary>For the view: the line of yours a stand-by question quotes, and when you said it.</summary>
    (string? Quote, string? Said) QuotedIn(long id)
    {
        var r = _conn.Rows<(string? Quoted, long? Pledge)>("SELECT quoted, pledge_id FROM career_conversation WHERE id = @id", new { id }).FirstOrDefault();
        if (r.Pledge is not { } pledge) return (null, null);
        var made = _conn.Rows<(long Conversation, string Made)>("SELECT conversation_id, made FROM career_pledge WHERE id = @pledge", new { pledge })
            .FirstOrDefault();
        return (made.Conversation != 0 ? QuoteOf(made.Conversation) : r.Quoted, made.Made);
    }

    // ---- what he said, in the paper ----

    /// <summary>
    /// The week's "what he said": a promise judged this week, quoted with what came of it; else the
    /// last thing you said to the press this week, with what it did.
    /// </summary>
    object? SaidForPaper(Row c, long club, DateOnly from, DateOnly to, DateOnly d)
    {
        var judged = _conn.Rows<(long Conversation, string Status, string Detail, string Made)>("""
            SELECT conversation_id, status, detail, made FROM career_pledge
            WHERE club_id = @club AND judged >= @from AND judged <= @to AND status IN ('kept', 'broken') AND conversation_id IS NOT NULL
            ORDER BY judged DESC LIMIT 1
            """, new { club, from = Iso(from), to = Iso(to) }).FirstOrDefault();
        if (judged.Conversation != 0 && QuoteOf(judged.Conversation) is { Length: > 0 } quote)
        {
            var when = DateOnly.Parse(judged.Made).ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture);
            return new
            {
                section = "said", quote, when = $"You, {when}",
                followed = judged.Status == "kept" ? $"You said you would {judged.Detail}. You did." : $"You said you would {judged.Detail}. You did not.",
                kept = judged.Status == "kept",
            };
        }
        var said = _conn.Rows<(string Text, string Printed, string Answered, string? Reactions)>("""
            SELECT answer_text, printed, answered, reactions FROM career_conversation
            WHERE club_id = @club AND who = @press AND answer IS NOT NULL AND answered >= @from AND answered <= @to
            ORDER BY answered DESC, id DESC LIMIT 1
            """, new { club, press = Speaker.Press, from = Iso(from), to = Iso(to) }).FirstOrDefault();
        if (said.Text == null) return null;
        var reactions = said.Reactions == null ? [] : JsonSerializer.Deserialize<List<string>>(said.Reactions, TalkJson) ?? [];
        return new
        {
            section = "said", quote = said.Text.TrimEnd('.'), headline = said.Printed,
            when = $"You, {DateOnly.Parse(said.Answered).ToString("d MMMM", System.Globalization.CultureInfo.InvariantCulture)}",
            followed = reactions.FirstOrDefault(), kept = (bool?)null,
        };
    }
}
