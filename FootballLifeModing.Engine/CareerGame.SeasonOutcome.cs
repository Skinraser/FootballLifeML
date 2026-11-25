using Dapper;
using FootballLifeModing.Data;

namespace FootballLifeModing.Engine;

/// <summary>
/// What a season did to a league's clubs once it is over: who won it, who went up, who went down,
/// and who is in a confederation's competitions because of it. The rules a place leads to are in
/// CareerGame.TablePlaces; this is what actually happened, read from what the career wrote down —
/// the moves it applied (career_division_move) and the clubs a confederation really entered.
/// </summary>
public sealed partial class CareerGame
{
    /// <param name="Kind">champion, promotion, relegation or continental.</param>
    /// <param name="Detail">Why, or which stage it enters at; null when there is nothing to add.</param>
    public sealed record SeasonOutcomeRow(long ClubId, string Club, int? Position, string Kind, string Label, string? Detail);

    /// <param name="Finished">Whether the season has been settled; until then there is nothing to show.</param>
    public sealed record SeasonOutcomeView(bool Finished, IReadOnlyList<SeasonOutcomeRow> Rows);

    public static class OutcomeKinds
    {
        public const string Champion = "champion";
        public const string Promotion = "promotion";
        public const string Relegation = "relegation";
        public const string Continental = "continental";
    }

    /// <param name="of">The season to read, or the one being played when none is given.</param>
    public SeasonOutcomeView SeasonOutcome(long competitionId, int? of = null) =>
        Current is { } now ? SeasonOutcome(competitionId, of ?? (competitionId == now.CompetitionId ? YourSeason(now) : now.SeasonYear), null) : new SeasonOutcomeView(false, []);

    /// <param name="moves">
    /// This season's moves, when the caller already has them. A country's screen reads every one
    /// of its divisions at once, and working the whole world's moves out again for each of them
    /// would be the same work a dozen times over (CareerGame.CountrySeason).
    /// </param>
    SeasonOutcomeView SeasonOutcome(long competitionId, int season, IReadOnlyList<DivisionMove>? moves)
    {
        var c = Current;
        if (c == null) return new SeasonOutcomeView(false, []);

        // the final table is written when a league settles, so until there is one there is no
        // outcome to read: the season is still being played
        var final = _conn.Rows<(long ClubId, long Position)>(
                "SELECT club_id, position FROM career_league_final WHERE season = @season AND competition_id = @competitionId ORDER BY position",
                new { season, competitionId })
            .ToDictionary(r => r.ClubId, r => (int)r.Position);
        if (final.Count == 0) return new SeasonOutcomeView(false, []);

        var names = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM club").ToDictionary(x => x.Id, x => x.Name);
        var rows = new List<SeasonOutcomeRow>();
        string Named(long club) => names.GetValueOrDefault(club, "?");

        // who won it: the club that finished first, and whatever a play-off crowned on top of that
        var structure = WorldLeagues().FirstOrDefault(l => l.CompetitionId == competitionId);
        var titles = structure == null ? [] : ChampionsOf(structure.League.Id);
        if (titles.Count > 0)
            rows.AddRange(titles.Select(t => new SeasonOutcomeRow(t.ClubId, t.Club, final.GetValueOrDefault(t.ClubId),
                OutcomeKinds.Champion, "Champions", t.Tournament.Length > 0 ? t.Tournament : null)));
        else if (final.FirstOrDefault(f => f.Value == 1).Key is var first and > 0)
            rows.Add(new SeasonOutcomeRow(first, Named(first), 1, OutcomeKinds.Champion, "Champions", null));

        // up and down, as the career applied them: the reason is the league's own words
        // a club that played a group another league owns has no place in this league's own final
        // table, and saying it finished 0th is worse than saying nothing
        int? Placed(long club) => final.TryGetValue(club, out var at) ? at : null;
        foreach (var move in (moves ?? Moves(season)).Where(m => m.FromId == competitionId)
                     .OrderBy(m => final.GetValueOrDefault(m.ClubId, 99)))
            rows.Add(new SeasonOutcomeRow(move.ClubId, move.Club, Placed(move.ClubId),
                move.Up ? OutcomeKinds.Promotion : OutcomeKinds.Relegation,
                move.Up ? $"Promoted to {move.To}" : $"Relegated to {move.To}",
                move.Why.Length > 0 ? move.Why : null));

        rows.AddRange(ContinentalPlaces(final, season, structure));
        return new SeasonOutcomeView(true, rows);
    }

    /// <summary>
    /// The clubs of this table a confederation really entered for the edition this season feeds —
    /// next year's, since a European season follows the league one that earned the places. Read
    /// from the entries themselves rather than from the rules, so what it says is what will happen.
    /// </summary>
    List<SeasonOutcomeRow> ContinentalPlaces(Dictionary<long, int> final, int season, WorldLeague? league)
    {
        var entries = _conn.Rows<(string Competition, string Stage, long ClubId)>(
            "SELECT competition, stage, club_id FROM career_cont_entry WHERE edition = @edition", new { edition = season + 1 });
        var names = _conn.Rows<(long Id, string Name)>("SELECT id, name FROM club").ToDictionary(x => x.Id, x => x.Name);
        // what a league place EARNED, so the super cup is not one of them: a club is in it for
        // what it won last season, not for where it finished this one
        var known = PlaceCompetitions().Where(x => x.Competition.Kind == "club").ToList();
        // a club is entered again at every stage it goes through, so the one that says what the
        // season earned is the earliest: the round it came in at, not the round it reached
        // the competitions in the order their body lists them, which is seniority: a club that
        // falls out of the senior one and into the next is entered in both, and what its season
        // earned is the one it went into — the other is where it ended up, not where it qualified
        var seniority = known.Select((x, i) => (x.Competition.Id, i)).ToDictionary(x => x.Id, x => x.i);
        var rows = entries
            .Where(e => final.ContainsKey(e.ClubId))
            .Select(e => (Entry: e, Found: known.FirstOrDefault(x => x.Competition.Id == e.Competition)))
            .Where(x => x.Found.Competition != null)
            .Select(x => (x.Entry, x.Found, At: Math.Max(0, x.Found.Competition.Stages.ToList().FindIndex(s => s.Id == x.Entry.Stage))))
            // one cup a club, the one it entered: most senior first, and the round it came in at
            .GroupBy(x => x.Entry.ClubId)
            .Select(g => g.OrderBy(x => seniority.GetValueOrDefault(x.Entry.Competition, int.MaxValue))
                          .ThenBy(x => x.At).First())
            .Select(x => new SeasonOutcomeRow(x.Entry.ClubId, names.GetValueOrDefault(x.Entry.ClubId, "?"),
                final[x.Entry.ClubId], OutcomeKinds.Continental, x.Found.Competition.Name,
                x.Found.Competition.Stages.FirstOrDefault(s => s.Id == x.Entry.Stage)?.Name))
            .ToList();
        // Until the edition is drawn there are no entries to read — a European season is settled
        // when its first qualifying round comes round, weeks after the league that earned the
        // places has ended. Saying nothing in the meantime reads as nobody having qualified, so
        // the country's places are settled as they stand (CareerGame.Places) — the cup winner,
        // the play-off winner, whoever a place passed down to — and the entries replace them once
        // they exist.
        if (rows.Count == 0 && league != null && NationCodeOf(league.NationId) is { } code
            && TopLeagueOf(code)?.CompetitionId == league.CompetitionId)
        {
            foreach (var (body, competitions) in known.GroupBy(x => x.Body).Select(g => (g.Key, g.Select(x => x.Competition).ToList())))
            foreach (var place in ProjectedPlaces(body, code, season + 1))
            {
                if (place.ClubId is not { } club || !final.ContainsKey(club) || rows.Any(r => r.ClubId == club)) continue;
                var def = competitions.FirstOrDefault(c => c.Id == place.Competition);
                if (def == null) continue;
                var stage = def.Stages.FirstOrDefault(s => s.Id == place.Stage)?.Name;
                rows.Add(new SeasonOutcomeRow(club, names.GetValueOrDefault(club, "?"), final[club], OutcomeKinds.Continental,
                    def.Name, stage is { Length: > 0 } st ? $"{st} — {place.How.ToLowerInvariant()}, not drawn yet" : "not drawn yet"));
            }
        }
        return rows.OrderBy(r => r.Position ?? 99).ThenBy(r => r.Label, StringComparer.Ordinal).ToList();
    }
}
