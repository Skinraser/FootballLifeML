using Dapper;
using FootballLifeModing.Domain.Structures;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

// The play-offs that decide a champion rather than a division: Mexico's liguilla, the semi-finals
// and final that end a Central American Apertura, the tie between Ecuador's two stage winners,
// Uruguay's championship play-off. They are knockouts seeded by where the clubs finished, kept as
// cups (CareerGame.Cups) so a tie of yours is a match of your own season, and the club left at the
// end is the champion — which is what career_cup_won then holds.

public sealed partial class CareerGame
{
    /// <summary>
    /// A champion play-off, as a cup the career can draw and play.
    /// </summary>
    /// <param name="Tournament">
    /// The tournament it ends (Apertura), or null when it is played over the season's tournaments.
    /// </param>
    internal sealed record TitlePlayoff(WorldLeague League, ChampionPlayoff Rules, string? Tournament, CupStructure Cup);

    List<TitlePlayoff>? _titles;

    /// <summary>Every champion play-off the world's leagues end a tournament or a season with.</summary>
    internal List<TitlePlayoff> TitlePlayoffs()
    {
        if (_titles != null) return _titles;
        var list = new List<TitlePlayoff>();
        var closed = ClosedDays();
        foreach (var league in WorldLeagues())
        {
            var tournaments = league.League.Phases is { Kind: PhaseKinds.Tournaments } ph ? ph.Tournaments : [];
            foreach (var (t, i) in tournaments.Select((t, i) => (t, i)))
                if (t.Playoff is { } rules && Bracket(league, rules, $"ch{i + 1}", tournaments.Count, closed, t.Name) is { } cup)
                    list.Add(new TitlePlayoff(league, rules, t.Name, cup));
            if (league.League.Champion is { } season && Bracket(league, season, "ch", tournaments.Count, closed) is { } final)
                list.Add(new TitlePlayoff(league, season, null, final));
        }
        return _titles = list;
    }

    /// <summary>The knockout a champion play-off is, or null when its file doesn't say enough to play one.</summary>
    static CupStructure? Bracket(WorldLeague league, ChampionPlayoff p, string suffix, int tournaments,
                                 IReadOnlySet<string>? closed, string? tournament = null)
    {
        if (ParseDate(p.Final) is not { } final) return null;
        // a tournament played in zones takes its places from each zone
        var entrants = p.From == ChampionEntry.Winners ? tournaments
            : Places(p) * (tournament != null ? Math.Max(1, TournamentZones.Of(league.League).Count) : 1);
        // the club with the season's best record waits at the final for the winners to settle who
        // will play it, the way Uruguay's annual-table leader does
        var rounds = (entrants < 2 ? 0 : (int)Math.Ceiling(Math.Log2(entrants))) + (p.Annual > 0 ? 1 : 0);
        if (rounds < 1) return null;
        // a league that plays two tournaments decides two champions, and they are not the same
        // competition: Mexico's Apertura liguilla and its Clausura liguilla are each named for
        // the tournament they end, as they are in life
        var name = ChampionPlayoffName(league.Name, p, tournaments > 1 ? tournament : null);
        return new CupStructure
        {
            Id = $"{league.League.Id}-{suffix}",
            Name = name,
            Kind = CupKinds.Knockout,
            Rounds = KnockoutRounds(final, rounds, p.Format ?? "", closed),
        };
    }

    /// <summary>What a champion play-off is called, with the tournament it ends where there is more than one.</summary>
    internal static string ChampionPlayoffName(string league, ChampionPlayoff p, string? tournament)
    {
        var own = p.Name.Trim().Length > 0 ? p.Name.Trim() : "Championship play-off";
        return tournament is { Length: > 0 } t ? $"{league} {own} ({t})" : $"{league} {own}";
    }

    /// <summary>How many places of the table take part.</summary>
    static int Places(ChampionPlayoff p)
    {
        var from = p.Places.Count > 0 ? p.Places[0] : 0;
        var to = p.Places.Count > 1 ? p.Places[^1] : from;
        return from == 0 ? 0 : Math.Max(0, to - from + 1);
    }

    /// <summary>Every champion play-off round due today, drawn from where the clubs finished and played.</summary>
    internal int PlayTitleDay(DateOnly day)
    {
        var titles = TitlePlayoffs();
        if (titles.Count == 0) return 0;
        var c = Require();
        var year = c.SeasonYear;
        // a league of the world plays its country's seasons, not the career's: Argentina's 2027
        // Apertura and its knockout are played from January to May, while the career is still in
        // its 2026 — so a play-off is looked for in every season of its league that has matches
        var laid = _conn.Rows<(long Competition, long Season)>("""
            SELECT competition_id, season FROM career_competition_season
            WHERE season BETWEEN @from AND @to AND competition_id IN @ids
            """, new { from = year - 1, to = year + 1, ids = titles.Select(t => t.League.CompetitionId).Distinct() })
            .ToLookup(x => x.Competition, x => (int)x.Season);
        var played = 0;
        foreach (var title in titles)
        foreach (var season in InCareerYear(title.League) ? [year] : laid[title.League.CompetitionId].Order().ToList())
        {
            var shift = ShiftFor(title.League.Country, season);
            var own = shift + MovedYears(title, shift, season);
            // only around its own dates: see CareerGame.Playoffs, Span — asking every play-off
            // about every day of the season costs a scan of the fixtures each time
            var dates = title.Cup.Rounds
                .SelectMany(r => new[] { RoundDate(r.Date, own), RoundDate(r.SecondDate, own) })
                .Where(d => d != null).Select(d => d!.Value).ToList();
            if (dates.Count == 0 || day < dates.Min() || day > dates.Max().AddDays(28)) continue;
            for (var k = 0; k < title.Cup.Rounds.Count; k++)
            {
                var round = title.Cup.Rounds[k];
                var first = RoundDate(round.Date, own);
                var second = RoundDate(round.SecondDate, own);
                // the field is where the clubs finished, so it waits for the league's last match
                if (first <= day && !Drawn(season, title.Cup.Id, round.Id) && Settled(title.League.CompetitionId, season, title.Tournament)
                    && TitleField(title, k, season) is { } field)
                    played += DrawSeededRound(title.Cup, k, field, day, season, second);
                if (round.Legs == 2 && second <= day) played += PlaySecondLegs(title.Cup, round, season);
            }
        }
        return played;
    }

    /// <summary>
    /// How far the tournament this play-off ends was moved into the career's own year, so the
    /// play-off goes with it: a calendar-year league has one of its tournaments shifted by a whole
    /// year (CareerGame.WorldSeason), and the knockout that ends it is played after it, not where
    /// the file's own calendar put it.
    /// </summary>
    int MovedYears(TitlePlayoff title, int shift, int season)
    {
        var tournaments = title.League.League.Phases is { Kind: PhaseKinds.Tournaments } ph ? ph.Tournaments : [];
        var t = title.Tournament == null
            ? tournaments.LastOrDefault()
            : tournaments.FirstOrDefault(x => x.Name == title.Tournament);
        if (t == null || ParseDate(t.Dates.First) is not { } first) return 0;
        // only your own league's tournaments are moved (TournamentDates), so only its knockouts go with them
        if (!InCareerYear(title.League)) return 0;
        var from = WorldCalendar.AddYears(first, shift);
        var to = WorldCalendar.AddYears(ParseDate(t.Dates.Last) ?? first, shift);
        return InSeason(from, to, season).From.Year - from.Year;
    }

    /// <summary>
    /// The clubs a round of a champion play-off is drawn from, best-placed first; null while the
    /// round before it still has a tie to settle, which is no field to draw.
    /// </summary>
    List<long>? TitleField(TitlePlayoff title, int index, int season)
    {
        List<long> clubs;
        if (index == 0) clubs = TitleSeeds(title, season);
        else if (!Through(season, title.Cup.Id, index - 1, out clubs)) return null;
        if (index == title.Cup.Rounds.Count - 1 && title.Rules.Annual > 0 && Annual(title, season) is { } best)
            clubs = clubs.Contains(best) ? clubs : clubs.Prepend(best).ToList();
        return clubs;
    }

    /// <summary>The clubs that enter it: the table's places, or the champions of the tournaments it is played over.</summary>
    List<long> TitleSeeds(TitlePlayoff title, int season)
    {
        var order = Table(title.League.CompetitionId, season: season).Select(r => r.ClubId).ToList();
        if (title.Rules.From != ChampionEntry.Winners)
        {
            var from = title.Rules.Places.Count > 0 ? title.Rules.Places[0] : 0;
            var to = title.Rules.Places.Count > 1 ? title.Rules.Places[^1] : from;
            if (from == 0) return [];
            List<long> Places(string? phase) => Table(title.League.CompetitionId, phase: phase, season: season)
                .Select(r => r.ClubId).Skip(from - 1).Take(Math.Max(0, to - from + 1)).ToList();
            // a tournament played in zones sends the places of each zone, the zones' firsts first
            // and so on down: seeded that way, the first of one zone meets the last of the other,
            // as the Liga Profesional's 1st A meets 8th B
            if (title.Tournament != null && TournamentZones.Of(title.League.League) is { Count: >= 2 } zones)
            {
                var each = zones.Select(z => Places(TournamentZones.Phase(title.Tournament, z))).ToList();
                return Enumerable.Range(0, each.Max(x => x.Count))
                    .SelectMany(i => each.Where(x => i < x.Count).Select(x => x[i]))
                    .ToList();
            }
            return Places(title.Tournament);
        }
        var tournaments = title.League.League.Phases is { Kind: PhaseKinds.Tournaments } ph ? ph.Tournaments : [];
        var winners = tournaments.Select(t => TournamentChampion(title.League, t, season)).OfType<long>().Distinct().ToList();
        // the better club of the year is the seeded one, so it plays at home where a round is one match
        return winners.OrderBy(club => order.IndexOf(club) is var i && i < 0 ? int.MaxValue : i).ToList();
    }

    /// <summary>Who won a tournament: its own play-off if it has one, otherwise the club that topped its table.</summary>
    long? TournamentChampion(WorldLeague league, SeasonTournament t, int season)
    {
        if (t.Playoff != null
            && TitlePlayoffs().FirstOrDefault(x => x.League.CompetitionId == league.CompetitionId && x.Tournament == t.Name) is { } po)
            return _conn.ExecuteScalar<long?>("""
                SELECT winner_club_id FROM career_cup_tie
                WHERE season = @season AND cup = @cup AND round_no = @last AND winner_club_id IS NOT NULL LIMIT 1
                """, new { season, cup = po.Cup.Id, last = po.Cup.Rounds.Count - 1 });
        return Table(league.CompetitionId, phase: t.Name, season: season).Select(r => (long?)r.ClubId).FirstOrDefault();
    }

    /// <summary>The club of the season's own table that waits at the final.</summary>
    long? Annual(TitlePlayoff title, int season)
    {
        var club = Table(title.League.CompetitionId, season: season).Select(r => r.ClubId).Skip(title.Rules.Annual - 1).FirstOrDefault();
        return club == 0 ? null : club;
    }

    /// <summary>Who is champion of a tournament, or of the season, once its play-off is over.</summary>
    /// <param name="season">The league's season to read; the one it is in now when none is given (SeasonNow).</param>
    public long? ChampionOf(string structureId, string? tournament = null, int? season = null)
    {
        var c = Current;
        if (c == null) return null;
        var title = TitlePlayoffs().FirstOrDefault(t => t.League.League.Id == structureId && t.Tournament == tournament);
        if (title == null) return null;
        return TitleWinner(title, season ?? SeasonNow(title.League));
    }

    /// <summary>The club that won a champion play-off in a season, once its final is played.</summary>
    long? TitleWinner(TitlePlayoff title, int season) =>
        _conn.ExecuteScalar<long?>("""
            SELECT winner_club_id FROM career_cup_tie
            WHERE season = @season AND cup = @cup AND round_no = @last AND winner_club_id IS NOT NULL LIMIT 1
            """, new { season, cup = title.Cup.Id, last = title.Cup.Rounds.Count - 1 });

    /// <summary>
    /// Who has been crowned in a league so far this season: a tournament's champion once its
    /// play-off is over, and the season's once the last one is.
    /// </summary>
    public List<LeagueChampion> ChampionsOf(string structureId, int? season = null)
    {
        var list = new List<LeagueChampion>();
        foreach (var title in TitlePlayoffs().Where(t => t.League.League.Id == structureId))
        {
            if (ChampionOf(structureId, title.Tournament, season) is not { } club) continue;
            var name = _conn.ExecuteScalar<string?>("SELECT name FROM club WHERE id = @club", new { club });
            if (name != null) list.Add(new LeagueChampion(title.Tournament, club, name));
        }
        return list;
    }
}

/// <summary>A champion a play-off has decided: of a tournament, or of the season when it has no name.</summary>
public sealed record LeagueChampion(string? Tournament, long ClubId, string Club);
