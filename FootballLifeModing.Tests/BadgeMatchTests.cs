using FootballLifeModing.Api;
using FootballLifeModing.Domain.Structures;

namespace FootballLifeModing.Tests;

/// <summary>
/// Matching our league and club names to the football-logos.cc catalogue. A league is matched
/// more strictly than a club: the wrong league logo is wrong on every one of its clubs' screens.
/// </summary>
public class BadgeMatchTests
{
    static readonly Catalogue Logos = new("test", "2026-10-28", new()
    {
        ["england"] = [new CatalogueLogo("english-premier-league", "Premier League", "p.png")],
        ["germany"] = [new CatalogueLogo("bundesliga", "Bundesliga", "b.png")],
        ["ghana"] = [new CatalogueLogo("ghana-premier-league", "Premier League", "g.png"), new CatalogueLogo("vision-fc", "Vision FC", "v.png")],
        ["qatar"] = [new CatalogueLogo("qatar-sc", "Qatar SC", "q.png")],
        ["australia"] = [new CatalogueLogo("football-australia", "Football Australia", "a.png")],
        ["italy"] = [new CatalogueLogo("serie-d", "Serie D", "d.png")],
        ["spain"] = [new CatalogueLogo("la-liga", "La Liga", "l.png"), new CatalogueLogo("real-madrid", "Real Madrid", "r.png")],
        ["uruguay"] = [new CatalogueLogo("liverpool-fc-montevideo", "Liverpool", "u.png")],
        ["south-korea"] = [new CatalogueLogo("daegu-fc", "Daegu FC", "k.png")],
        ["russia"] = [new CatalogueLogo("dynamo-moscow", "Dynamo Moscow", "dm.png"), new CatalogueLogo("krylya", "Krylya Sovetov", "ks.png")],
        ["romania"] = [new CatalogueLogo("cfr-cluj", "CFR Cluj", "c.png")],
        ["portugal"] = [new CatalogueLogo("cd-aves", "CD Aves", "a.png")],
        ["brazil"] = [new CatalogueLogo("botafogo-sp", "Botafogo SP", "bs.png"), new CatalogueLogo("botafogo-pb", "Botafogo PB", "bp.png")],
        ["czechia"] = [new CatalogueLogo("dukla-prague", "Dukla Prague", "dp.png")],
    });

    static string? Slug(string country, string name, bool league) =>
        BadgeFetcher.Find(Logos, country, name, league)?.Slug;

    [Fact]
    public void A_league_takes_the_logo_of_its_own_name()
    {
        Assert.Equal("bundesliga", Slug("germany", "Bundesliga", league: true));
        // a group of one league is still that league
        Assert.Equal("serie-d", Slug("italy", "Italian Serie D Grp. B", league: true));
    }

    [Fact]
    public void A_second_level_doesnt_take_the_first_levels_logo()
    {
        Assert.Null(Slug("germany", "Bundesliga 2", league: true));
    }

    [Fact]
    public void A_league_never_takes_another_countrys_logo()
    {
        // "Premier League" is a dozen countries' league; Korea DPR's isn't England's
        Assert.Null(Slug("korea-dpr", "Premier Football League", league: true));
    }

    [Fact]
    public void A_name_only_one_country_uses_is_still_taken()
    {
        // our country names don't always match the catalogue's ("China PR"), and only one
        // country has a Bundesliga, so the logo is safe to take from wherever it is
        Assert.Equal("bundesliga", Slug("deutschland", "Bundesliga", league: true));
    }

    [Fact]
    public void Letters_inside_a_word_arent_a_match()
    {
        // "Di-vision" is not Vision FC, and "Qatari" is not Qatar SC
        Assert.Null(Slug("ghana", "Ghanaian Premier Division", league: true));
        Assert.Null(Slug("qatar", "Qatari Second Division", league: true));
    }

    [Fact]
    public void A_club_is_still_matched_by_its_initial()
    {
        Assert.Equal("real-madrid", Slug("spain", "R. Madrid", league: false));
    }

    [Fact]
    public void A_club_doesnt_wear_another_countrys_crest()
    {
        // half the world has a Liverpool; England's is not Montevideo's
        Assert.Null(Slug("england", "Liverpool", league: false));
        Assert.Equal("liverpool-fc-montevideo", Slug("uruguay", "Liverpool", league: false));
    }

    [Fact]
    public void A_wikipedia_article_about_another_country_is_turned_down()
    {
        string[] elsewhere = ["saudi arabia", "england"];
        Assert.True(CrestFiles.AboutAnotherCountry("association football club in Saudi Arabia", elsewhere));
        // "English football club" never writes the country's name out
        Assert.True(CrestFiles.AboutAnotherCountry("English football club", elsewhere));
        Assert.False(CrestFiles.AboutAnotherCountry("football club in Oman", elsewhere));
        Assert.False(CrestFiles.AboutAnotherCountry(null, elsewhere));
    }

    /// <summary>A club by every name it could be looked up under, as a fetch would try them.</summary>
    static string? Match(string country, string name, bool league = false) =>
        ClubNames.Candidates(name, new Dictionary<string, string>())
            .Select(n => BadgeFetcher.Find(Logos, country, n, league)).FirstOrDefault(l => l != null)?.Slug;

    [Fact]
    public void A_founding_year_doesnt_hide_a_club()
    {
        Assert.Equal("cfr-cluj", Match("romania", "FC CFR 1907 Cluj"));
    }

    [Fact]
    public void A_name_spelled_across_an_alphabet_is_still_the_same_club()
    {
        Assert.Equal("dynamo-moscow", Match("russia", "Dinamo Moscow"));
        Assert.Equal("krylya", Match("russia", "Krylja Sovetov Samara"));
    }

    [Fact]
    public void Letters_in_the_middle_of_a_word_arent_a_club()
    {
        // Chaves is not Aves, however much of it the letters spell
        Assert.Null(Match("portugal", "GD Chaves"));
        // and a four-letter first word isn't dropped unless it is written as an abbreviation
        Assert.Null(Match("czechia", "Loko Prague"));
    }

    [Fact]
    public void A_region_tells_two_clubs_of_one_name_apart()
    {
        Assert.Equal("botafogo-pb", Match("brazil", "Botafogo Futebol Clube (PB)"));
        Assert.Equal("botafogo-sp", Match("brazil", "Botafogo Futebol Clube (SP)"));
    }

    [Fact]
    public void A_club_can_be_told_to_keep_its_initials()
    {
        var aliases = new Dictionary<string, string> { ["Loko Prague"] = ClubNames.NoPicture, ["Opava"] = "SFC Opava" };
        // every name near "Loko Prague" is Dukla's, so the club is left alone
        Assert.True(ClubNames.LeaveAlone("Loko Prague", aliases));
        Assert.False(ClubNames.LeaveAlone("Opava", aliases));
    }

    [Fact]
    public void A_cup_doesnt_take_its_federations_badge()
    {
        // all "Hahn Australia Cup" and "Football Australia" have in common is the country
        Assert.Null(Slug("australia", "Hahn Australia Cup", league: true));
    }

    [Fact]
    public void A_cup_is_filed_under_a_number_of_its_own()
    {
        // the same id is the same number every run, so last run's picture is found again
        Assert.Equal(CupBadge.IdOf("eng-fa"), CupBadge.IdOf("eng-fa"));
        Assert.NotEqual(CupBadge.IdOf("eng-fa"), CupBadge.IdOf("eng-lc"));
        Assert.True(CupBadge.IdOf("eng-fa") > 0);
        // and every cup of the world has its own, so none wears another's badge
        var ids = new[] { "eng-fa", "eng-lc", "eng-cs", "esp-cup", "ita-cup", "ucl", "uel", "uecl" }
            .Select(CupBadge.IdOf).ToList();
        Assert.Equal(ids.Count, ids.Distinct().Count());
    }

    [Fact]
    public void Our_own_spelling_of_a_country_still_finds_it()
    {
        // we write "Korea Republic", the catalogue writes "south-korea"
        Assert.Equal("south-korea", BadgeFetcher.CountryOf(Logos, "Korea Republic"));
        Assert.Equal("daegu-fc", Slug(BadgeFetcher.CountryOf(Logos, "Korea Republic")!, "Daegu FC", league: false));
    }
}
