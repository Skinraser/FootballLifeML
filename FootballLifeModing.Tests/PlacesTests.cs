using Dapper;
using FootballLifeModing.Data;
using FootballLifeModing.Domain;
using FootballLifeModing.Engine;
using FootballLifeModing.Import;
using Xunit;
using static FootballLifeModing.Tests.NewLifeFixture;

namespace FootballLifeModing.Tests;

/// <summary>
/// Reading a town off a club's own name (Domain.Places, docs/fans.md). What matters here is not
/// how many clubs get a city — most never will — but that none of them gets the wrong one.
/// </summary>
public class PlacesTests
{
    [Theory]
    [InlineData("Russia", "Spartak Moscow", "Moscow")]
    [InlineData("Ukraine", "Dynamo Kyiv", "Kyiv")]
    [InlineData("England", "Sheffield Wednesday", "Sheffield")]
    [InlineData("Serbia", "FK Crvena zvezda Beograd", "Beograd")]
    [InlineData("Australia", "Gold Coast United", "Gold Coast")]
    public void A_town_is_read_off_the_name(string nation, string club, string town) =>
        Assert.Equal(town, Places.In(nation, club));

    [Fact]
    public void The_longer_town_wins()
    {
        // both towns are in Argentina's list and the club name holds both; the one that is really
        // the club's home is the longer of the two
        Assert.Equal("Santiago del Estero", Places.In("Argentina", "Club Central Córdoba de Santiago del Estero"));
        Assert.Equal("Córdoba", Places.In("Argentina", "Instituto Córdoba"));
    }

    [Theory]
    [InlineData("Israel", "Hapoel Tel-Aviv", "Tel Aviv")]
    [InlineData("Switzerland", "FC St. Gallen 1879", "St. Gallen")]
    [InlineData("Australia", "St. George City FA", "St George")]
    public void Punctuation_between_the_words_is_not_part_of_the_name(string nation, string club, string town) =>
        Assert.Equal(town, Places.In(nation, club));

    [Fact]
    public void One_town_spelled_two_ways_is_still_one_town()
    {
        // which is the whole point of putting them in the same entry: two clubs are only in the
        // same city if the city comes out as the same string
        Assert.Equal(Places.In("Czechia", "Sparta Prague"), Places.In("Czechia", "SK Slavia Praha"));
        Assert.Equal(Places.In("Russia", "Pari Nizhniy Novgorod"), Places.In("Russia", "Pobeda Nizhny Novgorod"));
        Assert.Equal(Places.In("Austria", "First Vienna FC"), Places.In("Austria", "FAC Wien"));
    }

    [Theory]
    // The words two clubs of one country share most often are not towns but the word for "club" —
    // every one of these came out of an earlier attempt at guessing, which is why there is a list.
    // The club's real town may well be read off these names; what must never happen is the word
    // below coming back as the city.
    [InlineData("Romania", "ACS Progresul Mogoşoaia", "Progresul")]
    [InlineData("Israel", "Hapoel Katamon", "Hapoel")]
    [InlineData("Denmark", "Lyngby Boldklub", "Boldklub")]
    [InlineData("Azerbaijan", "Neftçi Peşəkar Futbol Klubu", "Klubu")]
    [InlineData("Italy", "Città di Gela", "Città")]
    [InlineData("Brazil", "Athletic Club SAF", "SAF")]
    [InlineData("Türkiye", "Bandırma Spor", "Spor")]
    [InlineData("Chile", "Club de Deportes Limache", "Deportes")]
    public void A_word_meaning_club_is_never_the_town(string nation, string club, string word) =>
        Assert.NotEqual(word, Places.In(nation, club));

    [Fact]
    public void Those_names_are_read_for_the_town_they_do_carry()
    {
        Assert.Equal("Mogoşoaia", Places.In("Romania", "ACS Progresul Mogoşoaia"));
        // Lyngby Boldklub is the one here that was also looked up, and the lookup is finer than
        // the reading: the town's own name is Kongens Lyngby
        Assert.Equal("Kongens Lyngby", Places.In("Denmark", "Lyngby Boldklub"));
        Assert.Equal("Gela", Places.In("Italy", "Città di Gela"));
        Assert.Equal("Limache", Places.In("Chile", "Club de Deportes Limache"));
        // and where the name carries none, none is invented
        Assert.Null(Places.In("Brazil", "Athletic Club SAF"));
    }

    [Fact]
    public void A_town_is_a_whole_word_and_not_the_start_of_one()
    {
        Assert.Equal("Adana", Places.In("Türkiye", "Adana Demirspor A.Ş."));
        Assert.Null(Places.In("Türkiye", "Adanaspor"));
    }

    [Theory]
    // Turkish clubs carry the town in the club word itself, which is a spelling like any other
    [InlineData("Türkiye", "Trabzonspor A.Ş.", "Trabzon")]
    [InlineData("Türkiye", "Bursaspor", "Bursa")]
    [InlineData("Türkiye", "MKE Ankaragücü", "Ankara")]
    // and Swedish ones put the town in the genitive
    [InlineData("Sweden", "Halmstads BK", "Halmstad")]
    [InlineData("Sweden", "IFK Norrköping FK", "Norrköping")]
    // as do French ones, in the adjective
    [InlineData("France", "Stade Brestois 29", "Brest")]
    public void A_town_hidden_in_a_longer_word_is_still_the_town(string nation, string club, string town) =>
        Assert.Equal(town, Places.In(nation, club));

    [Fact]
    public void A_region_in_the_name_does_not_move_the_club_to_its_capital()
    {
        // FC Thun Berner Oberland plays in Thun. Reading "Berner" as Bern put it sixty miles away
        // and handed it the wrong derby, which is exactly the failure this whole list exists to
        // avoid — so the spelling came out and the town stands on its own.
        Assert.Equal("Thun", Places.In("Switzerland", "FC Thun Berner Oberland"));
        Assert.Equal("Bern", Places.In("Switzerland", "FC Prishtina Bern"));
    }

    [Fact]
    public void One_town_spelled_two_ways_in_one_country_is_one_town()
    {
        // Moldova writes the same two towns with a cedilla and with a comma below, and two clubs
        // are only in the same city if the city comes out as the same string
        Assert.Equal(Places.In("Moldova", "CSF Bălţi"), Places.In("Moldova", "FC Atletico Bălți"));
        Assert.Equal(Places.In("Moldova", "FC Zimbru Chişinău"), Places.In("Moldova", "FC Chișinău"));
    }

    [Fact]
    public void A_country_nobody_has_been_through_has_no_towns()
    {
        Assert.Null(Places.In("Narnia", "Cair Paravel City"));
        Assert.Null(Places.In(null, "Cair Paravel City"));
    }

    [Fact]
    public void Every_town_in_the_list_is_a_town_in_exactly_one_country()
    {
        // a sanity check on the table itself: nothing blank, nothing duplicated inside a country
        foreach (var group in Places.All.GroupBy(p => p.Nation))
        {
            Assert.All(group, p => Assert.False(string.IsNullOrWhiteSpace(p.Town)));
            Assert.Equal(group.Count(), group.Select(p => p.Town).Distinct().Count());
        }
    }

    // ---- the ones that had to be looked up ----

    [Fact]
    public void A_name_that_says_no_town_gets_one_looked_up()
    {
        // No rule will ever read London off "Arsenal" or Cairo off "Zamalek". Those towns were
        // looked up a club at a time and live in cities.tsv, which is the only honest way to have
        // them at all.
        Assert.True(Places.LookedUpCount > 1000,
            $"the looked-up towns should run to thousands, not {Places.LookedUpCount}");
        Assert.Equal("Cairo", Places.In("Egypt", "Zamalek Sporting Club"));
    }

    [Fact]
    public void A_looked_up_town_beats_a_reading_of_the_name()
    {
        // Tigre is a town in the list, so reading the name of Club Atlético Tigre gives "Tigre" —
        // the partido. The club actually plays in Victoria, inside it, and somebody looked that
        // up. The lookup is a source; the reading is only ever a rule, so the source wins.
        Assert.Equal("Victoria", Places.In("Argentina", "Club Atlético Tigre"));
        Assert.Equal("Tigre", Places.In("Argentina", "Some Other Club de Tigre"));
    }

    [Fact]
    public void The_derbies_everybody_knows_are_there()
    {
        // The point of all of it. None of these names says its town, so every one of them had to
        // be looked up, and if any pair stops matching there is a famous derby the game no longer
        // knows about.
        foreach (var (nation, a, b) in new[]
                 {
                     ("England", "Liverpool", "Everton"),
                     ("Scotland", "Celtic", "Rangers"),
                     ("Italy", "Juventus", "Torino"),
                     ("Italy", "S.S. Lazio", "AS Roma"),
                     ("Egypt", "Al-Ahly Sporting Club", "Zamalek Sporting Club"),
                 })
        {
            var one = Places.In(nation, a);
            Assert.False(string.IsNullOrEmpty(one), $"{a} has no town");
            Assert.Equal(one, Places.In(nation, b));
        }
    }

    // ---- and the same thing where it is actually used ----

    [Fact]
    public void The_import_puts_a_club_in_its_town()
    {
        using var tmp = new TempDir();
        var src = tmp.Sub("NewLife");
        Write(src, "Europe",
            [new("1", "Manchester United", 204, "Premier League"),
             new("2", "Manchester City", 204, "Premier League"),
             new("3", "Wanderers Athletic", 204, "Premier League")],
            Enumerable.Range(0, 3).SelectMany(c =>
                Enumerable.Range(0, 11).Select(i => new Player($"{c}{i:00}", $"Player {c}-{i}", "2000-05-17", $"{c + 1}"))));
        using var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        NewLifeImporter.Import(db, src);

        var cities = db.Connection.Rows<(string Name, string? City)>("SELECT name, city FROM club ORDER BY name");
        Assert.Equal("Manchester", cities.Single(c => c.Name == "Manchester City").City);
        Assert.Equal("Manchester", cities.Single(c => c.Name == "Manchester United").City);
        // and a club nobody has heard of, whose name says nothing, has no town — which is not a
        // failure, it is simply all that is known about it
        Assert.Null(cities.Single(c => c.Name == "Wanderers Athletic").City);
    }

    [Fact]
    public void Filling_the_towns_again_leaves_the_ones_somebody_typed()
    {
        using var tmp = new TempDir();
        var src = tmp.Sub("NewLife");
        Write(src, "Europe",
            [new("1", "Manchester United", 204, "Premier League"), new("2", "Arsenal", 204, "Premier League")],
            Enumerable.Range(0, 22).Select(i => new Player($"{i:00}", $"Player {i}", "2000-05-17", $"{i % 2 + 1}")));
        using var db = WorldDb.Open(Path.Combine(tmp.Path, "world.fl26db"));
        NewLifeImporter.Import(db, src);
        db.Connection.Execute("UPDATE club SET city = 'London' WHERE name = 'Arsenal'");

        Assert.Equal(0, db.FillCities());   // nothing left to find
        Assert.Equal("London", db.Connection.ExecuteScalar<string>("SELECT city FROM club WHERE name = 'Arsenal'"));
    }

    [Fact]
    public void Two_clubs_in_one_town_are_each_other_s_derby()
    {
        var (tmp, db, clubs) = CareerTests.League();
        using (tmp)
        using (db)
        {
            // the city is read before the career starts, exactly as it would be in a world that
            // came through the import
            db.Connection.Execute("UPDATE club SET city = 'Verona' WHERE id IN @ids",
                new { ids = new[] { clubs[2], clubs[5] } });
            var game = new CareerGame(db);
            game.Start("Test Manager", clubs[2], season: 2026, seed: 7);
            Assert.Equal(clubs[5], game.RivalOf(clubs[2]));
        }
    }
}
