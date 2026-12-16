using System.Text.Json;
using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What you said that has to come true (docs/conversations.md). Every promise made to the supporters
// or the board in answer to a question is written down with the day it falls due, and judged on
// that day — or on the day the thing it was about is settled, a derby the evening it is played —
// whatever you have done since. Keeping your word is worth more than anything the answer bought you
// at the time, and breaking it costs more again, and it is remembered: the next promise you make
// those people is worth less (Words.Credit). A promise made to one of your players goes where the
// dressing room's promises have always gone (CareerGame.Promises).
public sealed partial class CareerGame
{
    public static class PledgeKinds
    {
        /// <summary>Win one match.</summary>
        public const string Win = "win";

        /// <summary>Take a number of points from the next league games.</summary>
        public const string Form = "form";

        /// <summary>Finish at or above a place in your league.</summary>
        public const string Finish = "finish";

        /// <summary>A player is still yours when the window shuts.</summary>
        public const string Keep = "keep";

        /// <summary>A player is gone when the window shuts.</summary>
        public const string Sell = "sell";

        /// <summary>The wage bill is within the wage budget by the day.</summary>
        public const string Wages = "wages";
    }

    sealed record PledgeRow(long Id, long ClubId, string Audience, string Kind, long? PlayerId, long? AboutClubId, long? FixtureId,
                            long Season, long Target, long Span, string Made, string Due, string Status, string Detail,
                            string OnKept, string OnBroken);

    const string PledgeColumns = """
        id AS Id, club_id AS ClubId, audience AS Audience, kind AS Kind, player_id AS PlayerId, about_club_id AS AboutClubId,
        fixture_id AS FixtureId, season AS Season, target AS Target, span AS Span, made AS Made, due AS Due, status AS Status,
        detail AS Detail, on_kept AS OnKept, on_broken AS OnBroken
        """;

    void WritePledge(Row c, long club, long conversation, PledgeSpec p) =>
        _conn.Execute("""
            INSERT INTO career_pledge (conversation_id, club_id, audience, kind, player_id, about_club_id, fixture_id, season,
                                       target, span, made, due, status, detail, on_kept, on_broken)
            VALUES (@conversation, @club, @to, @kind, @player, @about, @fixture, @season, @target, @span, @made, @due, 'open',
                    @detail, @kept, @broken)
            """, new
        {
            conversation, club, to = p.To, kind = p.Kind, player = p.PlayerId, about = p.ClubId, fixture = p.FixtureId,
            season = p.Season, target = p.Target, span = p.Span, made = Iso(c.Date), due = Iso(p.Due), detail = p.Detail,
            kept = JsonSerializer.Serialize(p.Kept, TalkJson), broken = JsonSerializer.Serialize(p.Broken, TalkJson),
        });

    /// <summary>What you are still held to at this club, and what became of the last few.</summary>
    List<PledgeView> Pledges(long club) =>
        _conn.Rows<PledgeRow>($"""
            SELECT {PledgeColumns} FROM career_pledge WHERE club_id = @club
            ORDER BY status = 'open' DESC, id DESC LIMIT 12
            """, new { club })
            .Select(p => new PledgeView(p.Id, p.Audience, p.Detail, p.Made, p.Due, p.Status))
            .ToList();

    /// <summary>
    /// Every promise that can be judged today. A match is judged once it is played, a run of games
    /// once that many have been played, a finish once the season is written up, and everything else
    /// on its day. A promise made at a club you have since left is void: there is nobody left there
    /// to hold you to it.
    /// </summary>
    internal void JudgePledges(DateOnly d)
    {
        var c = Current;
        if (c == null) return;
        var club = MyClub(c);
        var open = _conn.Rows<PledgeRow>($"SELECT {PledgeColumns} FROM career_pledge WHERE status = 'open'");
        foreach (var p in open)
        {
            if (p.ClubId != club)
            {
                _conn.Execute("UPDATE career_pledge SET status = 'void', judged = @day WHERE id = @id", new { id = p.Id, day = Iso(d) });
                continue;
            }
            if (Settle(c, d, p) is not { } judged) continue;
            var (kept, reactions) = judged;
            var to = p.Audience == Audience.Fans ? "the supporters" : "the board";
            Send(d, p.Audience == Audience.Board ? "board" : "news",
                kept ? $"You kept your word to {to}" : $"You broke your word to {to}",
                $"You said you would {p.Detail}. " + (kept ? "You did. " : "You did not. ") + string.Join(" ", reactions),
                importance: kept ? Importance.Stop : Importance.Alert,
                data: new { card = "pledge", to = p.Audience, detail = p.Detail, kept, made = p.Made, reactions,
                            // your words, as the papers printed them the day you said them
                            quote = PledgeQuote(p.Id) });
        }
    }

    /// <summary>Judges one promise if it can be judged today: writes the verdict and what it did.</summary>
    (bool Kept, List<string> Reactions)? Settle(Row c, DateOnly d, PledgeRow p)
    {
        if (Verdict(c, d, p) is not { } kept) return null;
        _conn.Execute("UPDATE career_pledge SET status = @status, judged = @day WHERE id = @id",
            new { id = p.Id, day = Iso(d), status = kept ? PromiseStatus.Kept : PromiseStatus.Broken });
        var effects = JsonSerializer.Deserialize<List<Effect>>(kept ? p.OnKept : p.OnBroken, TalkJson) ?? [];
        // a promise you stood by when it was quoted back to you counts for more either way (CareerGame.Press)
        var stakes = _conn.ExecuteScalar<double?>("SELECT stakes FROM career_pledge WHERE id = @id", new { id = p.Id }) ?? 1;
        if (stakes != 1) effects = effects.Select(e => e with { By = Math.Round(e.By * stakes, 1) }).ToList();
        return (kept, ApplyEffects(c, d, p.ClubId, effects, p.PlayerId));
    }

    /// <summary>What you are held to about where this season finishes, for the season's screen.</summary>
    public sealed record SeasonPledge(string To, string Detail, bool Kept, IReadOnlyList<string> Reactions);

    /// <summary>
    /// The promises about where you would finish, judged as the season is written up and shown on
    /// its screen rather than one popup each after it. The same words said twice are one line.
    /// </summary>
    internal List<SeasonPledge> SettleSeasonPledges(Row c, DateOnly d, long season)
    {
        var club = c.ClubId;
        var judged = new List<SeasonPledge>();
        foreach (var p in _conn.Rows<PledgeRow>($"""
                     SELECT {PledgeColumns} FROM career_pledge
                     WHERE status = 'open' AND kind = @kind AND season = @season AND club_id = @club ORDER BY id
                     """, new { kind = PledgeKinds.Finish, season, club }))
            if (Settle(c, d, p) is { } v)
                judged.Add(new SeasonPledge(p.Audience, p.Detail, v.Kept, v.Reactions));
        return judged.GroupBy(x => (x.To, x.Detail))
            .Select(g => g.First() with { Reactions = g.SelectMany(x => x.Reactions).Distinct().ToList() })
            .ToList();
    }

    /// <summary>Whether you are already held to finishing this high this season.</summary>
    internal bool HeldToFinish(long club, long season, long place) =>
        _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_pledge
            WHERE status = 'open' AND kind = @kind AND club_id = @club AND season = @season AND target <= @place
            """, new { kind = PledgeKinds.Finish, club, season, place }) > 0;

    /// <summary>Kept, broken, or not yet known.</summary>
    bool? Verdict(Row c, DateOnly d, PledgeRow p)
    {
        var due = DateOnly.Parse(p.Due);
        switch (p.Kind)
        {
            case PledgeKinds.Win when p.FixtureId is { } fixture:
            {
                var f = _conn.Rows<(long Home, long? Hg, long? Ag)>(
                    "SELECT home_club_id, home_goals, away_goals FROM fixture WHERE id = @fixture", new { fixture }).FirstOrDefault();
                // not played yet, or postponed: it waits for the match
                if (f.Hg is not { } hg || f.Ag is not { } ag) return null;
                return f.Home == p.ClubId ? hg > ag : ag > hg;
            }
            case PledgeKinds.Form:
            {
                var games = _conn.Rows<(long Home, long Hg, long Ag)>("""
                    SELECT home_club_id, home_goals, away_goals FROM fixture
                    WHERE competition_id = @competition AND home_goals IS NOT NULL AND date >= @made
                      AND (home_club_id = @club OR away_club_id = @club)
                    ORDER BY date LIMIT @span
                    """, new { competition = c.CompetitionId, made = p.Made, club = p.ClubId, span = p.Span });
                var points = games.Sum(g =>
                {
                    var (ours, theirs) = g.Home == p.ClubId ? (g.Hg, g.Ag) : (g.Ag, g.Hg);
                    return ours > theirs ? 3 : ours == theirs ? 1 : 0;
                });
                if (points >= p.Target) return true;
                // what cannot be reached any more is broken now rather than in five weeks
                if (points + 3 * (p.Span - games.Count) < p.Target) return false;
                return games.Count >= p.Span || d > due ? false : null;
            }
            case PledgeKinds.Finish:
            {
                var place = _conn.ExecuteScalar<long?>("SELECT position FROM career_season WHERE season = @season AND club_id = @club AND left_on IS NULL",
                    new { season = p.Season, club = p.ClubId });
                if (place is { } at) return at <= p.Target;
                return d > due ? (TablePlace(p.ClubId) is { } now ? now <= p.Target : false) : null;
            }
            case PledgeKinds.Keep when p.PlayerId is { } player:
                if (PlayerAt(player) != p.ClubId) return false;
                return d > due ? true : null;
            case PledgeKinds.Sell when p.PlayerId is { } player:
                if (PlayerAt(player) != p.ClubId) return true;
                return d > due ? false : null;
            case PledgeKinds.Wages:
            {
                if (d <= due) return null;
                var money = Finance(p.ClubId);
                return money.WageBill <= money.WageBudget;
            }
        }
        return d > due ? false : null;
    }

    /// <summary>What you said when you made a promise, word for word, for the verdict to quote back.</summary>
    string? PledgeQuote(long pledge) =>
        _conn.ExecuteScalar<string?>("""
            SELECT v.answer_text FROM career_pledge p JOIN career_conversation v ON v.id = p.conversation_id WHERE p.id = @pledge
            """, new { pledge });
}
