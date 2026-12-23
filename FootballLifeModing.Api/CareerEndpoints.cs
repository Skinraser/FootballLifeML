using FootballLifeModing.Engine;
using FootballLifeModing.Engine.Sim;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace FootballLifeModing.Api;

/// <param name="File">The save's file name, as the list gives it.</param>
public sealed record SaveRequest(string? File, string? Name = null);

/// <param name="Players">The players picked for your country's squad this window.</param>
public sealed record SquadPickRequest(IReadOnlyList<long> Players);

/// <param name="Name">What to call the save; it becomes the file name.</param>
public sealed record NewSaveRequest(string Manager, long ClubId, string? Name);

/// <summary>The career app's API: everything goes through <see cref="CareerGame"/> on the open save.</summary>
static class CareerEndpoints
{
    public static void MapCareer(RouteGroupBuilder api)
    {
        var g = api.MapGroup("/career");

        g.MapGet("", (World w) => Get(w, c => c.Info()));

        // ---- the saved careers, one database a save (Api.SaveStore) ----
        var saves = g.MapGroup("/saves");
        saves.MapGet("", (World w, SaveStore s) => s.All(w.Db.Path));
        saves.MapPost("/open", async (World w, SaveStore s, SaveRequest r) =>
        {
            var path = s.PathOf(r.File ?? throw new ArgumentException("which save?"));
            if (!File.Exists(path)) throw new ArgumentException("no such save");
            await w.Reopen(path);
            return await Run(w, c => c.Info());
        });
        // a new save is the world copied under a name; the career is then started in the copy, so
        // the world itself is never played in
        saves.MapPost("/new", async (World w, SaveStore s, NewSaveRequest r) =>
        {
            var path = s.Create(r.Name ?? "");
            await w.Reopen(path);
            return await Run(w, c => c.Start(r.Manager, r.ClubId));
        });
        saves.MapPost("/rename", async (World w, SaveStore s, SaveRequest r) =>
        {
            var path = s.PathOf(r.File ?? "");
            // the open save is closed, moved and opened again; any other is just moved
            var to = string.Equals(Path.GetFullPath(path), Path.GetFullPath(w.Db.Path), StringComparison.OrdinalIgnoreCase)
                ? await w.RenameOpen(() => s.Rename(r.File ?? "", r.Name ?? ""))
                : s.Rename(r.File ?? "", r.Name ?? "");
            return new { file = Path.GetFileName(to) };
        });
        saves.MapPost("/delete", (World w, SaveStore s, SaveRequest r) =>
        {
            var path = s.PathOf(r.File ?? "");
            if (string.Equals(Path.GetFullPath(path), Path.GetFullPath(w.Db.Path), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("that save is open; open another one first");
            s.Delete(r.File!);
            return new { deleted = r.File };
        });
        // Choosing a country, a league and a club is done against the WORLD, not the database that
        // happens to be open: a new career is the world copied (SaveStore.Create), so a chooser
        // reading an open save would offer the leagues and clubs of a world two seasons old — one
        // whose divisions have moved, and which may not even hold a league the world has since
        // gained. What you pick from is now what you get.
        g.MapGet("/nations", (World w, SaveStore s) => OnWorld(w, s, c => c.PlayableNations()));
        g.MapGet("/leagues", (World w, SaveStore s, long? nationId) => OnWorld(w, s, c => c.Leagues(nationId)));
        g.MapGet("/leagues/{id:long}/clubs", (World w, SaveStore s, long id) => OnWorld(w, s, c => c.Clubs(id)));
        g.MapPost("/start", (World w, StartCareerRequest r) => Run(w, c => c.Start(r.Manager, r.ClubId)));
        // ending a career can't be undone, so the database is copied first
        g.MapPost("/end", async (World w) =>
        {
            var snapshot = await w.Run(db => db.Snapshot(w.SnapshotsDir, "before ending the career"));
            await Run(w, c => { c.End(); return true; });
            return new { snapshot };
        });

        g.MapGet("/home", (World w) => Get(w, c => c.Home()));
        g.MapPost("/continue", (World w) => Run(w, c => c.Continue()));
        // the same, a day at a time, so the calendar shows each day as it is done
        g.MapPost("/continue-step", (World w) => Run(w, c => c.ContinueStep()));
        g.MapPost("/simulate-to", (World w, SimulateToRequest r) => Run(w, c => c.SimulateTo(r.Date, r.BudgetMs is > 0 ? TimeSpan.FromMilliseconds(r.BudgetMs.Value) : null, r.LeaveTheDay)));
        // Continue begins the next season itself when the one being played is over, so nothing in
        // the app presses this; it stays because a season is still a thing that can be begun.
        g.MapPost("/next-season", (World w) => Run(w, c => c.NextSeason()));

        g.MapGet("/inbox", (World w) => Get(w, c => c.Inbox()));
        g.MapPost("/inbox/{id:long}/read", (World w, long id) => Quiet(w, c => { c.MarkRead(id); return true; }));
        g.MapPost("/inbox/read", (World w) => Quiet(w, c => { c.MarkAllRead(); return true; }));

        // the warnings the screen has to put in front of you, and saying it has (CareerGame.Importance)
        g.MapGet("/alerts", (World w) => Get(w, c => c.Alerts()));
        g.MapPost("/alerts/seen", (World w, SeenRequest r) => Quiet(w, c => { c.MarkSeen(r.Ids ?? []); return true; }));

        // side=nation: the country you manage, its call-ups as a squad (CareerGame.NationTactics)
        g.MapGet("/squad", (World w, long? clubId, string? side) =>
            Get(w, c => side == "nation" ? c.NationSquadList() : c.SquadAsSeen(clubId)));
        // any club of the world: its name, league place, squad and money (CareerGame.Team)
        g.MapGet("/teams/{id:long}", (World w, long id) => Get(w, c => c.Team(id)));
        // the world's managers: a club's man in its dugout, one man's page, and all of them (CareerGame.ManagerViews)
        g.MapGet("/teams/{id:long}/manager", (World w, long id) => Get(w, c => c.ManagerOf(id)));
        g.MapGet("/managers", (World w) => Get(w, c => c.Managers()));
        g.MapGet("/managers/{id:long}", (World w, long id) => Get(w, c => c.ManagerProfile(id)));
        g.MapGet("/players/{id:long}", (World w, long id) => Get(w, c => c.Player(id)));
        // your reserve sides (docs/b-team-plan.md): which you have, who plays their matches, and
        // moving a man between them and the first team (CareerGame.Family)
        g.MapGet("/sides", (World w) => Get(w, c => c.MySidesBelow()));
        g.MapPut("/sides/{id:long}/play", (World w, long id, SidePlayRequest r) => Run(w, c => c.SetYouPlay(id, r.You)));
        g.MapGet("/players/{id:long}/side", (World w, long id, long? to) => Get(w, c => c.SideMove(id, to)));
        g.MapPost("/players/{id:long}/side", (World w, long id, SideMoveRequest r) => Run(w, c => c.MoveSide(id, r.To)));
        g.MapPost("/players/{id:long}/release", (World w, long id) => Run(w, c => { c.Release(id); return true; }));
        g.MapPost("/players/{id:long}/renew", (World w, long id, RenewRequest r) => Run(w, c => c.Renew(id, r.Wage, r.Years)));
        // the same offer, but giving back what he said rather than throwing when he says no:
        // he signs, he names a figure of his own, or he walks out (docs/negotiation.md)
        g.MapPost("/players/{id:long}/talk", (World w, long id, RenewRequest r) => Run(w, c => c.SendTerms(id, r.Wage, r.Years, r.Contract)));

        // side=nation: the country's own shape, XI and instructions, which its matches are played with
        g.MapGet("/tactics", (World w, string? side) => Get(w, c => side == "nation" ? c.NationTactics() : c.Tactics()));
        g.MapPut("/tactics", (World w, TacticsRequest r, string? side) =>
            Run(w, c => side == "nation" ? c.SetNationTactics(r.Formation, r.Players, r.Bench) : c.SetTactics(r.Formation, r.Players, r.Bench)));
        g.MapPost("/tactics/auto", (World w, AutoPickRequest r, string? side) =>
            Run(w, c => side == "nation" ? c.AutoPickNation(r.Formation) : c.AutoPick(r.Formation)));
        g.MapPut("/tactics/instructions", (World w, InstructionsView i, string? side) =>
            Run(w, c => side == "nation" ? c.SetNationInstructions(i) : c.SetInstructions(i)));
        // the captain and the set-piece takers: who could have each job, and naming one (or nobody, for the best on the pitch)
        g.MapGet("/tactics/takers/{job}", (World w, string job, string? side) => Get(w, c => c.TakerChoice(job, side == "nation")));
        g.MapPut("/tactics/takers/{job}", (World w, string job, TakerRequest r, string? side) => Run(w, c => c.SetTaker(job, r.PlayerId, side == "nation")));

        // today's XI: the side and the bench for your next match only; the tactics sheet stays as it is (docs/today-xi.md)
        g.MapGet("/fixtures/{id:long}/xi", (World w, long id) => Get(w, c => c.TodayXi(id)));
        g.MapPut("/fixtures/{id:long}/xi", (World w, long id, TodayXiRequest r) => Run(w, c => c.SetTodayXi(id, r.Players, r.Bench)));
        g.MapDelete("/fixtures/{id:long}/xi", (World w, long id) => Run(w, c => c.ResetTodayXi(id)));

        // a match you watch: it plays a few minutes at a time, and waits at half-time and at the end
        g.MapGet("/fixtures/{id:long}/live", (World w, long id) => Get(w, c => c.Live(id)));
        g.MapPost("/fixtures/{id:long}/live/advance", (World w, long id, int? minutes) => Run(w, c => c.Advance(id, minutes ?? 1)));
        g.MapPost("/fixtures/{id:long}/live/sub", (World w, long id, SubRequest r) => Run(w, c => c.LiveSubstitute(id, r.Off, r.On)));
        g.MapPost("/fixtures/{id:long}/live/finish", (World w, long id) => Run(w, c => c.FinishLive(id)));
        g.MapDelete("/fixtures/{id:long}/live", (World w, long id) => Run(w, c => { c.AbandonLive(id); return true; }));

        // a club's season is its league, its cups and whatever it is playing in Europe; asking for
        // "all" or for one round is asking about the league, and leaves the cups out
        g.MapGet("/fixtures", (World w, long? clubId, int? round, bool? all, int? season, string? side) =>
            Get(w, c =>
            {
                // the country you manage: its qualifiers, tournament games and friendlies
                if (side == "nation") return c.NationFixtures();
                // the club whose matches are yours is the one you manage now: a career between
                // jobs has none, and its old club's fixtures are not its own any more
                var club = all == true ? null : clubId ?? c.MyClubId();
                if (all != true && club == null) return [];
                var league = c.Fixtures(club, round, season: season);
                // a season of its own is the league's alone: the cups are read on their own screen,
                // and the cup fixtures here are only ever the ones still to be played
                if (club is not { } id || round != null || season != null) return league;
                // your league, the cup ties you play yourself, and the ones the world plays for you
                return league.Concat(c.YourCupFixtures(id)).Concat(c.CupFixtures(id)).Concat(c.ContinentalFixtures(id))
                    .OrderBy(f => f.Date, StringComparer.Ordinal).ThenBy(f => f.Id).ToList();
            }));
        // the cup rounds your club is in but hasn't been drawn for, so the calendar can pencil them in
        g.MapGet("/clubs/{id:long}/past", (World w, long id) => Get(w, c => c.ClubPast(id)));
        g.MapGet("/clubs/{id:long}/transfers", (World w, long id) => Get(w, c => c.ClubTransfers(id)));
        g.MapGet("/club-dates", (World w) => Get(w, c => c.ClubDates()));
        g.MapGet("/cup-dates", (World w, long? clubId) => Get(w, c => c.CupDates(clubId ?? c.MyClubId() ?? 0)));

        g.MapGet("/fixtures/{id:long}", (World w, long id) => Get(w, c => c.Match(id)));
        g.MapPost("/fixtures/{id:long}/simulate", (World w, long id) => Run(w, c => c.Simulate(id)));
        g.MapPost("/fixtures/{id:long}/result", (World w, long id, ResultRequest r) => Run(w, c => c.EnterResult(id, r.Home, r.Away)));
        // id names the league to read, for a club playing a group another league owns; without
        // one it is the club's own league
        g.MapGet("/table", (World w, int? season, string? phase, bool? regularOnly, long? id) =>
            Get(w, c => c.Table(competitionId: id, regularOnly: regularOnly ?? false, phase: phase, season: season)));
        // the parts of the season that have a table of their own: a split, a championship group
        g.MapGet("/table/phases", (World w, long? id, int? season) =>
            Get(w, c => c.LeaguePhases(id ?? c.Info().CompetitionId ?? 0, season)));
        // which places of your league lead into Europe, Asia or Africa this season
        g.MapGet("/table/places", (World w) => Get(w, c => c.TablePlaces()));
        // The competitions your own club is in, and how each of them stands. Each takes a season,
        // so the screen can look back over the ones already played; without one it is this season.
        g.MapGet("/seasons", (World w) => Get(w, c => c.Seasons()));
        g.MapGet("/competitions", (World w, int? season, long? team) => Get(w, c => c.MyCompetitions(season, team)));
        g.MapGet("/competitions/cup", (World w, string id, int? season) => Get(w, c => c.Cup(id, season)));
        // how a season ended for your league: champions, who went up and down, who is in Europe
        g.MapGet("/competitions/outcome", (World w, long? id, int? season) =>
            Get(w, c => c.SeasonOutcome(id ?? c.Info().CompetitionId ?? 0, season)));
        g.MapGet("/competitions/continental", (World w, string id, int? season) => Get(w, c => c.Continental(id, season)));
        g.MapGet("/leaders", (World w, int? season) => Get(w, c => c.Leaders(season: season)));
        // a league's awards: yours with no id; the leagues that have any; each league's managers of the season
        g.MapGet("/awards", (World w, long? competition) => Get(w, c => c.Awards(competition ?? c.Info().CompetitionId)));
        g.MapGet("/awards/leagues", (World w) => Get(w, c => c.AwardCompetitions()));
        g.MapGet("/awards/managers", (World w, long? competition) => Get(w, c => c.ManagerAwards(competition)));
        g.MapGet("/scorers", (World w) => Get(w, c => c.Scorers()));
        // the paper, the game of the week, the diary, the world's awards and what the papers say of a
        // man (docs/news-and-stories.md)
        g.MapGet("/paper", (World w, long? id) => Get(w, c => (id is { } e ? c.Edition(e) : c.LatestEdition())
                                                              ?? throw new KeyNotFoundException("no paper yet")));
        g.MapGet("/paper/ticker", (World w) => Get(w, c => c.Ticker()));
        // Home's news card: the world's stories since the run began, and the mark a run sets as it starts
        g.MapGet("/news", (World w) => Get(w, c => c.Feed()));
        g.MapPost("/news/mark", (World w) => Quiet(w, c => { c.MarkFeed(); return true; }));
        g.MapGet("/paper/game-of-week", (World w) => Get(w, c => new { current = c.GameOfWeek(), fixtures = c.GamesOfWeek() }));
        g.MapGet("/diary", (World w, string? month) => Get(w, c => c.Diary(month) ?? throw new KeyNotFoundException("no diary yet")));
        g.MapGet("/diary/months", (World w) => Get(w, c => c.DiaryMonths()));
        g.MapGet("/awards/world", (World w, int? season) => Get(w, c => c.WorldAwards(season)));
        g.MapGet("/players/{id:long}/papers", (World w, long id) => Get(w, c => c.InThePapers(id)));
        g.MapGet("/matches/{id:long}/press", (World w, long id) => Get(w, c => c.PressAfter(id)));

        g.MapGet("/transfers/search", (World w, string? text, int? position, int? maxAge, int? minLevel, long? maxValue) =>
            Get(w, c => c.Search(text, position, maxAge, minLevel, maxValue)));
        // the full search, squad needs, one man's fit and cost, and saved searches (docs/transfers-search.md)
        g.MapPost("/transfers/find", (World w, SearchQuery q) => Get(w, c => c.Find(q)));
        g.MapGet("/transfers/options", (World w) => Get(w, c => c.SearchOptions()));
        g.MapGet("/transfers/clubs/{league:long}", (World w, long league) => Get(w, c => c.SearchClubs(league)));
        g.MapGet("/transfers/needs", (World w) => Get(w, c => c.SquadNeeds()));
        g.MapGet("/transfers/fit/{id:long}", (World w, long id) => Get(w, c => c.TransferFit(id)));
        g.MapGet("/transfers/saved", (World w) => Get(w, c => c.SavedSearches()));
        g.MapPost("/transfers/saved", (World w, SaveSearchRequest r) => Run(w, c => c.SaveSearch(r.Name, r.Query)));
        g.MapDelete("/transfers/saved/{id:long}", (World w, long id) => Run(w, c => { c.DeleteSearch(id); return true; }));
        g.MapGet("/shortlist", (World w) => Get(w, c => c.Shortlist()));
        g.MapPut("/shortlist/{id:long}", (World w, long id) => Run(w, c => { c.SetShortlisted(id, true); return true; }));
        g.MapDelete("/shortlist/{id:long}", (World w, long id) => Run(w, c => { c.SetShortlisted(id, false); return true; }));
        g.MapPost("/transfers/offer", (World w, OfferRequest r) => Run(w, c => r.Summer
            ? c.SendForSummer(r.PlayerId, r.Wage ?? 0, r.Years ?? 1, r.Contract)
            : c.SendOffer(r.PlayerId, r.Fee, r.Wage, r.Years, r.Deal, r.Contract)));
        // what he asks with this role and this release clause, as you change them (CareerGame.ContractExtras)
        g.MapPost("/players/{id:long}/ask", (World w, long id, ContractExtras r) => Get(w, c => c.CountContract(id, r)));
        // what his club would count the terms of an offer at, as you change them (CareerGame.DealClauses)
        g.MapPost("/transfers/count", (World w, OfferRequest r) => Get(w, c => c.CountTerms(r.PlayerId, r.Fee, r.Deal ?? DealTerms.None, r.Years)));
        g.MapGet("/offers/{id:long}/share", (World w, long id, long fee, int sellOn) => Get(w, c => new { worth = c.CountBidShare(id, fee, sellOn) }));
        g.MapGet("/club/owed", (World w) => Get(w, c => c.Owed()));
        // your offers the other side has or has answered, one man's, and taking one back (CareerGame.Replies)
        g.MapGet("/sent", (World w) => Get(w, c => c.SentOffers()));
        g.MapGet("/sent/{player:long}", (World w, long player) => Get(w, c => new { sent = c.SentFor(player) }));
        g.MapDelete("/sent/{id:long}", (World w, long id) => Run(w, c => new { message = c.WithdrawOffer(id) }));
        g.MapGet("/offers", (World w) => Get(w, c => c.Offers()));
        g.MapPost("/offers/{id:long}/accept", (World w, long id) => Run(w, c => new { message = c.AcceptOffer(id) }));
        // the clubs after one man, and telling them about each other or the papers about him (CareerGame.Bidding)
        g.MapGet("/offers/player/{id:long}", (World w, long id) => Get(w, c => c.BidTalk(id)));
        g.MapPost("/offers/player/{id:long}/tell", (World w, long id) => Run(w, c => new { message = c.TellBidders(id) }));
        g.MapPost("/offers/{id:long}/leak", (World w, long id) => Run(w, c => new { message = c.LeakOffer(id) }));
        g.MapPost("/offers/{id:long}/reject", (World w, long id) => Run(w, c => { c.RejectOffer(id); return true; }));
        // asking a bidding club for more than it offered: it pays, it improves, or it walks away
        g.MapPost("/offers/{id:long}/counter", (World w, long id, CounterRequest r) => Run(w, c => c.CounterOffer(id, r.Fee, r.Deal)));
        // everything being argued over right now, and walking away from one of them
        g.MapGet("/talks", (World w) => Get(w, c => c.Talking()));
        // scouts, and what they have sent back (docs/scouting.md)
        g.MapGet("/scouting", (World w) => Get(w, c => c.Scouts()));
        // what your people make of whoever you play next (docs/opposition.md)
        g.MapGet("/scouting/opposition", (World w, long? fixtureId) => Get(w, c => c.Opposition(fixtureId)));
        g.MapPost("/scouting/{staffId:long}/player/{playerId:long}", (World w, long staffId, long playerId) =>
            Run(w, c => new { message = c.ScoutPlayer(staffId, playerId) }));
        g.MapPost("/scouting/{staffId:long}/competition/{competitionId:long}", (World w, long staffId, long competitionId) =>
            Run(w, c => new { message = c.ScoutCompetition(staffId, competitionId) }));
        g.MapPost("/scouting/{staffId:long}/recall", (World w, long staffId) =>
            Run(w, c => new { message = c.RecallScout(staffId) }));
        g.MapPost("/talks/{kind}/{playerId:long}/end", (World w, string kind, long playerId) =>
            Run(w, c => new { message = c.EndTalk(kind, playerId) }));
        g.MapGet("/transfers", (World w) => Get(w, c => c.Transfers()));
        // every move in the world in one window, narrowed to a part of it (docs/transfer-centre.md)
        g.MapGet("/transfer-centre", (World w, string? period, string? confederation, long? country, long? league, string? type,
                string? line, string? q, bool? mine, string? sort, bool? asc, int? page) =>
            Get(w, c => c.TransferCentre(new TransferCentreQuery(period, confederation, country, league, type, line, q,
                mine ?? false, sort, asc ?? false, page ?? 1))));
        g.MapGet("/transfer-centre/leagues", (World w, string? period, string? confederation, long? country) =>
            // every league in the world, a quarter of a megabyte: kept until the career moves (World.Cached)
            w.Cached($"transfer-leagues|{period}|{confederation}|{country}",
                () => Get(w, c => c.TransferLeagues(new TransferCentreQuery(period, confederation, country)))));
        g.MapGet("/transfer-centre/clubs", (World w, string? period, string? confederation, long? country, long? league,
                string? q, string? sort, bool? asc, int? page) =>
            Get(w, c => c.TransferClubs(new TransferCentreQuery(period, confederation, country, league, Search: q,
                Sort: sort, Ascending: asc ?? false, Page: page ?? 1))));
        g.MapGet("/transfer-centre/leagues/{id:long}", (World w, long id, string? period) => Get(w, c => c.TransferLeague(id, period)));
        g.MapGet("/transfer-centre/clubs/{id:long}", (World w, long id, string? period) => Get(w, c => c.TransferClub(id, period)));
        // a club's market since the career began, and a man's every move (docs/world-market-plan.md, item 8)
        g.MapGet("/transfer-centre/clubs/{id:long}/history", (World w, long id) => Get(w, c => c.ClubMarket(id)));
        g.MapGet("/players/{id:long}/moves", (World w, long id) => Get(w, c => c.PlayerMoves(id)));
        // the players you have put up for sale, and what you want for them (docs/selling.md)
        g.MapGet("/selling", (World w) => Get(w, c => c.Selling()));
        g.MapGet("/selling/{playerId:long}/quote", (World w, long playerId) => Get(w, c => c.QuoteSale(playerId)));
        g.MapPost("/selling/{playerId:long}", (World w, long playerId, ListRequest r) =>
            Run(w, c => new { message = c.ListForTransfer(playerId, r.Asking) }));
        g.MapPost("/selling/{playerId:long}/unlist", (World w, long playerId) =>
            Run(w, c => new { message = c.Unlist(playerId) }));

        g.MapGet("/loans", (World w) => Get(w, c => c.Loans()));
        g.MapPost("/loans/borrow", (World w, BorrowRequest r) => Run(w, c => c.SendLoan(r.PlayerId, r.WageShare, r.OptionFee)));
        g.MapPost("/loans/out", (World w, SendOutRequest r) => Run(w, c => c.SendOut(r.PlayerId, r.WageShare)));
        g.MapPost("/loans/{playerId:long}/recall", (World w, long playerId) => Run(w, c => c.Recall(playerId)));
        // the option to buy a man you have on loan, taken up or let go (docs/loans.md)
        g.MapPost("/loans/{playerId:long}/option/take", (World w, long playerId) => Run(w, c => c.TakeOption(playerId)));
        g.MapPost("/loans/{playerId:long}/option/decline", (World w, long playerId) => Run(w, c => c.DeclineOption(playerId)));
        g.MapGet("/loans/{playerId:long}/option", (World w, long playerId) => Get(w, c => c.OptionQuote(playerId)));
        g.MapGet("/loans/{playerId:long}/option-ask", (World w, long playerId) => Get(w, c => new { fee = c.OptionAsk(playerId) }));
        // your deals agreed out of a window, waiting for the next one (docs/world-market-plan.md, item 13)
        g.MapGet("/transfers/agreed", (World w) => Get(w, c => c.AgreedDeals()));
        // clubs asking you for one of your players, and the ones you have said can go (docs/loans.md)
        g.MapGet("/loans/asking", (World w) => Get(w, c => c.LoanAsking()));
        g.MapPost("/loans/asking/{id:long}/accept", (World w, long id) => Run(w, c => c.AcceptLoanRequest(id)));
        g.MapPost("/loans/asking/{id:long}/decline", (World w, long id) => Run(w, c => c.DeclineLoanRequest(id)));
        // asking them to cover more of his wages than they offered (docs/negotiation.md)
        g.MapPost("/loans/asking/{id:long}/counter", (World w, long id, LoanCounterRequest r) =>
            Run(w, c => c.CounterLoanRequest(id, r.WageShare)));
        g.MapPost("/loans/{playerId:long}/offer", (World w, long playerId) =>
            Run(w, c => new { message = c.OfferOnLoan(playerId) }));
        g.MapPost("/loans/{playerId:long}/keep", (World w, long playerId) =>
            Run(w, c => new { message = c.KeepHim(playerId) }));

        // the dressing room (docs/dressing-room.md): what they feel, what you told them, and
        // what you say to them before kick-off
        g.MapGet("/dressing-room", (World w) => Get(w, c => c.DressingRoom()));
        g.MapGet("/promises", (World w) => Get(w, c => c.Promises()));
        g.MapPost("/players/{id:long}/request/grant", (World w, long id) => Run(w, c => new { message = c.GrantRequest(id) }));
        g.MapPost("/players/{id:long}/request/refuse", (World w, long id, RefuseRequest r) =>
            Run(w, c => new { message = c.RefuseRequest(id, string.IsNullOrWhiteSpace(r.Promise) ? null : r.Promise) }));
        g.MapGet("/fixtures/{id:long}/talk", (World w, long id) => Get(w, c => c.TalkFor(id)));
        // everything you could say, and how the room would take each of it: a talk is given once,
        // so choosing one blind was a guess rather than a decision (CareerGame.TeamTalk)
        g.MapGet("/fixtures/{id:long}/talk/options", (World w, long id) => Get(w, c => c.TalkOptions(id)));
        g.MapPost("/fixtures/{id:long}/talk", (World w, long id, TalkRequest r) => Run(w, c => c.TeamTalk(id, r.Tone)));

        g.MapGet("/training", (World w) => Get(w, c => c.Training()));
        g.MapPost("/training", (World w, TrainingRequest r) => Run(w, c => c.SetTraining(r.Emphasis, r.Intensity)));
        g.MapPost("/training/focus", (World w, FocusRequest r) => Run(w, c => c.SetFocus(r.PlayerId, r.Focus)));

        // the academy, and bringing a boy out of it (docs/youth-and-potential.md)
        g.MapGet("/academy", (World w) => Get(w, c => c.Academy()));
        g.MapPost("/academy/{id:long}/promote", (World w, long id) => Run(w, c => c.Promote(id)));
        g.MapPost("/academy/{id:long}/release", (World w, long id) => Run(w, c => c.ReleaseYouth(id)));
        // what goes into it a season, and what the head of youth looks for (docs/youth.md, part 7)
        g.MapPost("/academy/plan", (World w, AcademyPlanRequest r) => Run(w, c => c.SetAcademyPlan(r.Spend, r.Focus)));

        g.MapGet("/staff", (World w) => Get(w, c => c.Staff()));
        g.MapPost("/staff/{id:long}/hire", (World w, long id) => Run(w, c => c.Hire(id)));
        g.MapPost("/staff/{id:long}/sack", (World w, long id) => Run(w, c => c.Sack(id)));

        g.MapGet("/club", (World w, int? season) => Get(w, c => c.Club(season)));
        // the board as somebody you deal with (docs/board.md): the season meeting, asking it for
        // money, what it insists on and its halfway review
        g.MapGet("/club/board/meeting", (World w) => Quiet(w, c => c.BoardMeeting()));
        g.MapPost("/club/board/meeting/close", (World w) => Run(w, c => c.CloseMeeting()));
        g.MapPost("/club/board/meeting/{objectiveId:long}/{option}", (World w, long objectiveId, string option) =>
            Run(w, c => c.AnswerMeeting(objectiveId, option)));
        g.MapGet("/club/board/ask", (World w) => Get(w, c => c.BoardAsks()));
        g.MapPost("/club/board/ask", (World w, BoardAskRequest r) => Run(w, c => c.AskTheBoard(r.Kind, r.Amount)));
        g.MapGet("/club/board/watch", (World w) => Get(w, c => c.BoardWatch()));
        g.MapPost("/club/board/review/{answer}", (World w, string answer) =>
            Run(w, c => new { message = c.AnswerReview(answer == "take") }));
        // the people who pay to be there (docs/fans.md)
        g.MapGet("/fans", (World w) => Get(w, c => c.Support()));
        // what the press, the board and your players ask you, and what you say (docs/conversations.md)
        g.MapGet("/conversations", (World w) => Get(w, c => c.Conversations()));
        g.MapGet("/conversations/{id:long}", (World w, long id) => Get(w, c => c.Conversation(id)));
        g.MapPost("/conversations/{id:long}", (World w, long id, SayRequest r) => Run(w, c => c.Answer(id, r.Choice)));
        g.MapPut("/fans/ticket", (World w, TicketRequest r) => Run(w, c => new { message = c.SetTicketPrice(r.Price) }));
        g.MapGet("/club/finances", (World w, long? clubId) => Get(w, c => c.FinanceHistory(clubId)));
        // each season's books with where its prize money came from, the one under way first
        g.MapGet("/club/finances/seasons", (World w, long? clubId) => Get(w, c => c.FinanceSeasons(clubId)));
        // the balance week by week and where the season is heading (docs/economy.md)
        g.MapGet("/club/finances/outlook", (World w) => Get(w, c => c.FinanceOutlook()));
        // where money beyond the season's plan and sale fees go, and how far the board lets it go (docs/economy.md)
        g.MapGet("/club/sponsors/{slot}/exit", (World w, string slot) => Get(w, c => c.SponsorExit(slot)));
        g.MapPost("/club/sponsors/{slot}/buy-out", (World w, string slot) => Run(w, c => new { message = c.BuyOutSponsor(slot) }));
        g.MapGet("/club/facilities", (World w) => Get(w, c => c.FacilitiesOf()));
        g.MapPost("/club/facilities/{kind}", (World w, string kind) => Run(w, c => c.AskForLevel(kind)));
        g.MapGet("/players/{id:long}/learning", (World w, long id) => Get(w, c => c.LearningOf(id)));
        g.MapPost("/players/{id:long}/learning", (World w, long id, LearningRequest r) => Run(w, c => c.SetLearning(id, r.Skill, r.Position)));
        g.MapPost("/club/ground/expand", (World w, ExpandRequest r) => Run(w, c => c.AskToExpand(r.Size)));
        g.MapGet("/club/finances/rule", (World w) => Get(w, c => c.MoneyRule()));
        g.MapPost("/club/finances/rule", (World w, MoneyRuleRequest r) => Run(w, c => c.SetMoneyRule(r.ToTransfers, r.ToWages, r.SalePc)));
        // who pays to have their name on the club, and what is on the table (docs/sponsorship.md)
        g.MapGet("/club/sponsors", (World w) => Get(w, c => c.Sponsors()));
        // the clubs asking for a pre-season friendly, and the six you take (docs/pre-season.md)
        g.MapGet("/friendlies", (World w) => Get(w, c => c.Friendlies()));
        g.MapPut("/friendlies/{date}", (World w, string date, FriendlyPickRequest r) => Run(w, c => c.PickFriendly(date, r.OfferId)));
        g.MapPost("/friendlies/reset", (World w) => Run(w, c => c.ResetFriendlies()));
        g.MapPost("/friendlies/confirm", (World w) => Run(w, c => new { message = c.ConfirmFriendlies() }));
        g.MapPost("/club/sponsors/{id:long}/accept", (World w, long id) => Run(w, c => new { message = c.AcceptSponsor(id) }));
        // a season written up by an older build without its reputation line gets it on the way in
        g.MapGet("/manager", (World w) => Quiet(w, c => { c.FirstWatchList(); return c.Manager(); }));
        g.MapGet("/manager/trophies", (World w) => Get(w, c => c.Trophies()));
        g.MapGet("/manager/trophies/season", (World w, string reference, long club) => Get(w, c => c.SeasonDetail(reference, club)));
        // a season of yours looked back on, and a club's records since the career began (docs/history.md)
        g.MapGet("/season/reviews", (World w) => Get(w, c => c.ReviewSeasons()));
        g.MapGet("/season/review/league", (World w, int season, long? club) =>
            // kept until the career next moves (World.Cached): it takes seconds to read, and a season
            // looked back on again — LT RT and back, the popup opened twice — is answered at once
            w.Cached($"review-league|{season}|{club}", () =>
                Get(w, c => c.SeasonReviewLeague(season, club) ?? throw new KeyNotFoundException($"No league season {season} of yours."))));
        g.MapGet("/season/review", (World w, int season, long? club) =>
            Get(w, c => c.SeasonReview(season, club) ?? throw new KeyNotFoundException($"no season {season} of yours there")));
        g.MapGet("/club/records", (World w, long? club) => Get(w, c => c.ClubRecords(club)));

        // the manager market: the jobs open around the world, the ones you are talking to clubs
        // about, and leaving the one you have
        g.MapGet("/jobs", (World w) => Get(w, c => c.Jobs()));
        g.MapPost("/jobs/{clubId:long}/apply", (World w, long clubId) => Run(w, c => new { message = c.Apply(clubId) }));
        g.MapPost("/jobs/offers/{id:long}/accept", (World w, long id) => Run(w, c => new { message = c.AcceptJob(id) }));
        g.MapPost("/jobs/offers/{id:long}/decline", (World w, long id) => Run(w, c => new { message = c.DeclineJob(id) }));
        g.MapPost("/jobs/offers/{id:long}/withdraw", (World w, long id) => Run(w, c => new { message = c.WithdrawApplication(id) }));
        g.MapGet("/jobs/offers/{id:long}/interview", (World w, long id) => Get(w, c => c.Interview(id)));
        // what a club's board will ask of you and promise you, before you sign (docs/board.md, part 5)
        // a write: a club in a league whose books the career does not keep yet has them set up first
        g.MapGet("/jobs/offers/{id:long}/terms", (World w, long id) => Run(w, c => c.JobTerms(id)));
        g.MapPost("/jobs/offers/{id:long}/terms/{kind}", (World w, long id, string kind) => Run(w, c => c.AskJobPromise(id, kind)));
        // your contract (docs/manager-contracts.md): read it, ask for a new one, answer an offer
        g.MapGet("/jobs/contract", (World w) => Get(w, c => c.Contract()));
        g.MapPost("/jobs/contract/ask", (World w) => Run(w, c => c.AskForContract()));
        g.MapPost("/jobs/contract/propose/{seasons:int}", (World w, int seasons) => Run(w, c => c.ProposeContractLength(seasons)));
        g.MapPost("/jobs/contract/take/{seasons:int}", (World w, int seasons) => Run(w, c => new { message = c.TakeContract(seasons) }));
        g.MapPost("/jobs/contract/decline", (World w) => Run(w, c => new { message = c.DeclineContract() }));
        g.MapPost("/jobs/offers/{id:long}/contract/{seasons:int}", (World w, long id, int seasons) => Run(w, c => c.ProposeJobContract(id, seasons)));
        g.MapPost("/jobs/offers/{id:long}/clause-off", (World w, long id) => Run(w, c => c.AskJobClauseOff(id)));
        g.MapPost("/jobs/offers/{id:long}/interview/{n:int}/{answer:int}", (World w, long id, int n, int answer) =>
            Quiet(w, c => c.AnswerInterview(id, n, answer)));
        g.MapGet("/manager/watching", (World w) => Quiet(w, c => { c.FirstWatchList(); return c.Watching(); }));
        g.MapGet("/manager/pitches", (World w) => Quiet(w, c => c.Pitches()));
        g.MapGet("/manager/pitch/{clubId:long}", (World w, long clubId) => Quiet(w, c => c.Pitch(clubId)));
        g.MapPost("/manager/pitch/{clubId:long}", (World w, long clubId) => Run(w, c => new { message = c.OfferYourself(clubId) }));
        g.MapPost("/manager/watching/{clubId:long}", (World w, long clubId, bool? interested) =>
            Run(w, c => new { message = c.LetKnow(clubId, interested ?? true) }));
        // whether clubs, or countries, may come to you with their jobs
        g.MapPost("/jobs/looking", (World w, string job, bool on) => Run(w, c => c.SetLooking(job, on)));
        g.MapPost("/jobs/resign", (World w, string? job) => Run(w, c => new { message = c.Resign(job ?? "club") }));

        // the country you manage, if you manage one: where it stands, its squad and its matches
        g.MapGet("/country", (World w) => Get(w, c => c.Country()));
        g.MapGet("/country/board", (World w) => Get(w, c => c.NationBoard()));
        g.MapPut("/country/squad", (World w, SquadPickRequest r) => Run(w, c => new { picked = c.PickNationalSquad(r.Players) }));
        g.MapPost("/country/matches/{id:long}/simulate", (World w, long id) => Run(w, c => new { message = c.SimulateInternational(id) }));
        g.MapPost("/country/matches/{id:long}/result", (World w, long id, ResultRequest r) =>
            Run(w, c => new { message = c.EnterInternationalResult(id, r.Home, r.Away) }));
    }

    // the structure files come with the database: with them the career plays the whole world, not just your league
    // and so does the world the career was cut from, whose updates reach it at each season's end
    static Task<T> Run<T>(World w, Func<CareerGame, T> work) =>
        w.Run(db => work(new CareerGame(db, w.PlayingDir).FromGeneral(w.Structures.Dir).FromWorld(w.Template)));

    /// <summary>The same for a request that only reads: beside the writer, not behind it (World.Read).</summary>
    static Task<T> Get<T>(World w, Func<CareerGame, T> work) =>
        w.Read(db => work(new CareerGame(db, w.PlayingDir).FromGeneral(w.Structures.Dir).FromWorld(w.Template)));

    /// <summary>A write none of the world's kept answers is made from (World.Cached): a message marked read.</summary>
    static Task<T> Quiet<T>(World w, Func<CareerGame, T> work) =>
        w.Run(db => work(new CareerGame(db, w.PlayingDir).FromGeneral(w.Structures.Dir).FromWorld(w.Template)), changesWorld: false);

    /// <summary>The same, over the world template rather than whichever database is open.</summary>
    static Task<T> OnWorld<T>(World w, SaveStore s, Func<CareerGame, T> work) =>
        w.RunOn(s.World, db => work(new CareerGame(db, w.Structures.Dir)));
}

public sealed record StartCareerRequest(string Manager, long ClubId);
/// <param name="Kind">transfer, wage, towages or totransfers; <paramref name="Amount"/> a week's for wages.</param>
public sealed record BoardAskRequest(string Kind, long Amount);
/// <param name="Asking">What you want for him; null takes the price a club would ask.</param>
public sealed record ListRequest(long? Asking);
public sealed record TacticsRequest(string Formation, List<long?> Players, List<long?>? Bench = null);
public sealed record AutoPickRequest(string? Formation);
public sealed record TodayXiRequest(List<long?> Players, List<long?>? Bench = null);
public sealed record TakerRequest(long? PlayerId);
public sealed record SidePlayRequest(bool You);
public sealed record SideMoveRequest(long To);
public sealed record ResultRequest(int Home, int Away);
public sealed record SubRequest(long Off, long On);
public sealed record OfferRequest(long PlayerId, long Fee, long? Wage, int? Years, DealTerms? Deal = null, ContractExtras? Contract = null, bool Summer = false);

/// <summary>What you want for a player another club has bid for.</summary>
public sealed record CounterRequest(long Fee, DealTerms? Deal = null);
public sealed record TicketRequest(long Price);
public sealed record FriendlyPickRequest(long? OfferId);
public sealed record SayRequest(string Choice);
public sealed record SaveSearchRequest(string Name, SearchQuery Query);
public sealed record LoanCounterRequest(int WageShare);
public sealed record BorrowRequest(long PlayerId, int WageShare, long? OptionFee);
public sealed record TrainingRequest(string Emphasis, string Intensity);

/// <summary>What goes into your academy a season, and what your head of youth looks for (docs/youth.md).</summary>
public sealed record AcademyPlanRequest(long Spend, string? Focus);
public sealed record LearningRequest(string? Skill, int? Position);
public sealed record ExpandRequest(string Size);
public sealed record MoneyRuleRequest(int ToTransfers, int ToWages, int SalePc);
public sealed record FocusRequest(long PlayerId, string Focus);
public sealed record SendOutRequest(long PlayerId, int WageShare);
public sealed record RenewRequest(long Wage, int Years, ContractExtras? Contract = null);

/// <param name="Promise">What you tell him to keep him: playing_time, sell, or nothing at all.</param>
public sealed record RefuseRequest(string? Promise);

/// <param name="Tone">calm, encourage, demand or blast (CareerGame.Sim.Talks).</param>
public sealed record TalkRequest(string Tone);

/// <param name="Ids">The warnings the screen has shown, which are not to be shown again.</param>
public sealed record SeenRequest(IReadOnlyList<long>? Ids);

/// <param name="Date">The day to run the career on to, yyyy-MM-dd.</param>
/// <param name="BudgetMs">How long one call may work before it answers; short for a run shown day by day.</param>
public sealed record SimulateToRequest(string Date, int? BudgetMs = null, bool LeaveTheDay = false);
