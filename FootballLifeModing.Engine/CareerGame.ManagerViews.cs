using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The managers as the screens show them (docs/managers.md, "On the screens"): the dugout on a
// club's page and on match day, a manager's own page, and the World's list of them. Everything is
// read off what the career kept — his spells, the tables, the cups won, the matches against you.
public sealed partial class CareerGame
{
    // ---- the dugout ----

    /// <summary>
    /// A club's manager as a screen shows him, or nothing at all for your own club or country: there
    /// the side is set up the way you set it up, and the dugout is yours. A club between managers
    /// still has a style — the last man's, which the caretaker keeps — but no man.
    /// </summary>
    public DugoutView? ManagerOf(long clubId)
    {
        if (Current is { } c && (MyClub(c) == clubId || c.NationClubId == clubId)) return null;
        var style = StyleOf(clubId);
        var bare = new DugoutView(style.Name, style.How, ShapeOf(clubId), Of(style.Plan).Describe(), Read: HowToPlay(style.Name));
        if (Current == null || ManagerAt(clubId) is not { } m) return bare;
        var day = Current.Date;
        var spell = _conn.Rows<(string Started, long Id)>(
            "SELECT started, id FROM career_manager_spell WHERE manager_id = @id AND club_id = @clubId AND ended IS NULL",
            new { id = m.Id, clubId }).FirstOrDefault();
        var since = spell.Started ?? m.Since;
        var against = Against(m.Id);
        var (board, tone) = BoardWord(clubId);
        return bare with
        {
            ManagerId = m.Id, Name = m.Name, NationId = m.NationId, Nation = NationName(m.NationId), Age = m.AgeIn(day.Year),
            ExPlayer = m.PlayerId != null, Was = WasA(m.PlayerId), Since = since,
            TitlesHere = since == null ? 0 : Titles(clubId, since, null).Count,
            Board = board, BoardTone = tone, Against = against.Record, LastTime = against.Last,
            Record = since == null ? null : RecordOf(clubId, since, null),
        };
    }

    string? NationName(long? nation) => nation is { } n ? _conn.ExecuteScalar<string?>("SELECT name FROM nation WHERE id = @n", new { n }) : null;

    /// <summary>"was a centre-back": what a former player played, for the line under his name.</summary>
    string? WasA(long? player)
    {
        if (player is not { } id) return null;
        var position = _conn.ExecuteScalar<long?>("SELECT registered_position FROM player WHERE id = @id", new { id });
        return position is { } p && p >= 0 && p < Positions.Names.Length ? $"was a {Positions.Names[p]}" : "a former player";
    }

    /// <summary>What your staff say about playing against each style: one line, the space it leaves.</summary>
    static string HowToPlay(string style) => style switch
    {
        "Possession" => "Presses high and holds a high line: the space is in behind. He keeps his shape when he's ahead.",
        "Gegenpress" => "Comes at you from the first whistle and tires late: keep the ball early, and the last twenty minutes are yours.",
        "Counter-attack" => "Sits deep and breaks fast: don't commit men forward without cover, and he has little to offer if you score first.",
        "Low block" => "Five at the back and nothing through the middle: go wide and be patient, set pieces count.",
        "Direct" => "Long balls and second balls: win the first header and the midfield is yours.",
        "Wing play" => "Everything goes wide: double up on the wingers and the crosses dry up.",
        "Youth project" => "Young and quick, and naive with it: slow the game down and make them think.",
        _ => "No fixed way of playing: he picks his best eleven and adapts to you.",
    };

    /// <summary>
    /// What the board makes of him, in a word: read off where the side stands against where its
    /// squad should have it, held against what that board stands — the same sum that decides
    /// whether it sacks him.
    /// </summary>
    (string? Word, string? Tone) BoardWord(long club)
    {
        if (Current is not { } c) return (null, null);
        var run = ClubRunsToday().FirstOrDefault(r => r.Club == club);
        if (run == null) return ("settled", "even");
        var patience = ClubPatience(c, club);
        return run.Behind switch
        {
            <= -3 => ("delighted with him", "good"),
            <= 0 => ("fully behind him", "good"),
            var b when b < patience / 2.0 => ("watching closely", "even"),
            var b when b < patience => ("losing patience", "warn"),
            _ => ("on thin ice", "bad"),
        };
    }

    List<ClubRun>? _runsToday;
    string? _runsDay;

    /// <summary>The world's clubs against their squads, read once a day for the screens.</summary>
    List<ClubRun> ClubRunsToday()
    {
        var c = Require();
        if (_runsToday != null && _runsDay == c.GameDate) return _runsToday;
        _runsDay = c.GameDate;
        return _runsToday = ClubRuns((int)c.Season);
    }

    // ---- results ----

    /// <summary>Every finished match of a club between two days, from the leagues and cups, the continental nights and a country's friendlies.</summary>
    List<(string Date, long Home, long Away, long HomeGoals, long AwayGoals, string Competition)> MatchesOf(long club, string from, string? to) =>
        _conn.Rows<(string Date, long Home, long Away, long HomeGoals, long AwayGoals, string Competition)>($"""
            SELECT f.date, f.home_club_id, f.away_club_id, f.home_goals, f.away_goals, coalesce(co.name, f.cup, 'League')
            FROM fixture f LEFT JOIN competition co ON co.id = f.competition_id
            WHERE (f.home_club_id = @club OR f.away_club_id = @club) AND f.home_goals IS NOT NULL
              AND f.date >= @from AND (@to IS NULL OR f.date <= @to) AND ({NotFriendly("f")} OR f.international_id IS NOT NULL)
            UNION ALL
            SELECT date, home_club_id, away_club_id, home_goals, away_goals, competition FROM career_cont_match
            WHERE (home_club_id = @club OR away_club_id = @club) AND home_goals IS NOT NULL
              AND date >= @from AND (@to IS NULL OR date <= @to)
            UNION ALL
            SELECT date, home_club_id, away_club_id, home_goals, away_goals, 'Friendly' FROM career_international
            WHERE (home_club_id = @club OR away_club_id = @club) AND home_goals IS NOT NULL
              AND date >= @from AND (@to IS NULL OR date <= @to)
            """, new { club, from, to });

    WdlView RecordOf(long club, string from, string? to)
    {
        int w = 0, d = 0, l = 0;
        foreach (var m in MatchesOf(club, from, to))
        {
            var (mine, theirs) = m.Home == club ? (m.HomeGoals, m.AwayGoals) : (m.AwayGoals, m.HomeGoals);
            if (mine > theirs) w++; else if (mine == theirs) d++; else l++;
        }
        return new WdlView(w, d, l);
    }

    /// <summary>
    /// His record against you: every match between a side of his and a side of yours while each
    /// of you had it, and the last of them in words.
    /// </summary>
    (WdlView? Record, string? Last) Against(long manager)
    {
        var his = _conn.Rows<(long Club, string Started, string? Ended)>(
            "SELECT club_id, started, ended FROM career_manager_spell WHERE manager_id = @manager", new { manager });
        var yours = _conn.Rows<(long Club, string Started, string? Ended)>("SELECT club_id, started, ended FROM career_job");
        int w = 0, d = 0, l = 0;
        (string Date, string Line)? last = null;
        foreach (var h in his)
        foreach (var y in yours)
        {
            if (h.Club == y.Club) continue;
            var from = string.CompareOrdinal(h.Started, y.Started) > 0 ? h.Started : y.Started;
            var to = h.Ended == null ? y.Ended : y.Ended == null ? h.Ended : string.CompareOrdinal(h.Ended, y.Ended) < 0 ? h.Ended : y.Ended;
            if (to != null && string.CompareOrdinal(from, to) > 0) continue;
            foreach (var m in MatchesOf(h.Club, from, to).Where(m => m.Home == y.Club || m.Away == y.Club))
            {
                // his side's result, as a record against you is told
                var (him, you) = m.Home == h.Club ? (m.HomeGoals, m.AwayGoals) : (m.AwayGoals, m.HomeGoals);
                if (him > you) w++; else if (him == you) d++; else l++;
                if (last == null || string.CompareOrdinal(m.Date, last.Value.Date) > 0)
                {
                    var word = you > him ? "Won" : you == him ? "Drew" : "Lost";
                    last = (m.Date, $"{word} {you}–{him}, {CompetitionLabel(m.Competition)} {m.Date[..4]}");
                }
            }
        }
        return w + d + l == 0 ? (null, null) : (new WdlView(w, d, l), last?.Line);
    }

    Dictionary<string, string>? _competitionNames;

    /// <summary>A cup's or a continental competition's name from its id; a league's name as it is.</summary>
    string CompetitionLabel(string id)
    {
        _competitionNames ??= BuildCompetitionNames();
        return _competitionNames.GetValueOrDefault(id, id);
    }

    Dictionary<string, string> BuildCompetitionNames()
    {
        var names = new Dictionary<string, string>();
        try
        {
            foreach (var w in AllCups()) names.TryAdd(w.Cup.Id, w.Cup.Name);
            foreach (var b in Bodies())
            foreach (var d in b.Competitions) names.TryAdd(d.Id, d.Name);
        }
        catch (Exception) { /* a world without structure files names nothing */ }
        return names;
    }

    // ---- trophies ----

    /// <summary>The trophies a club won between two days: its league titles, its cups and its continental wins, newest first.</summary>
    List<(string Date, string Name, string Kind)> Titles(long club, string from, string? to)
    {
        var won = new List<(string Date, string Name, string Kind)>();
        foreach (var (season, league) in _conn.Rows<(long Season, string League)>("""
                     SELECT f.season, co.name FROM career_league_final f JOIN competition co ON co.id = f.competition_id
                     WHERE f.club_id = @club AND f.position = 1
                     """, new { club }))
            won.Add(($"{season + 1}-05-31", league, "league"));
        foreach (var (season, cup) in _conn.Rows<(long Season, string Cup)>("SELECT season, cup FROM career_cup_won WHERE club_id = @club", new { club }))
            won.Add(($"{season + 1}-05-31", CompetitionLabel(cup), "cup"));
        foreach (var (date, competition) in _conn.Rows<(string Date, string Competition)>("""
                     SELECT (SELECT max(m.date) FROM career_cont_match m WHERE m.edition = w.edition AND m.competition = w.competition), w.competition
                     FROM career_cont_won w WHERE w.club_id = @club
                     """, new { club }))
            won.Add((date ?? "", CompetitionLabel(competition), "continental"));
        return won.Where(t => string.CompareOrdinal(t.Date, from) >= 0 && (to == null || string.CompareOrdinal(t.Date, to) <= 0))
            .OrderByDescending(t => t.Date).ToList();
    }

    /// <summary>
    /// What a club's cups and continental campaigns came to in a season: each one it played, won or
    /// how far it got, as the objectives read a run (CupReached, ContinentalReached).
    /// </summary>
    List<RunView> RunsOf(long club, int season)
    {
        var runs = new List<RunView>();
        foreach (var cup in _conn.Rows<string>("""
                     SELECT DISTINCT cup FROM career_cup_tie WHERE season = @season AND (home_club_id = @club OR away_club_id = @club)
                     """, new { season, club }))
        {
            var (reached, what) = CupReached(season, cup, club);
            if (reached == null || what.Length == 0) continue;
            runs.Add(new RunView(CompetitionLabel(cup), Short(what), what.StartsWith("won the", StringComparison.Ordinal), "cup"));
        }
        foreach (var competition in _conn.Rows<string>("""
                     SELECT DISTINCT competition FROM career_cont_match
                     WHERE edition IN @editions AND (home_club_id = @club OR away_club_id = @club) AND home_goals IS NOT NULL
                     """, new { editions = new[] { season, season + 1 }, club }))
        {
            var (reached, what) = ContinentalReached(season, competition, club);
            if (reached == null || what.Length == 0) continue;
            runs.Add(new RunView(CompetitionLabel(competition), Short(what), what.StartsWith("won the", StringComparison.Ordinal), "continental"));
        }
        return runs;

        // "won the Georgian Cup" → "Won"; "went out in the round of 16" → "Round of 16"; "lost the Super Cup" → "Lost"
        static string Short(string what) =>
            what.StartsWith("won the", StringComparison.Ordinal) ? "Won"
            : what.StartsWith("lost the", StringComparison.Ordinal) ? "Lost"
            : what.StartsWith("went out in the ", StringComparison.Ordinal) ? UpperFirst(what["went out in the ".Length..])
            : UpperFirst(what);
    }

    // ---- his page ----

    /// <summary>A manager's own page: who he is, how he plays, his record season by season, what he is known for, and the player he was.</summary>
    public ManagerProfileView? ManagerProfile(long id)
    {
        var c = Require();
        if (ManagerById(id) is not { } m) return null;
        var day = c.Date;
        var style = ManagerStyles.All.FirstOrDefault(s => s.Name == m.Style) ?? ManagerStyles.All[^1];
        var spells = _conn.Rows<(long Id, long Club, string Started, string? Ended, string? How, string? Why)>(
            "SELECT id, club_id, started, ended, how, why FROM career_manager_spell WHERE manager_id = @id ORDER BY started DESC", new { id });
        var careerStart = c.StartedAt;
        var rows = new List<ManagerSeasonView>();
        var trophies = 0;
        foreach (var s in spells)
        {
            var club = ClubName(s.Club);
            var fromSeason = SeasonOf(string.CompareOrdinal(s.Started, careerStart) < 0 ? careerStart : s.Started);
            var toSeason = SeasonOf(s.Ended ?? c.GameDate);
            var won = Titles(s.Club, s.Started, s.Ended);
            trophies += won.Count;
            for (var season = toSeason; season >= fromSeason; season--)
            {
                var final = _conn.Rows<(long Position, string League)>("""
                    SELECT f.position, co.name FROM career_league_final f JOIN competition co ON co.id = f.competition_id
                    WHERE f.club_id = @club AND f.season = @season
                    """, new { club = s.Club, season }).FirstOrDefault();
                var honours = won.Where(t => t.Date.Length >= 7 && SeasonOf(t.Date) == season)
                    .Select(t => t.Name).ToList();
                var lastOfSpell = season == toSeason;
                var (verdict, tone) = lastOfSpell && s.Ended != null
                    ? (s.How switch { "sacked" => "Sacked", "left" => "Left for a bigger job", "not renewed" => "Not renewed", "retired" => "Retired", _ => UpperFirst(s.How ?? "Left") },
                       s.How switch { "sacked" => "bad", "left" => "info", _ => "" })
                    : final.League != null && final.Position == 1 ? ("Champions", "good")
                    : lastOfSpell && s.Ended == null && final.League == null ? ("In charge", "") : ("", "");
                rows.Add(new ManagerSeasonView(SeasonLabel(season), s.Club, club, final.League, final.League == null ? null : (int)final.Position,
                    honours.Count == 0 ? null : string.Join(" · ", honours), verdict, tone, false, RunsOf(s.Club, season)));
            }
            if (string.CompareOrdinal(s.Started, careerStart) < 0)
                rows.Add(new ManagerSeasonView(s.Started[..4] == careerStart[..4] ? s.Started[..4] : $"{s.Started[..4]}–{careerStart[2..4]}", s.Club, club, null, null, null, "before the career", "", true));
        }
        var against = Against(id);
        var current = spells.FirstOrDefault(s => s.Ended == null);
        // what he is known for and where: the same readings a board makes of you (docs/manager-standing.md)
        var reading = ManagerCaseFor(m, day);
        var known = reading.Labels.Select(l => new TagView(l.Title, l.Tone switch
        {
            "bad" => "bad",
            "good" when l.Key is "title" or "cups" => "gold",
            "good" => "",
            _ => "info",
        })).ToList();
        if (m.PlayerId != null && spells.Count <= 1) known.Add(new TagView(spells.Count == 0 ? "Looking for a first job" : "First job", ""));
        if (known.Count == 0) known.Add(new TagView(trophies == 0 ? "Nothing won yet" : "Known for nothing in particular", ""));
        var whereKnown = string.Join(" · ", reading.Fame.Country.Select(x => (x.Key, Level: FameLevel(x.Value)))
            .Where(x => x.Level > 0).OrderByDescending(x => x.Level).ThenBy(x => Nation(x.Key).Name).Take(3)
            .Select(x => $"{FameWords[x.Level]} in {InSentenceCountry(Nation(x.Key).Name)}"));
        var player = m.PlayerId is { } pid ? AsPlayer(pid, m) : null;
        if (player is { PlayedForYou: { } years }) known.Insert(0, new TagView($"Played for you, {years}", "purple"));
        var (board, boardTone) = current.Club != 0 ? BoardWord(current.Club) : (null, null);
        var outFor = m.Status == "free" && m.Since is { } since ? (int)((day.DayNumber - OnDay(since).DayNumber) / 30.4) : (int?)null;
        return new ManagerProfileView(m.Id, m.Name, m.NationId, NationName(m.NationId), m.AgeIn(day.Year), m.Status,
            current.Club == 0 ? null : current.Club, current.Club == 0 ? null : ClubName(current.Club), current.Started, outFor,
            style.Name, style.How, style.Formation, Of(style.Plan), LooksFor(style), style.AgeTilt switch { <= -1.5 => "builds with young players", <= -0.5 => "leans young", >= 1 => "buys experience", >= 0.5 => "leans experienced", _ => "no age preference" },
            player == null ? null : $"He played the game this way himself, and sets his sides up to.",
            rows.Count(r => !r.BeforeCareer), trophies, against.Record, against.Last, board, boardTone, known, player,
            current.Club == 0 ? null : RecordOf(current.Club, current.Started, null), rows,
            m.Status == "work" ? _conn.ExecuteScalar<string?>("SELECT contract_ends FROM career_manager WHERE id = @id", new { id }) : null,
            whereKnown.Length == 0 ? null : whereKnown, ManagerHonours(id));
    }

    /// <summary>The abilities a style looks for, by name, in the order he weighs them (ManagerStyles.All).</summary>
    static List<string> LooksFor(ManagerStyle style) => style.Name switch
    {
        "Possession" => ["Low pass", "Tight possession", "Ball control"],
        "Gegenpress" => ["Stamina", "Speed", "Ball winning"],
        "Counter-attack" => ["Speed", "Acceleration", "Defensive awareness"],
        "Low block" => ["Defensive awareness", "Physical contact", "Heading"],
        "Direct" => ["Heading", "Kicking power", "Physical contact"],
        "Wing play" => ["Speed", "Dribbling", "Curl"],
        "Youth project" => ["Speed", "Stamina", "Ball control"],
        _ => ["Balance", "Stamina"],
    };

    /// <summary>The player a former player was: his position and best, when he stopped, where he played and what he did for you.</summary>
    AsPlayerView? AsPlayer(long player, WorldManager m)
    {
        var row = _conn.Rows<(string Name, long Position)>("SELECT name, registered_position FROM player WHERE id = @player", new { player }).FirstOrDefault();
        if (row.Name == null) return null;
        var peak = _conn.ExecuteScalar<long?>("SELECT peak FROM player_peak WHERE player_id = @player", new { player });
        var retired = _conn.Rows<(long? Club, string On)>("SELECT club_id, on_date FROM player_retired WHERE player_id = @player", new { player }).FirstOrDefault();
        var clubs = _conn.Rows<(long Club, long Apps, long Goals, string From, string To)>($"""
            SELECT pm.club_id, count(*), coalesce(sum(pm.goals), 0), min(f.date), max(f.date)
            FROM player_match pm JOIN fixture f ON f.id = pm.fixture_id WHERE pm.player_id = @player AND ({NotFriendly("f")} OR f.international_id IS NOT NULL)
            GROUP BY pm.club_id ORDER BY max(f.date) DESC
            """, new { player }).ToList();
        var yours = _conn.Rows<(long Club, string Started, string? Ended)>("SELECT club_id, started, ended FROM career_job");
        string? forYou = null;
        var lines = new List<AsPlayerClubView>();
        foreach (var cl in clubs)
        {
            var mine = yours.Any(y => y.Club == cl.Club && string.CompareOrdinal(cl.To, y.Started) >= 0
                                                       && (y.Ended == null || string.CompareOrdinal(cl.From, y.Ended) <= 0));
            if (mine) forYou = $"{cl.From[..4]}–{cl.To[..4]}";
            lines.Add(new AsPlayerClubView($"{cl.From[..4]}–{cl.To[2..4]}", cl.Club, ClubName(cl.Club), (int)cl.Apps, (int)cl.Goals, mine));
        }
        var age = retired.On == null ? (int?)null : int.Parse(retired.On[..4]) - (int)m.Born;
        return new AsPlayerView(player, row.Position >= 0 && row.Position < Positions.Names.Length ? Positions.Names[row.Position] : "",
            (int)(peak ?? 0), age, retired.On, retired.Club, retired.Club is { } rc ? ClubName(rc) : null,
            clubs.Sum(x => (int)x.Apps), lines, forYou);
    }

    static int SeasonOf(string iso) => int.Parse(iso[..4]) - (int.Parse(iso.Substring(5, 2)) < 7 ? 1 : 0);

    static string SeasonLabel(int season) => $"{season}/{(season + 1) % 100:00}";

    // ---- the news ----

    /// <summary>
    /// What the inbox hears about a manager's move: only the moves you have a reason to care
    /// about — a club in your league, a club you used to manage, a man who once played for you —
    /// and a famous name retiring. The rest of the world's dugouts change without a word.
    /// </summary>
    void ManagerNews(WorldManager m, long club, DateOnly day, string stage, string? why)
    {
        if (Current is not { } c) return;
        var league = _conn.ExecuteScalar<long?>("SELECT competition_id FROM club WHERE id = @club", new { club });
        var inYours = league == c.CompetitionId && club != MyClub(c);
        var formerClub = club != MyClub(c) && _conn.ExecuteScalar<long>(
            "SELECT count(*) FROM career_job WHERE club_id = @club AND ended IS NOT NULL", new { club }) > 0;
        var forYou = m.PlayerId is { } pid ? PlayedForYou(pid) : null;
        // a famous name: one who has held a job the size of the world's biggest for a season or more
        var famous = stage == "retired" && StatureOf(PastOf(m.Id, day), day) >= 75;
        string? reason = stage == "appointed" && forYou != null ? "Your former player"
            : formerClub ? "Former club"
            : inYours || famous ? ClubLeague(club) ?? "World" : null;
        if (reason == null) return;
        var name = ClubName(club);
        var age = m.AgeIn(day.Year);
        var spells = _conn.ExecuteScalar<long>("SELECT count(*) FROM career_manager_spell WHERE manager_id = @id", new { id = m.Id });
        var first = stage == "appointed" && spells <= 1;
        var style = ManagerStyles.All.FirstOrDefault(s => s.Name == m.Style) ?? ManagerStyles.All[^1];
        // who he takes over from, if the last man went within the season
        var before = stage == "appointed"
            ? _conn.Rows<(string Name, string? How)>("""
                SELECT mm.name, s.how FROM career_manager_spell s JOIN career_manager mm ON mm.id = s.manager_id
                WHERE s.club_id = @club AND s.manager_id <> @id AND s.ended IS NOT NULL ORDER BY s.ended DESC LIMIT 1
                """, new { club, id = m.Id }).FirstOrDefault()
            : default;
        var after = before.Name == null ? "" : before.How switch
        {
            "sacked" => $" after {Surname(before.Name)} is sacked",
            "retired" => $" after {Surname(before.Name)} retires",
            _ => $" to replace {Surname(before.Name)}",
        };
        var subject = stage switch
        {
            "appointed" when forYou != null && first => $"{Surname(m.Name)} takes his first job, at {name}",
            "appointed" when forYou != null => $"{Surname(m.Name)}, once yours, takes over {name}",
            "appointed" when formerClub => $"Your old club {name} appoint {m.Name}",
            "appointed" => $"{name} appoint {m.Name}{after}",
            "sacked" when formerClub => $"Your old club {name} sack {m.Name}",
            "sacked" => $"{name} sack {m.Name}",
            _ => $"{m.Name} retires at {age}",
        };
        var player = m.PlayerId is { } p2 ? AsPlayer(p2, m) : null;
        var body = stage switch
        {
            "appointed" => (forYou != null
                    ? $"{m.Name}, who played {forYou.Value.Apps} times for you between {forYou.Value.Years}, has been named manager of {name}."
                    : $"{name} have named {m.Name} as their new manager.")
                + (first ? " It is his first job." : "")
                + $" His way is {style.Name.ToLowerInvariant()}, in a {style.Formation}: {LowerFirst(style.How)}",
            "sacked" => $"{name} have sacked {m.Name}" + (why is { Length: > 0 } ? $": {LowerFirst(why.TrimEnd('.'))}." : "."),
            _ => $"{m.Name} has retired from management at {age}, leaving {name}.",
        };
        // a sacking makes the paper by itself (SackingNews); a new man and a retirement are the
        // manager's own news, and go on Home's news card with it
        if (stage != "sacked")
            NewsItem(day, stage, "world", inYours || formerClub || forYou != null ? 55 : 45, subject, body, club, yours: InYourCountry(club));
        Send(day, "news", subject, body, "manager", m.Id, read: reason == "World" || (!inYours && !formerClub && forYou == null),
            data: new
            {
                card = "manager", stage = first ? "first" : stage, managerId = m.Id, name = m.Name, nationId = m.NationId,
                nation = NationName(m.NationId), age, style = style.Name, formation = style.Formation, exPlayer = m.PlayerId != null,
                club = CardClubOf(club), why = reason,
                asPlayer = player == null ? null : $"{player.Position} · best level {player.BestLevel}",
                forYou = forYou == null ? null : $"{forYou.Value.Apps} apps · {forYou.Value.Goals} goals",
            });
    }


    string? ClubLeague(long club) => _conn.ExecuteScalar<string?>(
        "SELECT co.name FROM club cl JOIN competition co ON co.id = cl.competition_id WHERE cl.id = @club", new { club });

    /// <summary>What a former player did for clubs of yours while you had them, if anything.</summary>
    (int Apps, int Goals, string Years)? PlayedForYou(long player)
    {
        var r = _conn.Rows<(long Apps, long Goals, string? From, string? To)>($"""
            SELECT count(*), coalesce(sum(pm.goals), 0), min(f.date), max(f.date)
            FROM player_match pm JOIN fixture f ON f.id = pm.fixture_id
            JOIN career_job j ON j.club_id = pm.club_id AND f.date >= j.started AND (j.ended IS NULL OR f.date <= j.ended)
            WHERE pm.player_id = @player AND ({NotFriendly("f")} OR f.international_id IS NOT NULL)
            """, new { player }).FirstOrDefault();
        return r.Apps == 0 || r.From == null ? null : ((int)r.Apps, (int)r.Goals, $"{r.From[..4]} and {r.To![..4]}");
    }

    // ---- the world's list ----

    /// <summary>
    /// Every manager in the game, for the World's Managers tab: those in work, those out of work,
    /// and the former players coming through who have not had a job yet.
    /// </summary>
    public ManagersView Managers()
    {
        var c = Require();
        var day = c.Date;
        var men = _conn.Rows<(long Id, string Name, long? Nation, string? NationName, long Born, string Style, long? Club, string? ClubName, string Status, string? Since, long? Player)>("""
            SELECT m.id, m.name, m.nation_id, n.name, m.born, m.style, m.club_id, cl.name, m.status, m.since, m.player_id
            FROM career_manager m LEFT JOIN nation n ON n.id = m.nation_id LEFT JOIN club cl ON cl.id = m.club_id
            WHERE m.status <> 'retired'
            """);
        var managed = _conn.Rows<long>("SELECT DISTINCT manager_id FROM career_manager_spell").ToHashSet();
        var last = _conn.Rows<(long Manager, long Club, string Name, string Started, string? Ended, string? How)>("""
            SELECT s.manager_id, s.club_id, cl.name, s.started, s.ended, s.how FROM career_manager_spell s JOIN club cl ON cl.id = s.club_id
            WHERE s.ended IS NOT NULL ORDER BY s.ended
            """).GroupBy(s => s.Manager).ToDictionary(g => g.Key, g => g.Last());
        // where each is known, read off the biggest job he has held: the list's quick reading; his
        // profile reads him in full (CareerGame.ManagerPast)
        var clubSizes = ClubStandings();
        var nationSizes = NationReputations();
        var biggest = _conn.Rows<(long Manager, long Club)>("SELECT manager_id, club_id FROM career_manager_spell")
            .Select(s => (s.Manager, s.Club, Size: nationSizes.TryGetValue(s.Club, out var n) ? n : clubSizes.GetValueOrDefault(s.Club, 40)))
            .GroupBy(s => s.Manager).ToDictionary(g => g.Key, g => g.MaxBy(s => s.Size));
        var rows = men.Select(m =>
        {
            var (known, size) = biggest.TryGetValue(m.Id, out var b)
                ? ($"{(b.Size >= 85 ? "Well known" : b.Size >= 70 ? "Known" : b.Size >= 50 ? "Getting known" : "Heard of")} in {InSentenceCountry(NationOfClub(b.Club).Country)}", b.Size)
                : (m.Player != null ? "Known as a player" : "Unknown", 0);
            var coming = m.Status == "free" && m.Player != null && !managed.Contains(m.Id);
            var group = m.Status == "work" ? "work" : coming ? "coming" : "free";
            long? club = m.Club;
            string? clubName = m.ClubName;
            string? note = null, tone = null;
            if (group == "work") note = m.Since is { Length: >= 7 } s ? $"since {MonthYear(s)}" : null;
            else if (group == "free" && last.TryGetValue(m.Id, out var l))
            {
                club = l.Club;
                clubName = $"{l.Name} · {l.Started[..4]}–{l.Ended![2..4]}";
                (note, tone) = l.How switch
                {
                    "sacked" => ($"Sacked · {MonthYear(l.Ended)}", "bad"),
                    "not renewed" => ("Contract not renewed", ""),
                    "retired" => ("Retired", ""),
                    _ => ($"Left · {MonthYear(l.Ended)}", ""),
                };
            }
            else if (coming)
            {
                clubName = "no job yet";
                (note, tone) = ("Ready for a first job", "purple");
            }
            return new ManagerRowView(m.Id, m.Name, m.Nation, m.NationName, day.Year - (int)m.Born, m.Player != null, club, clubName,
                m.Style, known, size, group, note, tone);
        }).OrderByDescending(r => r.Size).ThenBy(r => r.Name).ToList();
        return new ManagersView(rows);
    }

    static string MonthYear(string iso) =>
        new DateOnly(int.Parse(iso[..4]), int.Parse(iso.Substring(5, 2)), 1).ToString("MMM yyyy", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>A won, drawn and lost record.</summary>
public sealed record WdlView(int W, int D, int L);

/// <summary>A label with a tone: good, gold, bad, info, purple or none.</summary>
public sealed record TagView(string Label, string Tone);

/// <param name="BeforeCareer">A spell, or the part of one, from before the career began: only its years are known.</param>
/// <param name="Runs">The cups and continental campaigns the club played that season: won, or the round it went out in.</param>
public sealed record ManagerSeasonView(string Season, long ClubId, string Club, string? League, int? Finished, string? Honours,
                                       string Verdict, string Tone, bool BeforeCareer, List<RunView>? Runs = null);

/// <summary>One cup or continental campaign: its name, what it came to ("Won", "Round of 16"), and which kind it is.</summary>
public sealed record RunView(string Competition, string Reached, bool Won, string Kind);

public sealed record AsPlayerClubView(string Years, long ClubId, string Club, int Apps, int Goals, bool Yours);

/// <param name="PlayedForYou">The years he played for a club of yours, if he did.</param>
public sealed record AsPlayerView(long PlayerId, string Position, int BestLevel, int? RetiredAge, string? RetiredOn, long? LastClubId,
                                  string? LastClub, int Apps, List<AsPlayerClubView> Clubs, string? PlayedForYou);

/// <param name="OutForMonths">For a man out of work: how long.</param>
/// <param name="ContractEnds">The last day of his contract at a club; none at a country, whose contracts run campaign to campaign.</param>
/// <param name="StyleNote">A line under the style for a man whose style came from how he played.</param>
public sealed record ManagerProfileView(long Id, string Name, long? NationId, string? Nation, int Age, string Status,
                                        long? ClubId, string? Club, string? Since, int? OutForMonths,
                                        string Style, string How, string Formation, InstructionsView Plan, List<string> Looks, string AgeLean,
                                        string? StyleNote, int Seasons, int Trophies, WdlView? Against, string? LastTime,
                                        string? Board, string? BoardTone, List<TagView> KnownFor, AsPlayerView? AsPlayer, WdlView? RecordHere,
                                        List<ManagerSeasonView> Record, string? ContractEnds = null, string? Known = null,
                                        List<CareerGame.ManagerHonourView>? Awards = null);

/// <param name="Group">work, free or coming.</param>
public sealed record ManagerRowView(long Id, string Name, long? NationId, string? Nation, int Age, bool ExPlayer, long? ClubId, string? Club,
                                    string Style, string Known, int Size, string Group, string? Note, string? Tone);

public sealed record ManagersView(List<ManagerRowView> Rows);
