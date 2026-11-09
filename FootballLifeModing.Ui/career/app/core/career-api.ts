import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable, firstValueFrom } from 'rxjs';
import {
  Award,
  BadgeProgress,
  BadgeReport,
  BadgeWhere,
  CareerInfo,
  ClubChoice,
  ClubView,
  SponsorsView,
  ContinentalView,
  ContinueResult,
  CounterResult,
  CountrySeason,
  DressingRoomView,
  TalkView,
  PromiseView,
  CupDate,
  CupView,
  ExportReport,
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
  MatchView,
  Message,
  LeaguePhase,
  MyCompetition,
  SeasonOutcomeView,
  NationChoice,
  NationRankingView,
  OfferResult,
  OfferView,
  PlaceMark,
  PlayerCard,
  SaveInfo,
  ScorerRow,
  SquadRow,
  StandingRow,
  Tactics,
  TransferRecord,
  TransferTarget,
  WorldCalendarView,
  WorldCompetitionView,
  WorldFixturesView,
  WorldTableView,
  SeasonFinance,
  LoansView,
  LoanResult,
  StaffScreen,
  TrainingView,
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
      if (e instanceof HttpErrorResponse) throw new Error(e.error?.error ?? `${e.status} ${e.statusText}`);
      throw e;
    }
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
  simulateTo = (date: string, budgetMs?: number) => this.post<ContinueResult>('/simulate-to', { date, budgetMs });

  inbox = () => this.get<Message[]>('/inbox');
  read = (id: number) => this.post<boolean>(`/inbox/${id}/read`);
  readAll = () => this.post<boolean>('/inbox/read');

  /** The warnings the career has raised and the screen has not shown yet. */
  alerts = () => this.get<Message[]>('/alerts');
  alertsSeen = (ids: number[]) => this.post<boolean>('/alerts/seen', { ids });

  squad = (clubId?: number) => this.get<SquadRow[]>('/squad', { clubId });
  player = (id: number) => this.get<PlayerCard>(`/players/${id}`);
  release = (id: number) => this.post<boolean>(`/players/${id}/release`);
  renew = (id: number, wage: number, years: number) => this.post<PlayerCard>(`/players/${id}/renew`, { wage, years });

  tactics = () => this.get<Tactics | null>('/tactics');
  setTactics = (formation: string, players: (number | null)[]) => this.put<Tactics>('/tactics', { formation, players });
  autoPick = (formation?: string) => this.post<Tactics>('/tactics/auto', { formation });
  setInstructions = (i: Instructions) => this.put<Tactics>('/tactics/instructions', i);

  live = (id: number) => this.get<LiveView>(`/fixtures/${id}/live`);
  advance = (id: number, minutes: number) => this.post<LiveView>(`/fixtures/${id}/live/advance?minutes=${minutes}`);
  liveSub = (id: number, off: number, on: number) => this.post<LiveView>(`/fixtures/${id}/live/sub`, { off, on });
  finishLive = (id: number) => this.post<MatchView>(`/fixtures/${id}/live/finish`);
  abandonLive = (id: number) => this.delete<boolean>(`/fixtures/${id}/live`);

  cupDates = () => this.get<CupDate[]>('/cup-dates');
  fixtures = (q: { clubId?: number; round?: number; all?: boolean; season?: number } = {}) => this.get<Fixture[]>('/fixtures', q);
  match = (id: number) => this.get<MatchView>(`/fixtures/${id}`);
  simulate = (id: number) => this.post<MatchView>(`/fixtures/${id}/simulate`);
  enterResult = (id: number, home: number, away: number) => this.post<MatchView>(`/fixtures/${id}/result`, { home, away });
  table = (season?: number, phase?: string, regularOnly?: boolean, id?: number) =>
    this.get<StandingRow[]>('/table', { season, phase, regularOnly, id });
  tablePhases = (season?: number, id?: number) => this.get<LeaguePhase[]>('/table/phases', { season, id });
  /** Which places of your own league lead into a continental competition this season. */
  tablePlaces = () => this.get<PlaceMark[]>('/table/places');
  scorers = () => this.get<ScorerRow[]>('/scorers');
  leaders = () => this.get<LeaderRow[]>('/leaders');
  awards = () => this.get<Award[]>('/awards');

  gameLink = () => this.get<GameLinkStatus>('/gamelink');
  installGameLink = (gameDir: string, tablesDir: string) => this.post<{ log: string[]; warnings: string[] }>('/gamelink/install', { gameDir, tablesDir });
  forgetGameLink = () => this.post<boolean>('/gamelink/forget');
  exportMatch = (fixtureId: number) => this.post<ExportReport>(`/gamelink/export/${fixtureId}`);
  importResults = () => this.post<ImportOutcome[]>('/gamelink/import');

  search = (q: { text?: string; position?: number | null; maxAge?: number | null; minLevel?: number | null; maxValue?: number | null }) =>
    this.get<TransferTarget[]>('/transfers/search', q);
  shortlist = () => this.get<TransferTarget[]>('/shortlist');
  setShortlisted = (id: number, on: boolean) => (on ? this.put<boolean>(`/shortlist/${id}`) : this.delete<boolean>(`/shortlist/${id}`));
  offer = (playerId: number, fee: number, wage: number, years: number) => this.post<OfferResult>('/transfers/offer', { playerId, fee, wage, years });
  offers = () => this.get<OfferView[]>('/offers');
  acceptOffer = (id: number) => this.post<{ message: string }>(`/offers/${id}/accept`);
  rejectOffer = (id: number) => this.post<boolean>(`/offers/${id}/reject`);
  /** Asks a bidding club for more than it offered: it pays, it improves its bid, or it walks away. */
  counterOffer = (id: number, fee: number) => this.post<CounterResult>(`/offers/${id}/counter`, { fee });
  transfers = () => this.get<TransferRecord[]>('/transfers');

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
  worldRankings = () => this.get<NationRankingView[]>('/world/rankings');

  /** One country's divisions top to bottom, and what became of each of them. */
  worldCountry = (scope: string, season?: number) => this.get<CountrySeason>('/world/country', { scope, season });
  worldContinental = (id: string, season?: number) => this.get<ContinentalView | null>('/world/continental', { id, season });

  // the competitions your own club is in: its league, its cups, its European campaign. Each
  // takes a season, so the screen can look back; without one it is the season being played.
  seasons = () => this.get<number[]>('/seasons');
  myCompetitions = (season?: number) => this.get<MyCompetition[]>('/competitions', { season });
  seasonOutcome = (season?: number, id?: number) => this.get<SeasonOutcomeView>('/competitions/outcome', { season, id });
  myCup = (id: string, season?: number) => this.get<CupView | null>('/competitions/cup', { id, season });
  myContinental = (id: string, season?: number) => this.get<ContinentalView | null>('/competitions/continental', { id, season });

  /** The dressing room: what they feel, what you told them, and what you say before kick-off. */
  dressingRoom = () => this.get<DressingRoomView | null>('/dressing-room');
  promises = () => this.get<PromiseView[]>('/promises');
  grantRequest = (id: number) => this.post<{ message: string }>(`/players/${id}/request/grant`, {});
  refuseRequest = (id: number, promise?: string) => this.post<{ message: string }>(`/players/${id}/request/refuse`, { promise });
  talkFor = (fixtureId: number) => this.get<TalkView | null>(`/fixtures/${fixtureId}/talk`);
  teamTalk = (fixtureId: number, tone: string) => this.post<TalkView>(`/fixtures/${fixtureId}/talk`, { tone });

  training = () => this.get<TrainingView | null>('/training');
  setTraining = (emphasis: string, intensity: string) => this.post<TrainingView>('/training', { emphasis, intensity });
  setFocus = (playerId: number, focus: string) => this.post<TrainingView>('/training/focus', { playerId, focus });

  staff = () => this.get<StaffScreen | null>('/staff');
  hireStaff = (id: number) => this.post<StaffScreen>(`/staff/${id}/hire`, {});
  sackStaff = (id: number) => this.post<StaffScreen>(`/staff/${id}/sack`, {});

  loans = () => this.get<LoansView>('/loans');
  borrow = (playerId: number, wageShare: number, optionFee?: number) =>
    this.post<LoanResult>('/loans/borrow', { playerId, wageShare, optionFee: optionFee ?? null });
  sendOnLoan = (playerId: number, wageShare: number) => this.post<LoanResult>('/loans/out', { playerId, wageShare });
  recallLoan = (playerId: number) => this.post<LoanResult>(`/loans/${playerId}/recall`, {});

  club = () => this.get<ClubView | null>('/club');
  clubFinances = (clubId?: number) => this.get<SeasonFinance[]>('/club/finances', { clubId });
  /** Who pays to have their name on the club, and the proposals waiting for an answer. */
  sponsors = () => this.get<SponsorsView>('/club/sponsors');
  acceptSponsor = (id: number) => this.post<{ message: string }>(`/club/sponsors/${id}/accept`, {});
  manager = () => this.get<ManagerView>('/manager');

  jobs = () => this.get<JobsView>('/jobs');
  applyForJob = (clubId: number) => this.post<{ message: string }>(`/jobs/${clubId}/apply`, {});
  acceptJob = (id: number) => this.post<{ message: string }>(`/jobs/offers/${id}/accept`, {});
  declineJob = (id: number) => this.post<{ message: string }>(`/jobs/offers/${id}/decline`, {});
  resign = (job: 'club' | 'nation' = 'club') => this.post<{ message: string }>(`/jobs/resign?job=${job}`, {});

  country = () => this.get<CountryView | null>('/country');
  pickNationalSquad = (players: number[]) => this.put<{ picked: number }>('/country/squad', { players });
  simulateInternational = (id: number) => this.post<{ message: string }>(`/country/matches/${id}/simulate`, {});
  enterInternationalResult = (id: number, home: number, away: number) =>
    this.post<{ message: string }>(`/country/matches/${id}/result`, { home, away });
}
