using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// The play-offs a season ends with: the clubs below the automatic places fighting for the last
// one up, or a club of the league above defending its place. They are a knockout seeded by where
// the clubs finished — the best-placed get the byes — and they are kept as cup ties, so a tie of
// yours is a match of your own season like any other (CareerGame.Cups).

public sealed partial class CareerGame
{
    /// <summary>A league's play-off, as a cup the career can draw and play.</summary>
    internal sealed record LeaguePlayoff(WorldLeague League, Playoff Rules, CupStructure Cup, int Teams);

    List<LeaguePlayoff>? _playoffs;

    /// <summary>Every play-off the world's leagues end their season with.</summary>
    internal List<LeaguePlayoff> Playoffs()
    {
        if (_playoffs != null) return _playoffs;
        var list = new List<LeaguePlayoff>();
        foreach (var league in WorldLeagues())
        foreach (var (rules, i) in league.League.Playoffs.Select((p, i) => (p, i)))
        {
            var teams = Teams(rules);
            if (teams + (rules.Against == null ? 0 : 1) < 2 || FinalOf(league, rules, teams) is not { } final) continue;
            list.Add(new LeaguePlayoff(league, rules, Bracket(league, rules, i, teams, final, ClosedDays()), teams));
        }
        return _playoffs = list;
    }

    /// <summary>
    /// The day a play-off's final is played: the file's own, or, where the file gives none (Serie
    /// B's, the National League's), as many weeks after the league's last match day as it has
    /// rounds, so its first round is a week after the season ends. Null when neither is known.
    /// </summary>
    static DateOnly? FinalOf(WorldLeague league, Playoff p, int teams)
    {
        if (ParseDate(p.Final) is { } final) return final;
        // a play-off written out as stages carries its days on them; the last one that names a
        // day is the one the rest are counted back from
        if (PlayoffStages.Of(p).LastOrDefault(st => ParseDate(st.Date) != null) is { } dated)
            return ParseDate(dated.Date);
        if (ParseDate(league.League.Dates.Last) is not { } last) return null;
        return last.AddDays(7 * RoundsOf(p, teams));
    }

    /// <summary>The rounds a play-off of that size needs, the defending club's own included.</summary>
    static int RoundsOf(Playoff p, int teams) =>
        Math.Max(1, (teams < 2 ? 0 : (int)Math.Ceiling(Math.Log2(teams))) + (p.Against == null ? 0 : 1));

    /// <summary>
    /// How many clubs take part: every run of places the play-off takes off the tables, whether
    /// its file writes the runs under its stages or in the older single-bracket shape.
    /// </summary>
    static int Teams(Playoff p) => PlayoffStages.Entrants(p);

    /// <summary>How many places a run covers, first to last inclusive.</summary>
    static int Span(List<int> places)
    {
        var from = places.Count > 0 ? places[0] : 0;
        var to = places.Count > 1 ? places[^1] : from;
        return from == 0 ? 0 : Math.Max(0, to - from + 1);
    }

    /// <summary>
    /// The rounds a field of that size needs, ending on the final's own day and a week apart
    /// before it. Two legs where the format asks for them.
    /// </summary>
    static CupStructure Bracket(WorldLeague league, Playoff p, int index, int teams, DateOnly final, IReadOnlySet<string>? closed)
    {
        // the club of the division above defends its place in the last round, once the league's
        // own clubs have settled who will play it — France, Germany, Czechia and the Netherlands
        // all do it that way
        var list = StageRounds(PlayoffStages.Of(p), final, closed);
        var what = p.For == PlayoffPurposes.Relegation ? "relegation" : p.For == PlayoffPurposes.Continental ? "continental" : "promotion";
        return new CupStructure
        {
            Id = $"{league.League.Id}-po{index + 1}",
            Name = $"{league.Name} {what} play-off",
            Kind = CupKinds.Knockout,
            Rounds = list,
        };
    }

    /// <summary>Every play-off round due today, drawn from where the clubs finished and played.</summary>
    internal int PlayPlayoffDay(DateOnly day)
    {
        var playoffs = Playoffs();
        if (playoffs.Count == 0) return 0;
        var c = Require();
        var played = 0;
        var touched = new HashSet<(int Country, int Season)>();
        foreach (var po in playoffs)
        {
            // a play-off is only looked at around its own dates. It may be drawn late — the
            // league it seeds from can still be playing — but not for ever: without this the
            // whole world's play-offs were asked about on every day of the season, and asking
            // costs a scan of the fixtures a round at a time.
            // It belongs to the season whose dates it falls in, which for a calendar-year country
            // (Chile's final is in December) is the one before the career's: the career turned
            // its year in June, half-way through that country's season.
            int season = 0, shift = 0, weeks = 0;
            var found = false;
            foreach (var year in new[] { c.SeasonYear, c.SeasonYear - 1 })
            {
                shift = ShiftFor(po.League.Country, year);
                weeks = Weeks(po, year, shift);
                if (Span(po, shift, weeks) is not { } span || day < span.From || day > span.To) continue;
                (season, found) = (year, true);
                break;
            }
            if (!found) continue;
            for (var k = 0; k < po.Cup.Rounds.Count; k++)
            {
                var round = po.Cup.Rounds[k];
                var first = RoundDate(round.Date, shift)?.AddDays(7 * weeks);
                var second = RoundDate(round.SecondDate, shift)?.AddDays(7 * weeks);
                // a play-off is seeded by where the clubs finished, so it waits for the league's
                // last match — which may be yours, still unplayed on the day it would be drawn
                if (first <= day && !Drawn(season, po.Cup.Id, round.Id) && Settled(po.League.CompetitionId, season))
                    played += DrawPlayoffRound(po, k, day, season, second);
                if (round.Legs == 2 && second <= day) played += PlaySecondLegs(po.Cup, round, season);
            }
            touched.Add((po.League.CountryCode, season));
        }
        // A country's leagues can all have settled while its play-offs were still being played,
        // and the country is only looked at when a league settles — so the final that decides the
        // last place up would leave nobody moving. Winning it is the other way a country finishes,
        // and so is a play-off's days running out without a winner (PlayoffOver). Every country
        // with a play-off on its dates is looked at, whatever was played today: a final can be
        // decided on a day this pass itself plays nothing (a leg of yours, played on its own), and
        // SettleCountryIfDone does nothing for a country that isn't ready.
        foreach (var (country, season) in touched)
            SettleCountryIfDone(country, season, day);
        return played;
    }

    /// <summary>
    /// The days a play-off can be drawn or played on: from its first round until a month after
    /// its last, which is room enough for a league that overran and for a tie of yours waiting
    /// on its own day.
    /// </summary>
    (DateOnly From, DateOnly To)? Span(LeaguePlayoff po, int shift, int weeks)
    {
        var dates = po.Cup.Rounds
            .SelectMany(r => new[] { RoundDate(r.Date, shift), RoundDate(r.SecondDate, shift) })
            .Where(d => d != null).Select(d => d!.Value.AddDays(7 * weeks)).ToList();
        return dates.Count == 0 ? null : (dates.Min(), dates.Max().AddDays(28));
    }

    /// <summary>
    /// Whether a play-off's days are behind it: one that never found a field (nobody in its
    /// places) has nothing more to wait for, and its country moves its clubs without it.
    /// </summary>
    bool PlayoffOver(LeaguePlayoff po, int season, DateOnly day)
    {
        var shift = ShiftFor(po.League.Country, season);
        return Span(po, shift, Weeks(po, season, shift)) is not { } span || day >= span.To;
    }

    readonly Dictionary<string, int> _playoffWeeks = [];

    /// <summary>
    /// How many whole weeks a play-off has to move back. Its dates are written for a league that
    /// ends when its file says it does; a season that needs more match days than the window holds
    /// runs past that, and the play-off would then be drawn while the league was still playing.
    /// Moving it in weeks keeps it on its own day and keeps two legs a week apart.
    /// </summary>
    int Weeks(LeaguePlayoff po, int season, int shift)
    {
        var key = $"{po.Cup.Id}/{season}";
        if (_playoffWeeks.TryGetValue(key, out var kept)) return kept;
        var weeks = 0;
        var last = _conn.ExecuteScalar<string?>("""
            SELECT max(date) FROM fixture WHERE season = @season AND competition_id = @competition
            """, new { season, competition = po.League.CompetitionId });
        if (ParseDate(last) is { } end && RoundDate(po.Cup.Rounds[0].Date, shift) is { } opens)
            while (opens.AddDays(7 * weeks) <= end) weeks++;
        return _playoffWeeks[key] = weeks;
    }

    /// <summary>
    /// Whether the league has finished: a play-off's field is the clubs that finished in its
    /// places, so there is nothing to draw while a match of that league is still to be played. A
    /// league played in tournaments settles one of them at a time, so a play-off of the first does
    /// not wait on the second: <paramref name="phase"/> names the tournament it belongs to.
    /// </summary>
    internal bool Settled(long competition, int season, string? phase = null) => _conn.ExecuteScalar<long>($"""
        SELECT count(*) FROM fixture
        WHERE season = @season AND competition_id = @competition AND home_goals IS NULL
          {(phase == null ? "" : "AND (phase = @phase OR phase LIKE @inZone)")}
        """, new { season, competition, phase, inZone = phase + TournamentZones.Separator + "%" }) == 0;

    int DrawPlayoffRound(LeaguePlayoff po, int index, DateOnly day, int season, DateOnly? secondDay)
    {
        var last = index == po.Cup.Rounds.Count - 1;
        // a later round is the round before it decided; while one of those ties is still waiting
        // on a leg — yours, played on its own day — there is no field yet, so it waits a day
        var stages = PlayoffStages.Of(po.Rules);
        var stage = stages[index];
        List<long> clubs;
        // a stage says where its clubs come from — runs off the tables, and the winners or the
        // losers of a stage already played. The older shape is read into the same thing, so this
        // is the one path: only a stage that names no source at all falls back to the field.
        if (stage.From.Count > 0)
        {
            clubs = [];
            foreach (var from in stage.From)
            {
                // a continental play-off's field is the best clubs the places before it left over,
                // so it waits for whatever settles those places (a cup final, a title play-off)
                if (from.Best is > 0 && from.Stage == null)
                {
                    if (ContinentalField(po, from.Best.Value, season) is not { } field) return 0;
                    clubs.AddRange(field);
                    continue;
                }
                if (from.Stage == null) { clubs.AddRange(Run(po, from.League, from.Group, from.Places, season)); continue; }
                var earlier = stages.FindIndex(x => string.Equals(x.Id, from.Stage, StringComparison.OrdinalIgnoreCase));
                if (earlier < 0) continue;
                if (from.Of == StageOutcome.Losers)
                {
                    if (!Beaten(season, po.Cup.Id, earlier, out var losers)) return 0;
                    clubs.AddRange(losers);
                }
                else
                {
                    if (!Through(season, po.Cup.Id, earlier, out var winners)) return 0;
                    clubs.AddRange(winners);
                }
            }
            clubs = clubs.Distinct().ToList();
        }
        else if (index == 0) clubs = Seeds(po, season);
        else if (!Through(season, po.Cup.Id, index - 1, out clubs)) return 0;
        // drawn rather than seeded: the pool is shuffled from the career's own seed, so the same
        // save always produces the same draw
        if (po.Rules.Seeding == PlayoffSeeding.Drawn && clubs.Count > 2)
        {
            var rng = Seeded.Rng(Require().Seed, 44, po.League.CompetitionId * 100 + season * 10 + index);
            clubs = clubs.OrderBy(_ => rng.Next()).ToList();
        }
        // the last round is where the club from above comes in, as the one with its place to lose.
        // Which club that is depends on the final table above, so the draw waits for it: drawn
        // while that league was still playing, the club that played could end up in another place
        if (last && po.Rules.Against is { } against)
        {
            if (LeagueIn(po.League, against.League) is { } above && !Settled(above.CompetitionId, season)) return 0;
            if (Defending(po, against, season) is { } defender) clubs = clubs.Prepend(defender).ToList();
        }
        // a bracket whose rounds the file writes out pairs every club it is given: its writer has
        // counted them (the Primera Nacional's Reducido opens with fourteen and sends seven on).
        // One read off a format leaves the byes to the draw, which is how a six-club format gives
        // its top two seeds a bye to the semi-finals
        return DrawSeededRound(po.Cup, index, clubs, day, season, secondDay, pad: po.Rules.Stages.Count == 0);
    }

    /// <summary>
    /// One round of a knockout seeded by where its clubs finished: the bracket is as big as the
    /// rounds left, the best-placed take the byes, and the better-placed club of a pair is at home.
    /// </summary>
    /// <param name="pad">
    /// Fill the bracket out to a power of two with byes for the best-placed. Without it every club
    /// plays, and only an odd field gives one bye, to the best-placed club.
    /// </param>
    int DrawSeededRound(CupStructure cup, int index, List<long> clubs, DateOnly day, int season, DateOnly? secondDay,
                        bool pad = true)
    {
        if (clubs.Count < 2)
        {
            // nobody to play: whoever is left has won it
            if (clubs.Count == 1)
                Record(season, cup.Id, cup.Rounds[index], index, 0, day, clubs[0], null, null, null, clubs[0], "bye");
            return 0;
        }
        // as big as this round's own field, not as the rounds left: a bracket whose rounds are
        // written out lets clubs in later, so its first round can be far smaller than the final
        // counted backwards would make it (Moldova's opens with four and its next has eight)
        var slots = 1;
        while (slots < clubs.Count) slots <<= 1;
        var byes = pad ? Math.Max(0, Math.Min(clubs.Count - 2, slots - clubs.Count)) : 0;
        // an odd field after the byes would leave the club in the middle with nobody: it takes
        // a bye too, rather than being dropped from the round without a word
        if ((clubs.Count - byes) % 2 == 1) byes++;
        var playing = clubs.Skip(byes).ToList();
        var squads = SquadsOf(clubs, day);
        var round = cup.Rounds[index];
        var slot = 0;
        var ties = 0;
        foreach (var club in clubs.Take(byes))
            Record(season, cup.Id, round, index, slot++, day, club, null, null, null, club, "bye");
        for (var i = 0; i < playing.Count / 2; i++)
        {
            var home = playing[i];
            var away = playing[playing.Count - 1 - i];
            ties++;
            PlayOrSchedule(cup, round, index, slot++, day, secondDay, home, away, season, squads);
        }
        return ties;
    }

    /// <summary>A tie of yours waits for you; every other is settled now.</summary>
    void PlayOrSchedule(CupStructure cup, CupRound round, int index, int slot, DateOnly day, DateOnly? secondDay,
                        long home, long away, int season, Dictionary<long, List<SquadPlayer>> squads)
    {
        var yours = Current is { } c ? MyClub(c) : null;
        if (home == yours || away == yours)
        {
            var tie = Record(season, cup.Id, round, index, slot, day, home, away, null, null, null, null, secondDay);
            Schedule(tie, season, cup, round, index, day, home, away, 1);
            if (round.Legs == 2 && secondDay is { } d) Schedule(tie, season, cup, round, index, d, away, home, 2);
            return;
        }
        var rng = Seeded.Rng(Require().Seed, 44, HashOf(cup.Id) * 100 + index * 10 + slot);
        if (round.Legs == 2)
        {
            // both legs at once: the second is at the other ground, with the first counted in
            var first = PlayTieMatch(home, away, squads, rng, round.IfLevel, settles: false);
            var second = PlayTieMatch(away, home, squads, rng, round.IfLevel, settles: true, carry: first.Away - first.Home);
            var tie = Record(season, cup.Id, round, index, slot, day, home, away, first.Home, first.Away,
                second.HomeWent == true ? away : home, second.Decided, secondDay,
                (second.ExtraAway, second.ExtraHome), (second.PensAway, second.PensHome));
            _conn.Execute("UPDATE career_cup_tie SET second_home_goals = @sh, second_away_goals = @sa WHERE id = @tie",
                new { tie, sh = second.Home, sa = second.Away });
            return;
        }
        var m = PlayTieMatch(home, away, squads, rng, round.IfLevel, settles: true);
        Record(season, cup.Id, round, index, slot, day, home, away, m.Home, m.Away, m.HomeWent == true ? home : away, m.Decided,
            extra: (m.ExtraHome, m.ExtraAway), pens: (m.PensHome, m.PensAway));
    }

    /// <summary>
    /// The clubs a round sent through, and whether it is finished at all: a round with a tie
    /// still to be settled has no field to give the next one.
    /// </summary>
    bool Through(int season, string cup, int round, out List<long> clubs)
    {
        var ties = _conn.Rows<(long? Winner, long Slot)>("""
            SELECT winner_club_id, slot FROM career_cup_tie
            WHERE season = @season AND cup = @cup AND round_no = @round ORDER BY slot
            """, new { season, cup, round });
        clubs = ties.Where(t => t.Winner != null).Select(t => t.Winner!.Value).ToList();
        return ties.Count > 0 && clubs.Count == ties.Count;
    }

    /// <summary>
    /// The clubs a round knocked out, in its own order. A stage can take them on: a play-out
    /// between the beaten clubs of a round is a bracket like any other.
    /// </summary>
    bool Beaten(int season, string cup, int round, out List<long> clubs)
    {
        var ties = _conn.Rows<(long? Winner, long Home, long? Away, long Slot)>(
            """
            SELECT winner_club_id, home_club_id, away_club_id, slot FROM career_cup_tie
            WHERE season = @season AND cup = @cup AND round_no = @round ORDER BY slot
            """, new { season, cup, round });
        clubs = ties.Where(t => t.Winner != null && t.Away != null)
            .Select(t => t.Winner == t.Home ? t.Away!.Value : t.Home)
            .ToList();
        // a bye is nobody's defeat, so a round of byes settles with no losers at all
        return ties.Count > 0 && ties.All(t => t.Winner != null);
    }

    /// <summary>The league's own clubs in it, best-placed first.</summary>
    List<long> Seeds(LeaguePlayoff po, int season)
    {
        // the league's own run first, so the clubs of the stronger group take the byes, then every
        // run that joins it in the order the structure names them
        var seeds = Run(po, po.Rules.In, po.Rules.Group, po.Rules.Places, season);
        foreach (var join in po.Rules.Join)
            seeds.AddRange(Run(po, join.League ?? po.Rules.In, join.Group, join.Places, season));
        return seeds.Distinct().ToList();
    }

    /// <summary>
    /// A run of places off one table: a group's, of this league or of another. A club that could
    /// not take the place the play-off is for — its own first team plays there — stands down, and
    /// the run reaches further down the table for the next one.
    /// </summary>
    List<long> Run(LeaguePlayoff po, string? inLeague, string? group, List<int> places, int season)
    {
        var of = inLeague != null ? LeagueIn(po.League, inLeague) ?? po.League : po.League;
        var table = Table(of.CompetitionId, phase: group, season: season).Select(r => r.ClubId).ToList();
        return Places(table, places, PromotesTo(po), Drawn(po.Cup.Id, season)).ToList();
    }

    /// <summary>
    /// Everyone this play-off has already drawn this season. A place read off a table goes to the
    /// best club that can still take it: one that is in the bracket already holds a place of its
    /// own, so the place passes on, exactly as it does for a club that may not go up at all.
    /// </summary>
    IReadOnlySet<long> Drawn(string cup, int season) => _conn
        .Rows<long>("""
            SELECT home_club_id FROM career_cup_tie WHERE season = @season AND cup = @cup
            UNION SELECT away_club_id FROM career_cup_tie WHERE season = @season AND cup = @cup AND away_club_id IS NOT NULL
            """, new { season, cup })
        .ToHashSet();

    /// <summary>
    /// The highest league a play-off can put a club in: its own target, or, where its rounds are
    /// written out, the best of the leagues they send clubs to. A club that may not play there —
    /// a reserve side whose first team does — does not take a place in it, and the next club in
    /// the table takes that place instead; the rule is the same wherever a place is won.
    /// </summary>
    long? PromotesTo(LeaguePlayoff po)
    {
        if (po.Rules.To is { Length: > 0 } to) return LeagueIn(po.League, to)?.CompetitionId;
        return PlayoffStages.Leaving(po.Rules).Keys
            .Select(id => LeagueIn(po.League, id))
            .OfType<WorldLeague>()
            .OrderBy(l => l.League.Level)
            .FirstOrDefault(l => l.League.Level <= po.League.League.Level)?.CompetitionId;
    }

    /// <summary>The club of the division above whose place is at stake.</summary>
    long? Defending(LeaguePlayoff po, PlayoffOpponent against, int season)
    {
        if (LeagueIn(po.League, against.League) is not { } above) return null;
        var club = Table(above.CompetitionId, phase: against.Group, season: season).Select(r => r.ClubId).Skip(against.Place - 1).FirstOrDefault();
        return club == 0 ? null : club;
    }

    /// <summary>Who won a play-off, once it is over.</summary>
    internal long? PlayoffWinner(LeaguePlayoff po, int season) => _conn.ExecuteScalar<long?>("""
        SELECT winner_club_id FROM career_cup_tie
        WHERE season = @season AND cup = @cup AND round_no = @last AND winner_club_id IS NOT NULL LIMIT 1
        """, new { season, cup = po.Cup.Id, last = po.Cup.Rounds.Count - 1 });

    /// <summary>
    /// The club beaten in the final of a play-off: the one a relegation play-off sends down. A
    /// promotion play-off is won; a relegation play-off is survived, and what it decides is who
    /// did not survive it.
    /// </summary>
    internal long? PlayoffLoser(LeaguePlayoff po, int season) => _conn.ExecuteScalar<long?>("""
        SELECT CASE WHEN winner_club_id = home_club_id THEN away_club_id ELSE home_club_id END
        FROM career_cup_tie
        WHERE season = @season AND cup = @cup AND round_no = @last
          AND winner_club_id IS NOT NULL AND away_club_id IS NOT NULL LIMIT 1
        """, new { season, cup = po.Cup.Id, last = po.Cup.Rounds.Count - 1 });
    /// <summary>
    /// The rounds a play-off's stages are played in: the last on the final's own day and the ones
    /// before it a week apart, unless a stage names its own. Legs, ids and names come from the
    /// stages, so a file that writes its rounds out and one that gives a format both end here.
    /// </summary>
    public static List<CupRound> StageRounds(List<PlayoffStage> stages, DateOnly final, IReadOnlySet<string>? closed = null)
    {
        var list = new List<CupRound>();
        var cursor = final;
        for (var k = stages.Count - 1; k >= 0; k--)
        {
            var stage = stages[k];
            var on = ParseDate(stage.Date) ?? cursor;
            var legs = Math.Max(1, stage.Legs);
            var second = legs == 2 ? NotInAWindow(on, closed) : on;
            var first = legs == 2 ? Before(second, 4, closed) : NotInAWindow(on, closed);
            list.Insert(0, new CupRound
            {
                Id = stage.Id,
                Name = stage.Name,
                Date = Iso(first),
                Legs = legs,
                SecondDate = legs == 2 ? Iso(second) : null,
                IfLevel = CupLevelRules.ExtraTime,
            });
            cursor = first.AddDays(-7);
        }
        return list;
    }

    /// <summary>
    /// The rounds of a knockout of that size: the last on the final's own day, the ones before it a
    /// week apart, and two legs wherever the format asks for them.
    /// </summary>
    public static List<CupRound> KnockoutRounds(DateOnly final, int rounds, string format,
                                                  IReadOnlySet<string>? closed = null)
    {
        // walked back from the final, so a two-legged round takes its second leg's day and plays
        // the first midweek before it, and the round before it starts a week earlier again. A leg
        // the players are away for moves to the nearest day they are not, the tie at a time: the
        // first leg goes with the second, and never past it.
        var list = new List<CupRound>();
        var cursor = final;
        for (var k = rounds - 1; k >= 0; k--)
        {
            var isFinal = k == rounds - 1;
            var isSemi = k == rounds - 2;
            var legs = format.Contains("legs2") ? 2
                : isFinal && format.Contains("final2") ? 2
                : isSemi && (format.Contains("semis2") || format.Contains("eliminator2")) ? 2
                : 1;
            var second = legs == 2 ? NotInAWindow(cursor, closed) : cursor;
            var first = legs == 2 ? Before(second, 4, closed) : NotInAWindow(cursor, closed);
            list.Insert(0, new CupRound
            {
                Id = isFinal ? "po-final" : isSemi ? "po-semi" : $"po-r{k + 1}",
                Name = isFinal ? "Final" : isSemi ? "Semi-finals" : $"Round {k + 1}",
                Date = Iso(first),
                Legs = legs,
                SecondDate = legs == 2 ? Iso(second) : null,
                IfLevel = CupLevelRules.ExtraTime,
            });
            cursor = first.AddDays(-7);
        }
        return list;
    }

    /// <summary>
    /// The day <paramref name="days"/> before <paramref name="to"/>, out of an international
    /// window where it can be: a first leg that cannot escape one keeps its own day rather than
    /// landing on its second leg or after it, because a tie played on the wrong day is still a tie.
    /// </summary>
    static DateOnly Before(DateOnly to, int days, IReadOnlySet<string>? closed)
    {
        var want = to.AddDays(-days);
        var moved = NotInAWindow(want, closed);
        if (moved < to) return moved;
        // the open day the rule found is the second leg's own day or later, so the first leg looks
        // back instead: earlier is the only direction left that keeps the tie in order
        for (var d = want; d > to.AddDays(-28); d = d.AddDays(-1))
            if (closed == null || !closed.Contains(Iso(d))) return d;
        return want;
    }

    /// <summary>
    /// The day as the bracket has it, unless the players are away (MatchCalendar.NotInAWindow).
    /// The rule lives with the calendar that defines a window; a tie's two legs are moved here,
    /// by <see cref="Before"/>, because only the bracket knows them as a pair.
    /// </summary>
    internal static DateOnly NotInAWindow(DateOnly day, IReadOnlySet<string>? closed) =>
        MatchCalendar.NotInAWindow(day, closed);

}
