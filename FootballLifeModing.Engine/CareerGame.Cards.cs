using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;
using FootballLifeModing.Domain.Model;

namespace FootballLifeModing.Engine;

// The figures a message is about, kept beside its text so the inbox can draw it as a card
// (MessageView.Data). Each payload is an anonymous object with a "card" field naming its shape;
// the career app's inbox has one card for each (career/app/shared/message-card.ts). They are
// written on the day, so a card shows what was true when the message came, not what is true now.
public sealed partial class CareerGame
{
    /// <summary>A player as a card shows him: who, where he plays, how old, how good.</summary>
    internal sealed record CardPlayer(long Id, string Name, string Pos, int Age, int Level, string? Nation);

    /// <summary>A club as a card shows it: the crest is drawn from its id, the rest is its line under the name.</summary>
    internal sealed record CardClub(long Id, string Name, string? League, string? Country);

    internal CardPlayer? CardPlayerOf(long id, DateOnly d)
    {
        var p = _conn.Rows<(long Id, string Name, string Birth, long Position, long Level, string? Nation)>("""
            SELECT p.id, p.name, p.birth_date, p.registered_position, p.level, n.name
            FROM player p LEFT JOIN nation n ON n.id = p.nation_id WHERE p.id = @id
            """, new { id }).FirstOrDefault();
        if (p.Name == null) return null;
        var pos = p.Position >= 0 && p.Position < Positions.Names.Length ? Positions.Names[p.Position] : "?";
        return new CardPlayer(p.Id, p.Name, pos, Domain.Model.PlayerItem.AgeAt(p.Birth, d), (int)p.Level, p.Nation);
    }

    internal CardClub CardClubOf(long id)
    {
        var c = _conn.Rows<(string Name, string? League, string? Country)>("""
            SELECT c.name, co.name, n.name
            FROM club c LEFT JOIN competition co ON co.id = c.competition_id LEFT JOIN nation n ON n.id = c.nation_id
            WHERE c.id = @id
            """, new { id }).FirstOrDefault();
        return new CardClub(id, c.Name ?? "?", c.League, c.Country);
    }

    /// <summary>What a fixture is part of, as a card heads it: the league, or the cup and its round.</summary>
    internal (string Competition, string? Stage) CardCompetitionOf(long fixtureId)
    {
        var f = _conn.Rows<(long? Competition, string? Cup, string? Round, long? Leg, string? League)>("""
            SELECT f.competition_id, f.cup, f.cup_round, f.leg, co.name
            FROM fixture f LEFT JOIN competition co ON co.id = f.competition_id WHERE f.id = @fixtureId
            """, new { fixtureId }).FirstOrDefault();
        if (f.Cup == Friendly) return ("Friendly", null);
        if (f.Cup is { } cupId)
        {
            if (AllCups().FirstOrDefault(w => w.Cup.Id == cupId)?.Cup is { } cup)
            {
                var round = cup.Rounds.FirstOrDefault(r => r.Id == f.Round);
                var name = round?.Name ?? f.Round;
                return (cup.Name, round is { Legs: 2 } && f.Leg != null ? $"{name}, {(f.Leg == 1 ? "first" : "second")} leg" : name);
            }
            var european = ContinentalCompetitions().FirstOrDefault(x => x.Competition.Id == cupId).Competition;
            if (european != null) return (european.Name, european.Stages.FirstOrDefault(s => s.Id == f.Round)?.Name ?? f.Round);
        }
        return (f.League ?? "", null);
    }

    /// <summary>A job as its card shows it: the club or country, where you stand against it, and what happened.</summary>
    /// <param name="stage">approach, offered, refused, withdrawn, filled, appointed, resigned or sacked.</param>
    internal object JobCard(string stage, long club, string kind = "club", long? offerId = null, string? reason = null,
                            DateOnly? until = null, string? why = null) => new
    {
        card = "job", stage, offerId, club = CardClubOf(club), job = kind, reason,
        until = until is { } u ? Iso(u) : null, why, standing = StandingOf(club, kind),
        yours = _conn.Rows<(long Club, string Kind)>("SELECT club_id, kind FROM career_job").Select(j => StandingOf(j.Club, j.Kind)).DefaultIfEmpty(0).Max(),
    };

    /// <summary>One of your players as the dressing room sees him today.</summary>
    internal object? CardMoodOf(long playerId, DateOnly d)
    {
        var c = Require();
        if (MyClub(c) is not { } club) return null;
        var morale = MoraleAt(club).GetValueOrDefault(playerId, Morale.Settled);
        var share = PlayingShares(club, YourSeason(c), [playerId]).GetValueOrDefault(playerId);
        var status = StatusOf(club, playerId, d);
        return new
        {
            player = CardPlayerOf(playerId, d), morale = (int)Math.Round(morale), mood = Morale.Word(morale),
            person = PersonOf(playerId).Read(), share = Math.Round(share, 3), expected = Morale.Expected(status), status,
        };
    }

    /// <summary>The dressing room: who, how they feel, and what you promised.</summary>
    /// <param name="stage">unhappy, asked, granted, staying, promised, kept or broken.</param>
    internal object DressingCard(string stage, IEnumerable<long> players, DateOnly d, object? promise = null) => new
    {
        card = "dressing", stage, players = players.Select(id => CardMoodOf(id, d)).Where(x => x != null).ToList(), promise,
    };

    /// <summary>One player of yours changing hands, or a deal for one that came to something else.</summary>
    internal object MoveCard(string stage, long player, long? from, long? to, DateOnly d, long fee = 0, long wage = 0,
                             int? wageShare = null, string? until = null, long? asking = null, long cost = 0) => new
    {
        card = "move", stage, player = CardPlayerOf(player, d), from = from is { } f ? CardClubOf(f) : null,
        to = to is { } t ? CardClubOf(t) : null, fee, wage, wageShare, until, asking, cost,
    };

    /// <summary>A list of players with one thing to say about each.</summary>
    /// <param name="tone">good, bad, warn or neutral: how the list reads at a glance.</param>
    internal object PeopleCard(string tone, IEnumerable<(long Player, long? Club, string? Note, int? Change)> rows, DateOnly d) => new
    {
        card = "people", tone,
        players = rows.Select(r => new
        {
            player = CardPlayerOf(r.Player, d), club = r.Club is { } cl && cl > 0 ? CardClubOf(cl) : null, note = r.Note, change = r.Change,
        }).Where(x => x.player != null).ToList(),
    };

    /// <summary>The same list for players who may already have gone from the database: built from what is known of them.</summary>
    internal object PeopleCardOf(string tone, IEnumerable<(CardPlayer Player, long? Club, string? Note)> rows) => new
    {
        card = "people", tone,
        players = rows.Select(r => new
        {
            player = r.Player, club = r.Club is { } cl && cl > 0 ? CardClubOf(cl) : null, note = r.Note, change = (int?)null,
        }).ToList(),
    };

    /// <summary>A player who has just retired, as he was on his last day (RetireAmong).</summary>
    static CardPlayer Retired((string Name, long Club, int Level, string Why, long Id, int Age, int Position) g) =>
        new(g.Id, g.Name, g.Position >= 0 && g.Position < Positions.Names.Length ? Positions.Names[g.Position] : "?", g.Age, g.Level, null);

    /// <summary>What the board has asked of you, as a list.</summary>
    internal object ObjectivesCard(string stage, string label, IEnumerable<ObjectiveView> asked, long? transferBudget = null) => new
    {
        card = "objectives", stage, label, transferBudget,
        items = asked.Select(o => new { name = o.Name, kind = o.Kind, text = o.Text, detail = o.Detail, weight = o.Weight }).ToList(),
    };

    /// <summary>A bid's card again, for a bid that has moved since it came in.</summary>
    internal object BidCard(OfferView o, long fee, long? asking, string stage, DateOnly d) => new
    {
        card = "bid", offerId = o.Id, buyer = CardClubOf(o.BuyerId), player = CardPlayerOf(o.PlayerId, d), fee, value = o.Value,
        asking, by = o.Expires, stage,
    };

    /// <summary>A loan request's card again, for a request that has moved since it came in.</summary>
    internal object LoanCard(LoanRequestRow r, long wageShare, string stage, DateOnly d)
    {
        var wage = ContractOf(r.PlayerId)?.Wage ?? Economy.Wage(Player(r.PlayerId).Value);
        return new
        {
            card = "loan", requestId = r.Id, club = CardClubOf(r.ClubId), player = CardPlayerOf(r.PlayerId, d), wageShare, wage,
            by = r.Expires, stage,
        };
    }
}
