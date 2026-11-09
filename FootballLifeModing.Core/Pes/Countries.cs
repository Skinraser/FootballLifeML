namespace FootballLifeModing.Core.Pes;

public sealed record Country(int Id, string Name);

/// <summary>Country.bin: the flag id a league's world-file line names as country= (mkflags.countries).</summary>
public static class Countries
{
    public static List<Country> Read(PesTable table)
    {
        var list = new List<Country>();
        for (var i = 0; i < table.Count; i++)
        {
            var r = table.Record(i);
            var name = Bin.CStr(r.Slice(CountryRec.EnglishName, CountryRec.NameLen)).Trim();
            if (name.Length > 0) list.Add(new Country(CountryRec.FlagId(r), name));
        }
        return list.OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }
}
