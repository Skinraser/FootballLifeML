namespace FootballLifeModing.Domain;

/// <summary>
/// Where a club plays, read off its own name (docs/fans.md).
///
/// <para>
/// The source data has no city, and the obvious trick — strip the club words and keep what is
/// left — does not work: run it over four and a half thousand clubs and the words two clubs of
/// one country most often share are <i>ACS</i>, <i>CSM</i>, <i>Hapoel</i>, <i>Boldklub</i>,
/// <i>Kulübü</i> and <i>Città</i>. Those are the word for "club" in languages a stop-list written
/// blind will never finish covering, and a wrong city is worse than none: it invents a derby
/// between two clubs three hundred miles apart and prints it as fact.
/// </para>
///
/// <para>
/// So the machine does the finding and a person does the deciding. Every token shared by two or
/// more clubs of one country was listed out — 487 of them, which is small enough to read — and
/// then, for the countries whose leagues somebody is likely to manage in, every word of every
/// club name in the country, which is sixty or seventy words apiece. The ones below are the ones
/// that are actually towns. Nothing here was recalled from memory or fetched from the web; each
/// is a word that stands in the club names of this very database, next to the clubs it belongs
/// to. A club whose name says no town gets no city, which costs nothing on its own: the city is
/// there to find a derby, and a club that does not name its town usually has no neighbour naming
/// it either.
/// </para>
///
/// <para>
/// A country that has not been read word by word still has the towns two or more of its clubs
/// agree on. Deepening one is a reading, not a rewrite: print its words, keep the towns.
/// </para>
///
/// <para>
/// And where a name says nothing at all — Arsenal, Everton, Juventus, Sheriff, Ludogorets — there
/// is no rule that could ever help, so those towns were looked up a club at a time and live in
/// <c>cities.tsv</c>. That file wins over everything here. Between the two of them, the thing to
/// watch is a town written two ways: <i>Cluj</i> and <i>Cluj-Napoca</i> are one place, and if the
/// reading says one and the lookup says the other then a city is split in half and its derby
/// quietly stops existing. Where that happens the entry below carries the fuller spelling first
/// and the word the clubs actually use as its alias, so both come out as one town.
/// </para>
/// </summary>
public static class Places
{
    /// <summary>
    /// One line per country: towns separated by <c>;</c>, and where a town is spelled two ways in
    /// the data, the spellings separated by <c>|</c> after the one to keep. Hyphens, dots and
    /// apostrophes are not written here — matching ignores them, so <c>Tel Aviv</c> finds
    /// "Hapoel Tel-Aviv" and <c>St Gallen</c> finds "FC St. Gallen 1879".
    /// </summary>
    static readonly (string Nation, string Towns)[] Curated =
    [
        ("Algeria", "Alger"),
        ("Andorra", "Escaldes"),
        ("Angola", "Benguela; Luanda"),
        ("Argentina", "Chivilcoy; Córdoba; Formosa; La Plata; Mendoza; Merlo; Puerto Madryn|Madryn; Quilmes; Rafaela; " +
                      "Río Cuarto; Santiago del Estero; San Miguel de Tucumán|Tucumán; Acassuso; Adrogué; Almagro; Banfield; Barracas; " +
                      "Burzaco; Cipolletti; Dock Sud; Escobar; Godoy Cruz; Ituzaingó; Jujuy; Junín; Laferrere; Lanús; " +
                      "Liniers; Maipú; Morón; Pilar; Posadas; Ramallo; Rawson; Resistencia; Rosario; Salta; Sarandí; " +
                      "Temperley; Tigre; Viedma"),
        ("Armenia", "Yerevan"),
        ("Australia", "Bankstown; Blacktown; Brisbane; Dandenong; Gold Coast; Macarthur; Melbourne; Newcastle; " +
                      "St George; Sydney; Wallsend; Adelaide; Altona; Avondale; Awaba; Bentleigh; Cardiff; " +
                      "Central Coast; Cessnock; Dudley; Heidelberg; Hurstville; Lambton; Leichhardt; Manly; " +
                      "Moreton Bay; Mount Druitt; Oakleigh; Perth; Preston; Redhead; Rochedale; Rockdale; Rydalmere; " +
                      "Singleton; St Albans; Sunshine Coast; Sutherland; Toronto; Wollongong; Wynnum"),
        ("Austria", "Klagenfurt; Lustenau; Salzburg; St Johann; Vienna|Wien; Allerheiligen; Altach; Amstetten; " +
                    "Bad Schallerbach; Bleiburg; Bregenz; Bürmoos; Deutschlandsberg|Deutschlandsberger; Dietach; " +
                    "Dornbirn; Fügen; Gleisdorf; Gloggnitz; Graz|Grazer; Grödig; Grünau; Gurten; Hallein; Hartberg; " +
                    "Hohenems; Horn; Imst; Innsbruck; Kalsdorf; Kapfenberg; Kitzbühel; Krems|Kremser; Kuchl; " +
                    "Kufstein; Lauterach; Leobendorf; Leonfelden; Linz; Lochau; Mattersburg|Mattersburger; Oberwart; " +
                    "Parndorf; Reichenau; Ried; Röthis; Saalfelden; Scheiblingkirchen; Schwaz; Seekirchen; " +
                    "St Pölten; Steyr; Tillmitsch; Traiskirchen; Treibach; Velden; Voitsberg; Völkermarkt; Wallern; " +
                    "Wals; Weiz; Wels; Wolfsberg|Wolfsberger; Wolfurt"),
        ("Bahrain", "Buri; Manama; Riffa"),
        ("Belarus", "Gomel; Minsk; Vitebsk; Baranovichi; Bobruisk; Borisov; Brest; Dolbizno; Dzerzhinsk; Grodno; " +
                    "Lida; Mogilev; Molodechno; Mozyr; Novopolotsk; Orsha; Osipovichi; Ostrovets; Pinsk; Slonim; " +
                    "Slutsk; Smorgon; Soligorsk; Zhodino"),
        ("Belgium", "Anderlecht; Antwerpen|Antwerp; Beveren; Bilzen; Braine; Brugge; Brussels; Charleroi; Dessel; Eisden; " +
                    "Eupen; Flénu; Genk; Gent; Habay; Harelbeke; Hasselt; Heist; Hoogstraten; Houtvenne; Knokke; " +
                    "Kortrijk; La Louvière|Louvière; Leuven; Liège; Lokeren; Lommel; Mechelen; Merelbeke; Meux; " +
                    "Mons; Onhaye; Roeselare; Seraing; Tienen; Tubize; Virton; Waregem; Westerlo; Zelzate"),
        ("Bolivia", "Potosí"),
        ("Bosnia and Herzegovina", "Banja Luka; Mostar; Sarajevo"),
        ("Botswana", "Gaborone"),
        ("Brazil", "Anápolis; Brusque; Caxias do Sul|Caxias; Criciúma; Cuiabá; Fortaleza; Itabaiana; Limeira; Londrina; Maringá; " +
                   "Mirassol; Recife; Santos; São Bernardo; São Paulo; Volta Redonda"),
        ("Bulgaria", "Plovdiv; Sofia; Varna; Blagoevgrad; Burgas; Dobrich; Dupnitsa; Gabrovo; Kardzhali; Montana; " +
                     "Nesebar; Pazardzhik; Pleven; Razgrad; Ruse; Samokov; Sandanski; Stara Zagora; Svoge; " +
                     "Veliko Tarnovo; Vratsa"),
        ("Cameroon", "Garoua"),
        ("Chile", "Concepción; Antofagasta; Arica; Colchagua; Colina; Concón; Copiapó; Coquimbo; Curicó; Iquique; " +
                  "La Calera; La Serena; Limache; Linares; Lota; Osorno; Ovalle; Puerto Montt; Quillota; Recoleta; " +
                  "Rengo; Salamanca; Talca; Temuco; Viña del Mar"),
        ("China PR", "Dalian; Qingdao; Shanghai; Shenzhen"),
        ("Colombia", "Cali; Barranquilla; Bogotá; Bucaramanga; Cartagena; Cúcuta; Envigado; Medellín; Palmira; Pasto; " +
                     "Pereira; Yumbo"),
        ("Croatia", "Varaždin; Zagreb; Bjelovar; Dugo Selo; Dugopolje; Gorica; Hrvace; Karlovac; Klis; Koprivnica; " +
                    "Križevci; Opatija; Osijek; Ploče; Požega; Pula; Rijeka; Sesvete; Sisak; Solin; Split; Unešić; " +
                    "Vinkovci; Vukovar; Zaprešić; Zmijavci; Čavle; Ždralovi"),
        ("Cyprus", "Aradippou; Famagusta; Limassol; Nicosia"),
        ("Czechia", "Brno; Prague|Praha; Benešov; Česká Lípa; České Budějovice; Domažlice; Dvůr Králové; " +
                    "Hradec Králové; Jablonec; Jihlava; Karviná; Kladno; Kroměříž; Liberec; Mladá Boleslav; Olomouc; " +
                    "Opava; Ostrava; Pardubice; Plzeň; Prostějov; Písek; Příbram; Teplice; Třinec; Vlašim; Zlín; " +
                    "Ústí nad Labem"),
        ("Denmark", "Aalborg; Aarhus; Brabrand; Brøndby; Esbjerg; Fredericia; Hellerup; Herfølge; Hillerød; Hobro; " +
                    "Horsens; Hvidovre; Kolding; København; Køge; Lyngby; Middelfart; Nykøbing; Næstved; Odense; " +
                    "Randers; Roskilde; Silkeborg; Skive; Thisted; Vejle; Viborg"),
        ("Ecuador", "Cuenca; Guayaquil"),
        ("Egypt", "Mahalla; Alexandria; Assiut; Cairo; Dayrout; Gouna; Ismailia|Ismaily; Mansoura; Tanta"),
        ("England", "Accrington; Aldershot; Altrincham; Barnet; Barnsley; Barrow; Bedford; Billericay; Birmingham; " +
                    "Blackburn; Blackpool; Bolton; Boreham Wood; Boston; Bournemouth; Brackley; Bradford; Braintree; " +
                    "Brentford; Brighton; Bristol; Bromley; Burnley; Burton; Buxton; Cambridge; Cardiff; Carlisle; " +
                    "Charlton; Chelmsford; Chelsea; Cheltenham; Chesham; Chester; Chesterfield; Chorley; Colchester; " +
                    "Coventry; Crawley; Crewe; Dagenham; Darlington; Derby; Doncaster; Dorking; Dover; Eastleigh; " +
                    "Ebbsfleet; Exeter; Farnborough; Farnham; Fleetwood; Folkestone; Fulham; Gateshead; Gillingham; " +
                    "Grimsby; Halifax; Hampton; Harborough; Harrogate; Hartlepool; Hebburn; Hednesford; " +
                    "Hemel Hempstead|Hemel; Hereford; Hornchurch; Horsham; Huddersfield; Hull; Ipswich; " +
                    "Kidderminster; King's Lynn; Leeds; Leicester; Leyton; Lincoln; Liverpool; Luton; Macclesfield; " +
                    "Maidenhead; Maidstone; Manchester; Mansfield; Merthyr; Middlesbrough; Milton Keynes; Morecambe; " +
                    "Newcastle; Newport; Northampton; Norwich; Nottingham; Oldham; Oxford; Peterborough; Plymouth; " +
                    "Portsmouth; Preston; Radcliffe; Reading; Rochdale; Rotherham; Salford; Salisbury; Scarborough; " +
                    "Scunthorpe; Sheffield; Shrewsbury; Slough; Solihull; South Shields; Southampton; Southend; " +
                    "Southport; Spalding; Spennymoor; Stevenage; Stockport; Stoke-on-Trent|Stoke; Sunderland; Sutton; Swansea; " +
                    "Swindon; Tamworth; Telford; Tonbridge; Torquay; Tottenham; Totton; Truro; Walsall; Walton; " +
                    "Watford; Wealdstone; West Bromwich; Weston-super-Mare; Wigan; Wimbledon; Woking; Wolverhampton; " +
                    "Worksop; Worthing; Wrexham; Wycombe; Yeovil; York"),
        ("Estonia", "Nõmme; Tallinn"),
        ("France", "Amiens; Angers; Angoulême; Annecy; Aubagne; Auxerre; Avranches; Bastia; Bayonne|Bayonnais; " +
                   "Biesheim; Borgo; Boulogne; Bourg; Bourges; Brest|Brestois; Caen; Canet; Cannes; Chambly; " +
                   "Chantilly; Châteaubriant; Châteauroux; Clermont; Colmar; Concarneau; Créteil; Dieppe|Dieppois; " +
                   "Dijon; Dinan; Dunkerque; Epinal; Fleury; Fréjus; Granville; Grenoble; Guingamp; Haguenau; " +
                   "Hyères; Istres; Laval|Lavallois; Le Havre|Havre; Le Mans|Mans; Le Puy|Puy; Lens; Les Herbiers; " +
                   "Lille; Limonest; Locminé; Lorient; Lyon|Lyonnais; Marseille; Metz; Monaco; Montbéliard; " +
                   "Montlouis; Montpellier; Nancy; Nantes; Nice; Nîmes; Orléans; Paris; Pau; Pontivy; Quevilly; " +
                   "Reims; Rennes|Rennais; Rodez; Rouen; Rumilly; Saint-Étienne; Saint-Malo; Saint-Maur; " +
                   "Saint-Priest; Saint-Raphaël; Saumur; Sochaux; Strasbourg; Tarbes; Thionville; Toulon; Toulouse; " +
                   "Troyes; Valenciennes; Versailles; Villefranche"),
        ("Georgia", "Gori; Tbilisi"),
        ("Germany", "Aachen; Aalen; Ansbach; Aubstadt; Aue; Augsburg; Babelsberg; Bayreuth; Bergisch Gladbach; " +
                    "Berlin; Bielefeld; Bocholt; Bochum; Bonn|Bonner; Braunschweig; Bremen|Bremer; Buchbach; " +
                    "Burghausen; Chemnitz|Chemnitzer; Cottbus; Darmstadt; Delmenhorst; Dortmund; Dresden; " +
                    "Drochtersen; Duisburg; Düsseldorf; Eichstätt; Eltersdorf; Elversberg; Emden; Erfurt; Essen; " +
                    "Flensburg; Frankfurt; Freiberg; Freiburg; Fürth; Greifswald|Greifswalder; Großaspach; " +
                    "Gütersloh; Haiger; Halle|Hallescher; Hamburg|Hamburger; Hannover|Hannoverscher; Havelse; " +
                    "Heidenheim; Hilden; Hoffenheim; Homburg; Illertissen; Ingolstadt; Jeddeloh; Jena; " +
                    "Kaiserslautern; Karlsruhe|Karlsruher; Kassel; Kiel; Köln; Landsberg; Leipzig; Leverkusen; " +
                    "Lotte; Luckenwalde; Lübeck; Magdeburg; Mainz; Mannheim; Memmingen; Meppen; Mönchengladbach; " +
                    "München; Münster; Norderstedt; Nürnberg; Oberhausen; Offenbach; Oldenburg; Osnabrück; " +
                    "Paderborn; Regensburg; Rostock; Rödinghausen; Saarbrücken; Sandhausen; Schweinfurt; Schöningen; " +
                    "Siegen; Stahnsdorf; Steinbach; Stuttgart|Stuttgarter; Todesfelde; Trier; Ulm; Unterhaching; " +
                    "Verl; Vilzing; Walldorf; Wiedenbrück; Wiesbaden; Wolfsburg; Würzburg|Würzburger; Zwickau"),
        ("Greece", "Athens; Salonika; Chrysoupolis; Kalamata; Kallithea; Karditsa|Karditsas; Kifisia|Kifisias; " +
                   "Larisa|Larisas; Piraeus; Pyrgos; Syros|Syrou; Tripolis; Volos|Volou; Zakynthos"),
        ("Guatemala", "Ciudad de Guatemala|Guatemala; Achuapa; Aguacatan; Amatitlán; Antigua; Chiquimulilla; Coatepeque; Cobán; Fraijanes; " +
                      "Guastatoya; Iztapa; Mixco; Quiche; Sayaxché"),
        ("Guinea", "Kaloum; Kamsar"),
        ("Honduras", "Tocoa; Campamento; Choloma; Juticalpa; La Ceiba|Ceiba; Roatán; Tegucigalpa; Tela"),
        ("Hungary", "Ajka; Budapest; Csákvár; Debrecen; Fehérvár; Győr; Karcag|Karcagi; Kazincbarcika; " +
                    "Kecskemét|Kecskeméti; Kisvárda; Kozármisleny; Mezőkövesd; Nagykanizsa; Nyíregyháza; Paks|Paksi; " +
                    "Soroksár; Szeged; Szentlőrinc; Tiszakécske|Tiszakécskei"),
        ("Iceland", "Akureyri; Reykjavík"),
        ("Indonesia", "Balikpapan; Banda Aceh; Bandung; Bekasi; Biak; Ciamis; Depok; Jakarta; Jayapura; Jepara; " +
                      "Kediri; Kendal; Kudus; Lamongan; Makassar; Medan; Padang; Pekanbaru; Samarinda; Semarang; " +
                      "Sidoarjo; Sleman; Solo; Surabaya; Tangerang; Yogyakarta"),
        ("Iran", "Kerman; Tehran"),
        ("Israel", "Haifa; Jerusalem; Kfar Kasem; Kfar Saba; Kfar Shalem; Kiryat Gat; Kiryat Shmona; Kiryat Yam; " +
                   "Petach Tikva; Tel Aviv; Acre; Afula; Ashdod; Be'er Sheva; Herzliya; Jaffa; Modi'in; Nazareth; " +
                   "Netanya; Ra'anana; Ramat Gan; Reineh; Rishon LeZion; Sakhnin; Tiberias"),
        ("Italy", "Ascoli; Milano; Modena; Monza; Palermo; Verona; Alessandria; Altamura; Altavilla; Altopascio; " +
                  "Anagni; Ancona; Andria; Anzio; Arezzo; Arzignano; Asti; Avellino; Avola; Bari; Barletta; " +
                  "Bassano; Benevento; Bisceglie; Bologna; Bolzano; Borgosesia; Bra; Brescia; Brindisi; Broni; " +
                  "Brusaporto; Budoni; Cagliari; Caldiero; Campobasso; Campodarsego; Carpi; Casarano; Catania; " +
                  "Catanzaro; Celle; Cerignola; Cesena; Chioggia; Como; Conegliano; Coriano; Cosenza; Crema; " +
                  "Crotone; Desenzano; Empoli; Enna; Este; Fiorenzuola; Foggia; Foligno; Follonica; Forio; Forlì; " +
                  "Frosinone; Gela; Giugliano; Giulianova; Gozzano; Gravina; Grosseto; Gubbio; Guidonia; Imperia; " +
                  "Ischia; L'Aquila; Lamezia Terme|Lamezia; Lanciano; Latina; Lecce; Lecco; Legnago; Lentigione; Licata; " +
                  "Livorno; Lumezzane; Manfredonia; Mantova; Martina; Melfi; Merate; Mestre; Milano|Milan; " +
                  "Milazzo; Millesimo; Modica; Monastir; Monopoli; Montecchio; Montecelio; Montevarchi; Nardò; " +
                  "Nibbiano; Noale; Novara; Ospitaletto; Padova; Palazzolo; Parma; Pavia; Perugia; Pesaro; " +
                  "Pescara; Piacenza; Pineto; Pisa; Pontedera; Potenza; Prato; Ragusa; Ravenna; Renate; Roma; " +
                  "Rovato; Saluzzo; Sandonà; Sassuolo; Scandicci; Scanzorosciate; Schio; Senigallia; Seravezza; " +
                  "Sesto San Giovanni|Sesto; Sestri Levante; Siena; Siracusa; Sorrento; Spezia; Tavarnelle; Teramo; Termoli; " +
                  "Terranuova; Torino; Trapani; Trento; Trestina; Treviso; Udine; Vado; Varazze; Varese; Venezia; " +
                  "Vercelli; Vicenza"),
        ("Japan", "Osaka; Tochigi; Tokyo; Yokohama; Akita; Chiba; Ehime; Fujieda; Fukuoka; Fukushima; Gifu; Gunma; " +
                  "Hachinohe; Hiroshima; Imabari; Iwaki; Iwata; Kagoshima; Kanazawa; Kashima; Kashiwa; Kawasaki; " +
                  "Kitakyushu; Kobe; Kochi; Kofu; Kumamoto; Kyoto; Machida; Matsumoto; Mito; Miyazaki; Nagano; " +
                  "Nagasaki; Nagoya; Nara; Niigata; Oita; Okayama; Omiya; Sagamihara; Sapporo; Sendai; Shiga; " +
                  "Shimizu; Shonan; Tokushima; Tosu; Tottori; Toyama; Urawa; Yamagata; Yamaguchi"),
        ("Kazakhstan", "Almaty; Aqtaý; Astana; Qostanai; Semei; Aqtöbe; Arys; Atyrau; Ekibastūz; Kókshetaý; Oral; " +
                       "Pavlodar; Petropavl; Qarağandy; Qyzylorda; Shymkent; Taldyqorğan; Taraz; Türkistan; Zhezkazgan; " +
                       "Óskemen; Ūlytau"),
        ("Korea Republic", "Seoul; Suwon"),
        ("Kyrgyzstan", "Bishkek; Kant"),
        ("Libya", "Benghazi; Tripoli"),
        ("Luxembourg", "Esch; Luxembourg; Beggen; Belval; Belvaux; Berbourg; Bettembourg; Bissen; Bous; Canach; " +
                       "Differdange; Dudelange; Ettelbruck; Feulen; Hesperange; Hostert; Käerjéng; Lorentzweiler; " +
                       "Mamer; Mersch; Mondercange; Mondorf; Niederkorn; Pétange; Remich; Rodange; Rosport; Rumelange; " +
                       "Strassen; Walferdange; Wiltz"),
        ("Mexico", "Cancún; Durango; Guadalajara; Juárez; León; Monterrey; Morelia; Oaxaca; Pachuca; Puebla; " +
                   "Querétaro; Tampico; Tepatitlán; Tijuana; Tlaxcala; Toluca; Zacatecas"),
        ("Moldova", "Bălți|Bălţi; Cahul; Chirsova; Chișinău|Chişinău; Comrat; Congaz; Drochia; Edineț; Făleşti; " +
                    "Hînceşti; Ialoveni; Leova; Ocnița; Orhei; Rîbniţa; Sireţi; Strășeni; Stăuceni; Tiraspol; " +
                    "Ungheni; Visoca; Țarigrad"),
        ("Montenegro", "Podgorica"),
        ("Morocco", "Fès; Oujda"),
        ("Mozambique", "Pemba"),
        ("Netherlands", "Alkmaar; Almelo; Almere; Arnhem; Barendrecht; Breda; Den Bosch; Den Haag; Dongen; Dordrecht; " +
                        "Echt; Eemdijk; Eindhoven; Emmen; Ermelo; Gemert; Genemuiden; Goes; Groningen; Hardenberg; " +
                        "Harkema|Harkemase; Heerenveen; Helmond; Hoek; Hoogeveen; Katwijk; Kerkrade; Kloetinge; Lisse; " +
                        "Maassluis; Maastricht; Nijkerk; Nijmegen; Noordwijk; Oss; Poortugaal; Raalte; " +
                        "Rijnsburg|Rijnsburgse; Rotterdam; Scherpenzeel; Sittard; Spakenburg; Staphorst; Utrecht; Venlo; " +
                        "Volendam; Waalwijk; Wierden; Zwolle"),
        ("New Zealand", "Auckland"),
        ("Nicaragua", "Managua"),
        ("Nigeria", "Lagos"),
        ("North Macedonia", "Skopje; Strumica; Tetovo"),
        ("Norway", "Arendal; Bodø; Brattvåg; Bryne; Egersund|Egersunds; Eidsvoll|Eidsvold; Fredrikstad; Grorud; " +
                   "Halden; Haugesund; Hønefoss; Kjelsås; Kongsvinger; Kristiansund; Levanger; Lillestrøm; " +
                   "Lysekloster; Lørenskog; Mjøndalen; Molde; Moss; Notodden; Oslo; Rana; Ranheim; Raufoss; " +
                   "Sandefjord; Sandnes; Sandviken; Sarpsborg; Sogndal; Sotra; Stjørdal|Stjørdals; Strømmen; " +
                   "Tromsdalen; Tromsø; Tønsberg; Ullensaker; Åsane; Ålesund|Aalesunds"),
        ("Paraguay", "Asunción; Capiatá; Carapeguá; Encarnación; Itá; Luque|Luqueño; Paraguarí; Santaní"),
        ("Peru", "Ayacucho; Cajamarca; Cusco; Huancayo; Lima; Llacuabamba; Moquegua; Tacna"),
        ("Poland", "Kraków; Poznań; Rzeszów; Szczecin; Warszawa; Bielsko-Biała; Białystok; Bydgoszcz; Bytom; " +
                   "Chojnice; Chorzów; Częstochowa; Gdańsk; Gdynia; Gliwice; Grodzisk; Grudziądz; Głogów; Katowice; " +
                   "Kielce; Kleczew; Legnica; Lubin; Lublin; Mielec; Niepołomice; Nowy Sącz; Nowy Targ; Opole; " +
                   "Pruszków; Płock; Radom; Siedlce; Skierniewice; Stalowa Wola; Tychy; Wrocław; Zabrze; " +
                   "Zielona Góra; Łódź|Łódzki; Łęczna; Świdnik"),
        ("Portugal", "Alpendorada; Alverca; Amadora; Amarante; Amora; Arouca; Braga; Bragança; Caldas; Calheta; " +
                     "Camacha; Castro Daire; Chaves; Cinfães; Covilhã; Elvas; Estoril; Fafe; Famalicão; Felgueiras; " +
                     "Fátima; Guarda; Lagoa; Leiria; Lisboa; Lourosa; Machico; Mafra; Maia; Malveira; Montalegre; " +
                     "Mortágua; Paredes; Penafiel; Portel; Porto; Rebordosa; Santarém; Serpa; Vinhais; Viseu; Vizela"),
        ("Qatar", "Al Gharafa; Al Rayyan; Al Shamal"),
        ("Romania", "Alba Iulia; Arad; Baia Mare; Braşov; București|Bucureşti; Cluj-Napoca|Cluj; Constanţa; Râmnicu Sărat; Râmnicu Vâlcea; " +
                    "Satu Mare; Timișoara|Timişoara; Târgu Jiu; Târgu Secuiesc; Adjud; Afumaţi; Agigea; Alexandria; Bacău; " +
                    "Balş; Bascov; Beiuş; Berca; Bistriţa; Blaj; Blejoi; Botoşani; Braniştea; Breaza; Buzău; Băicoi; " +
                    "Băneasa; Cernavodă; Chiajna; Clinceni; Corbeanca; Covasna; Craiova; Crevedia; Cugir; " +
                    "Curtişoara; Câmpulung; Călăraşi; Dej; Deva; Drăgăneşti; Dumbrăviţa; Filiaşi; Fundulea; " +
                    "Fărcăşeşti; Galaţi; Gheorgheni; Ghiroda; Giurgiu; Hunedoara; Hârtieşti; Iaşi; Leordeni; Lieşti; " +
                    "Lupeni; Mediaş; Modelu; Mogoşoaia; Moreni; Odorheiu Secuiesc; Oneşti; Oradea; Otăsău; Paşcani; " +
                    "Pecica; Petroşani; Plopeni; Popeşti; Pucioasa; Putna; Păuleşti; Păuşeşti; Recea; Reşiţa; Sibiu; " +
                    "Sighetu; Slatina; Slobozia; Suceava; Sântana; Sântandrei; Săcele; Titu; Tunari; Turnu Măgurele; " +
                    "Turnu Severin; Târgovişte; Târgu Mureş; Tăşnad; Vaslui; Voluntari; Zalău; Zărneşti; Şag; " +
                    "Şelimbăr; Ştefăneştii"),
        ("Russia", "Astrakhan; Moscow; Nizhny Novgorod|Nizhniy Novgorod; Saint Petersburg|St Petersburg; " +
                   "Bakhchisaray; Barnaul; Belgorod; Bryansk; Chelyabinsk; Cherepovets; Cherkessk; Dolgoprudny; " +
                   "Dzerzhinsk; Grozny; Irkutsk; Ivanovo; Izberbash; Izhevsk; Kaliningrad; Kaluga; Kazan; " +
                   "Khabarovsk; Khasavyurt; Kirov; Kostroma; Krasnodar; Krasnoyarsk; Kursk; Lipetsk; Maikop; " +
                   "Makhachkala; Miass; Murom; Naberezhnye Chelny; Nalchik; Nazran; Nizhnekamsk; Novosibirsk; " +
                   "Novotroitsk; Obninsk; Omsk; Orel; Orenburg; Penza; Perm; Peschanokopskoye; Pyatigorsk; " +
                   "Ramenskoe; Rostov; Ryazan; Samara; Saransk; Saratov; Sevastopol; Smolensk; Sochi; Stavropol; " +
                   "Tambov; Togliatti; Tomsk; Tula; Tver; Tyumen; Ufa; Uljanovsk; Vladikavkaz; Vladimir; " +
                   "Vladivostok; Volgograd; Vologda; Voronezh; Yalta; Yaroslavl; Yekaterinburg"),
        ("Saudi Arabia", "Abha; Bukiryah; Diriyah; Jeddah; Neom; Riyadh; Zulfi"),
        ("Scotland", "Aberdeen; Alloa; Arbroath; Ayr; Cove; Dundee; Dunfermline; East Kilbride; Falkirk; Greenock; " +
                     "Hamilton; Inverness; Kilmarnock; Livingston; Montrose; Motherwell; Peterhead; Stenhousemuir"),
        ("Serbia", "Beograd; Novi Pazar; Novi Sad; Zemun; Bor; Ivanjica; Kruševac; Leskovac; Loznica; Lučani; Niš; " +
                   "Pančevo; Smederevo; Surdulica; Topola; Vršac; Zrenjanin; Čačak; Šabac"),
        ("Slovakia", "Banská Bystrica; Bratislava; Považská Bystrica; Bytča; Galanta; Humenné; Komárno; Košice; " +
                     "Liptovský Mikuláš; Malženice; Michalovce; Podbrezová; Prešov; Ružomberok; Skalica; Streda; " +
                     "Trenčín; Trnava; Zlaté Moravce; Zvolen; Šamorín; Žilina"),
        ("Slovenia", "Ljubljana; Ajdovščina; Beltinci; Bilje; Brežice; Celje; Dekani; Grosuplje; Jesenice; Kidričevo; " +
                     "Koper; Kranj; Krško; Lendava; Maribor; Murska Sobota; Novo Mesto; Radomlje; Sežana; Velenje; " +
                     "Vrhnika"),
        ("South Africa", "Cape Town; Durban; Polokwane; Pretoria; Richards Bay; Stellenbosch; Upington"),
        ("Spain", "Albacete; Alcalá; Alcorcón; Algeciras; Alicante; Almería; Amorebieta; Antequera; Arnedo; " +
                  "Astorga; Avilés; Badajoz; Barakaldo; Barbastro; Barcelona; Bilbao; Burgos; Calamocha; " +
                  "Cartagena; Castellón; Ceuta; Cieza; Compostela; Coria; Coruña; Cádiz; Córdoba; Eibar; Elche; " +
                  "Estepona; Ferrol; Gernika; Getafe; Getxo; Gijón; Girona; Granada; Guadalajara; Huelva; Huesca; " +
                  "Ibiza; Irún; Jaén; Leganés; Linares; Llanera; Lorca; Luanco; Lucena; Lugo; Madrid; Majadahonda; " +
                  "Mallorca; Manresa; Marbella; Mijas; Murcia; Málaga; Mérida; Navalcarnero; Olot; Orihuela; " +
                  "Ourense; Oviedo; Las Palmas de Gran Canaria|Palmas; Pamplona; Ponferrada; Pontevedra; Portugalete; Puertollano; Reus; " +
                  "Sabadell; Salamanca; Santander; Sestao; Sevilla; Tafalla; Talavera; Tamaraceite; Tarragona; " +
                  "Tenerife; Terrassa; Teruel; Tordesillas; Torrelavega; Torremolinos; Utebo; Valencia; " +
                  "Valladolid; Vigo; Villarreal; Zamora; Zaragoza; Águilas; Ávila"),
        ("Sweden", "Degerfors; Enköping|Enköpings; Eskilstuna; Falkenberg|Falkenbergs; Göteborg; " +
                   "Halmstad|Halmstads; Helsingborg|Helsingborgs; Hässleholm|Hässleholms; Jönköping|Jönköpings; " +
                   "Järfälla; Kalmar; Karlstad; Kristianstad; Laholm|Laholms; Landskrona; Ljungskile; Lund|Lunds; " +
                   "Malmö; Mjällby; Norrköping; Piteå; Sandviken|Sandvikens; Skövde; Sollentuna; Stockholm; " +
                   "Stocksund; Sundsvall; Trelleborg|Trelleborgs; Trollhättan; Tvååker|Tvååkers; Umeå; " +
                   "Varberg|Varbergs; Värnamo; Västerås; Åtvidaberg|Åtvidabergs; Ängelholm|Ängelholms; Örebro; " +
                   "Östersund|Östersunds"),
        ("Switzerland", "Basel; Lausanne; St. Gallen|St Gallen; Zürich; Aarau; Baden; Bassecourt; Bavois; Bellinzona; Bern; " +
                        "Biel|Bienne; Bonstetten; Bulle; Buochs; Carouge; Cham; Chênois; Coffrane; Courtételle; " +
                        "Delémont; Dietikon; Echallens; Eschen; Freienbach; Gossau; Grand-Saconnex; Gümligen; Jona; " +
                        "Kreuzlingen; Kriens; La Chaux-de-Fonds; Lancy; Langenthal; Locarno; Lugano; Luzern; Mauren; " +
                        "Mendrisio; Meyrin; Monthey; Muri; Muttenz; Münsingen; Naters; Neuchâtel; Nyon|Nyonnais; " +
                        "Paradiso; Payerne; Portalban; Rapperswil; Schaffhausen; Schötz; Sion; Solothurn; Taverne; " +
                        "Thalwil; Thun; Tuggen; Vaduz; Vevey; Widnau; Wil; Winterthur; Wohlen; Yverdon; Zug"),
        ("Tajikistan", "Dushanbe; Khujand; Tursunzoda"),
        ("Togo", "Kara; Lomé"),
        ("Tunisia", "Agareb; Ariana; Bizerte|Bizertin; Bouchemma; Béja; Chebba; Gabès|Gabésien; Gafsa; Jendouba; " +
                    "Kairouan; Kasserine; Kerkennah; Korba; Le Kef; Mahdia; Marsa; Moknine; Monastir; Msaken; " +
                    "Médenine; Mégrine; Métlaoui; Redeyef; Sfax|Sfaxien; Soliman; Sousse|Soussien; Tataouine; Tunis; " +
                    "Zarzis"),
        ("Turkmenistan", "Aşgabat"),
        ("Türkiye", "Adana; Ankara; Aksaray; Aliağa; Alanya|Alanyaspor; Ankara|Ankaragücü|Ankaraspor; " +
                    "Antalya|Antalyaspor; Bandırma; Batman; Bingöl; Bodrum; Bolu|Boluspor; Bursa|Bursaspor; " +
                    "Elazığ|Elazığspor; Erbaa|Erbaaspor; Erzincan|24Erzincanspor; Erzurum|Erzurumspor; " +
                    "Eskişehir|Eskişehirspor; Eyüp|Eyüpspor; Fethiye|Fethiyespor; Gaziantep; Gebze; Hatay|Hatayspor; " +
                    "Isparta; Iğdır; Karacabey; Kastamonu|Kastamonuspor; Kayseri|Kayserispor; Kocaeli|Kocaelispor; " +
                    "Konya|Konyaspor; Kütahya|Kütahyaspor; Kırklareli|Kırklarelispor; Manisa; Maraş; Mardin; " +
                    "Menemen; Muğla|Muğlaspor; Muş; Ordu|Orduspor; Pendik|Pendikspor; Rize|Rizespor; " +
                    "Sakarya|Sakaryaspor; Samsun|Samsunspor; Serik; Sincan; Sivas|Sivasspor; Soma|Somaspor; " +
                    "Trabzon|Trabzonspor; Van; İnegöl|İnegölspor; İskenderun|İskenderunspor; İstanbul|İstanbulspor; " +
                    "Çorlu; Çorum; Ümraniye|Ümraniyespor; Şanlıurfa|Şanlıurfaspor"),
        // Ukraine was the first league read word by word rather than only where two clubs agree —
        // it is the one this was built against — and a town one club is alone in is still its town.
        ("Ukraine", "Cherkasy; Chernihiv; Chernivtsi; Donetsk; Horodenka; Kharkiv; Khmelnytskyi; " +
                    "Kovalivka; Kryvyi Rih; Kudrivka; Kulykiv; Kyiv; Lozova; Luhansk; Lviv; Mariupol; " +
                    "Odesa; Oleksandriia; Petrove; Poltava; Rivne; Stryi; Sumy; Tarasivka; Ternopil; " +
                    "Trostianets; Vilkhivtsi; Vinnytsia; Volochysk; Vyshhorod; Zalishchyky; " +
                    "Zaporizhzhia; Zhytomyr"),
        ("United Arab Emirates", "Dibba; Dubai; Fujairah"),
        ("United States", "Miami; New York; Atlanta; Austin; Birmingham; Brooklyn; Charleston; Charlotte; Chicago; " +
                          "Cincinnati; Columbus; Dallas; Detroit; El Paso; Hartford; Houston; Indianapolis|Indy; " +
                          "Las Vegas; Lexington; Loudoun; Louisville; Monterey; Montréal; Nashville; Oakland; Orlando; " +
                          "Philadelphia; Phoenix; Pittsburgh; Portland; Sacramento; Salt Lake; San Antonio; San Diego; " +
                          "San Jose; Seattle; Tampa; Toronto; Tulsa; Vancouver"),
        ("Uruguay", "Montevideo"),
        ("Uzbekistan", "Toshkent"),
        ("Vietnam", "Bac Ninh; Ha Noi; Ninh Binh"),
    ];

    /// <param name="Town">What to call it, whichever spelling was found.</param>
    /// <param name="Needle">The spelling to look for, already normalised and space-wrapped.</param>
    readonly record struct Spelling(string Town, string Needle);

    static readonly Dictionary<string, Spelling[]> ByNation = Build();

    static Dictionary<string, Spelling[]> Build()
    {
        var map = new Dictionary<string, Spelling[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var (nation, towns) in Curated)
        {
            var all = new List<Spelling>();
            foreach (var town in towns.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                var spellings = town.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                foreach (var s in spellings) all.Add(new Spelling(spellings[0], $" {Plain(s)} "));
            }
            // the longest spelling first, so that "Santiago del Estero" is read before "Córdoba"
            // and Club Central Córdoba de Santiago del Estero is not put in Córdoba
            map[nation] = all.OrderByDescending(s => s.Needle.Length).ToArray();
        }
        return map;
    }

    // ---- the ones looked up a club at a time ----

    /// <summary>
    /// Towns that no reading of the name could give, looked up club by club and kept in
    /// <c>cities.tsv</c> beside this file: one line of <c>nation, club, town</c> per club, tab
    /// separated. Arsenal's name does not say London and never will, and the only honest way to
    /// know is to go and look it up — so that is what this is, and it is data rather than code
    /// because there are thousands of them and they are checked against a source, not reasoned
    /// out. It is consulted first: where somebody has looked a club up, that beats any rule.
    /// </summary>
    static readonly Dictionary<(string Nation, string Club), string> Looked = LoadLooked();

    static Dictionary<(string, string), string> LoadLooked()
    {
        var map = new Dictionary<(string, string), string>();
        using var stream = typeof(Places).Assembly
            .GetManifestResourceStream("FootballLifeModing.Domain.cities.tsv");
        if (stream == null) return map;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var parts = line.Split('\t');
            if (parts.Length < 3) continue;
            var (nation, club, town) = (parts[0].Trim(), parts[1].Trim(), parts[2].Trim());
            if (nation is "" or "nation" || club.Length == 0 || town.Length == 0) continue;
            map[(nation, Plain(club))] = town;
        }
        return map;
    }

    /// <summary>How many clubs have had their town looked up, for the tests and the docs.</summary>
    public static int LookedUpCount => Looked.Count;

    /// <summary>
    /// The town a club plays in, or null — which is still an ordinary answer and not a failure.
    /// A town somebody looked up for this exact club wins; otherwise the club's own name is read.
    /// </summary>
    public static string? In(string? nation, string? clubName)
    {
        if (nation == null || string.IsNullOrWhiteSpace(clubName)) return null;
        var plain = Plain(clubName);
        if (Looked.TryGetValue((nation, plain), out var looked)) return looked;
        if (!ByNation.TryGetValue(nation, out var towns)) return null;
        var hay = $" {plain} ";
        foreach (var t in towns)
            if (hay.Contains(t.Needle, StringComparison.Ordinal)) return t.Town;
        return null;
    }

    /// <summary>Lowercase, and every run of punctuation or space reduced to one space.</summary>
    static string Plain(string s)
    {
        var sb = new System.Text.StringBuilder(s.Length);
        foreach (var ch in s.ToLowerInvariant())
        {
            if (char.IsLetterOrDigit(ch)) sb.Append(ch);
            else if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
        }
        return sb.ToString().TrimEnd();
    }

    /// <summary>Every town this knows of, for the tests and for anyone checking the list.</summary>
    public static IReadOnlyList<(string Nation, string Town)> All =>
        ByNation.SelectMany(p => p.Value.Select(t => t.Town).Distinct().Select(t => (p.Key, t))).ToList();
}
