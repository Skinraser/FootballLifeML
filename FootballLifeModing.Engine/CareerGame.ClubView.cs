using System.Globalization;
using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// How one club sees you, in its own words (docs/manager-market.md, "Clubs watching you").
//
// A board's case for you is a sum (CareerGame.JobCase), but what it says about you is never the
// same at two clubs: Qarabağ remember the night your Dinamo Batumi knocked them out, Groningen know
// only what reached the Netherlands from Georgia and know it was Georgia, a German club has watched
// your Heidenheim twice a season. Everything here is read off what happened — the matches between
// your sides and theirs, how well their country and their continent know you, what they want from
// their next manager, how their own manager is doing — so the words change with the club, the
// country, the confederation and the season, and nothing is picked at random.
public sealed partial class CareerGame
{
    /// <summary>Something a club has seen of you: a tie, a season in their league, word from a neighbour.</summary>
    public sealed record SeenItem(string Title, string Detail, string Tone = "even");

    /// <summary>How a club reads you for its job: the verdict, what it likes and what holds it back.</summary>
    public sealed record ClubRead(string Fit, string FitTone, IReadOnlyList<string> Likes, IReadOnlyList<string> Worries)
    {
        /// <summary>The read in two or three sentences, for a line on a shortlist.</summary>
        public string Sentence =>
            $"{Fit}." + (Likes.Count > 0 ? $" They like that {string.Join("; and that ", Likes)}." : "")
                      + (Worries.Count > 0 ? $" What holds them back: {string.Join("; and ", Worries)}." : "");
    }

    /// <summary>
    /// What one screen asks over and over while it is built (the same spells, the same tables), kept
    /// only for that one build: set by the screen, dropped when it is done, so nothing goes stale.
    /// </summary>
    Dictionary<string, object>? _memo;

    T Memo<T>(string key, Func<T> make) where T : notnull
    {
        if (_memo == null) return make();
        if (_memo.TryGetValue(key, out var v)) return (T)v;
        var made = make();
        _memo[key] = made;
        return made;
    }

    static string JoinAnd(IReadOnlyList<string> xs) =>
        xs.Count <= 1 ? string.Join("", xs) : string.Join(", ", xs.Take(xs.Count - 1)) + " and " + xs[^1];

    // ---- what they have seen ----

    /// <summary>
    /// What a club has seen of you, the most telling first: ties between your sides and theirs,
    /// your seasons in its country, word from a neighbour or its continent, and the thing you are
    /// known for that it wants.
    /// </summary>
    internal List<SeenItem> SeenBy(Row c, ManagerCase me, long club, string need)
    {
        var seen = new List<SeenItem>();
        seen.AddRange(Meetings(c, club));

        var (nation, conf, countryName) = NationOfClub(club);
        var country = InSentenceCountry(countryName);
        var own = me.Fame.Country.GetValueOrDefault(nation);
        var level = FameLevel(own);
        if (level > 0 && FameWhy(me.Fame.Facts.GetValueOrDefault(nation), country) is { Length: > 0 } why)
            seen.Add(new($"{FameWords[level]} in {country}", why, level >= 3 ? "good" : "even"));
        else if (BestKnownNear(me.Fame, conf, nation) is { } near)
        {
            var (nearNation, nearPoints) = near;
            var nearName = Nation(nearNation).Name;
            var what = FameWhy(me.Fame.Facts.GetValueOrDefault(nearNation), nearName).TrimEnd('.');
            var weight = LeagueWeight(nearNation, club);
            seen.Add(new($"Word from {nearName}", (what.Length > 0 ? $"{what}. " : "")
                + (weight < -8 ? $"They know it was {nearName}: it counts for less than the same would here."
                   : weight > 8 ? $"Harder football than theirs, and they know it."
                   : $"Football much like their own, and they take it seriously."),
                FameLevel(nearPoints) >= 3 ? "even" : "mute"));
        }
        else if (me.Fame.WorldFacts.Count > 0)
            seen.Add(new("Known around the world", $"{Cap(string.Join("; ", me.Fame.WorldFacts.Distinct()))}. That reaches every continent.", "good"));
        else if (TravelFame(me.Fame) >= 0.4 && me.Fame.Country.MaxBy(x => x.Value * TravelShare(FootballOf(me.Fame, x.Key))).Key is var far and > 0)
            seen.Add(new($"Word from {InSentenceCountry(Nation(far).Name)}",
                $"{FameWhy(me.Fame.Facts.GetValueOrDefault(far), Nation(far).Name)} Football they watch from far away.", "even"));
        else if (me.Fame.Continent.GetValueOrDefault(conf) > 0.3)
            seen.Add(new($"Your nights in {ContinentName(conf)}",
                "Nobody near them has seen you work, but your continental campaigns reached them.", "mute"));
        else
            seen.Add(new("Only your name", $"Nothing you have done has been seen in {country} or near it: they read about you.", "mute"));

        return seen;
    }

    /// <summary>The country in the club's confederation that knows you best, when it is not the club's own.</summary>
    (long Nation, double Points)? BestKnownNear(Fame fame, long conf, long except)
    {
        // the neighbour whose word counts for most here: how well it knows you, weighed by its football against theirs
        var here = NationStanding(except);
        var best = fame.Country.Where(x => x.Key != except && conf != 0 && Nation(x.Key).Confederation == conf && FameLevel(x.Value) > 0)
            .OrderByDescending(x => x.Value * Math.Clamp(1 + (FootballOf(fame, x.Key) - here) / 25, 0.3, 1.5)).FirstOrDefault();
        return best.Key == 0 ? null : (best.Key, best.Value);
    }

    /// <summary>
    /// How much stronger your league in a country was than the club's own: the average size of
    /// the clubs in the last league you managed there against the clubs in its league.
    /// </summary>
    int LeagueWeight(long nation, long club)
    {
        var standings = ClubStandings();
        var mine = _conn.Rows<(long Competition, long Club)>(
                "SELECT s.competition_id, s.club_id FROM career_season s ORDER BY s.season DESC")
            .FirstOrDefault(x => NationOfClub(x.Club).Nation == nation).Competition;
        var theirs = _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club });
        double Avg(long? competition) => competition is { } id
            ? _conn.Rows<long>("SELECT id FROM club WHERE competition_id = @id AND kind = 0", new { id })
                .Select(x => (double)standings.GetValueOrDefault(x, 40)).DefaultIfEmpty(40).Average()
            : 40;
        return mine == 0 ? 0 : (int)Math.Round(Avg(mine) - Avg(theirs));
    }

    /// <summary>
    /// Every meeting between a side of yours, while it was yours, and this club: a continental tie
    /// they will not have forgotten, or the league games of a division you shared.
    /// </summary>
    List<SeenItem> Meetings(Row c, long club)
    {
        var items = new List<(string When, SeenItem Item)>();
        var spells = Memo("club-spells", () => _conn.Rows<(long Club, string Started, string? Ended)>(
            "SELECT club_id, started, ended FROM career_job WHERE kind = 'club'"));
        foreach (var (mine, from, ended) in spells)
        {
            if (mine == club) continue;
            var to = ended ?? Iso(c.Date);
            var yours = ClubName(mine);

            // continental ties, a stage at a time
            // every tie of that spell, read once per screen and looked through for this club
            var cont = Memo($"cont-{mine}-{from}", () => _conn.Rows<(long Edition, string Competition, string Stage, long Grp, long Home, long Away, long Hg, long Ag, string Date)>("""
                SELECT edition, competition, stage, grp, home_club_id, away_club_id, home_goals, away_goals, date
                FROM career_cont_match
                WHERE (home_club_id = @mine OR away_club_id = @mine)
                  AND home_goals IS NOT NULL AND date > @from AND date <= @to ORDER BY date
                """, new { mine, from, to })).Where(m => m.Home == club || m.Away == club).ToList();
            foreach (var tie in cont.GroupBy(x => (x.Edition, x.Competition, x.Stage)))
            {
                var def = ContinentalCompetitions().FirstOrDefault(x => x.Competition.Id == tie.Key.Competition).Competition;
                var name = def?.Name ?? "continental competition";
                var stage = def?.Stages.FirstOrDefault(s => s.Id == tie.Key.Stage)?.Name ?? "";
                var legs = tie.Select(m =>
                {
                    var home = m.Home == mine;
                    // a continental score is the whole match, extra time already in it
                    var f = (int)(home ? m.Hg : m.Ag);
                    var a = (int)(home ? m.Ag : m.Hg);
                    return (F: f, A: a, Home: home);
                }).ToList();
                var scores = string.Join(", ", legs.Select(l => $"{(l.F > l.A ? "won" : l.F < l.A ? "lost" : "drew")} {l.F}–{l.A} {(l.Home ? "at home" : "away")}"));
                var knockout = tie.All(m => m.Grp == 0) && !tie.Key.Stage.Contains("league", StringComparison.OrdinalIgnoreCase);
                var f = legs.Sum(l => l.F);
                var a = legs.Sum(l => l.A);
                var where = stage.Length > 0 ? $"{InSentence(stage)}, {tie.Key.Edition}" : $"{tie.Key.Edition}";
                var item = knockout && f > a
                    ? new SeenItem($"You knocked them out of the {name}", $"{yours}, {where}: {scores}. They have not forgotten it.", "good")
                    : knockout && f < a
                        ? new SeenItem($"They knocked your {yours} out of the {name}", $"{Cap(where)}: {scores}. They saw what you tried.", "even")
                        : new SeenItem($"Played your {yours} in the {name}", $"{Cap(where)}: {scores}.", f >= a ? "good" : "even");
                items.Add((tie.Max(m => m.Date), item));
            }

            // the league and cup games of a division you shared
            var games = Memo($"games-{mine}-{from}", () => _conn.Rows<(long Home, long Away, long Hg, long Ag, string? League, string Date)>($"""
                SELECT f.home_club_id, f.away_club_id, f.home_goals, f.away_goals, co.name, f.date FROM fixture f
                LEFT JOIN competition co ON co.id = f.competition_id
                WHERE (f.home_club_id = @mine OR f.away_club_id = @mine)
                  AND f.home_goals IS NOT NULL AND f.cont_match_id IS NULL AND f.international_id IS NULL AND {NotFriendly("f")}
                  AND f.date > @from AND f.date <= @to
                """, new { mine, from, to })).Where(g => g.Home == club || g.Away == club).ToList();
            if (games.Count > 0)
            {
                var results = games.Select(g =>
                {
                    var home = g.Home == mine;
                    var f = home ? g.Hg : g.Ag;
                    var a = home ? g.Ag : g.Hg;
                    return (Won: f > a, Lost: f < a, AwayWin: !home && f > a);
                }).ToList();
                int w = results.Count(r => r.Won), l = results.Count(r => r.Lost), d = results.Count - w - l;
                var league = games.Select(g => g.League).FirstOrDefault(x => x != null);
                var record = $"won {w}, drew {d}, lost {l}" + (league != null ? $" in the {league}" : "");
                var away = results.Any(r => r.AwayWin) ? " — and won at their place" : "";
                var title = games.Count == 1
                    ? w == 1 ? $"Your {yours} beat them" : l == 1 ? $"They beat your {yours}" : $"Drew with your {yours}"
                    : w > l ? $"Your {yours} had the better of them" : l > w ? $"They had the better of your {yours}" : $"Met your {yours} {Counted(games.Count)} times";
                items.Add((games.Max(g => g.Date), new SeenItem(title, $"{Cap(record)}{away}.", w > l ? "good" : w < l ? "even" : "even")));
            }
        }
        // they see you every week when you are in their league now
        if (Managing(c) && _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club }) is { } theirs
            && theirs == c.CompetitionId)
            items.Add((Iso(c.Date), new SeenItem("In their league", $"They watch your {ClubName(c.ClubId)} twice a season, and their scouts see the rest.", "even")));
        return items.OrderByDescending(x => x.When).Select(x => x.Item).Take(3).ToList();
    }

    // ---- what they want, and their own manager ----

    /// <summary>Where a club stands against its squad: this season once six games are played, last season before.</summary>
    (int Place, int Expected, string When, string? League)? ClubSituation(Row c, long club) =>
        Memo($"situation-{club}", () => new Box<(int Place, int Expected, string When, string? League)?>(ClubSituationNow(c, club))).Value;

    sealed record Box<T>(T Value);

    (int Place, int Expected, string When, string? League)? ClubSituationNow(Row c, long club)
    {
        if (_conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club }) is not { } competition) return null;
        foreach (var (season, when) in new[] { (c.SeasonYear, "this season"), (c.SeasonYear - 1, "last season") })
        {
            var table = Memo($"table-{competition}-{season}", () => Table(competition, season: season));
            var row = table.FirstOrDefault(r => r.ClubId == club);
            if (row is not { Played: >= 6 }) continue;
            var strengths = Memo($"strengths-{competition}-{season}", () => Strengths(table.Select(r => r.ClubId)));
            var expected = table.Select(r => r.ClubId).OrderByDescending(x => strengths.GetValueOrDefault(x))
                .Select((x, i) => (x, i)).First(x => x.x == club).i + 1;
            var league = _conn.ExecuteScalar<string?>("SELECT name FROM competition WHERE id = @competition", new { competition });
            return (row.Position, expected, when, league);
        }
        return null;
    }

    /// <summary>What a club wants next time, and why: its place against its squad, then its need.</summary>
    internal string WantsOf(Row c, long club, string need)
    {
        var situation = ClubSituation(c, club) is { } s
            ? $"{Cap(s.When)} {Ordinal(s.Place)} in the {s.League} with a squad built for {Ordinal(s.Expected)}. "
            : "";
        return situation + NeedWords(need).Wants;
    }

    /// <summary>How secure their own manager is: what decides whether the job ever comes open.</summary>
    internal string TheirManager(Row c, long club)
    {
        var since = _conn.ExecuteScalar<string?>("SELECT max(date) FROM career_manager_change WHERE club_id = @club", new { club });
        var arrived = since is { Length: >= 10 } ? OnDay(since) : (DateOnly?)null;
        if (arrived is { } a && c.Date.DayNumber - a.DayNumber < 120)
            return $"Their manager only came in in {a.ToString("MMMM", CultureInfo.InvariantCulture)}. The job will not open soon unless it goes badly wrong.";
        var tenure = arrived is { } t ? $" (in the job since {t.ToString("MMMM yyyy", CultureInfo.InvariantCulture)})" : "";
        if (ClubSituation(c, club) is not { } s)
            return $"Their manager{tenure} has nothing to answer for yet this season.";
        var below = s.Place - s.Expected;
        var patience = ClubPatience(c, club);
        return below >= patience - 1
            ? $"Their manager{tenure} is on thin ice: {Ordinal(s.Place)} {s.When} with a squad built for {Ordinal(s.Expected)}. If it goes on, the job opens."
            : below >= 2
                ? $"Their manager{tenure} is under some pressure: {Ordinal(s.Place)} {s.When}, below what his squad should do."
                : below <= -2
                    ? $"Their manager{tenure} is doing well: {Ordinal(s.Place)} {s.When} with a squad built for {Ordinal(s.Expected)}. You would be waiting a while."
                    : $"Their manager{tenure} is about where his squad should be. Nothing is pushing him out.";
    }

    // ---- how you fit ----

    static string NeedVerb(string need) => need switch
    {
        ClubNeeds.Survival => "stay up",
        ClubNeeds.Promotion => "go up",
        ClubNeeds.Honours => "win things",
        ClubNeeds.Build => "grow",
        ClubNeeds.Country => "do well at a tournament",
        _ => "stay where it belongs",
    };

    /// <summary>
    /// How a club reads you for its job, in its own terms: the reasons for and against, each tied
    /// to this club — its need, its country, its size, its meetings with you — and ordered by how
    /// much that club cares about each.
    /// </summary>
    internal ClubRead ReadFor(Row c, ManagerCase me, VacancyRow v, JobCase j)
    {
        var need = j.Need;
        var w = NeedTable[need];
        var (nation, conf, countryName) = NationOfClub(v.ClubId);
        var country = InSentenceCountry(countryName);
        var size = (int)v.Reputation;
        var likes = new List<(double W, string Text)>();
        var worries = new List<(double W, string Text)>();

        // what you are known for, against what they want and what they hold against a manager
        var wanted = WantedLabels(need);
        var earned = me.Labels.Where(l => wanted.ContainsKey(l.Key)).ToList();
        var fits = earned.Where(l => WorthAt(l.Size, size) >= 0.5).OrderByDescending(l => wanted[l.Key]).ToList();
        if (fits.Count == 0 && earned.Count > 0)
            worries.Add((w.Own, $"what you are known for ({string.Join(", ", earned.Take(3).Select(f => f.Title.ToLowerInvariant()))}) was done in a smaller football than theirs"));
        else if (fits.Count > 0)
            likes.Add((w.Own * 2, fits.Count == 1
                ? $"“{fits[0].Title}” is what a club that wants to {NeedVerb(need)} looks for ({Lower(fits[0].Why).TrimEnd('.')})"
                : $"you are known for what a club that wants to {NeedVerb(need)} looks for — {string.Join(", ", fits.Take(3).Select(f => f.Title.ToLowerInvariant()))}"));
        else if (v.Kind == "club")
            worries.Add((w.Own, $"nothing you have done says you can make a club {NeedVerb(need)}"));
        var patient = need is ClubNeeds.Build or ClubNeeds.Steady;
        foreach (var l in me.Labels.Where(l => l.Tone == "bad"))
        {
            if (l.Key.StartsWith("sacked-", StringComparison.Ordinal))
                worries.Add((w.Availability * 1.5, $"{l.Why.Split('.')[0].Replace(", ", " sacked you in ", StringComparison.Ordinal)}"
                    + (need == ClubNeeds.Survival ? ", and a club in trouble cannot afford a manager who gets sacked" : "")));
            else if (l.Key == "walked")
                worries.Add((patient ? 3 : 1.5, Lower(l.Why).TrimEnd('.').Replace("left ", "you left ", StringComparison.Ordinal)
                    + (patient ? ", and a club that wants a manager who stays remembers that" : "")));
            else if (l.Key == "moves")
                worries.Add((patient ? 2.5 : 1, $"you move on quickly: {Lower(l.Why).TrimEnd('.')}"));
            else if (l.Key == "short")
                worries.Add((w.Record * 2, $"your sides have fallen short of what was asked: {Lower(l.Why).TrimEnd('.')}"));
        }

        // a trophy the whole world watched
        if (me.Fame.WorldFacts.Count > 0)
            likes.Add((w.Reputation * 2.2, $"you {me.Fame.WorldFacts[^1]}"));

        // whether their country knows you, against how known a club this size wants its manager
        var name = NameFactor(me.Fame, v, size, MetYourSides(v.ClubId)).Points;
        var own = FameLevel(me.Fame.Country.GetValueOrDefault(nation));
        var near = BestKnownNear(me.Fame, conf, nation);
        if (name >= 2)
            likes.Add((w.Reputation * 2, own >= 3 ? $"{country} knows your work well" : own > 0 ? $"{country} has seen enough of you for a club their size"
                : near is { } n ? $"what you did in {Nation(n.Nation).Name} is enough for a club their size" : "your name carries far enough for a club their size"));
        else if (name <= -2)
            worries.Add((w.Reputation * 2, own == 0
                ? near is { } n
                    ? $"nobody in {country} has seen you work: they know you only from {Nation(n.Nation).Name}" + (size >= 70 ? $", and a club their size wants a name all of {country} knows" : "")
                    : $"nobody in {country} or near it has seen you work"
                : size >= 70 ? $"{country} knows you only a little, and a club their size wants a name the whole country knows"
                : $"{country} has seen too little of you yet"));

        // your side this season
        if (Managing(c))
        {
            var mine = ClubName(c.ClubId);
            var s = ClubSituation(c, c.ClubId);
            var now = s is { When: "this season" };
            if (now && s!.Value.Expected - s.Value.Place >= 2)
                likes.Add((w.Form * 2, $"your {mine} are {Ordinal(s.Value.Place)} with a squad built for {Ordinal(s.Value.Expected)}"));
            else if (now && s!.Value.Place - s.Value.Expected >= 2)
                worries.Add((w.Form * 2, $"your {mine} are {Ordinal(s.Value.Place)}, below what the squad should do"));
            else if (!now && c.BoardConfidence < 42)
                worries.Add((w.Form, $"{mine}'s board has doubts about you, and word gets round"));
            else if (!now && c.BoardConfidence > 65)
                likes.Add((w.Form, $"{mine}'s board is delighted with you"));
        }
        else
            (need == ClubNeeds.Survival ? likes : worries).Add(need == ClubNeeds.Survival
                ? (w.Availability * 2, "you could start tomorrow, when every week counts")
                : (w.Availability * 0.5, "you have been out of work a while"));

        // the last season you saw through, against what its board asked
        var last = Memo("last-asked", () => new Box<SeasonAsk?>(SeasonsWithAsks(c.Date).LastOrDefault(x => x.Left == null && x.Target != null))).Value;
        if (last is { Target: { } t })
        {
            var club = ClubName(last.Club);
            if (last.Position <= t - 2)
                likes.Add((w.Record * 1.5, $"you took {club} to {Ordinal((int)last.Position)} when {Ordinal((int)t)} was asked"));
            else if (last.Position > t)
                worries.Add((w.Record * 1.5, $"{club} finished {Ordinal((int)last.Position)} under you when {Ordinal((int)t)} was asked"));
        }

        // the step up, and knowing the ground
        var leap = size - me.StepFrom;
        if (StepPenalty(leap) < 0) worries.Add((w.Experience * 2, size > me.Biggest
            ? "they are a bigger club than any you have managed"
            : "your name has not caught up with the job you are in yet"));
        else if (leap <= 0 && size >= me.Biggest - 3 && w.Experience >= 1) likes.Add((w.Experience * 0.6, "you have managed a club this size before"));
        if (v.Kind == "club" && me.History.Countries.Contains(nation))
            likes.Add((1, $"you know {country}'s football from the inside"));

        // and what happened when your sides met
        foreach (var m in Meetings(c, v.ClubId).Where(m => m.Tone == "good").Take(1))
            likes.Add((1.2, Lower(m.Title)));

        var margin = j.Score + j.Taste - j.Bar;
        var (fit, tone) = margin >= 2 ? ("A good fit", "good")
            : margin >= -2 ? ("Worth a look", "even")
            : margin >= UrgencyAtClosing + 2 ? ("A long shot: they would come to you if their search dragged on", "even")
            : ("Not for them yet", "bad");
        return new ClubRead(fit, tone,
            likes.OrderByDescending(x => x.W).Select(x => x.Text).Distinct().Take(2).ToList(),
            worries.Where(x => x.W >= 1).OrderByDescending(x => x.W).Select(x => x.Text).Distinct().Take(2).ToList());
    }
}
