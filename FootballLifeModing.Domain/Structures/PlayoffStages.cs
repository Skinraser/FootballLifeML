namespace FootballLifeModing.Domain.Structures;

/// <summary>
/// A play-off read as the rounds it is played in, however its file writes it. A file may name the
/// rounds itself — saying for each one where its winners and its losers go — or give one of the
/// fixed formats, which is the same thing said shorter. Everything downstream reads stages, so
/// the two kinds of file need no separate code anywhere else.
/// </summary>
public static class PlayoffStages
{
    /// <summary>The ids the fixed formats have always used, kept so older saves still read.</summary>
    public static string IdOf(int round, int rounds) =>
        round == rounds - 1 ? "po-final" : round == rounds - 2 ? "po-semi" : $"po-r{round + 1}";

    public static string NameOf(int round, int rounds) =>
        round == rounds - 1 ? "Final" : round == rounds - 2 ? "Semi-finals" : $"Round {round + 1}";

    /// <summary>How many clubs a run of places covers, first to last inclusive.</summary>
    public static int Span(List<int> places)
    {
        var from = places.Count > 0 ? places[0] : 0;
        var to = places.Count > 1 ? places[^1] : from;
        return from == 0 ? 0 : Math.Max(0, to - from + 1);
    }

    /// <summary>The clubs a play-off takes from the tables: its own run and every run that joins it.</summary>
    public static int Entrants(Playoff p) =>
        p.Stages.Count > 0
            ? p.Stages.Sum(st => st.From.Where(f => f.Stage == null).Sum(f => Span(f.Places) + (f.Best ?? 0)))
            : Span(p.Places) + p.Join.Sum(j => Span(j.Places)) + (p.Best ?? 0);

    /// <summary>
    /// The stages, in the order they are played. A file that writes them out is taken as it is; a
    /// file with a format has them worked out: as many rounds as the field needs, the first taking
    /// the clubs off the tables and each later one the winners of the one before.
    /// </summary>
    public static List<PlayoffStage> Of(Playoff p)
    {
        if (p.Stages.Count > 0) return p.Stages;
        // the club of the division above waits for the last round, so it adds a round of its own
        // rather than a place in the first: three clubs playing for one place need a round to go
        // from three to two and another to go from two to one, and then it plays the survivor.
        // Counting it among the entrants makes a bracket a round too short, which leaves the last
        // round with the defender and two clubs still in it.
        var teams = Entrants(p);
        var rounds = Math.Max(1, (teams < 2 ? 0 : (int)Math.Ceiling(Math.Log2(teams))) + (p.Against == null ? 0 : 1));
        var list = new List<PlayoffStage>();
        for (var k = 0; k < rounds; k++)
        {
            var last = k == rounds - 1;
            var semi = k == rounds - 2;
            list.Add(new PlayoffStage
            {
                Id = IdOf(k, rounds),
                Name = NameOf(k, rounds),
                Legs = p.Format.Contains("legs2") ? 2
                     : last && p.Format.Contains("final2") ? 2
                     : semi && (p.Format.Contains("semis2") || p.Format.Contains("eliminator2")) ? 2
                     : 1,
                Date = last ? p.Final : null,
                From = k == 0
                    ? [new StageSource { League = p.In, Group = p.Group, Places = p.Places },
                       .. p.Join.Select(j => new StageSource { League = j.League ?? p.In, Group = j.Group, Places = j.Places }),
                       .. p.Best is > 0 ? [new StageSource { Best = p.Best }] : new List<StageSource>()]
                    : [new StageSource { Stage = IdOf(k - 1, rounds), Of = StageOutcome.Winners }],
                // The fixed formats settle one place, in the last round, and nothing else moves.
                // A promotion play-off is won — its winner goes up; a relegation one is survived
                // — its winner keeps the place it had and the club beaten in it goes down.
                WinnersTo = last && p.For == PlayoffPurposes.Promotion ? NullIfBlank(p.To) : null,
                LosersTo = last && p.For == "relegation" ? NullIfBlank(p.To) : null,
            });
        }
        return list;
    }

    static string? NullIfBlank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    /// <summary>
    /// Every club this play-off takes out of a league, by the league it sends them to: what a
    /// league loses through it, next to what its relegation rows take directly.
    /// </summary>
    public static Dictionary<string, int> Leaving(Playoff p)
    {
        var out_ = new Dictionary<string, int>(StringComparer.Ordinal);
        var stages = Of(p);
        var byId = stages.ToDictionary(st => st.Id, StringComparer.OrdinalIgnoreCase);
        foreach (var stage in stages)
        {
            var clubs = Size(stage, byId, stages);
            // a round halves its field: half win it, half lose it
            Add(stage.WinnersTo, clubs / 2 + clubs % 2);
            Add(stage.LosersTo, clubs / 2);
        }
        return out_;

        void Add(string? to, int n)
        {
            if (to == null || byId.ContainsKey(to) || n <= 0) return;   // a stage, not a league
            out_[to] = out_.GetValueOrDefault(to) + n;
        }
    }

    /// <summary>
    /// How many clubs a stage holds, following its sources back through the bracket. A file can
    /// name rounds in a circle — round two taking the semi-final's winners while the semi-final
    /// takes round two's — and a reader that simply followed it would never come back, so every
    /// round is counted at most once on a path and a circle counts as nothing.
    /// </summary>
    public static int Size(PlayoffStage stage, Dictionary<string, PlayoffStage> byId, List<PlayoffStage> stages) =>
        Size(stage, byId, stages, []);

    static int Size(PlayoffStage stage, Dictionary<string, PlayoffStage> byId, List<PlayoffStage> stages,
                    HashSet<string> seen)
    {
        if (!seen.Add(stage.Id)) return 0;
        var n = 0;
        foreach (var from in stage.From)
        {
            if (from.Stage == null) { n += Span(from.Places) + (from.Best ?? 0); continue; }
            if (!byId.TryGetValue(from.Stage, out var earlier) || earlier == stage) continue;
            var there = Size(earlier, byId, stages, seen);
            n += from.Of == StageOutcome.Losers ? there / 2 : there / 2 + there % 2;
        }
        seen.Remove(stage.Id);
        return n;
    }

    /// <summary>The rounds this play-off names in a circle, which can never be played.</summary>
    public static List<string> Circular(Playoff p)
    {
        var stages = Of(p);
        var byId = stages.ToDictionary(st => st.Id, StringComparer.OrdinalIgnoreCase);
        var bad = new List<string>();
        foreach (var stage in stages)
            if (Reaches(stage, stage, byId, [])) bad.Add(stage.Name.Length > 0 ? stage.Name : stage.Id);
        return bad;
    }

    static bool Reaches(PlayoffStage from, PlayoffStage target, Dictionary<string, PlayoffStage> byId, HashSet<string> seen)
    {
        if (!seen.Add(from.Id)) return false;
        foreach (var source in from.From)
        {
            if (source.Stage == null || !byId.TryGetValue(source.Stage, out var earlier)) continue;
            if (earlier == target || Reaches(earlier, target, byId, seen)) return true;
        }
        return false;
    }
}
