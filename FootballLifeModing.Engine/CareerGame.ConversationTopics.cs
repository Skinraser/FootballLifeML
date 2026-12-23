using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// What each of them asks about, and what you can say to it (docs/conversations.md). A question is
// asked from what the week actually held; the answers are built again whenever they are looked at,
// from the career as it is then, so what your assistant reads into one is what it does.
public sealed partial class CareerGame
{
    public static class Topics
    {
        public const string Derby = "derby", Defeat = "defeat", Rumour = "rumour", Crowd = "crowd", Table = "table",
                            Title = "title", Unhappy = "unhappy";

        public const string Books = "books", Budget = "budget", Target = "target";

        public const string Minutes = "minutes", Contract = "contract", Named = "named";
    }

    // ================================================================ the press

    void PressAsks(Row c, DateOnly d, long club)
    {
        var name = ClubName(club);
        // the derby, if one is coming this week
        var rival = RivalOf(club);
        if (rival is { } r && NextAgainst(club, r, d, 7) is { } derby && !AskedLately(Topics.Derby, r, d, 28))
        {
            Ask(c, d, club, Speaker.Press, Topics.Derby,
                $"{ClubName(r)} on {Day(derby.Date)}. What does this one mean to you?", aboutClub: r, fixture: derby.Id);
            return;
        }

        // a defeat in the last week
        var last = _conn.Rows<(long Id, long Home, long Away, long Hg, long Ag, string Date)>($"""
            SELECT id, home_club_id, away_club_id, home_goals, away_goals, date FROM fixture f
            WHERE home_goals IS NOT NULL AND (home_club_id = @club OR away_club_id = @club) AND date > @since AND {NotFriendly("f")}
            ORDER BY date DESC LIMIT 1
            """, new { club, since = Iso(d.AddDays(-7)) }).FirstOrDefault();
        if (last.Id != 0)
        {
            var home = last.Home == club;
            var (ours, theirs) = home ? (last.Hg, last.Ag) : (last.Ag, last.Hg);
            var them = home ? last.Away : last.Home;
            if (ours < theirs && !AskedLately(Topics.Defeat, null, d, 6))
            {
                var worst = _conn.Rows<(long Player, double Rating)>("""
                    SELECT player_id, rating FROM player_match
                    WHERE fixture_id = @f AND club_id = @club AND started = 1 AND rating IS NOT NULL ORDER BY rating LIMIT 1
                    """, new { f = last.Id, club }).FirstOrDefault();
                var red = _conn.ExecuteScalar<long>(
                    "SELECT count(*) FROM player_match WHERE fixture_id = @f AND club_id = @club AND red > 0", new { f = last.Id, club });
                var facts = new Dictionary<string, long> { ["ours"] = ours, ["theirs"] = theirs, ["red"] = red };
                if (worst.Player != 0 && worst.Rating < 6.2) facts["worst"] = worst.Player;
                Ask(c, d, club, Speaker.Press, Topics.Defeat,
                    $"{ours}–{theirs} against {ClubName(them)}. What went wrong out there?",
                    player: null, aboutClub: them, fixture: last.Id, facts: facts);
                return;
            }
        }

        // a bid, or a club that has made it known it wants one of yours
        // A bid is news whenever it comes; talk of a club wanting him is only news while a window is
        // open or about to be. Once you have answered about a man, the press take that as the answer:
        // not again while you are held to keeping him, not about the same club inside a year, and
        // talk of another club not inside four months.
        var nearWindow = SeasonCalendar.Window(d) != null || SeasonCalendar.Window(d.AddDays(14)) != null;
        var wanted = _conn.Rows<(long Player, long Buyer, long Bid)>("""
            SELECT o.player_id, o.buyer_club_id, 1 FROM transfer_offer o JOIN player p ON p.id = o.player_id
            WHERE o.status = 'pending' AND p.club_id = @club
            UNION ALL
            SELECT k.player_id, k.buyer_club_id, 1 FROM career_leak k JOIN player p ON p.id = k.player_id WHERE p.club_id = @club AND k.leaked > @lately
            UNION ALL
            SELECT s.player_id, s.suitor_id, 0 FROM career_suitor s JOIN player p ON p.id = s.player_id WHERE p.club_id = @club
            """, new { club, lately = Iso(d.AddDays(-14)) }).FirstOrDefault(w => (w.Bid == 1 || nearWindow) && !RumourAnswered(w.Player, w.Buyer, w.Bid == 1, d));
        if (wanted.Player != 0)
        {
            Ask(c, d, club, Speaker.Press, Topics.Rumour,
                $"{ClubName(wanted.Buyer)} are said to want {PlayerName(wanted.Player)}. Is he for sale?",
                player: wanted.Player, facts: new Dictionary<string, long> { ["buyer"] = wanted.Buyer });
            return;
        }

        // the supporters have turned. Only on a fresh grievance: with no match played since the
        // press last asked (a summer between seasons) their mood cannot have moved, so the
        // question would just be asked again about the same thing
        if (Confidence(club) < Fans.Restless && !AskedLately(Topics.Crowd, null, d, 28) && PlayedSinceAsked(Topics.Crowd, club))
        {
            Ask(c, d, club, Speaker.Press, Topics.Crowd,
                $"The {name} supporters have been getting at you. What do you say to them?");
            return;
        }

        // where the table has you against what the board asked
        var played = MatchesPlayed(club, YourSeason(c));
        var target = LeagueTarget(c);
        var place = TablePlace(club);
        // once you have said where you will finish, that is your answer until the season is out
        if (target is { } t && place is { } at && played >= 6 && at >= t + 2 && !AskedLately(Topics.Table, null, d, 35)
            && !HeldToFinish(club, YourSeason(c), t))
        {
            Ask(c, d, club, Speaker.Press, Topics.Table,
                $"You are {Ordinal(at)}, and the board asked for {Ordinal((int)t)}. Is this squad good enough?",
                facts: new Dictionary<string, long> { ["place"] = at, ["target"] = t });
            return;
        }

        // flying, and won the last one
        if (place is { } high && high <= 2 && played >= 8 && target is > 1 && last.Id != 0
            && (last.Home == club ? last.Hg > last.Ag : last.Ag > last.Hg) && !AskedLately(Topics.Title, null, d, 60)
            && !HeldToFinish(club, YourSeason(c), 1))
        {
            Ask(c, d, club, Speaker.Press, Topics.Title,
                $"{Ordinal(high)} after {played} games. Can {name} win the league?",
                facts: new Dictionary<string, long> { ["place"] = high });
            return;
        }

        // somebody in the squad has had enough
        var sulking = _conn.Rows<long>("""
            SELECT p.id FROM player p JOIN player_state s ON s.player_id = p.id
            WHERE p.club_id = @club AND s.morale < 35 ORDER BY s.morale
            """, new { club }).FirstOrDefault(p => !AskedLately(Topics.Unhappy, p, d, 28));
        if (sulking != 0)
            Ask(c, d, club, Speaker.Press, Topics.Unhappy,
                $"{PlayerName(sulking)} does not look a happy man. Is there a problem?", player: sulking);
    }

    /// <summary>Whether the club has played since the topic was last raised (or it never was).</summary>
    bool PlayedSinceAsked(string topic, long club) =>
        _conn.ExecuteScalar<string?>("SELECT max(date) FROM career_conversation WHERE topic = @topic AND club_id = @club",
            new { topic, club }) is not { } asked
        || _conn.ExecuteScalar<long>($"""
            SELECT count(*) FROM fixture f WHERE home_goals IS NOT NULL AND date > @asked
              AND (home_club_id = @club OR away_club_id = @club) AND {NotFriendly("f")}
            """, new { asked, club }) > 0;

    (long Id, DateOnly Date)? NextAgainst(long club, long other, DateOnly d, int days)
    {
        var f = _conn.Rows<(long Id, string Date)>($"""
            SELECT id, date FROM fixture f WHERE home_goals IS NULL AND date >= @today AND date <= @soon AND {NotFriendly("f")}
              AND ((home_club_id = @club AND away_club_id = @other) OR (home_club_id = @other AND away_club_id = @club))
            ORDER BY date LIMIT 1
            """, new { club, other, today = Iso(d), soon = Iso(d.AddDays(days)) }).FirstOrDefault();
        return f.Id == 0 ? null : (f.Id, DateOnly.Parse(f.Date));
    }

    /// <summary>The league place the board asked for this season, if it asked.</summary>
    long? LeagueTarget(Row c) => _conn.ExecuteScalar<long?>("""
        SELECT target FROM career_objective WHERE kind = 'league' AND season = @s AND club_id = @club
          AND outcome IS NULL ORDER BY id DESC LIMIT 1
        """, new { s = YourSeason(c), club = c.ClubId });

    // ================================================================ the board

    void BoardAsks(Row c, DateOnly d, long club)
    {
        var money = Finance(club);
        // the books: overspent, or paying more in wages than the board allowed
        if ((money.Balance < 0 || money.WageBill > money.WageBudget * 1.05) && !AskedLately(Topics.Books, null, d, 90))
        {
            var squad = Squad(club, d);
            var best = squad.OrderByDescending(p => p.Level).Take(11).Select(p => p.Id).ToHashSet();
            var dearest = squad.Where(p => !best.Contains(p.Id) && LoanOf(p.Id) == null)
                .Select(p => (p.Id, Wage: ContractOf(p.Id)?.Wage ?? 0))
                .OrderByDescending(x => x.Wage).FirstOrDefault();
            if (dearest.Id != 0 && dearest.Wage > 0)
            {
                Ask(c, d, club, Speaker.Board, Topics.Books,
                    money.Balance < 0
                        ? $"The club is €{Money(-money.Balance)} overdrawn. {PlayerName(dearest.Id)} costs us €{Money(dearest.Wage)} a week and is not in your first eleven. Will you sell him?"
                        : $"The wage bill is €{Money(money.WageBill - money.WageBudget)} a week over what we agreed. {PlayerName(dearest.Id)} costs us €{Money(dearest.Wage)} a week and is not in your first eleven. Will you sell him?",
                    player: dearest.Id, facts: new Dictionary<string, long> { ["wage"] = dearest.Wage });
                return;
            }
        }

        // far below what was asked, and the board is worried
        var target = LeagueTarget(c);
        var place = TablePlace(club);
        if (target is { } t && place is { } at && MatchesPlayed(club, YourSeason(c)) >= 8 && at >= t + 3
            && c.BoardConfidence < 50 && !AskedLately(Topics.Target, null, d, 120) && !HeldToFinish(club, YourSeason(c), t))
        {
            Ask(c, d, club, Speaker.Board, Topics.Target,
                $"We asked for {Ordinal((int)t)} and we are {Ordinal(at)}. Where are we going to finish?",
                facts: new Dictionary<string, long> { ["place"] = at, ["target"] = t });
            return;
        }

        // a window has just opened
        if (SeasonCalendar.WindowOpened(d) is { } opened && d.DayNumber - opened.DayNumber <= 21
            && !AskedLately(Topics.Budget, null, d, 60))
            AskForBudget(c, d, club);
    }

    void AskForBudget(Row c, DateOnly d, long club)
    {
        var money = Finance(club);
        Ask(c, d, club, Speaker.Board, Topics.Budget,
            $"You have €{Money(money.TransferBudget)} to spend. Is that enough, or do you need more?",
            facts: new Dictionary<string, long> { ["budget"] = money.TransferBudget, ["balance"] = money.Balance });
    }

    // ================================================================ your players

    void PlayerAsks(Row c, DateOnly d, long club)
    {
        var squad = Squad(club, d);
        if (squad.Count == 0) return;
        var asking = _conn.Rows<long>("SELECT player_id FROM career_request WHERE status = 'open'").ToHashSet();
        var promised = _conn.Rows<long>("SELECT player_id FROM career_promise WHERE status = 'open'").ToHashSet();
        var moods = MoraleAt(club);

        // left out: he comes to tell you before he asks to go
        if (MatchesPlayed(club, YourSeason(c)) >= MatchesBeforeItCounts)
        {
            var shares = PlayingShares(club, YourSeason(c), squad.Select(p => p.Id).ToList());
            var left = squad
                // a man out injured or banned knows why he is not playing
                .Where(p => p.Available && p.Out == null && !asking.Contains(p.Id) && !promised.Contains(p.Id))
                .Select(p => (p, Share: shares.GetValueOrDefault(p.Id), Expected: Morale.Expected(StatusOf(club, p.Id, d)),
                              Mood: moods.GetValueOrDefault(p.Id, Morale.Settled)))
                .Where(x => x.Expected >= 0.3 && x.Share < x.Expected * 0.6 && x.Mood < 48)
                .OrderBy(x => x.Mood)
                .FirstOrDefault(x => !AskedLately(Topics.Minutes, x.p.Id, d, 42));
            // one man left out at a time comes to the door, not the whole bench in turn
            if (left.p != null && !AskedLately(Topics.Minutes, null, d, 28))
            {
                Ask(c, d, club, Speaker.Player, Topics.Minutes,
                    left.Share < 0.05
                        ? "Boss, I've hardly kicked a ball this season. I didn't come here to watch. What's going on?"
                        : $"Boss, I've had {Math.Round(left.Share * 100)}% of the minutes this season. I didn't come here to watch. What's going on?",
                    player: left.p.Id);
                return;
            }
        }

        // a contract running down, and nobody has said anything
        var running = squad
            .Select(p => (p, Contract: ContractOf(p.Id)))
            .Where(x => x.Contract is { } k && k.Status is SquadStatus.Key or SquadStatus.Regular
                        && DateOnly.TryParse(k.Ends, out var ends) && ends.DayNumber - d.DayNumber is > 0 and <= 270
                        && !promised.Contains(x.p.Id) && !asking.Contains(x.p.Id)
                        // he knows where he is going when it ends (CareerGame.PreContracts)
                        && AgreedOf(x.p.Id) == null)
            .OrderBy(x => x.Contract!.Ends)
            .FirstOrDefault(x => !AskedLately(Topics.Contract, x.p.Id, d, 120));
        if (running.p != null)
            Ask(c, d, club, Speaker.Player, Topics.Contract,
                $"My contract runs out on {Day(DateOnly.Parse(running.Contract!.Ends))}. Where do I stand?",
                player: running.p.Id);
    }

    // ================================================================ the answers

    List<Choice> ChoicesFor(Row c, long club, ConversationRow r)
    {
        var f = FactsOf(r);
        // straight after a match there is always "no comment" (CareerGame.Press)
        if (f.GetValueOrDefault(AfterMatchFact) == 1)
            return [.. r.Topic == PressTopics.Result ? ResultChoices(c, club, r, f) : TopicChoices(c, club, r, f), NoComment(c, club)];
        if (r.Topic == PressTopics.StandBy) return StandByChoices(c, club, r, f);
        return TopicChoices(c, club, r, f);
    }

    List<Choice> TopicChoices(Row c, long club, ConversationRow r, Dictionary<string, long> f)
    {
        var me = c.ManagerName;
        var d = c.Date;
        switch (r.Topic)
        {
            case Topics.Derby when r.AboutClubId is { } rival && r.FixtureId is { } fixture:
            {
                var them = ClubName(rival);
                var date = _conn.ExecuteScalar<string?>("SELECT date FROM fixture WHERE id = @fixture", new { fixture }) is { } s
                    ? DateOnly.Parse(s) : d.AddDays(7);
                var restless = Confidence(club) < 50;
                return
                [
                    new("promise", $"We will beat {them}.",
                        [new(Audience.Fans, 5 * CreditWith(Audience.Fans), "a manager who promises them the derby"),
                         new(Audience.Squad, 1.5, "it puts the derby on their shoulders: the level-headed relish it, the nervy ones feel it", Lean: Lean.Temper)],
                        $"“We will beat them,” {me} promises",
                        new PledgeSpec(Audience.Fans, PledgeKinds.Win, $"beat {them}", date,
                            [new(Audience.Fans, 6, $"you said you would beat {them}, and you did"),
                             new(Audience.Squad, 2, "they delivered what you promised", Lean: Lean.Loyalty)],
                            [new(Audience.Fans, -10, $"you promised them {them} and did not deliver"),
                             new(Audience.Board, -2, "a promise made in public and broken in public")],
                            ClubId: rival, FixtureId: fixture)),
                    new("respect", $"{them} are a good side. We respect them.",
                        [restless
                            ? new(Audience.Fans, -3, "they want fire from a manager under pressure, not respect")
                            : new(Audience.Fans, -1, "they wanted a bit more fight in it"),
                         new(Audience.Board, 1, "a measured word before a heated week")],
                        $"{me} talks up {them}"),
                    new("another", "It is three points, like any other game.",
                        [new(Audience.Fans, -3, "nobody who buys a ticket thinks the derby is just another game"),
                         new(Audience.Squad, 2, "the pressure comes off them: a relief to the nervy, a let-down to the fiery", Lean: Lean.Temper)],
                        $"{me} plays down the derby"),
                ];
            }

            case Topics.Defeat:
            {
                var them = r.AboutClubId is { } o ? ClubName(o) : "them";
                var stronger = r.AboutClubId is { } opp && ClubStrength(opp) > ClubStrength(club) + 1;
                var board = (int)c.BoardConfidence;
                var choices = new List<Choice>
                {
                    new("shoulder", "That one is on me.",
                        [new(Audience.Squad, 3, "players back a manager who takes it on himself", Lean: Lean.Loyalty),
                         board < 40
                             ? new(Audience.Board, -3, "it sounds like a manager who has run out of answers")
                             : new(Audience.Board, -1.5, "it would rather hear what you will change"),
                         CreditWith(Audience.Fans) >= 1
                             ? new(Audience.Fans, 1.5, "they respect a manager who owns it")
                             : new(Audience.Fans, -0.5, "they have heard you say it before")],
                        $"“That one is on me,” says {me}"),
                };
                if (f.TryGetValue("worst", out var worst) && PlayerAt(worst) == club)
                {
                    var name = PlayerName(worst);
                    choices.Add(new("name", $"{name} has to do a lot better than that.",
                        [new(Audience.Player, Words.Named(PersonOf(worst)), "being named in public after a defeat", worst, Personal: true),
                         new(Audience.Squad, -1.5, "they close ranks around a team-mate hung out in public", Lean: Lean.Loyalty),
                         Confidence(club) < 50
                             ? new(Audience.Fans, 1.5, "they saw the same thing")
                             : new(Audience.Fans, -0.5, "they do not like seeing one of their own blamed")],
                        $"{me} singles out {name} after defeat",
                        Then: (cc, day) => NamedFollowUp(cc, day, club, worst)));
                }
                if (f.GetValueOrDefault("red") > 0)
                    choices.Add(new("referee", "Ten men for most of it. The decisions cost us.",
                        [new(Audience.Fans, 2, "they saw it the same way"),
                         new(Audience.Squad, 1, "a manager on their side"),
                         new(Audience.Board, -1, "it does not want excuses")],
                        $"{me} blames the officials"));
                choices.Add(stronger
                    ? new("better", $"{them} were the better side today.",
                        [new(Audience.Board, 1.5, $"a realistic word: {them} are stronger"),
                         Confidence(club) < 50
                             ? new(Audience.Fans, -2, "it sounds like accepting it")
                             : new(Audience.Fans, 0, "")],
                        $"{me}: {them} deserved it")
                    : new("standards", "That was not good enough from any of us.",
                        [new(Audience.Squad, 2.5, "a professional hears a standard; the rest hear a complaint", Lean: Lean.Standard),
                         new(Audience.Board, 2, $"it is what it wanted to hear after losing to {them}"),
                         new(Audience.Fans, 1, "they felt the same")],
                        $"“Not good enough,” says {me}"));
                choices.Add(new("nothing", "We move on to the next one.",
                    [Confidence(club) < 50
                        ? new(Audience.Fans, -1.5, "they wanted to hear something")
                        : new(Audience.Fans, -0.5, "it was not much of an answer")],
                    $"{me} gives little away"));
                return choices;
            }

            case Topics.Rumour when r.AboutPlayerId is { } p && PlayerAt(p) == club:
            {
                var name = PlayerName(p);
                var who = PersonOf(p);
                var buyer = f.GetValueOrDefault("buyer");
                var bigger = buyer != 0 && ClubStrength(buyer) > ClubStrength(club) + 2;
                var important = StatusOf(club, p, d) is SquadStatus.Key or SquadStatus.Regular;
                var due = NextWindowEnd(d);
                return
                [
                    new("keep", $"{name} is not for sale.",
                        [new(Audience.Player, Math.Round(4 * who.LoyaltyShare - (bigger ? 4.5 : 3) * who.AmbitionShare, 1),
                             bigger ? "being kept from a bigger club" : "being told he is wanted here", p, Personal: true),
                         new(Audience.Fans, (important ? 3 : 1) * CreditWith(Audience.Fans), "they want their best players kept")],
                        $"{me}: {name} is not for sale",
                        new PledgeSpec(Audience.Fans, PledgeKinds.Keep, $"keep {name} past the end of the window", due,
                            [new(Audience.Fans, 2, $"you said {name} would stay, and he has")],
                            [new(Audience.Fans, -8, $"you said {name} was not for sale"),
                             new(Audience.Squad, -2, "they saw what your word is worth")],
                            PlayerId: p)),
                    new("price", "Every player has a price.",
                        [new(Audience.Player, Math.Round(4 * who.AmbitionShare - 4 * who.LoyaltyShare, 1),
                             "hearing that he could go", p, Personal: true),
                         new(Audience.Fans, important ? -2 : -0.5, "it sounds like he is on his way"),
                         new(Audience.Board, 1, "it keeps the price up")],
                        $"{me} opens the door for {name}"),
                    new("nothing", "I don't talk about other clubs' interest.",
                        [new(Audience.Player, Math.Round(-1.5 * who.AmbitionShare, 1), "he wanted to know where he stands", p, Personal: true)],
                        $"{me} stays quiet on {name}"),
                ];
            }

            case Topics.Crowd:
            {
                var (rank, clubs) = RankInLeague(c, club);
                var points = (int)Math.Ceiling(Board.ExpectedPoints(rank, clubs) * 5);
                return
                [
                    new("judge", "Judge us on the next five games.",
                        [new(Audience.Fans, 4 * CreditWith(Audience.Fans), "a manager who asks to be judged")],
                        $"“Judge us on the next five,” says {me}",
                        new PledgeSpec(Audience.Fans, PledgeKinds.Form, $"take {points} points from the next five league games",
                            d.AddDays(60),
                            [new(Audience.Fans, 6, "you asked to be judged, and the results came"), new(Audience.Board, 2, "the run it wanted")],
                            [new(Audience.Fans, -8, "you asked them to judge you, and they have"), new(Audience.Board, -2, "another promise gone")],
                            Target: points, Span: 5)),
                    new("patience", "I ask for their patience.",
                        [CreditWith(Audience.Fans) >= 1
                            ? new(Audience.Fans, 1.5, "a fair thing to ask of them")
                            : new(Audience.Fans, -1.5, "they have been patient before and it got them nothing"),
                         new(Audience.Board, 1, "a calm word")],
                        $"{me} asks for patience"),
                    new("hit", "They should be getting behind the team.",
                        [new(Audience.Fans, -5, "being told off by the manager"),
                         new(Audience.Squad, 2, "a manager standing up for them", Lean: Lean.Loyalty),
                         new(Audience.Board, -2, "a row with the supporters is the last thing it needs")],
                        $"{me} hits back at the supporters"),
                ];
            }

            case Topics.Table:
            {
                var target = (int)f.GetValueOrDefault("target");
                var place = (int)f.GetValueOrDefault("place");
                var money = Finance(club);
                var tight = money.Balance < 0 || money.TransferBudget < money.WageBudget * 4;
                return
                [
                    new("back", "This squad is good enough.",
                        [new(Audience.Squad, 3, "being backed in public", Lean: Lean.Loyalty),
                         place - target >= 4 ? new(Audience.Board, -1, "it would rather hear what you will change") : new(Audience.Board, 0, ""),
                         Confidence(club) < 50 ? new(Audience.Fans, -1, "they can see the table") : new(Audience.Fans, 0, "")],
                        $"{me} backs his squad"),
                    new("signings", "We need to strengthen.",
                        [new(Audience.Squad, -2, "they hear that they are not good enough", Lean: Lean.Ambition),
                         new(Audience.Fans, 2, "they want new faces"),
                         tight
                             ? new(Audience.Board, -4, "there is no money, and now you have said so in public")
                             : new(Audience.Board, -1, "it would rather have been asked in private")],
                        $"{me} calls for new signings",
                        Then: (cc, day) => { if (!AskedLately(Topics.Budget, null, day, 28)) AskForBudget(cc, day, club); }),
                    new("target", $"We will finish {Ordinal(target)} or better.",
                        [new(Audience.Board, 2 * CreditWith(Audience.Board), "being told the target stands"),
                         new(Audience.Fans, 2 * CreditWith(Audience.Fans), "a manager who believes it")],
                        $"{me}: we will finish {Ordinal(target)}",
                        FinishPledge(c, Audience.Board, target, $"finish {Ordinal(target)} or better",
                            [new(Audience.Board, 4, $"you said {Ordinal(target)}, and you got there"), new(Audience.Fans, 2, "you did what you said")],
                            [new(Audience.Board, -6, $"you told the world you would finish {Ordinal(target)}"), new(Audience.Fans, -3, "another promise gone")])),
                ];
            }

            case Topics.Title:
                return
                [
                    new("claim", "Yes. We can win it.",
                        [new(Audience.Fans, 5 * CreditWith(Audience.Fans), "a manager who says out loud what they are dreaming"),
                         new(Audience.Squad, 2, "the level-headed grow with it; the nervy feel the weight", Lean: Lean.Temper),
                         new(Audience.Board, 1, "ambition, as long as it comes off")],
                        $"“We can win it,” says {me}",
                        FinishPledge(c, Audience.Fans, 1, "win the league",
                            [new(Audience.Fans, 8, "you said you would win it, and you did"), new(Audience.Board, 5, "a title")],
                            [new(Audience.Fans, -5, "you told them you would win it"), new(Audience.Board, -3, "a promise it read in the papers")])),
                    new("modest", "One game at a time.",
                        [new(Audience.Squad, 1.5, "it keeps their feet on the ground"),
                         new(Audience.Fans, -1, "they want to be allowed to dream"),
                         new(Audience.Board, 1, "no hostages to fortune")],
                        $"{me} keeps his feet on the ground"),
                ];

            case Topics.Unhappy when r.AboutPlayerId is { } p && PlayerAt(p) == club:
            {
                var name = PlayerName(p);
                return
                [
                    new("back", $"{name} is an important player for us.",
                        [new(Audience.Player, 6, "being backed in public", p)],
                        $"{me} backs {name}",
                        Holds: $"play {name} as much as a man of his standing expects",
                        Then: (cc, day) => MakePromise(cc, day, p, PromiseKinds.PlayingTime)),
                    new("private", "That stays in the dressing room.",
                        [new(Audience.Player, 1, "it was kept private", p),
                         new(Audience.Squad, 1, "what is said in there stays in there", Lean: Lean.Pro)],
                        $"{me} keeps it in house"),
                    new("earn", "He knows what he has to do.",
                        [new(Audience.Player, Words.Challenged(PersonOf(p)), "being told in public to earn it", p, Personal: true)],
                        $"{me}: {name} knows what he has to do"),
                ];
            }

            // ---------------------------------------------------------- the board

            case Topics.Books when r.AboutPlayerId is { } p && PlayerAt(p) == club:
            {
                var name = PlayerName(p);
                var target = LeagueTarget(c);
                var onTrack = target is { } t && TablePlace(club) is { } at && at <= t;
                var important = StatusOf(club, p, d) is SquadStatus.Key or SquadStatus.Regular;
                var due = NextWindowEnd(d);
                return
                [
                    new("sell", "Yes. He can go.",
                        [new(Audience.Board, 4, "the books come first"),
                         new(Audience.Player, Words.ShownTheDoor(PersonOf(p)), "learning the club wants his wages off the books", p, Personal: true),
                         new(Audience.Squad, -1, "they see a team-mate sold to pay the bills", Lean: Lean.Loyalty)],
                        $"You agree to sell {name}",
                        new PledgeSpec(Audience.Board, PledgeKinds.Sell, $"sell {name}", due,
                            [new(Audience.Board, 4, $"you said {name} would go, and he went")],
                            [new(Audience.Board, -8, $"you agreed to sell {name}, and he is still here")],
                            PlayerId: p),
                        Then: (_, _) => { try { ListForTransfer(p); } catch (InvalidOperationException) { } }),
                    new("needed", "He is part of my plans.",
                        [important && onTrack
                             ? new(Audience.Board, -1, "it accepts it while the results come")
                             : new(Audience.Board, -5, "it sees wages it cannot afford on the bench"),
                         new(Audience.Player, 3, "being fought for", p)],
                        $"You keep {name}"),
                    new("wages", "I will bring the wage bill down another way.",
                        [new(Audience.Board, 2 * CreditWith(Audience.Board), "it will take your word for it")],
                        "You promise the board a smaller wage bill",
                        new PledgeSpec(Audience.Board, PledgeKinds.Wages, "bring the wage bill within the budget", due,
                            [new(Audience.Board, 4, "you got the wage bill down, as you said")],
                            [new(Audience.Board, -7, "the wage bill is still over what it can pay")])),
                ];
            }

            case Topics.Budget:
            {
                var money = Finance(club);
                // what the board can give: some of what is in the bank beyond the budget, if it
                // trusts you with it
                var spare = money.Balance - money.TransferBudget;
                var grant = c.BoardConfidence >= 55 && spare > 0
                    ? Economy.Round(Math.Min(spare * 0.4, Math.Max(money.TransferBudget, money.WageBudget * 20) * 0.5))
                    : 0;
                var target = LeagueTarget(c);
                var better = target is { } t ? (int)Math.Max(1, t - 1) : 0;
                var choices = new List<Choice>
                {
                    new("enough", "It is enough.",
                        [new(Audience.Board, 3, "a manager who lives within his means")],
                        "You tell the board the budget is enough"),
                };
                choices.Add(grant > 0
                    ? new("more", "I need more.",
                        [new(Audience.Board, -1, $"it can find €{Money(grant)}, and it will expect it spent well")],
                        $"The board finds you €{Money(grant)} more",
                        better > 0
                            ? FinishPledge(c, Audience.Board, better, $"finish {Ordinal(better)} or better with the extra money",
                                [new(Audience.Board, 4, "the money was well spent")],
                                [new(Audience.Board, -6, "the money was spent and the table did not move")])
                            : null,
                        Then: (_, _) => _conn.Execute("UPDATE career_club SET transfer_budget = transfer_budget + @grant WHERE club_id = @club",
                            new { grant, club }))
                    : new("more", "I need more.",
                        [new(Audience.Board, -3, "it has nothing more to give, and you asked anyway")],
                        "The board turns down your request for more money"));
                if (money.TransferBudget > 0)
                {
                    var back = Economy.Round(money.TransferBudget * 0.3);
                    choices.Add(new("back", "Take some of it back for the books.",
                        [new(Audience.Board, 5, $"€{Money(back)} back in the bank eases the books"),
                         new(Audience.Squad, -1, "the ambitious want a club that spends", Lean: Lean.Ambition)],
                        $"You hand €{Money(back)} back to the board",
                        Then: (_, _) => _conn.Execute("UPDATE career_club SET transfer_budget = max(0, transfer_budget - @back) WHERE club_id = @club",
                            new { back, club })));
                }
                return choices;
            }

            case Topics.Target:
            {
                var target = (int)f.GetValueOrDefault("target");
                var place = (int)f.GetValueOrDefault("place");
                var lower = (int)Math.Round((target + place) / 2.0, MidpointRounding.AwayFromZero);
                return
                [
                    new("stand", $"Where you asked: {Ordinal(target)}.",
                        [new(Audience.Board, 2 * CreditWith(Audience.Board), "it wants to believe you")],
                        $"You tell the board {Ordinal(target)} is still on",
                        FinishPledge(c, Audience.Board, target, $"finish {Ordinal(target)} or better",
                            [new(Audience.Board, 5, "you said you would get there, and you did")],
                            [new(Audience.Board, -6, "you told us you would get there")])),
                    new("lower", $"{Ordinal(lower)} is realistic now.",
                        [new(Audience.Board, -(2 + (place - target) * 0.6), "lowering the bar with half a season to play"),
                         new(Audience.Squad, 1.5, "the pressure comes off: a relief to the nervy", Lean: Lean.Temper)],
                        $"The board lowers its sights to {Ordinal(lower)}",
                        Then: (cc, day) => LowerLeagueObjective(cc, day, lower)),
                    new("fight", "It is on me to turn it round.",
                        [new(Audience.Board, -1, "it hears resolve, but no answer"),
                         new(Audience.Squad, 2, "a manager who takes it on himself", Lean: Lean.Loyalty)],
                        "You tell the board you will turn it round"),
                ];
            }

            // ---------------------------------------------------------- your players

            case Topics.Minutes when r.AboutPlayerId is { } p && PlayerAt(p) == club:
            {
                var heard = _conn.ExecuteScalar<long>("""
                    SELECT count(*) FROM career_conversation WHERE topic = @topic AND about_player_id = @p AND answer = 'patience' AND id <> @id
                    """, new { topic = Topics.Minutes, p, id = r.Id }) > 0;
                return
                [
                    new("play", "You'll get your games.",
                        [new(Audience.Player, 5 * CreditWithPlayer(p), "your word that he will play", p)],
                        $"You promise {PlayerName(p)} games",
                        Holds: $"play {PlayerName(p)} as much as a man of his standing expects",
                        Then: (cc, day) => MakePromise(cc, day, p, PromiseKinds.PlayingTime)),
                    new("earn", "Show me in training.",
                        [new(Audience.Player, Words.Challenged(PersonOf(p)), "being told to earn it", p, Personal: true)],
                        $"You tell {PlayerName(p)} to earn it"),
                    new("patience", "Your chance will come.",
                        [heard
                            ? new(Audience.Player, -2, "he has heard that from you before", p)
                            : new(Audience.Player, 1.5, "something to hold on to", p)],
                        $"You ask {PlayerName(p)} to be patient"),
                    new("door", "You can look for another club.",
                        [new(Audience.Player, Words.ShownTheDoor(PersonOf(p)), "being told he can go", p, Personal: true)],
                        $"You put {PlayerName(p)} on the list",
                        Then: (_, _) => { try { ListForTransfer(p); } catch (InvalidOperationException) { } }),
                ];
            }

            case Topics.Contract when r.AboutPlayerId is { } p && PlayerAt(p) == club:
            {
                var who = PersonOf(p);
                return
                [
                    new("talks", "We'll sit down and sort it soon.",
                        [new(Audience.Player, 4 * CreditWithPlayer(p), "your word that a new deal is coming", p)],
                        $"You promise {PlayerName(p)} talks",
                        Holds: $"offer {PlayerName(p)} a new contract within {PromiseDays / 3 * 2} days",
                        Then: (cc, day) => MakePromise(cc, day, p, PromiseKinds.Contract)),
                    new("notnow", "Not right now. Let's see how the season goes.",
                        [new(Audience.Player, Math.Round(-2 - 4 * who.AmbitionShare + 2 * who.LoyaltyShare, 1), "being kept waiting", p, Personal: true)],
                        $"You keep {PlayerName(p)} waiting"),
                    new("plans", "You're not in my long-term plans.",
                        [new(Audience.Player, Words.ShownTheDoor(who), "being told there is no future for him here", p, Personal: true)],
                        $"You tell {PlayerName(p)} he has no future here",
                        Then: (_, _) => { try { ListForTransfer(p); } catch (InvalidOperationException) { } }),
                ];
            }

            case Topics.Named when r.AboutPlayerId is { } p && PlayerAt(p) == club:
            {
                var who = PersonOf(p);
                return
                [
                    new("stand", "I stand by what I said.",
                        [new(Audience.Player, Words.Challenged(who) - 2, "you did not back down", p, Personal: true),
                         new(Audience.Squad, 1, "a manager who does not back down", Lean: Lean.Pro)],
                        $"You stand by what you said about {PlayerName(p)}"),
                    new("sorry", "I was wrong to say it in public.",
                        [new(Audience.Player, 6, "an apology", p),
                         new(Audience.Squad, 1, "a manager big enough to say it", Lean: Lean.Loyalty)],
                        $"You apologise to {PlayerName(p)}"),
                    new("prove", "Then prove me wrong.",
                        [new(Audience.Player, Math.Round(10 * who.DeterminationShare - 5, 1), "a challenge", p, Personal: true)],
                        $"You challenge {PlayerName(p)}"),
                ];
            }
        }
        // the man it was about has gone, or the question no longer makes sense: all that is left is to let it pass
        return [new("pass", "Let it pass.", [], "Nothing was said")];
    }

    // ---- what the answers set in motion ----

    /// <summary>A man you named in public comes to your door.</summary>
    void NamedFollowUp(Row c, DateOnly d, long club, long player) =>
        Ask(c, d, club, Speaker.Player, Topics.Named,
            "You hung me out to dry in front of the press. Why?", player: player);

    /// <summary>A promise to one man, judged the way the dressing room's promises always were (CareerGame.Promises).</summary>
    void MakePromise(Row c, DateOnly d, long player, string kind)
    {
        if (_conn.ExecuteScalar<long>("SELECT count(*) FROM career_promise WHERE player_id = @player AND kind = @kind AND status = 'open'",
                new { player, kind }) > 0) return;
        var due = kind == PromiseKinds.Contract ? d.AddDays(PromiseDays / 3 * 2) : Due(d, kind);
        _conn.Execute("""
            INSERT INTO career_promise (player_id, kind, made, due, status, detail) VALUES (@player, @kind, @made, @due, 'open', @detail)
            """, new { player, kind, made = Iso(d), due = Iso(due), detail = PromiseDetail(kind) });
    }

    static string PromiseDetail(string kind) => kind switch
    {
        PromiseKinds.PlayingTime => "to play as much as his standing expects",
        PromiseKinds.Contract => "to offer him a new contract",
        _ => "to let him go in the next window",
    };

    PledgeSpec? FinishPledge(Row c, string to, int place, string detail, List<Effect> kept, List<Effect> broken)
    {
        var season = YourSeason(c);
        return new PledgeSpec(to, PledgeKinds.Finish, detail, SeasonCalendar.End(season), kept, broken,
            Target: place, Season: season);
    }

    /// <summary>The board takes a lower place as the season's objective; the old one is kept, superseded.</summary>
    void LowerLeagueObjective(Row c, DateOnly d, int place)
    {
        var league = _conn.Rows<ObjectiveRow>($"""
            SELECT {ObjectiveColumns} FROM career_objective WHERE kind = 'league' AND season = @s AND club_id = @club AND outcome IS NULL
            ORDER BY id DESC LIMIT 1
            """, new { s = YourSeason(c), club = c.ClubId }).FirstOrDefault();
        if (league == null || place <= league.Target) return;
        var text = $"Finish {Ordinal(place)} or better";
        var reason = $"You told the board {Ordinal((int)league.Target)} was out of reach, and it agreed to {Ordinal(place)}.";
        _conn.Execute($"UPDATE career_objective SET outcome = '{ObjectiveOutcomes.Superseded}', closed_on = @on WHERE id = @id",
            new { id = league.Id, on = Iso(d) });
        Objective(c, d, (int)league.Season, ObjectiveKinds.League, league.Competition, league.Name, place, text, reason, reason);
    }

    /// <summary>Where your club ranks by strength in your league, and how many are in it.</summary>
    (int Rank, int Clubs) RankInLeague(Row c, long club)
    {
        var table = Table(c.CompetitionId);
        var ranks = RankByStrength(table.Select(t => t.ClubId).ToList());
        return (ranks.GetValueOrDefault(club, table.Count), Math.Max(1, table.Count));
    }

    /// <summary>The last day of the window open today, or of the next one to open.</summary>
    /// <summary>Whether the press already have your answer about this man and this club.</summary>
    bool RumourAnswered(long player, long buyer, bool bid, DateOnly d) =>
        _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_pledge WHERE player_id = @player AND kind = @keep AND status = 'open'
            """, new { player, keep = PledgeKinds.Keep }) > 0
        || _conn.ExecuteScalar<long>("""
            SELECT count(*) FROM career_conversation
            WHERE topic = @topic AND about_player_id = @player
              AND (date > @year AND json_extract(facts, '$.buyer') = @buyer OR @bid = 0 AND date > @months)
            """, new { topic = Topics.Rumour, player, buyer, bid = bid ? 1 : 0,
                       year = Iso(d.AddDays(-365)), months = Iso(d.AddDays(-120)) }) > 0;

    static DateOnly NextWindowEnd(DateOnly d)
    {
        for (var day = d; day <= d.AddDays(400); day = day.AddDays(1))
            if (SeasonCalendar.WindowEnds(day) is { } end) return end;
        return d.AddDays(90);
    }
}
