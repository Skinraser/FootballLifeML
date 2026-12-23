using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Engine.Sim;

namespace FootballLifeModing.Engine;

// A move a player wanted and his club turned down (docs/contracts.md, part 6). A club bids for a
// man and offers him a wage; his club says no; and if the move was one he wanted — a bigger club,
// a good deal more money — he does not forget it. He will not sign a new deal where he is, and
// when his contract runs out he joins the club that wanted him, on the terms it offered, as a free
// agent: what it could not buy, it waits for. The same goes for your players and for your bids.
public sealed partial class CareerGame
{
    /// <summary>
    /// How near the end of his deal a refused bid has to come for a man to wait it out: further
    /// off, the club that wanted him has moved on long before he could join it.
    /// </summary>
    const int SuitorMonths = 24;

    /// <summary>
    /// His club has turned down a bid for him. If he wanted the move, it is written down: he will
    /// not sign again there, and when his deal ends he goes to the club that bid.
    /// </summary>
    /// <param name="wage">What the bidding club offered him a week.</param>
    /// <returns>Whether he minded: the move was one he wanted.</returns>
    internal bool Turned(long player, long club, long suitor, long wage, DateOnly d)
    {
        var c = Require();
        // he knows where he is going already
        if (AgreedOf(player) != null) return false;
        if (ContractOf(player) is not { } deal || deal.ClubId != club) return false;
        if (string.CompareOrdinal(deal.Ends, Iso(d.AddMonths(SuitorMonths))) > 0) return false;
        var p = _conn.Rows<(long Level, string Birth)>("SELECT level, birth_date FROM player WHERE id = @player", new { player }).FirstOrDefault();
        if (p.Birth == null) return false;
        var age = Domain.Model.PlayerItem.AgeAt(p.Birth, d);
        if (!Wishes.WantsMove(Personality.Of(c.Seed, player), (int)p.Level, ClubStrength(club), ClubStrength(suitor), age, wage, deal.Wage))
            return false;
        _conn.Execute("""
            INSERT INTO career_suitor (player_id, club_id, suitor_id, wage, since) VALUES (@player, @club, @suitor, @wage, @since)
            ON CONFLICT(player_id) DO UPDATE SET club_id = excluded.club_id, suitor_id = excluded.suitor_id,
                wage = excluded.wage, since = excluded.since
            """, new { player, club, suitor, wage, since = Iso(d) });
        if (club == MyClub(c))
            Send(d, "contract", $"{PlayerName(player)} wanted that move",
                $"{PlayerName(player)} wanted to join {ClubName(suitor)} and will not sign a new contract with you. "
                + $"When his deal ends he goes to them on a free, unless you sell him first.",
                "player", player, importance: Importance.Stop,
                data: new { card = "suitor", player = CardPlayerOf(player, d), suitor = CardClubOf(suitor), wage, ends = deal.Ends,
                            value = Economy.Value((int)p.Level, age) });
        return true;
    }

    /// <summary>The club that wanted a man and was turned down by the club he is at, if there is one.</summary>
    internal (long Suitor, long Wage)? SuitorOf(long player, long club) =>
        _conn.Rows<(long Suitor, long Wage)>("SELECT suitor_id, wage FROM career_suitor WHERE player_id = @player AND club_id = @club",
            new { player, club }).Select(x => ((long, long)?)x).FirstOrDefault();

    /// <summary>
    /// The men whose deals have just ended and who had a club waiting for them: each joins it on the
    /// terms it offered, if it can still pay them. One it cannot is a free agent like any other.
    /// </summary>
    internal void JoinSuitors(IEnumerable<(long Player, long Club)> ended, DateOnly d)
    {
        var c = Require();
        var yours = MyClub(c);
        var news = new List<string>();
        var newsCards = new List<(long, long?, string?, int?)>();
        foreach (var (player, club) in ended)
        {
            if (SuitorOf(player, club) is not { } s || s.Suitor == club) continue;
            _conn.Execute("DELETE FROM career_suitor WHERE player_id = @player", new { player });
            var room = _conn.Rows<(long Budget, long Bill)>("SELECT wage_budget, wage_bill FROM career_club WHERE club_id = @club",
                new { club = s.Suitor }).FirstOrDefault();
            if (room.Budget > 0 && room.Bill + s.Wage > room.Budget) continue;
            var p = _conn.Rows<(string Name, long Level, string Birth)>("SELECT name, level, birth_date FROM player WHERE id = @player",
                new { player }).First();
            var age = Domain.Model.PlayerItem.AgeAt(p.Birth, d);
            var status = StatusIn(Squad(s.Suitor, d), player, (int)p.Level, age);
            var rng = Seeded.Rng(c.Seed, 31, player * 10_000 + d.DayNumber);
            Move(player, null, s.Suitor, 0, s.Wage, Contracts.Years(age, status), status,
                Contracts.ReleaseClause(Economy.Value((int)p.Level, age), status), d);
            if (s.Suitor == yours)
                Send(d, "transfer", $"{p.Name} joins you",
                    $"{p.Name}'s contract at {ClubName(club)} has run out, and he has joined you on a free, on the €{Money(s.Wage)} a week you offered.",
                    "player", player, importance: Importance.Stop,
                    data: MoveCard("signed", player, club, s.Suitor, d, wage: s.Wage));
            else if (club == yours || p.Level >= 78)
            {
                news.Add($"{p.Name} ({ClubName(club)} to {ClubName(s.Suitor)})");
                newsCards.Add((player, s.Suitor, $"from {ClubName(club)}", null));
            }
        }
        if (news.Count > 0) Send(d, "news", "Joining the clubs that wanted them", string.Join("; ", news) + ".", data: PeopleCard("neutral", newsCards, d));
    }
}
