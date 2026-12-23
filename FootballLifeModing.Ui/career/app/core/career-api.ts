import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import { BidTalk,
  LowerSide, SideMove,
  DealTerms, DealCountView, OwedView, ContractAsk, ContractExtras,
  ClubRecords, SeasonReview, ReviewSeasonView, ReviewLeague, Edition, NewsFeed, Ticker, GameOfWeek, DiaryView, DiaryMonth, WorldAwards, PapersView,
  WatchingClub, PitchView, InterviewView, FriendliesView,
  AcademyScreen,
  Award, ManagerAward,
  WorldOverviewView,
  BadgeProgress,
  BadgeReport,
  BadgeWhere,
  CareerInfo,
  ClubChoice,
  ClubView,
  LoanAskingView,
  OppositionReport,
  FansView,
  ConversationView,
  FinanceOutlook,
  ConversationsView,
  ScoutingView,
  SaleQuote, SellingView,
  MoneyRuleView,
  FacilitiesView, FacilityAnswer, LearningView, SponsorExit, SponsorsView,
  ContinentalView,
  ContinueResult,
  CounterResult,
  CountrySeason,
  DressingRoomView,
  TalkOptionsView,
  TalkView,
  PromiseView,
  ClubDate, ClubPastView, ClubTransfersView, CupDate,
  CupView,
  ExportReport,
  MarkTarget,
  Fixture,
  GameLinkStatus,
  HomeView,
  CountryView,
  ImportOutcome,
  Instructions,
  JobsView,
  LeaderRow,
  LeagueChoice,
  LiveView,
  ManagerView,
  TrophiesView,
  SeasonDetailView,
  MatchView,
  Message,
  LeaguePhase,
  MyCompetition,
  SeasonOutcomeView,
  NationChoice,
  NationRankingView,
  ClubRankingView,
  FifaRankRow,
  FifaSeason,
  OfferResult, SentOffer,
  OfferView,
  PlaceMark,
  PlayerCard,
  SaveInfo,
  ScorerRow,
  SquadRow,
  StandingRow,
  Tactics, TakerChoice, TakerJob, TodayXi,
  TransferRecord,
  TransferCentreQuery,
  TransferCentreView,
  TransferClubDetail,
  TransferClubsView,
  TransferLeagueDetail,
  TransferLeaguesView,
  TransferTarget,
  WorldCalendarView,
  WorldCompetitionView,
  WorldFixturesView,
  WorldTableView,
  SeasonBooks,
  SeasonFinance,
  LoansView,
  AgreedDeal,
  OptionQuote,
  PlayerMove,
  ClubMarketHistory,
  LoanResult,
  StaffScreen,
  TrainingView,
  TeamView, SearchQuery, SearchResult, SearchOption, SearchOptions, SquadNeed, TransferFit, SavedSearch, NationBoardView,
  Dugout, ManagerRow, ManagerProfile,
  BoardAskResult, BoardAskView, BoardMeetingView, BoardWatchView, JobTermsView, ContractAnswer,
} from './models';

type Params = Record<string, string | number | boolean | null | undefined>;

/** The career's .NET API (FootballLifeModing.Api, CareerEndpoints). A 400 carries a sentence for the user as the Error's message. */
@Injectable({ providedIn: 'root' })
export class CareerApi {
  private readonly http = inject(HttpClient);

  private async call<T>(request: () => Observable<T>): Promise<T> {
    try {
      return await firstValueFrom(request());
    } catch (e) {
      if (e instanceof HttpErrorResponse) throw new Error(this.said(e));
      throw e;
    }
  }

  /**
   * What went wrong, in words worth reading. A status of 0 is not a status at all: the request
   * never reached an answer — the window gave up on it, or the connection went — and the old
   * message for it, "0 Unknown Error", named neither the call that failed nor anything you could
   * do about it. The game's own refusals carry a sentence of their own and are shown as they are.
   */
  private said(e: HttpErrorResponse) {
    if (e.error?.error) return e.error.error as string;
    const where = e.url ? ` (${new URL(e.url, location.origin).pathname})` : '';
    return e.status === 0
      ? `The game didn't answer${where}. It may still be working — give it a moment and try again.`
      : `${e.status} ${e.statusText}${where}`;
  }

  private get<T>(url: string, params: Params = {}): Promise<T> {
    let p = new HttpParams();
    for (const [k, v] of Object.entries(params)) if (v !== null && v !== undefined && v !== '') p = p.set(k, String(v));
    return this.call(() => this.http.get<T>(`/api/career${url}`, { params: p }));
  }

  private post<T>(url: string, body: unknown = {}): Promise<T> {
    return this.call(() => this.http.post<T>(`/api/career${url}`, body));
  }

  private put<T>(url: string, body: unknown = {}): Promise<T> {
    return this.call(() => this.http.put<T>(`/api/career${url}`, body));
  }

  private delete<T>(url: string): Promise<T> {
    return this.call(() => this.http.delete<T>(`/api/career${url}`));
  }

  info = () => this.get<CareerInfo>('');
  nations = () => this.get<NationChoice[]>('/nations');
  leagues = (nationId?: number) => this.get<LeagueChoice[]>('/leagues', { nationId });
  clubs = (leagueId: number) => this.get<ClubChoice[]>(`/leagues/${leagueId}/clubs`);
  start = (manager: string, clubId: number) => this.post<CareerInfo>('/start', { manager, clubId });

  saves = () => this.get<SaveInfo[]>('/saves');
  openSave = (file: string) => this.post<CareerInfo>('/saves/open', { file });
  newSave = (name: string, manager: string, clubId: number) => this.post<CareerInfo>('/saves/new', { name, manager, clubId });
  renameSave = (file: string, name: string) => this.post<{ file: string }>('/saves/rename', { file, name });
  deleteSave = (file: string) => this.post<{ deleted: string }>('/saves/delete', { file });
  end = () => this.post<{ snapshot: string }>('/end');

  home = () => this.get<HomeView>('/home');
  continue = () => this.post<ContinueResult>('/continue');
  /** Continue, one day at a time: `more` says the same Continue goes on. */
  continueStep = () => this.post<ContinueResult>('/continue-step');
  /** One piece of a run to a day; with a short budget it answers about a day at a time. */
  simulateTo = (date: string, budgetMs?: number, leaveTheDay = false) =>
    this.post<ContinueResult>('/simulate-to', { date, budgetMs, leaveTheDay });

  inbox = () => this.get<Message[]>('/inbox');
  read = (id: number) => this.post<boolean>(`/inbox/${id}/read`);
  readAll = () => this.post<boolean>('/inbox/read');

  /** The warnings the career has raised and the screen has not shown yet. */
  alerts = () => this.get<Message[]>('/alerts');
  alertsSeen = (ids: number[]) => this.post<boolean>('/alerts/seen', { ids });

  /** side 'nation': the country you manage, its call-ups as a squad. */
  squad = (clubId?: number, side?: 'club' | 'nation') => this.get<SquadRow[]>('/squad', { clubId, side });
  /** Any club of the world: its name, league place, squad and money (CareerGame.Team). */
  team = (id: number) => this.get<TeamView | null>(`/teams/${id}`);
  /** A club's manager, or null for yours (CareerGame.ManagerViews). */
  clubManager = (clubId: number) => this.get<Dugout | null>(`/teams/${clubId}/manager`);
  /** Every manager in the world not yet retired. */
  managers = () => this.get<{ rows: ManagerRow[] }>('/managers');
  managerProfile = (id: number) => this.get<ManagerProfile | null>(`/managers/${id}`);
  /** What your squad has been doing on the ball; your own club only (docs/match-detail.md). */
  player = (id: number) => this.get<PlayerCard>(`/players/${id}`);
  release = (id: number) => this.post<boolean>(`/players/${id}/release`);
  /** Your reserve sides, who plays their matches, and moving a man between them and the first team (docs/b-team-plan.md). */
  sides = () => this.get<LowerSide[]>('/sides');
  setSidePlay = (id: number, you: boolean) => this.put<LowerSide>(`/sides/${id}/play`, { you });
  sideMove = (id: number, to?: number) => this.get<SideMove>(`/players/${id}/side`, { to });
  moveSide = (id: number, to: number) => this.post<SideMove>(`/players/${id}/side`, { to });
  renew = (id: number, wage: number, years: number) => this.post<PlayerCard>(`/players/${id}/renew`, { wage, years });
  /** The same offer, but giving back what he said rather than failing when he says no. */
  talkContract = (id: number, wage: number, years: number, contract?: ContractExtras) => this.post<OfferResult>(`/players/${id}/talk`, { wage, years, contract });

  /** Your scouts, and the word they have sent back (docs/scouting.md). */
  scouting = () => this.get<ScoutingView>('/scouting');
  /** What your people make of whoever you play next (docs/opposition.md). */
  opposition = (fixtureId?: number) => this.get<OppositionReport | null>('/scouting/opposition', { fixtureId });
  scoutPlayer = (staffId: number, playerId: number) =>
    this.post<{ message: string }>(`/scouting/${staffId}/player/${playerId}`, {});
  scoutCompetition = (staffId: number, competitionId: number) =>
    this.post<{ message: string }>(`/scouting/${staffId}/competition/${competitionId}`, {});
  recallScout = (staffId: number) => this.post<{ message: string }>(`/scouting/${staffId}/recall`, {});

  // today's XI: the side and bench for your next match only; the tactics sheet stays as it is
  todayXi = (fixtureId: number) => this.get<TodayXi>(`/fixtures/${fixtureId}/xi`);
  setTodayXi = (fixtureId: number, players: (number | null)[], bench: (number | null)[]) =>
    this.put<TodayXi>(`/fixtures/${fixtureId}/xi`, { players, bench });
  resetTodayXi = (fixtureId: number) => this.delete<TodayXi>(`/fixtures/${fixtureId}/xi`);

  // side 'nation': the country's own shape, XI and instructions
  tactics = (side?: 'club' | 'nation') => this.get<Tactics | null>(`/tactics${side === 'nation' ? '?side=nation' : ''}`);
  setTactics = (formation: string, players: (number | null)[], side?: 'club' | 'nation', bench?: (number | null)[]) =>
    this.put<Tactics>(`/tactics${side === 'nation' ? '?side=nation' : ''}`, { formation, players, bench });
  autoPick = (formation?: string, side?: 'club' | 'nation') =>
    this.post<Tactics>(`/tactics/auto${side === 'nation' ? '?side=nation' : ''}`, { formation });
  setInstructions = (i: Instructions, side?: 'club' | 'nation') =>
    this.put<Tactics>(`/tactics/instructions${side === 'nation' ? '?side=nation' : ''}`, i);
  /** The captain and the set-piece takers: who could have a job, and naming one (null: the best on the pitch). */
  takerChoice = (job: TakerJob, side?: 'club' | 'nation') =>
    this.get<TakerChoice>(`/tactics/takers/${job}${side === 'nation' ? '?side=nation' : ''}`);
  setTaker = (job: TakerJob, playerId: number | null, side?: 'club' | 'nation') =>
    this.put<Tactics>(`/tactics/takers/${job}${side === 'nation' ? '?side=nation' : ''}`, { playerId });

  live = (id: number) => this.get<LiveView>(`/fixtures/${id}/live`);
  advance = (id: number, minutes: number) => this.post<LiveView>(`/fixtures/${id}/live/advance?minutes=${minutes}`);
  liveSub = (id: number, off: number, on: number) => this.post<LiveView>(`/fixtures/${id}/live/sub`, { off, on });
  finishLive = (id: number) => this.post<MatchView>(`/fixtures/${id}/live/finish`);
  abandonLive = (id: number) => this.delete<boolean>(`/fixtures/${id}/live`);

  cupDates = () => this.get<CupDate[]>('/cup-dates');
  clubDates = () => this.get<ClubDate[]>('/club-dates');
  clubPast = (id: number) => this.get<ClubPastView>(`/clubs/${id}/past`);
  clubTransfers = (id: number) => this.get<ClubTransfersView>(`/clubs/${id}/transfers`);
  /** side 'nation': the country you manage, its qualifiers, tournament games and friendlies. */
  fixtures = (q: { clubId?: number; round?: number; all?: boolean; season?: number; side?: 'club' | 'nation' } = {}) =>
    this.get<Fixture[]>('/fixtures', q);
  match = (id: number) => this.get<MatchView>(`/fixtures/${id}`);
  simulate = (id: number) => this.post<MatchView>(`/fixtures/${id}/simulate`);
  enterResult = (id: number, home: number, away: number) => this.post<MatchView>(`/fixtures/${id}/result`, { home, away });
  table = (season?: number, phase?: string, regularOnly?: boolean, id?: number) =>
    this.get<StandingRow[]>('/table', { season, phase, regularOnly, id });
  tablePhases = (season?: number, id?: number) => this.get<LeaguePhase[]>('/table/phases', { season, id });
  /** Which places of your own league lead into a continental competition this season. */
  tablePlaces = () => this.get<PlaceMark[]>('/table/places');
  scorers = () => this.get<ScorerRow[]>('/scorers');
  leaders = (season?: number) => this.get<LeaderRow[]>('/leaders', { season });
  awards = (competition?: number) => this.get<Award[]>('/awards' + (competition != null ? `?competition=${competition}` : ''));
  /** The leagues that have awards: yours and the top divisions you would have heard of. */
  awardLeagues = () => this.get<number[]>('/awards/leagues');
  managerAwards = (competition?: number) =>
    this.get<ManagerAward[]>('/awards/managers' + (competition != null ? `?competition=${competition}` : ''));

  gameLink = () => this.get<GameLinkStatus>('/gamelink');
  installGameLink = (gameDir: string, tablesDir: string) => this.post<{ log: string[]; warnings: string[] }>('/gamelink/install', { gameDir, tablesDir });
  installRunnerLink = (gameDir: string, runnerDir: string) => this.post<{ log: string[]; warnings: string[] }>('/gamelink/install-runner', { gameDir, runnerDir });
  forgetGameLink = () => this.post<boolean>('/gamelink/forget');
  playMatch = (fixtureId: number, mark?: number) => this.post<ExportReport>(`/gamelink/play/${fixtureId}${mark ? `?mark=${mark}` : ''}`);
  /** Their outfield starters, the best first: who tight marking can be put on. */
  markTargets = (fixtureId: number) => this.get<MarkTarget[]>(`/gamelink/marks/${fixtureId}`);
  exportMatch = (fixtureId: number) => this.post<ExportReport>(`/gamelink/export/${fixtureId}`);
  importResults = () => this.post<ImportOutcome[]>('/gamelink/import');

  search = (q: { text?: string; position?: number | null; maxAge?: number | null; minLevel?: number | null; maxValue?: number | null }) =>
    this.get<TransferTarget[]>('/transfers/search', q);
  // the full search, where the squad is short, one man's fit and cost, and saved searches (docs/transfers-search.md)
  find = (q: SearchQuery) => this.post<SearchResult>('/transfers/find', q);
  searchOptions = () => this.get<SearchOptions>('/transfers/options');
  searchClubs = (league: number) => this.get<SearchOption[]>(`/transfers/clubs/${league}`);
  squadNeeds = () => this.get<SquadNeed[]>('/transfers/needs');
  transferFit = (id: number) => this.get<TransferFit | null>(`/transfers/fit/${id}`);
  savedSearches = () => this.get<SavedSearch[]>('/transfers/saved');
  saveSearch = (name: string, query: SearchQuery) => this.post<SavedSearch>('/transfers/saved', { name, query });
  deleteSearch = (id: number) => this.delete<boolean>(`/transfers/saved/${id}`);
  shortlist = () => this.get<TransferTarget[]>('/shortlist');
  setShortlisted = (id: number, on: boolean) => (on ? this.put<boolean>(`/shortlist/${id}`) : this.delete<boolean>(`/shortlist/${id}`));
  offer = (playerId: number, fee: number, wage: number, years: number, deal?: DealTerms, contract?: ContractExtras) =>
    this.post<OfferResult>('/transfers/offer', { playerId, fee, wage, years, deal, contract });
  /** Terms with a man in the last six months of his contract: he joins for nothing when it ends. */
  summerTerms = (playerId: number, wage: number, years: number, contract?: ContractExtras) =>
    this.post<OfferResult>('/transfers/offer', { playerId, fee: 0, wage, years, contract, summer: true });
  /** What he asks a week with this role and this release clause in his contract. */
  countContract = (playerId: number, x: ContractExtras) => this.post<ContractAsk>(`/players/${playerId}/ask`, x);
  /** Your offers for other clubs' players still out, or answered and waiting on you. */
  sentOffers = () => this.get<SentOffer[]>('/sent');
  sentFor = (playerId: number) => this.get<{ sent: SentOffer | null }>(`/sent/${playerId}`).then(r => r.sent);
  withdrawSent = (id: number) => this.delete<{ message: string }>(`/sent/${id}`);
  offers = () => this.get<OfferView[]>('/offers');
  acceptOffer = (id: number) => this.post<{ message: string }>(`/offers/${id}/accept`);
  /** The clubs after one of yours, telling them about each other, and telling the papers about a bid. */
  bidTalk = (playerId: number) => this.get<BidTalk>(`/offers/player/${playerId}`);
  tellBidders = (playerId: number) => this.post<{ message: string }>(`/offers/player/${playerId}/tell`);
  leakOffer = (id: number) => this.post<{ message: string }>(`/offers/${id}/leak`);
  rejectOffer = (id: number) => this.post<boolean>(`/offers/${id}/reject`);
  /** Asks a bidding club for more than it offered: it pays, it improves its bid, or it walks away. */
  counterOffer = (id: number, fee: number, deal?: DealTerms) => this.post<CounterResult>(`/offers/${id}/counter`, { fee, deal });
  /** What a bidder counts your share of the next sale at. */
  bidShare = (id: number, fee: number, sellOn: number) => this.get<{ worth: number }>(`/offers/${id}/share`, { fee, sellOn }).then(r => r.worth);
  countTerms = (playerId: number, fee: number, deal: DealTerms, years: number) => this.post<DealCountView>('/transfers/count', { playerId, fee, deal, years });
  owed = () => this.get<OwedView>('/club/owed');
  transfers = () => this.get<TransferRecord[]>('/transfers');
  transferCentre = (q: TransferCentreQuery) => this.get<TransferCentreView>('/transfer-centre', { ...q });
  transferLeagues = (q: TransferCentreQuery) => this.get<TransferLeaguesView>('/transfer-centre/leagues', { ...q });
  transferClubs = (q: TransferCentreQuery) => this.get<TransferClubsView>('/transfer-centre/clubs', { ...q });
  transferLeague = (id: number, period?: string) => this.get<TransferLeagueDetail>(`/transfer-centre/leagues/${id}`, { period });
  transferClub = (id: number, period?: string) => this.get<TransferClubDetail>(`/transfer-centre/clubs/${id}`, { period });
  /** The players you have put up for sale, and what you want for them. */
  selling = () => this.get<SellingView>('/selling');
  /** Where the sale popup starts: the price that sells, his worth, and the price nobody pays. */
  saleQuote = (playerId: number) => this.get<SaleQuote>(`/selling/${playerId}/quote`);
  listForTransfer = (playerId: number, asking?: number) =>
    this.post<{ message: string }>(`/selling/${playerId}`, { asking: asking ?? null });
  unlist = (playerId: number) => this.post<{ message: string }>(`/selling/${playerId}/unlist`, {});

  // the crests and flags saved in data/badges, by our own ids
  haveBadges = (kind: 'nations' | 'competitions' | 'clubs') =>
    this.call(() => this.http.get<number[]>(`/api/badges/have/${kind}`));
  fetchNationBadges = () => this.call(() => this.http.post<BadgeReport>('/api/badges/nations', {}));
  /** A country's cup badges, or every country's when none is named. */
  fetchCupBadges = (country?: string) =>
    this.call(() => this.http.post<BadgeReport>(`/api/badges/cups${country ? `?country=${encodeURIComponent(country)}` : ''}`, {}));
  fetchCompetitionBadges = (id: number) => this.call(() => this.http.post<BadgeReport>(`/api/badges/competitions/${id}`, {}));
  badgeRun = () => this.call(() => this.http.get<BadgeProgress>('/api/badges/all'));
  startBadgeRun = (onlyMissing = false) =>
    this.call(() => this.http.post<BadgeProgress>(`/api/badges/all${onlyMissing ? '?missing=true' : ''}`, {}));
  stopBadgeRun = () => this.call(() => this.http.delete<BadgeProgress>('/api/badges/all'));
  badgesWhere = () => this.call(() => this.http.get<BadgeWhere>('/api/badges/where'));

  /** Every competition in the world on a day, and the round each one is on. */
  world = (q: { date?: string; state?: string; scope?: string; kind?: string; text?: string } = {}) =>
    this.get<WorldCalendarView>('/world', q);
  worldCompetition = (id: string, date?: string) => this.get<WorldCompetitionView>('/world/competition', { id, date });
  worldTable = (id: string, phase?: string, season?: number, regularOnly?: boolean, competitionId?: number) =>
    this.get<WorldTableView>('/world/table', { id, phase, season, regularOnly, competitionId });
  worldFamily = (id: string) => this.get<{ name: string }>('/world/family', { id });
  worldPhases = (id: string, season?: number) => this.get<LeaguePhase[]>('/world/phases', { id, season });
  worldLeagueFixtures = (id: string, round?: number, season?: number) => this.get<WorldFixturesView>('/world/fixtures', { id, round, season });
  worldOutcome = (id: string, season?: number) => this.get<SeasonOutcomeView>('/world/outcome', { id, season });
  worldCup = (id: string, season?: number) => this.get<CupView | null>('/world/cup', { id, season });
  /** The confederations' rankings of their associations, counting the seasons the career has played. */
  /** Every confederation's ranking; or only the one a nation is in, with its row alone; or one body's. */
  /** With a ranking and `back`, that one ranking as it stood that many seasons ago. */
  worldRankings = (q: { nation?: number | null; body?: string; ranking?: string; back?: number } = {}) =>
    this.get<NationRankingView[]>('/world/rankings', { nation: q.nation ?? undefined, body: q.body, ranking: q.ranking, back: q.back });
  /** The confederations' rankings of their clubs: UEFA's and CAF's as the career has them, the rest as published. */
  clubRankings = (q: { body?: string; ranking?: string; back?: number } = {}) =>
    this.get<ClubRankingView[]>('/world/club-rankings', { body: q.body, ranking: q.ranking, back: q.back });
  /** FIFA's ranking of every country, moved by the internationals the career has played; with a season, as that season ended. */
  fifaRanking = (season?: number) => this.get<FifaRankRow[]>('/world/fifa-ranking', { season: season || undefined });
  /** The seasons the FIFA ranking was kept at the end of, after today's. */
  fifaSeasons = () => this.get<FifaSeason[]>('/world/fifa-ranking/seasons');
  /** The world screen's lists: a line a league, and the world's clubs by strength. */
  worldOverview = (top?: number) => this.get<WorldOverviewView>('/world/overview', { top });

  /** One country's divisions top to bottom, and what became of each of them. */
  worldCountry = (scope: string, season?: number) => this.get<CountrySeason>('/world/country', { scope, season });
  worldContinental = (id: string, season?: number) => this.get<ContinentalView | null>('/world/continental', { id, season });

  // the competitions your own club is in: its league, its cups, its European campaign. Each
  // takes a season, so the screen can look back; without one it is the season being played.
  seasons = () => this.get<number[]>('/seasons');
  /** team: the country you manage, for its competitions; your club's otherwise. */
  myCompetitions = (season?: number, team?: number) => this.get<MyCompetition[]>('/competitions', { season, team });
  seasonOutcome = (season?: number, id?: number) => this.get<SeasonOutcomeView>('/competitions/outcome', { season, id });
  myCup = (id: string, season?: number) => this.get<CupView | null>('/competitions/cup', { id, season });
  myContinental = (id: string, season?: number) => this.get<ContinentalView | null>('/competitions/continental', { id, season });

  /** The dressing room: what they feel, what you told them, and what you say before kick-off. */
  dressingRoom = () => this.get<DressingRoomView | null>('/dressing-room');
  promises = () => this.get<PromiseView[]>('/promises');
  grantRequest = (id: number) => this.post<{ message: string }>(`/players/${id}/request/grant`, {});
  refuseRequest = (id: number, promise?: string) => this.post<{ message: string }>(`/players/${id}/request/refuse`, { promise });
  talkFor = (fixtureId: number) => this.get<TalkView | null>(`/fixtures/${fixtureId}/talk`);
  talkOptions = (fixtureId: number) => this.get<TalkOptionsView>(`/fixtures/${fixtureId}/talk/options`);
  teamTalk = (fixtureId: number, tone: string) => this.post<TalkView>(`/fixtures/${fixtureId}/talk`, { tone });

  training = () => this.get<TrainingView | null>('/training');
  setTraining = (emphasis: string, intensity: string) => this.post<TrainingView>('/training', { emphasis, intensity });
  setFocus = (playerId: number, focus: string) => this.post<TrainingView>('/training/focus', { playerId, focus });

  academy = () => this.get<AcademyScreen | null>('/academy');
  promoteYouth = (id: number) => this.post<AcademyScreen>(`/academy/${id}/promote`, {});
  releaseYouth = (id: number) => this.post<AcademyScreen>(`/academy/${id}/release`, {});
  academyPlan = (spend: number, focus: string | null) => this.post<AcademyScreen>('/academy/plan', { spend, focus });
  staff = () => this.get<StaffScreen | null>('/staff');
  hireStaff = (id: number) => this.post<StaffScreen>(`/staff/${id}/hire`, {});
  sackStaff = (id: number) => this.post<StaffScreen>(`/staff/${id}/sack`, {});

  loans = () => this.get<LoansView>('/loans');
  borrow = (playerId: number, wageShare: number, optionFee?: number) =>
    this.post<LoanResult>('/loans/borrow', { playerId, wageShare, optionFee: optionFee ?? null });
  /** What his club opens at for an option to buy him at the end of a loan. */
  optionAsk = (playerId: number) => this.get<{ fee: number }>(`/loans/${playerId}/option-ask`);
  /** The option on a man you have on loan: what it would mean, and your answer. */
  optionQuote = (playerId: number) => this.get<OptionQuote>(`/loans/${playerId}/option`);
  takeOption = (playerId: number) => this.post<LoanResult>(`/loans/${playerId}/option/take`, {});
  declineOption = (playerId: number) => this.post<LoanResult>(`/loans/${playerId}/option/decline`, {});
  /** Your deals agreed out of a window, waiting for the next one. */
  agreedDeals = () => this.get<AgreedDeal[]>('/transfers/agreed');
  /** A man's every move in the career, and a club's market since it began. */
  playerMoves = (id: number) => this.get<PlayerMove[]>(`/players/${id}/moves`);
  clubMarket = (id: number) => this.get<ClubMarketHistory>(`/transfer-centre/clubs/${id}/history`);
  sendOnLoan = (playerId: number, wageShare: number) => this.post<LoanResult>('/loans/out', { playerId, wageShare });
  recallLoan = (playerId: number) => this.post<LoanResult>(`/loans/${playerId}/recall`, {});
  /** Clubs asking you for one of your players on loan, and the ones you have said can go. */
  loanAsking = () => this.get<LoanAskingView>('/loans/asking');
  acceptLoanRequest = (id: number) => this.post<LoanResult>(`/loans/asking/${id}/accept`, {});
  declineLoanRequest = (id: number) => this.post<LoanResult>(`/loans/asking/${id}/decline`, {});
  /** Asks a club that wants one of yours to cover more of his wages than it offered. */
  counterLoanRequest = (id: number, wageShare: number) =>
    this.post<LoanResult>(`/loans/asking/${id}/counter`, { wageShare });
  offerOnLoan = (playerId: number) => this.post<{ message: string }>(`/loans/${playerId}/offer`, {});
  keepHim = (playerId: number) => this.post<{ message: string }>(`/loans/${playerId}/keep`, {});

  club = (season?: number) => this.get<ClubView | null>('/club', { season });
  /** The board as somebody you deal with (docs/board.md): the season meeting, asking it, its demands and review. */
  boardMeeting = () => this.get<BoardMeetingView | null>('/club/board/meeting');
  answerMeeting = (objectiveId: number, option: string) =>
    this.post<BoardMeetingView>(`/club/board/meeting/${objectiveId}/${encodeURIComponent(option)}`, {});
  closeMeeting = () => this.post<BoardMeetingView | null>('/club/board/meeting/close', {});
  boardAsks = () => this.get<BoardAskView | null>('/club/board/ask');
  askTheBoard = (kind: string, amount: number) => this.post<BoardAskResult>('/club/board/ask', { kind, amount });
  boardWatch = () => this.get<BoardWatchView | null>('/club/board/watch');
  answerReview = (take: boolean) => this.post<{ message: string }>(`/club/board/review/${take ? 'take' : 'pushback'}`, {});
  jobTerms = (offerId: number) => this.get<JobTermsView>(`/jobs/offers/${offerId}/terms`);
  askJobPromise = (offerId: number, kind: string) => this.post<JobTermsView>(`/jobs/offers/${offerId}/terms/${kind}`, {});
  /** Your contract (docs/manager-contracts.md): ask for a new one, name a length, sign or turn down an offer. */
  askForContract = () => this.post<BoardAskResult>('/jobs/contract/ask', {});
  proposeContract = (seasons: number) => this.post<ContractAnswer>(`/jobs/contract/propose/${seasons}`, {});
  takeContract = (seasons: number) => this.post<{ message: string }>(`/jobs/contract/take/${seasons}`, {});
  declineContract = () => this.post<{ message: string }>('/jobs/contract/decline', {});
  proposeJobContract = (offerId: number, seasons: number) => this.post<JobTermsView>(`/jobs/offers/${offerId}/contract/${seasons}`, {});
  askJobClauseOff = (offerId: number) => this.post<JobTermsView>(`/jobs/offers/${offerId}/clause-off`, {});
  /** What the supporters make of you, and who has come (docs/fans.md). */
  fans = () => this.get<FansView | null>('/fans');
  setTicketPrice = (price: number) => this.put<{ message: string }>('/fans/ticket', { price });
  /** What the press, the board and your players have asked you, and what you are held to (docs/conversations.md). */
  conversations = () => this.get<ConversationsView>('/conversations');
  conversation = (id: number) => this.get<ConversationView | null>(`/conversations/${id}`);
  answer = (id: number, choice: string) => this.post<ConversationView>(`/conversations/${id}`, { choice });
  clubFinances = (clubId?: number) => this.get<SeasonFinance[]>('/club/finances', { clubId });
  clubFinanceSeasons = (clubId?: number) => this.get<SeasonBooks[]>('/club/finances/seasons', { clubId });
  /** Your club's balance week by week, and where the season is heading. */
  financeOutlook = () => this.get<FinanceOutlook | null>('/club/finances/outlook');
  /** Where money beyond the season's plan and sale fees go, and how far the board lets it go. */
  moneyRule = () => this.get<MoneyRuleView | null>('/club/finances/rule');
  setMoneyRule = (toTransfers: number, toWages: number, salePc: number) =>
    this.post<MoneyRuleView>('/club/finances/rule', { toTransfers, toWages, salePc });
  /** Who pays to have their name on the club, and the proposals waiting for an answer. */
  sponsors = () => this.get<SponsorsView>('/club/sponsors');
  acceptSponsor = (id: number) => this.post<{ message: string }>(`/club/sponsors/${id}/accept`, {});
  facilities = () => this.get<FacilitiesView>('/club/facilities');
  askForLevel = (kind: string) => this.post<FacilityAnswer>(`/club/facilities/${kind}`, {});
  learning = (playerId: number) => this.get<LearningView>(`/players/${playerId}/learning`);
  setLearning = (playerId: number, skill: string | null, position: number | null) =>
    this.post<LearningView>(`/players/${playerId}/learning`, { skill, position });
  askToExpand = (size: string) => this.post<{ yes: boolean; said: string; facilities: FacilitiesView }>('/club/ground/expand', { size });
  sponsorExit = (slot: string) => this.get<SponsorExit>(`/club/sponsors/${slot}/exit`);
  buyOutSponsor = (slot: string) => this.post<{ message: string }>(`/club/sponsors/${slot}/buy-out`, {});
  /** The clubs asking for a pre-season friendly, and the six on the dates now. */
  friendlies = () => this.get<FriendliesView | null>('/friendlies');
  pickFriendly = (date: string, offerId: number | null) => this.put<FriendliesView>(`/friendlies/${date}`, { offerId });
  resetFriendlies = () => this.post<FriendliesView>('/friendlies/reset', {});
  confirmFriendlies = () => this.post<{ message: string }>('/friendlies/confirm', {});
  manager = () => this.get<ManagerView>('/manager');
  /** Your trophies, and your best in every competition you have been in. */
  trophies = () => this.get<TrophiesView>('/manager/trophies');
  /** One season of one competition under you: its matches, record and scorers. */
  seasonDetail = (reference: string, club: number) => this.get<SeasonDetailView>('/manager/trophies/season', { reference, club });
  /** A season of yours looked back on, and a club's records since the career began (docs/history.md). */
  /** Every season of yours that has a review, newest first. */
  seasonReviews = () => this.get<ReviewSeasonView[]>('/season/reviews');
  /** The review's league page, read on its own: it takes longer than the rest. */
  seasonReviewLeague = (season: number, club?: number) => this.get<ReviewLeague>('/season/review/league', club ? { season, club } : { season });
  seasonReview = (season: number, club?: number) => this.get<SeasonReview>('/season/review', club ? { season, club } : { season });
  clubRecords = (club?: number) => this.get<ClubRecords>('/club/records', club ? { club } : {});

  /** The paper: an edition (the latest with none given), the ticker, the game of the week (docs/news-and-stories.md). */
  paper = (id?: number) => this.get<Edition>('/paper', id ? { id } : {});
  ticker = () => this.get<Ticker | null>('/paper/ticker');
  /** Home's news card: what the world did since the run began; and the mark a run sets as it starts. */
  news = () => this.get<NewsFeed>('/news');
  newsMark = () => this.post<boolean>('/news/mark', {});
  gameOfWeek = () => this.get<GameOfWeek>('/paper/game-of-week');
  /** The manager's diary: a month (the latest with none given), and every month kept. */
  diary = (month?: string) => this.get<DiaryView>('/diary', month ? { month } : {});
  diaryMonths = () => this.get<DiaryMonth[]>('/diary/months');
  /** The Ballon d'Or, Keeper and Manager of the year for a season (the latest with none given). */
  worldAwards = (season?: number) => this.get<WorldAwards | null>('/awards/world', season ? { season } : {});
  /** What the papers say of a man: his saga, or the rumours of the last two months. */
  inThePapers = (player: number) => this.get<PapersView | null>(`/players/${player}/papers`);
  /** The question the press put to you after a match. */
  matchPress = (fixture: number) => this.get<ConversationView | null>(`/matches/${fixture}/press`);

  /** The clubs keeping an eye on you, and letting one know you would be interested. */
  watching = () => this.get<WatchingClub[]>('/manager/watching');
  /** Offering yourself to a club with no job open: whether you can, and its answer when it gives one. */
  pitch = (clubId: number) => this.get<PitchView>(`/manager/pitch/${clubId}`);
  pitches = () => this.get<PitchView[]>('/manager/pitches');
  offerYourself = (clubId: number) => this.post<{ message: string }>(`/manager/pitch/${clubId}`, {});
  letKnow = (clubId: number, interested = true) =>
    this.post<{ message: string }>(`/manager/watching/${clubId}?interested=${interested}`, {});
  /** An application's interview: three questions, answered one at a time before the board decides. */
  interview = (offerId: number) => this.get<InterviewView>(`/jobs/offers/${offerId}/interview`);
  answerInterview = (offerId: number, n: number, answer: number) =>
    this.post<InterviewView>(`/jobs/offers/${offerId}/interview/${n}/${answer}`, {});

  jobs = () => this.get<JobsView>('/jobs');
  applyForJob = (clubId: number) => this.post<{ message: string }>(`/jobs/${clubId}/apply`, {});
  acceptJob = (id: number) => this.post<{ message: string }>(`/jobs/offers/${id}/accept`, {});
  declineJob = (id: number) => this.post<{ message: string }>(`/jobs/offers/${id}/decline`, {});
  withdrawApplication = (id: number) => this.post<{ message: string }>(`/jobs/offers/${id}/withdraw`, {});
  setLooking = (job: 'club' | 'nation', on: boolean) => this.post<JobsView>(`/jobs/looking?job=${job}&on=${on}`, {});
  resign = (job: 'club' | 'nation' = 'club') => this.post<{ message: string }>(`/jobs/resign?job=${job}`, {});

  country = () => this.get<CountryView | null>('/country');
  /** Your country's association: what it expects of each campaign, and its confidence in you (docs/manager-market.md). */
  countryBoard = () => this.get<NationBoardView | null>('/country/board');
  pickNationalSquad = (players: number[]) => this.put<{ picked: number }>('/country/squad', { players });
  simulateInternational = (id: number) => this.post<{ message: string }>(`/country/matches/${id}/simulate`, {});
  enterInternationalResult = (id: number, home: number, away: number) =>
    this.post<{ message: string }>(`/country/matches/${id}/result`, { home, away });
}
