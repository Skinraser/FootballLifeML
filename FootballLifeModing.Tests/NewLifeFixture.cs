using System.Text;
using FootballLifeModing.Domain.Schema;

namespace FootballLifeModing.Tests;

/// <summary>Writes a small NewLife part in the release's own CSV layout.</summary>
static class NewLifeFixture
{
    public record Club(string Id, string Name, int Country, string League);
    public record Player(string Id, string Name, string BirthDate, string ClubId, string Nationality = "204", string Age = "", string? GameId = null, string Position = "CF", int Ability = 70);

    static readonly string[] Extra = ["Stronger Foot", "Registered Position", "Nationality", "Age"];

    public static string Write(string dir, string part, IEnumerable<Club> clubs, IEnumerable<Player> players)
    {
        var d = Directory.CreateDirectory(Path.Combine(dir, part)).FullName;
        var sb = new StringBuilder("newlife_id,in_game,name,country,league,home_kit,away_kit,game_id\n");
        foreach (var c in clubs) sb.Append($"{c.Id},0,\"{c.Name}\",{c.Country},{c.League},plain #ff0000 #ffffff #ffffff,,\n");
        File.WriteAllText(Path.Combine(d, "clubs.csv"), sb.ToString());

        var headers = Schemas.Player.Fields.Where(f => f.SourceHeader != null && f.SourceHeader != "name" && f.SourceHeader != "birth_date")
            .Select(f => f.SourceHeader!).Where(h => !Extra.Contains(h)).ToList();
        sb.Clear().Append("newlife_id,game_id,name,birth_date,club_id,").AppendJoin(',', Extra).Append(',').AppendJoin(',', headers).Append('\n');
        foreach (var p in players)
        {
            sb.Append($"{p.Id},{p.GameId},\"{p.Name}\",{p.BirthDate},{p.ClubId},Right,{p.Position},{p.Nationality},{p.Age},");
            sb.AppendJoin(',', headers.Select(h => Value(h, p))).Append('\n');
        }
        File.WriteAllText(Path.Combine(d, "players.csv"), sb.ToString());
        File.WriteAllText(Path.Combine(d, "newlife.json"), "{\"version\": \"test\", \"part\": {\"name\": \"" + part + "\"}}");
        return d;
    }

    static string Value(string header, Player p)
    {
        var f = Schemas.Player.Fields.First(x => x.SourceHeader == header);
        return f.Kind switch
        {
            FieldKind.Bool => "0",
            _ when Schemas.Abilities.Contains(header) => p.Ability.ToString(),
            _ when header == "Height (cm)" => "180",
            _ when header == "Weight (kg)" => "75",
            _ => f.Min.ToString(),
        };
    }
}
