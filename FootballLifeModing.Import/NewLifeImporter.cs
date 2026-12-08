using FootballLifeModing.Domain;
using System.Globalization;
using FootballLifeModing.Domain.Model;
using FootballLifeModing.Domain.Schema;
using FootballLifeModing.Core.Pes;
using FootballLifeModing.Data;

namespace FootballLifeModing.Import;

public sealed record ImportResult(int Parts, long Nations, long Competitions, long Clubs, long Players, long Issues, TimeSpan Took);

/// <summary>
/// The first import of a NewLife release into an empty database (docs/import-newlife.md).
/// Nothing is generated: clubs, leagues and squads are as the source has them, and anything
/// odd is recorded in import_issue for the database to show. Re-importing with a review of
/// conflicts is a later step, so a database that already has NewLife data is refused.
/// </summary>
public static class NewLifeImporter
{
    public const string Source = "newlife";
    public const int SmallSquad = LeagueCheck.MinSquad;

    /// <param name="countryBin">Optional: FL26's Country.bin, for the countries' real names.</param>
    /// <param name="nationsFile">Optional: data/nations.csv, names, codes and confederations (Country.bin's names win).</param>
    public static ImportResult Import(WorldDb db, string path, string? countryBin = null, IProgress<string>? progress = null, string? nationsFile = null)
    {
        var started = DateTime.Now;
        var parts = NewLifePart.Find(path);
        if (db.Connection.QuerySingleLong("SELECT count(*) FROM source_link WHERE source = 'newlife'") > 0)
            throw new InvalidOperationException("this database already has a NewLife import; re-importing with a review of changes isn't there yet. Start a new database to import again.");

        var names = CountryNames.Known().ToDictionary(k => k.Key, k => new NationName(k.Key, k.Value, null, 0));
        if (nationsFile != null && File.Exists(nationsFile))
            foreach (var n in CountryNames.Load(nationsFile)) names[n.GameId] = n;
        if (countryBin != null)
            foreach (var c in Countries.Read(PesDb.Load(System.IO.Path.GetDirectoryName(countryBin)!, "Country")))
                names[c.Id] = names.TryGetValue(c.Id, out var n) ? n with { Name = c.Name } : new NationName(c.Id, c.Name, null, 0);

        using var tx = db.Connection.BeginTransaction();
        using var nations = new BulkWriter(db, tx, Schemas.Nation);
        using var competitions = new BulkWriter(db, tx, Schemas.Competition);
        using var clubs = new BulkWriter(db, tx, Schemas.Club);
        using var players = new BulkWriter(db, tx, Schemas.Player, "level");
        using var links = new RowWriter(db, tx, "source_link", "entity", "entity_id", "source", "source_id");
        using var issues = new RowWriter(db, tx, "import_issue", "source", "kind", "entity", "entity_id", "message");

        var nationIds = new Dictionary<int, long>();
        var nationNames = new Dictionary<long, string>();
        long issueCount = 0;
        void Issue(string kind, string entity, long? id, string message)
        {
            issues.Write(Source, kind, entity, id, message);
            issueCount++;
        }

        long NationOf(int gameId)
        {
            if (nationIds.TryGetValue(gameId, out var id)) return id;
            id = nationIds.Count + 1;
            var known = names.GetValueOrDefault(gameId);
            if (known == null) Issue("nation_unnamed", "nation", id, $"country {gameId} has no name yet");
            var nationName = known?.Name ?? $"Country {gameId}";
            nations.Write(id, [nationName, known?.Code, (long)(known?.Confederation ?? 0), (long)gameId]);
            nationIds[gameId] = id;
            nationNames[id] = nationName;
            return id;
        }

        // ---- clubs and leagues ----
        var clubIds = new Dictionary<string, long>();
        var competitionIds = new Dictionary<(int, string), long>();
        var clubNames = new Dictionary<(long, string), long>();
        foreach (var part in parts)
        {
            progress?.Report($"{part.Name}: clubs");
            using var s = part.Open("clubs.csv");
            foreach (var r in Csv.Read(s))
            {
                var id = clubIds.Count + 1L;
                var country = int.Parse(r["country"], CultureInfo.InvariantCulture);
                var nation = NationOf(country);
                long? competition = null;
                var league = r["league"].Trim();
                if (league.Length > 0)
                {
                    if (!competitionIds.TryGetValue((country, league), out var cid))
                    {
                        cid = competitionIds.Count + 1;
                        competitions.Write(cid, [league, nation, league]);
                        links.Write("competition", cid, Source, $"{country}/{league}");
                        competitionIds[(country, league)] = cid;
                    }
                    competition = cid;
                }
                else Issue("club_no_league", "club", id, $"{r["name"]} has no league in the source");

                // name, short name, nation, league, team above, city, kits — in the order
                // Schemas.Club declares them. The source carries no city, so the one town the
                // club's own name is legible about is read off it (Domain.Places, docs/fans.md);
                // most clubs have none, and that is the ordinary case rather than a failure.
                clubs.Write(id, [r["name"], null, nation, competition, null,
                    Places.In(nationNames.GetValueOrDefault(nation), r["name"]),
                    Blank(r["home_kit"]), Blank(r["away_kit"]), null /* kit_folder: filled by Assign kits */]);
                links.Write("club", id, Source, r["newlife_id"]);
                clubIds[r["newlife_id"]] = id;
                if (clubNames.TryGetValue((nation, r["name"]), out var twin))
                    Issue("club_duplicate_name", "club", id, $"{r["name"]}: a second club of this name in the same country (the other is #{twin})");
                else clubNames[(nation, r["name"])] = id;
            }
        }

        // ---- players ----
        var fields = Schemas.Player.Fields;
        var column = fields.Select((f, i) => (f.Column, i)).ToDictionary(x => x.Column, x => x.i);
        var squad = new Dictionary<long, int>();
        long playerCount = 0;
        foreach (var part in parts)
        {
            progress?.Report($"{part.Name}: players");
            using var s = part.Open("players.csv");
            foreach (var r in Csv.Read(s))
            {
                var id = ++playerCount;
                var values = new object?[fields.Count];
                var name = r["name"];
                for (var i = 0; i < fields.Count; i++)
                {
                    var f = fields[i];
                    switch (f.Column)
                    {
                        case "birth_date_approx":
                            values[i] = r["birth_date"].EndsWith("-01-01") || r["birth_date"].EndsWith("-08-31") ? 1L : 0L;
                            continue;
                        case "nation_id":
                            values[i] = int.TryParse(r["Nationality"], CultureInfo.InvariantCulture, out var nat) ? NationOf(nat) : null;
                            if (values[i] == null) Issue("player_no_nationality", "player", id, $"{name} has no nationality");
                            continue;
                        case "club_id":
                            values[i] = r["club_id"].Length == 0 ? null : clubIds.TryGetValue(r["club_id"], out var cl) ? cl : null;
                            if (values[i] is long club) squad[club] = squad.GetValueOrDefault(club) + 1;
                            else if (r["club_id"].Length > 0) Issue("player_unknown_club", "player", id, $"{name}: club {r["club_id"]} isn't in the source");
                            continue;
                    }
                    if (f.SourceHeader == null) { values[i] = f.Empty; continue; }
                    values[i] = Convert(f, r[f.SourceHeader], out var problem);
                    if (problem != null) Issue("player_bad_value", "player", id, $"{name}: {problem}");
                }

                var age = PlayerItem.AgeAt(r["birth_date"], new DateOnly(2026, 7, 1));
                if (int.TryParse(r["Age"], out var given) && Math.Abs(given - age) > 1)
                    Issue("player_age_mismatch", "player", id, $"{name}: age {given} in the source, {age} by birth date {r["birth_date"]} on 2026-07-01");

                players.Write(id, values, PlayerLevel.Of(c => (long)values[column[c]]!));
                links.Write("player", id, Source, r["newlife_id"]);
                if (playerCount % 50000 == 0) progress?.Report($"{part.Name}: {playerCount:N0} players");
            }
        }

        foreach (var club in clubIds.Values)
        {
            var n = squad.GetValueOrDefault(club);
            if (n < SmallSquad) Issue("club_small_squad", "club", club, $"{n} players (fewer than {SmallSquad})");
        }

        db.SetMeta("newlife_version", parts.Select(p => p.Version).FirstOrDefault(v => v != null), tx);
        db.SetMeta("newlife_parts", string.Join("; ", parts.Select(p => p.Name)), tx);
        db.SetMeta("newlife_imported", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), tx);
        progress?.Report("saving");
        tx.Commit();
        return new ImportResult(parts.Count, nationIds.Count, competitionIds.Count, clubIds.Count, playerCount, issueCount, DateTime.Now - started);
    }

    /// <summary>A source value as the field's database value; out-of-range numbers are clamped and reported.</summary>
    static object? Convert(FieldDef f, string text, out string? problem)
    {
        problem = null;
        switch (f.Kind)
        {
            case FieldKind.Text or FieldKind.Date:
                return text;
            case FieldKind.Bool:
                return text == "1" ? 1L : 0L;
            case FieldKind.Choice:
                var at = Array.IndexOf(f.Choices!, text);
                if (at >= 0) return (long)at;
                if (int.TryParse(text, out var n) && n >= 0 && n < f.Choices!.Length) return (long)n;
                problem = $"{f.Label} '{text}' is not one of {string.Join(", ", f.Choices!)}";
                return 0L;
            default:
                if (!long.TryParse(text, CultureInfo.InvariantCulture, out var v))
                {
                    problem = $"{f.Label} '{text}' is not a number";
                    return f.Empty;
                }
                if (f.Max != 0 && (v < f.Min || v > f.Max))
                {
                    problem = $"{f.Label} {v} is outside {f.Min}..{f.Max}";
                    v = Math.Clamp(v, f.Min, f.Max);
                }
                return v;
        }
    }

    static string? Blank(string s) => string.IsNullOrWhiteSpace(s) ? null : s;
}
