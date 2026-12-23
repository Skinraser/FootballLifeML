// What the career API sends (FootballLifeModing.Engine/Views.cs), field for field.

export interface CareerInfo {
  started: boolean;
  manager: string | null;
  clubId: number | null;
  club: string | null;
  competitionId: number | null;
  competition: string | null;
  nation: string | null;
  date: string | null;
  season: string | null;
  unread: number;
  window: string | null;
  confidence: number;
  seasonOver: boolean;
  position: number | null;
  /** Whether you are in a job. A career between jobs still names the club it was last at. */
  managing: boolean;
  /** A career waiting for its first job (a calendar-year league begins on 1 January): the day you take over. */
  arrives: string | null;
  /** The country you manage beside the club, if you manage one: its team's id and its name. */
  nationTeamId: number | null;
  nationTeam: string | null;
  /** Clubs have asked for pre-season friendlies, and the answer is still yours to give. */
  friendlies?: boolean;
  /** Your club's B team, if it has one: its id, its name, and whether you play its matches yourself. */
  reserveId?: number | null;
  reserve?: string | null;
  reserveYouPlay?: boolean;
}

export interface Fixture {
  id: number;
  round: number;
  date: string;
  homeId: number;
  home: string;
  awayId: number;
  away: string;
  homeGoals: number | null;
  awayGoals: number | null;
  /** The shoot-out, when it came to one; null when it didn't. */
  pensHome: number | null;
  pensAway: number | null;
  playedBy: string | null;
  yours: boolean;
  /** Our own competition id for a league match; null for a cup tie or a European night. */
  competitionId: number | null;
  /** Which folder of data/badges its logo is in, and the id there. */
  badgeKind: 'competitions' | 'cups' | null;
  badgeId: number | null;
  /** The competition's name: the league, the cup, or the European competition. */
  competition: string | null;
  /** league, cup or continental. */
  kind: string;
  /** Which round of a cup or stage of a European competition, when it isn't a league match. */
  stage: string | null;
}

/** A cup round your club is in that hasn't been drawn yet (CareerGame.Cups.cs). */
export interface CupDate { date: string; competition: string; round: string; badgeKind: string; badgeId: number }
/** A date the club keeps (CareerGame.ClubDates): a sponsor's offer closing, the board's review, a stand opening. */
export interface ClubDate { date: string; label: string; kind: 'sponsor' | 'friendlies' | 'board' | 'ground' | 'academy' }

export interface Goal { minute: number; clubId: number; scorer: string | null; assist: string | null }

export interface PlayerLine {
  playerId: number;
  name: string;
  clubId: number;
  position: string;
  started: boolean;
  minuteOn: number;
  minuteOff: number;
  goals: number;
  assists: number;
  yellow: number;
  red: number;
  injured: boolean;
  rating: number | null;
}

/** yellow, red, injury, or sub (player comes on for other). */
export interface MatchEvent { minute: number; kind: string; clubId: number; player: string; other: string | null }

export interface MatchStats {
  homePossession: number;
  homeShots: number; awayShots: number;
  homeOnTarget: number; awayOnTarget: number;
  homeCorners: number; awayCorners: number;
  homeFouls: number; awayFouls: number;
  homeXg: number; awayXg: number;
}

/** The man in the other dugout and how he sets a side up (CareerGame.Managers). */
export interface Dugout {
  style: string; how: string; formation: string; plan: string;
  /** Your staff's line on how to play against him. */
  read: string | null;
  /** The man himself; null at a club between managers, and the rest of these with him. */
  managerId: number | null; name: string | null; nationId: number | null; nation: string | null; age: number | null;
  exPlayer: boolean; was: string | null; since: string | null; titlesHere: number;
  board: string | null; boardTone: string | null; against: Wdl | null; lastTime: string | null; record: Wdl | null;
}

export interface Wdl { w: number; d: number; l: number }
export interface Tag { label: string; tone: string }

/** A season of a manager's record (CareerGame.ManagerViews). */
export interface ManagerSeason {
  season: string; clubId: number; club: string; league: string | null; finished: number | null; honours: string | null;
  verdict: string; tone: string; beforeCareer: boolean;
  /** The cups and continental campaigns his club played that season: won, or the round it went out in. */
  runs: Run[] | null;
}

/** One cup or continental campaign: what it came to ("Won", "Round of 16"). */
export interface Run { competition: string; reached: string; won: boolean; kind: 'cup' | 'continental' }

export interface AsPlayer {
  playerId: number; position: string; bestLevel: number; retiredAge: number | null; retiredOn: string | null;
  lastClubId: number | null; lastClub: string | null; apps: number;
  clubs: { years: string; clubId: number; club: string; apps: number; goals: number; yours: boolean }[];
  playedForYou: string | null;
}

export interface ManagerProfile {
  id: number; name: string; nationId: number | null; nation: string | null; age: number; status: 'work' | 'free' | 'retired';
  clubId: number | null; club: string | null; since: string | null; outForMonths: number | null;
  style: string; how: string; formation: string; plan: Instructions; looks: string[]; ageLean: string; styleNote: string | null;
  seasons: number; trophies: number; against: Wdl | null; lastTime: string | null; board: string | null; boardTone: string | null;
  knownFor: Tag[]; asPlayer: AsPlayer | null; recordHere: Wdl | null;
  /** Season by season, newest first; what came before the career as one greyed line a club. */
  record: ManagerSeason[];
  /** The last day of his contract at a club; none at a country (campaign to campaign). */
  contractEnds: string | null;
  /** Where he is known, as a board reads it: "Well known in England · Heard of in Spain". */
  known: string | null;
  /** Manager of the season and of the year, newest first. */
  awards: ManagerHonour[] | null;
}

/** A manager's award (docs/awards.md): Manager of the season in a league, or of the year. */
export interface ManagerHonour { year: number; season: string; award: string; club: string | null; league: string | null; why: string | null }

export interface ManagerRow {
  id: number; name: string; nationId: number | null; nation: string | null; age: number; exPlayer: boolean;
  clubId: number | null; club: string | null; style: string;
  /** Where he is known, read off the biggest job he has held: "Well known in England". */
  known: string;
  /** The size of that job, which the list sorts by. */
  size: number;
  group: 'work' | 'free' | 'coming';
  note: string | null; tone: string | null;
}

export interface MatchView {
  fixture: Fixture;
  goals: Goal[];
  homeStrength: number | null;
  awayStrength: number | null;
  players: PlayerLine[];
  events: MatchEvent[];
  stats: MatchStats | null;
  /** Null for your own club: that dugout is yours. */
  homeManager: Dugout | null;
  awayManager: Dugout | null;
  /** What the match meant beyond its score, for your side (docs/history.md); none for anybody else's. */
  notes?: HistoryNote[] | null;
}

/** Each instruction is an index into its list of choices (INSTRUCTION_CHOICES). */
export interface Instructions {
  mentality: number;
  pressing: number;
  line: number;
  tempo: number;
  width: number;
  passing: number;
  counter: boolean;
}

/** The lists the engine knows (Views.cs, InstructionsView), in the same order. */
export const INSTRUCTION_CHOICES = {
  mentality: ['Very defensive', 'Defensive', 'Balanced', 'Attacking', 'Very attacking'],
  pressing: ['Low press', 'Standard press', 'High press'],
  line: ['Deep line', 'Normal line', 'High line'],
  tempo: ['Slow', 'Normal', 'Fast'],
  width: ['Narrow', 'Normal', 'Wide'],
  passing: ['Short passing', 'Mixed passing', 'Direct passing'],
} as const;

/** The same choices, short enough to read on a button in a narrow panel. */
export const INSTRUCTION_SHORT = {
  mentality: ['V. def', 'Def', 'Balanced', 'Attack', 'V. att'],
  pressing: ['Low', 'Standard', 'High'],
  line: ['Deep', 'Normal', 'High'],
  tempo: ['Slow', 'Normal', 'Fast'],
  width: ['Narrow', 'Normal', 'Wide'],
  passing: ['Short', 'Mixed', 'Direct'],
} as const;

export type InstructionKey = keyof typeof INSTRUCTION_CHOICES;

export interface LivePlayer {
  playerId: number;
  name: string;
  position: string;
  onPitch: boolean;
  minuteOn: number;
  minuteOff: number;
  goals: number;
  assists: number;
  yellow: number;
  red: number;
  injured: boolean;
  fitness: number;
  shots: number;
  /** His level where he plays, or at his own position when he is on the bench. */
  level?: number;
  /** On the bench: his level at each position the side has on the pitch, by its name. */
  levels?: Record<string, number> | null;
}

export interface FeedItem { minute: number; kind: string; home: boolean | null; text: string }

export interface LiveView {
  fixture: Fixture;
  minute: number;
  homeGoals: number;
  awayGoals: number;
  yours: boolean;
  yoursIsHome: boolean;
  feed: FeedItem[];
  stats: MatchStats;
  pitch: LivePlayer[];
  bench: LivePlayer[];
  subsUsed: number;
  subsLeft: number;
  instructions: Instructions;
  finished: boolean;
  /** half-time, full-time, or null while it runs. */
  stopped: string | null;
  /** The shoot-out, once the match has come to one; null while it hasn't. */
  pensHome: number | null;
  pensAway: number | null;
}

export interface LeaderRow {
  playerId: number;
  player: string;
  clubId: number;
  club: string;
  position: string;
  apps: number;
  minutes: number;
  goals: number;
  assists: number;
  yellow: number;
  red: number;
  rating: number | null;
}

export interface Award {
  season: string; award: string; playerId: number; player: string; club: string | null; value: string | null;
  /** The season as a number (2026), beside its label. */
  year: number;
  clubId: number | null;
  /** The player's own position (CB, CMF…), where the team of the season stands him. */
  position: string;
  nationId: number | null;
  age: number | null;
  /** His league season at that club: appearances, goals, assists, mean rating. */
  apps: number | null; goals: number | null; assists: number | null; rating: number | null;
}

/** A league's manager of the season, or one of the two others on its shortlist (place 2 and 3). */
export interface ManagerAward {
  season: string; year: number; competitionId: number; place: number; clubId: number; club: string;
  managerId: number | null; yours: boolean; name: string; score: number; expected: number; finished: number;
  /** The case for him in words: where his side was expected to finish, where it did, what it won. */
  why: string;
}

export interface GameLinkStatus {
  installed: boolean;
  config: {
    gameDir: string; siderDir: string; tablesDir: string; exchangeDir: string; resultsDir: string;
    homeTeam: number; awayTeam: number; slotSize: number; installedAt: string;
    /** Set when matches are played through the match runner. */
    runnerDir: string | null;
  } | null;
  lastExport: { fixtureId: number; at: string; players: number } | null;
  waiting: string[];
  recent: ImportOutcome[];
  play: PlayState;
}

/** The match the runner is playing, or the last one it played. */
export interface PlayState {
  running: boolean;
  fixtureId: number | null;
  stage: string | null;
  message: string | null;
  exitCode: number | null;
  startedAt: string | null;
  output: string[];
}

export interface ImportOutcome { file: string; imported: boolean; message: string; fixtureId: number | null }

/** One of the other side's outfield starters, who can be marked tightly in FL26. */
export interface MarkTarget {
  playerId: number;
  name: string;
  position: string;
  level: number;
}

export interface ExportReport {
  fixtureId: number;
  home: { club: string; gameTeam: number; players: number; xi: string[] };
  away: { club: string; gameTeam: number; players: number; xi: string[] };
  nextMatchFile: string;
  warnings: string[];
}

export interface StandingRow {
  position: number;
  clubId: number;
  club: string;
  played: number;
  won: number;
  drawn: number;
  lost: number;
  goalsFor: number;
  goalsAgainst: number;
  goalDifference: number;
  points: number;
  form: string;
  yours: boolean;
  /** The group of a split, once the league has split; null while it is one table. */
  group: string | null;
}

export interface ScorerRow { playerId: number; player: string; club: string; goals: number; assists: number }

export interface Message {
  id: number;
  date: string;
  kind: string;
  subject: string;
  body: string;
  read: boolean;
  linkKind: string | null;
  linkId: number | null;
  /**
   * How much it matters, which is what the calendar stops for: 'normal' is the inbox and no
   * more, 'stop' halts the career on the day it happened, 'alert' halts it and puts it on the
   * screen (CareerGame.Importance).
   */
  importance: 'normal' | 'stop' | 'alert';
  /** The figures it is about, for the inbox to draw as a card; null for a message that is only text. */
  data?: MessageCard | null;
}

/** A player as a message card shows him (CareerGame.CardPlayer). */
export interface CardPlayer { id: number; name: string; pos: string; age: number; level: number; nation: string | null }
/** A club as a message card shows it (CareerGame.CardClub). */
export interface CardClub { id: number; name: string; league: string | null; country: string | null }

/** The figures behind a message, one shape per kind of card (CareerGame.Cards). */
export type MessageCard =
  | {
      card: 'bid'; offerId: number; buyer: CardClub; player: CardPlayer | null; fee: number; value: number; asking: number | null; by: string;
      /** A bid that has moved since it came in. */
      stage?: 'raised' | 'withdrawn';
    }
  | {
      card: 'loan'; requestId: number; club: CardClub; player: CardPlayer | null; wageShare: number; wage: number; by: string;
      stage?: 'improved' | 'withdrawn' | 'expired';
    }
  | {
      card: 'match'; fixtureId: number; competition: string; stage: string | null; home: CardClub; away: CardClub;
      homeGoals: number; awayGoals: number; homePens: number; awayPens: number; yoursAtHome: boolean;
      goals: { minute: number; home: boolean; scorer: string | null; assist: string | null }[];
      stats: { possession: number[]; shots: number[]; onTarget: number[]; xg: number[]; corners: number[] } | null;
      best: { id: number; name: string; pos: string; rating: number; goals: number; assists: number } | null;
      confidence: number; confidenceWas: number; mood: string;
      /** What it meant beyond the score (docs/history.md); older saves have none. */
      history?: { kind: string; text: string; good: boolean }[];
    }
  | { card: 'history'; fixtureId: number; club: CardClub; items: { kind: string; text: string; good: boolean; playerId: number | null }[] }
  | { card: 'confidence'; confidence: number; confidenceWas: number; mood: string; warningBelow: number }
  | { card: 'medical'; players: { player: CardPlayer | null; what: string | null; days: number; until: string | null; banned: number; fit?: boolean }[] }
  | { card: 'finance'; month: string; balance: number; taken: number; spent: number; wages: number; wageBudget: number; transferBudget: number }
  | { card: 'circling'; player: CardPlayer | null; clubs: { club: CardClub; starts: boolean; league: string | null }[]; says: string; ends: string; now: number; months: number }
  | { card: 'bids'; stage: 'leak' | 'round'; playerId: number; player: CardPlayer | null; value: number; leaked: string | null;
      clubs: { club: CardClub; fee: number; league: string | null; was: number | null; fresh: boolean; gone: boolean }[];
      mind: 'hurt' | 'tempted' | 'calm' | null; fans: 'angry' | 'calm' | null }
  | { card: 'leaving'; player: CardPlayer | null; club: CardClub; league: string | null; wage: number; years: number; ends: string; joins: string; why: string; now: number; open: boolean }
  | { card: 'clause'; buyer: CardClub; seller: CardClub; player: CardPlayer | null; fee: number; value: number; due: string; says: string }
  | { card: 'suitor'; player: CardPlayer | null; suitor: CardClub; wage: number; ends: string; value: number }
  | { card: 'intake'; boys: { id: number; name: string; pos: string; age: number; level: number; low: number; high: number }[] }
  | { card: 'draw'; cupId: string; cup: string; round: string; legs: number; date: string; home: CardClub; away: CardClub; yoursAtHome: boolean }
  | {
      card: 'results';
      items: {
        fixtureId: number; home: CardClub; away: CardClub; homeGoals: number; awayGoals: number; competition: string;
        country: string | null; label: string; text: string; yours: boolean;
        haul: { name: string; goals: number; assists: number } | null;
      }[];
    }
  | { card: 'deals'; deals: { player: CardPlayer | null; from: CardClub | null; to: CardClub; fee: number; yourLeague: boolean }[] }
  | { card: 'refusals'; players: { player: CardPlayer | null; club: CardClub; reason: string }[] }
  | {
      card: 'sponsor'; closes: string;
      slots: { slot: string; name: string; offers: { sponsor: string; trade: string; kind: string; annual: number; bonusPc: number; years: number }[] }[];
    }
  | {
      card: 'award'; award: string; period: string; player: CardPlayer | null; club: CardClub | null;
      rating: number; apps: number; goals: number; assists: number;
      /** How many places your men took in the month's teams of the week, and who. */
      weekPlaces?: number; weekWho?: { name: string; times: number }[];
      /** The players of the month of the leagues you would have heard of. */
      world?: { competitionId: number; league: string; country: string | null; player: CardPlayer | null; club: CardClub;
                rating: number; apps: number; goals: number; assists: number }[];
    }
  | {
      card: 'awards'; season: string;
      /** A team of the week's own heading, and how many of yours are in it; the season's awards have none. */
      title?: string; yours?: number;
      items: { award: string; player: CardPlayer | null; club: CardClub; value: string }[];
      team: { player: CardPlayer | null; club: CardClub; line: string; position: string; rating?: number }[];
    }
  | {
      card: 'job'; stage: 'approach' | 'offered' | 'refused' | 'withdrawn' | 'filled' | 'appointed' | 'resigned' | 'sacked' | 'not-renewed'
        | 'blocked' | 'expired' | 'contract-offer' | 'contract-better' | 'contract-withdrawn' | 'contract-wait' | 'contract-run'
        | 'contract-remind' | 'contract-relegation';
      offerId: number | null; club: CardClub; job: 'club' | 'nation'; reason: string | null; until: string | null; why: string | null;
      /** How big the job is, and the biggest you have held: the card says which way the step goes, never the numbers. */
      standing: number; yours: number;
    }
  | {
      card: 'dressing'; stage: 'unhappy' | 'asked' | 'granted' | 'staying' | 'promised' | 'kept' | 'broken';
      players: CardMood[];
      promise: { kind: string; made: string; due: string; detail: string } | null;
    }
  | {
      card: 'move';
      stage: 'signed' | 'sold' | 'released' | 'loanIn' | 'loanOut' | 'recalled' | 'loanRefused' | 'rejected' | 'countered' | 'talksOff'
        | 'declined' | 'lost' | 'agreed' | 'wants' | 'lapsed' | 'loanWants' | 'renewWants' | 'renewClause' | 'renewed' | 'promoted' | 'youthReleased';
      player: CardPlayer | null; from: CardClub | null; to: CardClub | null;
      fee: number; wage: number; wageShare: number | null; until: string | null; asking: number | null; cost: number;
      /** The offer of yours this answers. */
      sentId?: number;
    }
  | {
      card: 'people'; tone: 'good' | 'bad' | 'warn' | 'neutral' | 'dev';
      players: { player: CardPlayer; club: CardClub | null; note: string | null; change: number | null }[];
    }
  | {
      card: 'objectives'; stage: 'season' | 'added' | 'revised'; label: string; transferBudget: number | null; was?: string;
      items: { name: string; kind: string; text: string; detail: string; weight?: 'must' | 'should' | 'like' }[];
    }
  | {
      card: 'season'; label: string; place: number; of: number; group: string | null; points: number;
      won: number; drawn: number; lost: number; goalsFor: number; goalsAgainst: number;
      target: number; targetText: string; champion: CardClub; championPoints: number;
      move: { up: boolean; to: string } | null; verdict: string; confidence: number; confidenceWas: number;
      objectives: { name: string; text: string; outcome: string | null; result: string | null }[];
      /** What you said about where you would finish, judged with the season (older saves have none). */
      pledges?: { to: 'fans' | 'board'; detail: string; kept: boolean; reactions: string[] }[];
      /** What the season review is opened with (older saves have neither). */
      season?: number; clubId?: number;
    }
  | {
      card: 'movement';
      yours: { club: CardClub; up: boolean; from: string; to: string; why: string } | null;
      countries: { country: string; moves: { club: CardClub; from: string; to: string; up: boolean }[] }[];
    }
  | {
      card: 'press'; pressId: number; question: string | null; about: string | null;
      /** What you said and what it did, once you have said it. */
      answered: string | null; fans: string | null; squad: string | null; board: string | null; printed?: string;
    }
  | {
      /** A question from the press, the board or a player (docs/conversations.md). */
      card: 'talk'; talkId: number; who: 'press' | 'board' | 'player'; from: string; question: string; about: string | null;
      said: string | null; printed: string | null; reactions: string[]; pledge: string | null;
    }
  | { card: 'pledge'; to: 'fans' | 'board'; detail: string; kept: boolean; made: string; reactions: string[]; quote?: string | null }
  | { card: 'edition'; editionId: number; kind: 'weekly' | 'midweek'; lead: string; covers: string }
  | { card: 'breaking'; kind: string; headline: string; text: string; club: CardClub | null; facts: { label: string; value: string }[] }
  | {
      card: 'saga'; playerId: number; player: CardPlayer | null; state: 'open' | 'hot' | 'over'; stateText: string; ending: string | null;
      steps: { date: string; source: string; text: string }[]; bidId: number | null; read: string | null;
    }
  | { card: 'diary'; month: string; label: string; line: string | null }
  | { card: 'ballon'; season: number; stage: 'shortlist' | 'named'; yours: number }
  | { card: 'signing'; player: CardPlayer | null; from: CardClub | null; fee: number; mood: 'Pleased' | 'Doubtful' | 'Split'; read: string }
  | { card: 'scout'; scout: string; competition: string | null; found: number; players: { player: CardPlayer | null; reads: string; known: string }[] }
  | { card: 'staff'; stage: 'joined' | 'left'; name: string; role: string; quality: number; wage: number; cost: number }
  | { card: 'prize'; competition: string; season: string; amount: number; place: number; of: number }
  | {
      card: 'crowd'; month: string; mood: string; was: string; up: boolean; down: boolean;
      moves: { up: boolean; what: string }[];
      crowds: { fixtureId: number; date: string; opponent: string; crowd: number; fill: number; gate: number }[];
      soldOut: number; taken: number; planned: number; favourites: string[]; onHim: string[];
      wants: { text: string; done: boolean | null }[];
    }
  | { card: 'windfall'; month: string; amount: number; transfers: number; weekly: number; kept: number }
  | { card: 'reputation'; campaign: string; team: CardClub; from: number; to: number; standing: number }
  | { card: 'campaign'; campaign: string; team: CardClub; detail: string; changed: string[] }
  | {
      card: 'manager'; stage: 'appointed' | 'first' | 'sacked' | 'retired'; managerId: number; name: string;
      nationId: number | null; nation: string | null; age: number; style: string; formation: string; exPlayer: boolean;
      club: CardClub; why: string; asPlayer: string | null; forYou: string | null;
    };

/** One of your players as the dressing room sees him (CareerGame.CardMoodOf). */
export interface CardMood {
  player: CardPlayer | null; morale: number; mood: string; person: string;
  /** The share of the minutes he has had, and the share his standing expects. */
  share: number; expected: number; status: string;
}

export interface SquadRow {
  id: number;
  name: string;
  position: string;
  line: string;
  age: number;
  level: number;
  value: number;
  wage: number;
  goals: number;
  assists: number;
  slot: string | null;
  contractEnds: string | null;
  status: string | null;
  /** What the staff think he can become, as a range; only for your players. */
  potential: string | null;
  /** Since the season began. */
  levelChange: number;
  apps: number;
  minutes: number;
  rating: number | null;
  yellow: number;
  red: number;
  fitness: number;
  form: number;
  /** Why he can't play now (injured, banned), if he can't. */
  unavailable: string | null;
  /** "On loan from Example FC", or "On loan at Example FC until …" for one of yours who is out. */
  loan: string | null;
  /** "Joins Example FC on 1 July": he has agreed to leave. */
  leaving?: string | null;
  /** A national squad's: the club he plays for, and its id. */
  club?: string | null;
  clubId?: number | null;
  /** Another team's man as your scouts read him: "?" unwatched, a range once watched; absent for your own. */
  levelRead?: string | null;
  /** Your B team's squad: his games this season for the first team. */
  firstTeam?: number | null;
  /** Your B team's squad: over the age limit, one of the three it may field. */
  overAge?: boolean;
  /** Your B team's squad: named for your first team's next match. */
  picked?: boolean;
}

/** One of your reserve sides (docs/b-team-plan.md). */
export interface LowerSide {
  id: number;
  name: string;
  league: string | null;
  coach: string | null;
  /** You play its matches yourself; otherwise its coach does. */
  youPlay: boolean;
  depth: number;
  aboveId: number;
}

/** Moving a man between your sides: what it means, and why he cannot go when he cannot. */
export interface SideMove {
  playerId: number;
  player: string;
  position: string;
  age: number;
  level: number;
  fromId: number;
  from: string;
  toId: number;
  to: string;
  down: boolean;
  underAge: boolean;
  now: boolean;
  when: string;
  contract: string;
  overAge: number;
  overAgeLimit: number;
  coach: string;
  says: string;
  blocked: string | null;
}

export interface ContractView { wage: number; starts: string; ends: string; releaseClause: number | null; status: string }

/** What he asks to sign: with you (a transfer) or again (a renewal). */
export interface Terms { wage: number; maxYears: number; status: string; renewal: boolean }

export interface OfferView { id: number; date: string; playerId: number; player: string; buyerId: number; buyer: string; fee: number; value: number; expires: string; fans?: string | null;
  /** How they would pay it and what comes with it, when it is not all at once. */
  terms?: DealTerms | null;
  /** What they had offered before they raised it, and the day you told the papers about him. */
  was?: number | null; leaked?: string | null }

/** One of the clubs after a man of yours (CareerGame.BidTalk): out is one that stopped when it heard of a better bid. */
export interface BidClub {
  offerId: number; clubId: number; club: string; fee: number; was: number | null; first: number; date: string; expires: string; terms: DealTerms | null;
  goes: boolean; why: string; choice: boolean; out: boolean;
}

/** Everything about the clubs after a man of yours: the day they answer when you have told them, and the assistant's read. */
export interface BidTalk {
  playerId: number; player: string; value: number; clubs: BidClub[]; due: string | null;
  tell: { who: string; text: string }[]; leak: { who: string; text: string }[]; leaked: string | null; leakDue: string | null;
}

/** What a fee comes with (docs/transfer-deals-plan.md, 1): 1 season is all of it now, 0 is none of the rest. */
export interface DealTerms { seasons: number; apps: number; appsAt: number; goals: number; goalsAt: number; trophy: number; sellOn: number }

/** What his club counts an offer's terms at, and why, term by term (CareerGame.CountTerms). */
export interface DealCountView {
  fee: number; now: number;
  count: { wait: number; apps: number; goals: number; trophy: number; sellOn: number; total: number; capped: boolean };
  words: Record<string, string>;
}

/** One thing still to be paid on a transfer, or that may be (CareerGame.Owed). */
export interface OwedRow {
  id: number; kind: 'instalment' | 'apps' | 'goals' | 'trophy' | 'sell_on';
  playerId: number; player: string; club: string; clubId: number;
  /** The money; for a share of the profit, the fee he has to be sold over. */
  amount: number; share: number | null; threshold: number | null; due: string | null; in: boolean; so: number | null; left: number;
}
export interface OwedView { owe: number; mayOwe: number; owed: number; nextSeason: number; nextDue: string | null; rows: OwedRow[] }

/** What a bidding club said when you asked it for more (CareerGame.CounterOffer). */
export interface CounterResult { answer: 'paid' | 'improved' | 'withdrawn'; fee: number; message: string }

export interface LabelValue { label: string; value: number }

export interface PlayerCard {
  id: number;
  name: string;
  position: string;
  age: number;
  birthDate: string;
  level: number;
  clubId: number | null;
  club: string | null;
  nation: string | null;
  value: number;
  wage: number;
  height: number;
  foot: string;
  abilities: LabelValue[];
  positions: LabelValue[];
  skills: string[];
  goals: number;
  assists: number;
  yours: boolean;
  shortlisted: boolean;
  asking: number | null;
  contract: ContractView | null;
  terms: Terms | null;
  potential: string | null;
  levelChange: number;
  retired: boolean;
  apps: number;
  minutes: number;
  rating: number | null;
  fitness: number;
  form: number;
  unavailable: string | null;
  /** How his level reads: "68" for a man you know, "61–75" for one you do not (docs/scouting.md). */
  levelRead: string;
  /** Your best single guess, for anywhere with room for one number. Never show `level`: that is the truth. */
  reckon: number;
  /** 0–100, how well you know him. `level` and `value` above are what he really is. */
  known: number;
  word: string;
  /** What he is worth as you see him; the search list shows the same. Show this, not `value`. */
  valueRead: number;
  /** The move he has agreed and is waiting for the window to make. */
  agreed: AgreedDeal | null;
  /** Another club's man in the last six months of his contract: terms can be agreed with him now, for when it ends. */
  summer?: { ends: string; joins: string; ownClub: string } | null;
}

export interface SlotView {
  index: number; position: string; x: number; y: number; player: SquadRow | null; levelThere: number | null;
  /** What each man of the squad would be worth in this place, by id. */
  levels?: Record<number, number> | null;
}

/** The side for one match (docs/today-xi.md): side is how it plays today; sheetXi / sheetBench are the tactics sheet's. */
export interface TodayXi {
  fixtureId: number;
  nation: boolean;
  /** a pick of its own is kept for this match */
  picked: boolean;
  /** the match has kicked off here: changes are made from the touchline */
  started: boolean;
  side: Tactics;
  sheetXi: (number | null)[];
  sheetBench: number[];
}

export interface Tactics {
  formation: string;
  formations: string[];
  slots: SlotView[];
  strength: number;
  bench: SquadRow[];
  strengthRank: number;
  clubs: number;
  instructions: Instructions;
  /** What the XI and the instructions are worth in each third of the pitch. */
  shape: { label: string; value: number }[];
  /** The bench in order: the men you named, the places you left filled with the best left. */
  subs?: SquadRow[];
  /** Who has the armband and each set piece in the XI as it stands. */
  setPieces?: { lines: SetPieceLine[] } | null;
  /** How well the side knows each shape, in percent; none for a country. */
  drill?: Record<string, number> | null;
}

export type TakerJob = 'captain' | 'penalties' | 'free_kicks' | 'corners';

/** One job on the Tactics screen: the man who has it, and whether you named him or it fell to him. */
export interface SetPieceLine {
  job: TakerJob;
  title: string;
  playerId: number | null;
  name: string | null;
  chosen: boolean;
  /** The skill or the number that says why him. */
  why: string;
  note?: string | null;
}

/** The popup for one job: the eleven, best for it first. */
export interface TakerChoice {
  job: TakerJob;
  title: string;
  columns: string[];
  eleven: { id: number; name: string; position: string; values: number[]; skill: boolean; chosen: boolean; auto: boolean }[];
  chosen: number | null;
  auto: number | null;
  /** For the armband: who takes it when the captain comes off. */
  next: string | null;
}

export interface TransferTarget {
  id: number;
  name: string;
  position: string;
  age: number;
  level: number;
  clubId: number | null;
  club: string | null;
  nation: string | null;
  value: number;
  shortlisted: boolean;
  /** How his level reads: "68" for a man you know, "61–75" for one you do not (docs/scouting.md). */
  levelRead: string;
  /** 0–100, how well you know him. */
  known: number;
  /** And that in the words a scout would use. */
  word: string;
}

/** What the transfer search asks for; anything left out is not applied (docs/transfers-search.md). */
export interface SearchQuery {
  text?: string | null;
  positions?: string[] | null;
  /** Also a man who can play there, not only one who plays it naturally. */
  canPlay?: boolean;
  minAge?: number | null;
  maxAge?: number | null;
  /** As your scouts reckon him. */
  minLevel?: number | null;
  minPotential?: number | null;
  maxFee?: number | null;
  maxWage?: number | null;
  /** The fee in your budget and his wage in your wage room. */
  affordable?: boolean;
  /** Worth at least and at most, as your scouts read him. */
  minValue?: number | null;
  maxValue?: number | null;
  /** listed, loan, expiring or free. */
  availability?: string | null;
  willing?: boolean;
  hideInjured?: boolean;
  hideRivals?: boolean;
  confederation?: number | null;
  countries?: number[] | null;
  league?: number | null;
  /** The men of one club. */
  club?: number | null;
  nationality?: number | null;
  /** stronger, similar, weaker. */
  clubLevels?: string[] | null;
  foot?: number | null;
  minHeight?: number | null;
  skill?: string | null;
  personality?: string | null;
  /** well, partly, unknown. */
  knowledge?: string | null;
  shortlistOnly?: boolean;
  sort?: string;
  page?: number;
  pageSize?: number;
}

export interface SearchRow {
  id: number;
  name: string;
  position: string;
  /** The other positions he plays as well as his own. */
  alt: string;
  age: number;
  level: number;
  levelRead: string;
  known: number;
  word: string;
  potential: string | null;
  clubId: number | null;
  club: string | null;
  league: string | null;
  nation: string | null;
  contractEnds: string | null;
  wage: number;
  value: number;
  /** What his club would want. */
  fee: number;
  asking: number | null;
  /** listed, expiring, free, or null. */
  status: string | null;
  /** keen, open, unlikely. */
  join: string;
  joinWhy: string | null;
  shortlisted: boolean;
  injured: boolean;
  affordable: boolean;
  /** On the loan list: the percentage of his wages his club would ask you to pay. */
  loanShare?: number | null;
}

export interface SearchResult { rows: SearchRow[]; total: number; page: number; pageSize: number; capped: boolean; world: number }

export interface SearchOption { id: number; name: string; group: number }

export interface SearchOptions {
  confederations: SearchOption[];
  /** group: the confederation. */
  countries: SearchOption[];
  /** group: the country. */
  leagues: SearchOption[];
  skills: string[];
  personalities: string[];
}

/** A hole in your squad. kind: short, cover, contract, age, weak. */
export interface SquadNeed { position: string; title: string; detail: string; kind: string }

export interface CompareRow { label: string; his: number; ours: number }

export interface TransferFit {
  playerId: number;
  fit: string;
  against: string | null;
  againstLevel: number | null;
  compare: CompareRow[];
  fee: number;
  wage: number;
  contractEnds: string | null;
  budgetShare: number;
  wageNote: string;
  affordable: boolean;
  join: string;
  joinWhy: string | null;
  personality: string | null;
}

export interface SavedSearch { id: number; name: string; query: SearchQuery }

export interface TransferRecord { id: number; date: string; playerId: number; player: string; from: string | null; to: string | null; fee: number }

/** A player you have put up for sale (docs/selling.md). */
export interface Listed {
  playerId: number;
  name: string;
  position: string;
  age: number;
  level: number;
  value: number;
  wage: number;
  /** What you are asking for him. */
  asking: number;
  /** What a club would ask for a player of his kind: the price that sells. */
  suggested: number;
  listed: string;
  /** Whether somebody has a bid on the table for him right now. */
  interest: boolean;
}

// ---- the people who pay to be there (docs/fans.md) ----

/** One home match: who came, what they paid, what it took. */
export interface Gate {
  fixtureId: number;
  date: string;
  opponent: string;
  crowd: number;
  /** How full the ground was, 0–100. */
  fill: number;
  ticket: number;
  gate: number;
  derby: boolean;
}

export interface FansView {
  /** 0–100. 60 is settled: the crowd the economy was always built on. */
  confidence: number;
  mood: string;
  /** What you charge a head, against what a ticket is reckoned to be worth here. */
  ticket: number;
  going: number;
  capacity: number;
  /** Where you play, where the club's own name says so. Most clubs' names do not (docs/fans.md). */
  city: string | null;
  /** The club your supporters care about beating: the biggest other one in your city, or none. */
  rival: string | null;
  rivalId: number | null;
  average: number;
  last: number;
  taken: number;
  gates: Gate[];
  /** What the supporters want, which is not what the board wants. */
  wants: Want[];
  /** This season's mood, oldest first: each day something moved it, and what. */
  history?: MoodPoint[] | null;
  /** Up to three players the crowd has taken to (docs/fans.md). */
  favourites?: FanFavourite[] | null;
  /** Players the crowd has turned on for their form. */
  onHim?: FanJeered[] | null;
  /** What nearby ticket prices would bring on an ordinary day, with the assistant's read. */
  prices?: TicketPrice[] | null;
}

/** cause: match, week, price, departure or word. */
export interface MoodPoint { date: string; confidence: number; cause: string; detail: string | null }
export interface FanFavourite { playerId: number; name: string; love: number; why: string }
export interface FanJeered { playerId: number; name: string; since: string; form: number; line: number }
export interface TicketPrice { ticket: number; crowd: number; gate: number; read: string | null }

/** One thing the supporters are asking for. `done` is null while it is still open. */
export interface Want { text: string; detail: string; done: boolean | null }

// ---- what the press, the board and your players ask you (docs/conversations.md) ----

export interface ConversationChoice {
  key: string;
  text: string;
  /** Your assistant's read of it, in words: who would take it how, and what it would hold you to. */
  read: string;
}

export interface ConversationView {
  id: number;
  date: string;
  who: 'press' | 'board' | 'player';
  /** Who is asking, as a person: "The press", "The board", or the player's name. */
  from: string;
  topic: string;
  question: string;
  about: string | null;
  aboutPlayerId: number | null;
  /** What you can say. Empty once it is answered or has lapsed. */
  choices: ConversationChoice[];
  said: string | null;
  printed: string | null;
  /** Who took it how, once it is said. */
  reactions: string[];
  /** What you are now held to, if anything. */
  pledge: string | null;
  lapsed: boolean;
  /** Your assistant's name, while there is a choice to read. */
  assistant: string | null;
  /** A question quoting you back: your words, and the day you said them. */
  quote?: string | null;
  quoteMade?: string | null;
  fixtureId?: number | null;
}

/** Something you said that has a day by which it has to be true. */
export interface PledgeView { id: number; to: 'fans' | 'board'; detail: string; made: string; due: string; status: string }

export interface ConversationsView { open: ConversationView[]; recent: ConversationView[]; pledges: PledgeView[] }

export interface SellingView { listed: Listed[] }

/** Where the sale popup starts (CareerGame.QuoteSale). */
export interface SaleQuote { playerId: number; suggested: number; worth: number; ceiling: number; asking: number | null }

// ---- scouting (docs/scouting.md) ----

/** One of your scouts, and what he is doing with his week. */
export interface Scout {
  id: number;
  name: string;
  quality: number;
  age: number;
  wage: number;
  /** The country he knows, which is where he works fastest and sees most. */
  region: string | null;
  /** What he is away watching, or null if he is at home. */
  doing: string | null;
  until: string | null;
  daysLeft: number;
}

/** Word back on a player somebody has actually watched. */
export interface ScoutReport {
  playerId: number;
  player: string;
  position: string;
  age: number;
  club: string | null;
  /** "68" for a man you know, "61–75" for one you do not. */
  level: string;
  known: number;
  word: string;
  seen: string;
  /** What your staff think he could become, read through how well you know him. */
  potential: string;
  /** What a player of his level and age is worth, as the market reckons it. */
  value: number;
  /** When his contract runs out (ISO date); null for a free agent or a man without one written down. */
  contractEnds: string | null;
  /** How long your first free scout would be away watching him; 0 when none is free. */
  tripDays: number;
}

/** A man in an opposition report; his level reads through what you know of him. */
export interface DangerMan {
  playerId: number;
  name: string;
  position: string;
  age: number;
  /** "68" for a man you know, "61–75" for one you do not. */
  level: string;
  goals: number;
  assists: number;
  apps: number;
  rating: number | null;
}

/** What their season has actually been worth, per match. Measured, not modelled. */
export interface OppositionNumbers {
  scored: number; conceded: number;
  xgFor: number; xgAgainst: number;
  shots: number; shotsAgainst: number;
  possession: number; corners: number; fouls: number;
  matches: number;
}

/** What your people make of whoever you play next (docs/opposition.md). */
export interface OppositionReport {
  fixtureId: number;
  date: string;
  clubId: number;
  club: string;
  home: boolean;
  competition: string;
  manager: string;
  how: string;
  /** thin, fair or full — how much your scouting department could tell you. */
  depth: string;
  says: string;
  position: number | null;
  form: string;
  played: number; won: number; drawn: number; lost: number;
  goalsFor: number; goalsAgainst: number;
  /** Null until your people know that much. */
  shape: string | null;
  instructions: string | null;
  numbers: OppositionNumbers | null;
  danger: DangerMan[];
  likelyXi: DangerMan[];
  verdict: string[];
  goalsFrom: string[];
  /**
   * Whether every appearance of theirs is written down. Outside your own division only the
   * matches somebody did something in are kept (docs/match-detail.md), so apps and ratings would
   * be a count of their good days rather than of their season.
   */
  fullRecord: boolean;
}

export interface ScoutingView {
  scouts: Scout[];
  reports: ScoutReport[];
  /** How many are out on the road right now. */
  watching: number;
  /** How many players anybody has ever been sent to look at. */
  known: number;
}

/**
 * A negotiation as it stands (docs/negotiation.md). What they want is not what they asked at the
 * start: it comes down as you push, and `left` is how many more times they will listen before
 * they walk away. What they would actually settle for is never sent.
 */
export interface Negotiation {
  kind: string;
  playerId: number;
  player: string;
  /** The club on the other side, or null when it is your own player's wages. */
  with: string | null;
  /** What they are asking today. */
  wants: number;
  /** What they asked when it started. */
  opening: number;
  round: number;
  /** How many more goes they will give you. */
  left: number;
  /** Your last number. */
  offered: number | null;
  /** How keen they are, in words. */
  mood: string;
  /** Why they are keen, or why they are not. */
  why: string | null;
  /** They will not move at all, however often you ask. */
  firm: boolean;
  /** Somebody else in for the same player, who can simply sign him while you argue. */
  rival: string | null;
  /** What the closing window — or his running-down contract — is doing to this, in words. */
  clock: string | null;
  /** Their number has come down since they first named one. */
  moved: boolean;
  opened: string;
}

/** The place you promise him and the fee any club can have him for, beside the wage (CareerGame.ContractExtras). */
export interface ContractExtras { role: string | null; clause: number | null }

/** What he asks with them. `roleBy` and `clauseBy` are what each changes, below nothing when he asks less. */
export interface ContractAsk { ask: number; plain: number; place: string; roleBy: number; clauseBy: number; promise: boolean; room: number; roomAll: number }

export interface OfferResult {
  /** 'sent': they have it, and answer by `due` (CareerGame.Replies). */
  answer: 'sent' | 'accepted' | 'agreed' | 'countered' | 'rejected' | 'terms' | 'broken' | 'gone' | 'declined' | 'clause';
  asking: number;
  message: string;
  terms: Terms | null;
  talk: Negotiation | null;
  due?: string | null;
  /** The terms his club would take your fee with, when it asked for some. */
  ask?: DealTerms | null;
  /** The release clause he would sign with, when he will not sign without one. */
  clause?: number | null;
}

/** An offer of yours the other side has, or has answered and is waiting on you for (docs/transfer-deals-plan.md, 0b). */
export interface SentOffer {
  id: number; kind: 'offer' | 'renew' | 'loan' | 'free';
  playerId: number; player: string; position: string; age: number; level: string;
  clubId: number | null; club: string | null;
  fee: number; wage: number; years: number; wageShare: number | null; optionFee: number | null;
  /** Who has it: his club, then the man himself once his club has said yes. */
  stage: 'club' | 'man';
  sent: string; due: string;
  status: 'waiting' | 'answered' | 'broken';
  /** The role and the clause you offered with the wage, and the clause he said he would sign with. */
  contract?: ContractExtras | null; clauseAsked?: number | null;
  answer: string | null; message: string | null;
  asking: number | null; wageAsked: number | null;
  talk: Negotiation | null;
  /** The day a new offer sent today is answered by, when it is your move; the day they talk again, once broken off. */
  next: string | null;
  /** What you offered beside the fee, and what they asked for with it. */
  terms?: DealTerms | null; ask?: DealTerms | null;
}

export interface Finances {
  balance: number; transferBudget: number; wageBudget: number; wageBill: number; squadValue: number;
  /** What the club's B team costs a week, part of the wage bill (docs/b-team-plan.md). */
  reserveWages?: number;
  /** What the ground holds, what a home match brings in, and what one head through the turnstile is worth. */
  stadium: number; gateMatch: number; ticket: number;
  /** What the club is reckoned to earn over a whole season. */
  income: IncomeView;
  /** What it has actually taken and spent since the season began. */
  season: Ledger;
}

export interface LoanView {
  playerId: number; name: string; position: string; level: number; age: number;
  /** The club he is at, for one of yours who is out; the club that owns him for one you have in. */
  club: string; until: string; wageShare: number; optionFee: number | null;
  /** Null while the option is yours to decide; true once taken up, false once let go. */
  optionTaken: boolean | null;
  /** He must be bought when the loan ends. */
  obligation: boolean;
}

/** A deal of yours agreed out of a window, waiting for the next one (docs/world-market-plan.md, item 13). */
export interface AgreedDeal {
  playerId: number; player: string; position: string; age: number; level: number;
  fromClubId: number; fromClub: string; toClubId: number; toClub: string;
  /** 'free': agreed in the last six months of his contract; he moves when it ends. */
  kind: 'transfer' | 'loan' | 'free'; fee: number; wage: number; years: number; wageShare: number | null;
  optionFee: number | null; obligation: boolean; agreedOn: string; movesOn: string;
  /** He is coming to you; false when he is one of yours going. */
  in: boolean;
}

/** What taking up the option on a man you have on loan would mean. */
export interface OptionQuote {
  playerId: number; player: string; ownerClubId: number; owner: string; fee: number; until: string; decideBy: string;
  value: number; wageAsk: number; budget: number; wageRoom: number; taken: boolean | null;
}

/** One move of a man's in the career. */
export interface PlayerMove {
  date: string; fromId: number | null; from: string | null; toId: number | null; to: string | null; fee: number;
  kind: 'transfer' | 'free' | 'released' | 'loan'; until: string | null; outcome: string | null;
}

/** A club's market since the career began. */
export interface ClubMarketHistory {
  clubId: number; club: string; spent: number; received: number; in: number; out: number;
  recordBuy: PlayerMove | null; recordBuyName: string | null; recordSale: PlayerMove | null; recordSaleName: string | null;
  seasons: { season: number; spent: number; received: number; in: number; out: number }[];
}

export interface LoansView { out: LoanView[]; in: LoanView[] }

/** A club asking you for one of your players on loan (docs/loans.md). */
export interface LoanRequest {
  id: number;
  playerId: number;
  player: string;
  position: string;
  age: number;
  level: number;
  wage: number;
  clubId: number;
  club: string;
  /** The league they play in, where it is not your own. */
  where: string;
  /** What they will pay of his wages, as a percentage. */
  wageShare: number;
  date: string;
  expires: string;
  /** Whether you had said he could go out. */
  offered: boolean;
}

export interface LoanAskingView { requests: LoanRequest[]; offered: SquadRow[] }

export interface StaffRoleView {
  role: string; title: string; what: string;
  /** What your staff are worth at the job on their own, and with the assistant's help. */
  quality: number; effective: number;
  have: number; room: number;
  /** What the men doing this job cost a week. */
  wages: number;
  /** What a club of your standing would normally have here, and the best man out of work. */
  standard: number; best: number;
}

export interface StaffMember {
  id: number; role: string; name: string; title: string; quality: number; wage: number; age: number;
  contractEnds: string | null; yours: boolean;
}

/**
 * What employing these people does to the squad, against a club that employs nobody
 * (docs/training-and-staff.md). Growth is a percentage; injuryRisk is tenths of a percent a week
 * per player; injuryWeeks is how long an injury lasts once the physio has seen it, as a
 * percentage of what the injury itself was worth.
 */
export interface StaffEffectView {
  growth: number; growthKeeper: number; growthYoung: number;
  recovery: number; injuryRisk: number; injuryWeeks: number; potentialSpread: number;
}

export interface StaffScreen {
  roles: StaffRoleView[]; mine: StaffMember[]; market: StaffMember[];
  /** The backroom's weekly cost, and the club's whole bill against what the board allows. */
  wages: number; wageBill: number; wageBudget: number;
  effect: StaffEffectView;
}

/**
 * A boy in the academy (docs/youth-and-potential.md): what he is now, what your staff think he
 * could become, and what his first professional contract would cost a week.
 */
export interface AcademyPlayer {
  id: number; name: string; position: string; line: string; age: number; level: number;
  potential: string; wage: number;
  /** He is already better than the worst of the eighteen who would play. */
  ready: boolean;
}

export interface AcademyScreen {
  players: AcademyPlayer[];
  /** How many are in the senior squad, which is what promoting adds to. */
  senior: number;
  wageBill: number; wageBudget: number;
  /** How long a first professional contract runs. */
  years: number;
  /** How good the academy is, 0-100, and the club's standing it drifts back to without money (docs/youth.md). */
  rating: number; standing: number;
  /** What you put in a season, and what an ordinary season's spending for a club like yours is. */
  spend: number; ordinary: number;
  /** What your head of youth looks for first, and what he can be told to. */
  focus: string | null; focuses: string[];
}

export interface TrainingPlayer {
  id: number; name: string; position: string; age: number; level: number; potential: string | null; focus: string;
}

export interface TrainingView {
  emphasis: string; intensity: string;
  emphases: string[]; intensities: string[]; focuses: string[];
  squad: TrainingPlayer[];
  coaching: number; goalkeeping: number; fitness: number; physio: number; youth: number; assistant: number;
  /** Fitness your players get back in a day, and the weekly chance one is hurt in training. */
  recovery: number; injuryRisk: number;
}

/** @param talk The negotiation as it stands, when one is on the table (docs/negotiation.md). */
export interface LoanResult { done: boolean; text: string; talk: Negotiation | null; due?: string | null }

export interface IncomeView { gate: number; tv: number; commercial: number; total: number }

export interface Ledger {
  gate: number; tv: number; commercial: number; prize: number; transfersIn: number;
  wages: number; running: number; transfersOut: number; profit: number;
}

export interface SeasonFinance {
  season: string; income: number; gate: number; tv: number; commercial: number; prize: number; transfersIn: number;
  costs: number; wages: number; running: number; transfersOut: number; profit: number; balance: number;
}

/** One season of the books and where its prize money came from; the one under way is `current`. */
export interface SeasonBooks {
  year: number;
  current: boolean;
  figures: SeasonFinance;
  /** Where the club finished and what it paid; null while the season runs. */
  league: { competition: string; position: number; of: number; points: number; prize: number } | null;
  cups: PrizeLine[];
  /** Counted with broadcasting, as UEFA's money is. */
  continental: PrizeLine[];
  /** Each competition: the gate at its home matches and the prize money it paid. */
  earned: Earned[];
}

/** What one competition earned the club in a season; `result` is null while it is being played. */
export interface Earned { name: string; kind: 'league' | 'cup' | 'continental'; result: string | null; gate: number; homeMatches: number; prize: number; total: number }

/** Your club's balance week by week and where the season is heading (CareerGame.FinanceOutlook). */
export interface FinanceOutlook {
  weeks: { date: string; season: string; balance: number; income: number; costs: number }[];
  closes: { season: string; date: string; balance: number }[];
  projection: { date: string; balance: number }[];
  seasonEnds: string; season: string; balance: number; projected: number;
  weeklyCosts: number; monthlyIncome: number; homeMatchesLeft: number; gateMatch: number; weeksLeft: number;
  /** The season month by month: played from the weeks kept, the rest as the club reckons it. */
  months: FinanceMonth[];
}

/** One month's money by source. `bySource` is false for months kept before the sources were, which have only in and out. */
export interface FinanceMonth {
  month: string; played: boolean; bySource: boolean; current?: boolean;
  gate: number; tv: number; commercial: number; prize: number; sales: number;
  wages: number; running: number; signings: number; in: number; out: number;
}

export interface PrizeLine { name: string; reached: string; amount: number }

/**
 * One thing the board asked of you this season, as it asked it. `outcome` is null while the
 * season runs, then 'met', 'missed', or 'superseded' where the competition changed shape under it
 * and the board asked again (docs/objectives.md).
 */
export interface ObjectiveView {
  id: number;
  kind: 'league' | 'cup' | 'continental' | 'finance' | 'youth' | 'sales' | 'homegrown' | 'rival' | 'wages';
  competition: string;
  name: string;
  target: number;
  text: string;
  detail: string;
  setOn: string;
  reason: string | null;
  outcome: 'met' | 'missed' | 'superseded' | null;
  result: number | null;
  resultText: string | null;
  /** How hard the board presses it, and so what meeting or missing it is worth (docs/board.md). */
  weight: 'must' | 'should' | 'like';
}

/** The season's meeting with the board (docs/board.md, part 2): whether it sits, until when, and each ask in it. */
export interface BoardMeetingView {
  open: boolean;
  closes: string;
  closed: string | null;
  asks: MeetingAsk[];
}

export interface MeetingAsk {
  ask: ObjectiveView;
  answer: 'accepted' | 'argued' | 'offered' | null;
  /** The board's answer: yes, yes at a price, no — or proposed, a trade it has priced for you to take or leave. */
  verdict: 'yes' | 'price' | 'no' | 'proposed' | null;
  said: string | null;
  offered: number | null;
  offeredTarget: number | null;
  options: MeetingOption[];
}

export interface MeetingOption {
  id: string;
  kind: 'accept' | 'argue' | 'offer' | 'take' | 'leave';
  label: string;
  /** Your assistant's read, in words. */
  read: string;
}

/** What you may ask the board for between meetings (part 3), and what you asked this season. */
export interface BoardAskView {
  transferBudget: number;
  wageBudget: number;
  wageBill: number;
  options: BoardAskOption[];
  asked: BoardAsked[];
}

export interface BoardAskOption {
  kind: 'transfer' | 'wage' | 'towages' | 'totransfers';
  label: string;
  /** The amounts you can ask for; a week's for wages. */
  amounts: number[];
  read: string;
}

export interface BoardAsked {
  date: string;
  kind: string;
  amount: number;
  answer: 'yes' | 'no';
  condition: 'sell' | 'target' | null;
  status: 'done' | 'waiting' | 'refused' | 'lapsed';
  said: string;
}

export interface BoardAskResult { answer: 'yes' | 'no'; condition: string | null; said: string }

/** What the board insists on this season (part 4), its halfway review, and the promises between you. */
export interface BoardWatchView {
  demands: { kind: string; text: string; detail: string; status: 'open' | 'kept' | 'broken' | 'dropped'; closed: string | null; note: string | null }[];
  review: { text: string; detail: string; status: 'proposed' | 'applied' | 'withdrawn'; decides: string; said: string | null } | null;
  promises: { text: string; status: 'agreed' | 'set' | 'kept' | 'broken'; note: string | null }[];
}

/** A club job's board before you sign (part 5): what it will ask, what it insists on, the promises you may ask for. */
export interface JobTermsView {
  offerId: number;
  clubId: number;
  club: string;
  league: string;
  asks: { name: string; weight: 'must' | 'should' | 'like'; text: string; detail: string }[];
  insists: string[];
  promises: { kind: 'budget' | 'wages' | 'time'; text: string; amount: number; status: 'pending' | 'refused' | null; said: string | null }[];
  read: string;
  /** The contract that comes with the job: the board's length, where it stands after yours, its words, its clause. */
  contract: JobContractView | null;
  /** Your board's words when it will not let you go now: a fight against the drop, or a race on a knife-edge. */
  blocked: string | null;
}

export interface JobContractView { board: number; seasons: number; said: string; clause: string | null; clauseCanGo: boolean }

/** Your contract and where the board stands on renewing it (docs/manager-contracts.md). */
export interface ManagerContractView {
  clubId: number | null;
  club: string | null;
  signed: string | null;
  expires: string | null;
  seasons: number;
  relegation: string | null;
  monthsLeft: number | null;
  stance: 'none' | 'offer' | 'wait' | 'run';
  stanceWords: string | null;
  offerSeasons: number | null;
  offerSaid: string | null;
  canAsk: boolean;
  askRead: string | null;
  /** How a national job of yours runs, in words. */
  nation: string | null;
}

export interface ContractAnswer { seasons: number; agreed: boolean; said: string }

export interface BoardView {
  confidence: number;
  mood: string;
  /** The league objective's own words, read back as the board wrote them. */
  expectation: string;
  targetPosition: number;
  position: number | null;
  strengthRank: number;
  clubs: number;
  objectives: ObjectiveView[];
  /** The season shown, its label, the seasons the board has asked you for something here (newest first). */
  season: number;
  seasonLabel: string;
  seasons: number[];
  /** What moved the board's confidence that season, oldest first. */
  moves: ConfidenceMove[];
}

/** One move of the board's confidence: the day, where it went, by how much, and why. */
export interface ConfidenceMove { date: string; value: number; delta: number; what: string; why: string | null }

export interface ClubView { id: number; name: string; nation: string | null; competition: string | null; finances: Finances; board: BoardView; squad: number }

/** A deal the club has signed: who pays, what for, and what it is worth (docs/sponsorship.md). */
export interface SponsorDeal {
  /** What leaving it early costs, as a share of the guaranteed money still to come. */
  exitPc: number;
  slot: string;
  slotName: string;
  sponsor: string;
  trade: string;
  kind: string;
  kindName: string;
  /** What the deal says on the page. */
  annual: number;
  /** What it pays in the division the club is in now, which is what it is being paid. */
  payable: number;
  bonusPc: number;
  /** What it pays in a season with everything won. */
  mostPerYear: number;
  /** What the rate falls to a division down, and rises to a division up; 100 for no clause. */
  downPc: number;
  upPc: number;
  /** The division clause in words. */
  clause: string;
  /** What a season's league finish can do to it, in words — or that nothing can. */
  review: string;
  signed: string;
  until: string;
}

/** One of the three proposals for an empty slot. */
export interface SponsorOffer extends Omit<SponsorDeal, 'signed' | 'until' | 'payable'> {
  id: number;
  /** How the company puts it. */
  pitch: string;
  years: number;
  closes: string;
}

/**
 * Where money beyond the season's plan and sale fees go (docs/economy.md). The shares are percent,
 * in steps of ten; the board's limits come with its own words, never its character.
 */
export interface MoneyRuleView {
  toTransfers: number;
  toWages: number;
  salePc: number;
  /** The most of a windfall the board lets go to the budgets together. */
  mostToBudgets: number;
  /** The most of a sale fee it lets go to them. */
  mostOfSales: number;
  wagesAllowed: boolean;
  /** How the board puts it. */
  board: string;
  /** What the club has taken beyond its plan this season. */
  beyondPlan: number;
  /** What of it has been shared out so far. */
  shared: number;
}

export interface SponsorsView {
  deals: SponsorDeal[];
  offers: SponsorOffer[];
  /** What the deals pay where the club is now. */
  total: number;
  /** What they say on the page: different only where a division clause is biting. */
  signed: number;
}

export interface SeasonRow {
  season: string; club: string; competition: string; position: number; points: number; confidence: number;
  /** The day you left the club during the season, when you did; then the position and points are where it stood that day. */
  left?: string | null;
  /** sacked, resigned, or "left for" the next club. */
  why?: string | null;
  /** League matches the club had played by the day you left. */
  played?: number | null;
}

/** A country, or the rest of a continent, and how well it knows you. Level 0-4: unknown to well known. */
export interface KnownIn { nationId: number; country: string; level: number; words: string; why: string; continent: boolean }

/** Something you are known for, earned from what you did; a bad one fades. */
export interface ManagerLabel { key: string; title: string; why: string; tone: 'good' | 'bad' | 'even'; fading: boolean }

/** One season of your record, or a country's campaign, as a board reads it. */
export interface RecordLine {
  season: string; clubId: number; job: string; league: string; asked: string; finished: string;
  beyond: string; verdict: string; tone: 'good' | 'bad' | 'even' | 'now'; kind: 'club' | 'nation';
  /** The country the club plays in (or the country itself): Known for lists your seasons there under it. */
  nationId: number;
}

export interface ManagerView {
  name: string;
  club: string;
  startedAt: string;
  since: string;
  seasons: SeasonRow[];
  played: number;
  won: number;
  drawn: number;
  lost: number;
  managing: boolean;
  spells: Spell[] | null;
  known: KnownIn[] | null;
  labels: ManagerLabel[] | null;
  record: RecordLine[] | null;
  /** What the last twelve months changed in how you are seen. */
  lately: string[] | null;
  /** How many clubs are keeping an eye on you. */
  watching: number;
  /** Your Manager of the season and of the year awards, newest first. */
  awards: ManagerHonour[] | null;
}

/** A club keeping an eye on you. `told`: you have let them know you would be interested. */
export interface SeenItem { title: string; detail: string; tone: 'good' | 'bad' | 'even' | 'mute' }
/** How one club reads you: its verdict, what it likes and what holds it back, in its own terms. */
export interface ClubRead { fit: string; fitTone: 'good' | 'even' | 'bad'; likes: string[]; worries: string[]; sentence: string }
/** A club you offered yourself to with no job open (CareerGame.Pitch), or whether you can. */
export interface PitchView {
  clubId: number; club: string; can: boolean; why: string | null;
  status: 'none' | 'waiting' | 'answered'; date: string | null; answersOn: string | null;
  /** no · list (kept in mind, their manager on shorter notice) · move (they made room for you) */
  outcome: 'no' | 'list' | 'move' | null; said: string | null;
  fit: string | null; manager: string | null; risk: string | null;
}
export interface WatchingClub {
  clubId: number; club: string; league: string | null; country: string; place: number | null; since: string;
  /** The most telling thing they have seen of you, for the list. */
  hook: string;
  seen: SeenItem[];
  needTitle: string;
  /** Their situation, then what they will want from their next manager. */
  wants: string;
  read: ClubRead;
  /** How secure their own manager is: whether the job is likely to open. */
  manager: string;
  told: boolean; open: boolean;
}

/** A name on a job's shortlist, and where the board leans on it. */
export interface ShortlistEntry {
  name: string; line: string; tags: string[]; known: string;
  lean: 'Front-runner' | 'In with a chance' | 'Outsider'; why: string; you: boolean;
}

export interface InterviewAnswer { text: string; kind: string; gist: string }
export interface InterviewQuestion { n: number; who: string; question: string; answers: InterviewAnswer[]; answer: number | null }
export interface InterviewView { offerId: number; clubId: number; club: string; decides: string; questions: InterviewQuestion[] }

/** A job open somewhere in the world. `within` says whether you may apply for it. */
export interface Vacancy {
  clubId: number;
  club: string;
  competition: string | null;
  nation: string | null;
  reason: string;
  closes: string;
  reputation: number;
  within: boolean;
  talking: boolean;
  kind: 'club' | 'nation';
  /** UEFA, CONMEBOL, …: the confederation of the club's or country's own nation. */
  confederation?: string;
  /** Your assistant's read of an application made today. */
  verdict: 'yes' | 'close' | 'no';
  read: string | null;
  /** What the club weighs, one line each. */
  factors: JobFactor[] | null;
  /** The day they would answer an application made today. */
  decides: string | null;
  /** Set while a club that turned you down will not read you again. */
  turnedDownUntil: string | null;
  /** The day the job fell open. */
  opened: string | null;
  /** For a close call against you: the first day an application would lean your way. */
  betterFrom: string | null;
  /** What the club wants from its next manager, read off its situation when the job opened. */
  need: string | null;
  needTitle: string | null;
  wants: string | null;
  /** Every name on the board's list, you among them once you apply, best first. */
  shortlist: ShortlistEntry[] | null;
  /** Your application's id while you have one in: its interview. */
  interview: number | null;
}

export interface JobFactor {
  label: string;
  read: string;
  tone: 'good' | 'bad' | 'even';
  /** How much the club cares about it, from what it wants of its next manager. */
  weight: 'most' | 'some' | 'little';
}

/** `kind`: 'application' (you asked them) or 'approach' (they asked you). */
export interface JobOffer {
  id: number;
  clubId: number;
  club: string;
  competition: string | null;
  kind: 'application' | 'approach';
  date: string;
  by: string;
  reputation: number;
  note: string | null;
  job: 'club' | 'nation';
  /** The club's place in its league this season, once it has played a few games. */
  place: number | null;
  /** 'open' while you talk; 'rejected' for a refusal, whose `by` is the day they read you again. */
  status: 'open' | 'rejected';
}

export interface Spell {
  club: string;
  started: string;
  ended: string | null;
  why: string;
  record: { played: number; won: number; drawn: number; lost: number };
  kind: 'club' | 'nation';
  clubId: number;
}

export interface NationalPlayer {
  id: number;
  name: string;
  position: string;
  line: string;
  club: string;
  level: number;
  age: number;
  available: boolean;
  /** Why he cannot be taken, when he cannot: hurt, or banned. */
  unavailable: string | null;
  clubId: number;
  /** His club's league, if it has one. */
  league: string | null;
  caps: number;
  intlGoals: number;
  form: number;
  fitness: number;
  /** His share of his club's minutes this season, 0-100; null with no club or no matches. */
  minutesShare: number | null;
  seasonApps: number;
  seasonGoals: number;
  /** The last window he was in the squad for, before this one ("2028-11"). */
  lastCalled: string | null;
  /** In the XI on the country's Tactics screen. */
  inXi: boolean;
  /** Where he would play in your XI, how good he is there, and who has the place now. */
  bestSlot: string | null;
  levelThere: number | null;
  occupant: string | null;
  occupantLevel: number | null;
  /** His club has a match during the window. */
  clubPlaysInWindow: boolean;
}

export interface International {
  id: number;
  date: string;
  window: string;
  kind: string;
  homeId: number;
  home: string;
  awayId: number;
  away: string;
  homeGoals: number | null;
  awayGoals: number | null;
}

/** The country you manage. `window` is the international window open today, or null. */
export interface CountryView {
  id: number;
  name: string;
  rank: number;
  points: number;
  window: string | null;
  since: string | null;
  record: { played: number; won: number; drawn: number; lost: number };
  pool: NationalPlayer[];
  picked: number[];
  matches: International[];
  /** The window open now, or the next to open: what the call-ups are for. */
  next: CallUpWindow | null;
  /** How many of each line a squad is meant to have. */
  shape: { label: string; value: number }[] | null;
  /** The squad of the window before, to start again from. */
  lastSquad: number[] | null;
  lastWindow: string | null;
  myClubId: number | null;
  /** The country's matches in that window, soonest first. */
  windowMatches: International[] | null;
  /** How many could be picked at all; the pool is the best of them. */
  poolTotal: number;
  /** Who the selectors would pick today. */
  selectorsPick: number[] | null;
}

export interface CallUpWindow {
  id: string;
  from: string;
  to: string;
  /** The squad can be named today. */
  open: boolean;
  /** The country has played in it: the squad is fixed. */
  locked: boolean;
  /** The day of its first match, when the squad is fixed. */
  locksOn: string | null;
}

export interface JobsView {
  managing: boolean;
  club: string | null;
  reputation: number;
  unemployedSince: string | null;
  vacancies: Vacancy[];
  talking: JobOffer[];
  spells: Spell[];
  country: string | null;
  /** The biggest job that will look at you today. */
  ceiling: number;
  /** Your club, its job size, league and place: what an offer is set against. */
  clubId: number | null;
  clubSize: number;
  clubPlace: number | null;
  league: string | null;
  /** Your board's confidence in you, 0-100. */
  board: number;
  /** How every board reads your side and your record today. */
  formRead: string | null;
  recordRead: string | null;
  /** The biggest job you have held. */
  biggest: number;
  /** Applications turned down by clubs that will not read you again yet. */
  refused: JobOffer[] | null;
  /** Whether clubs, and countries, may come to you with their jobs: off, only those you told you would listen do. */
  lookingForClub: boolean;
  lookingForNation: boolean;
  /** Your contract, when you hold a job. */
  contract: ManagerContractView | null;
}

export interface HomeView {
  career: CareerInfo;
  next: Fixture | null;
  last: MatchView | null;
  recent: Fixture[];
  table: StandingRow[];
  messages: Message[];
  // null between jobs: a board and a bank account belong to a club, and you are at none
  board: BoardView | null;
  finances: Finances | null;
}

export interface ContinueResult {
  date: string;
  stopped: 'match' | 'international' | 'day' | 'news' | 'season' | 'season-end';
  simulated: number;
  text: string;
  /** The warnings raised on the day it stopped, for the screen to show; empty on an ordinary day. */
  alerts: Message[] | null;
  /** Everything the day stopped for, warnings first: what the stop card shows. */
  news?: Message[] | null;
  /** A step of Continue taken a day at a time stopped only because the day was done: ask for the next. */
  more?: boolean;
  /** The match it stopped for, when it stopped for one: the match day to open. */
  fixture?: number | null;
}

export interface NationChoice { id: number; name: string; code: string | null; leagues: number; clubs: number }

export interface LeagueChoice { id: number; name: string; nation: string; clubs: number; nationId: number; nationCode: string | null }

export interface BadgeReport { found: number; missing: number; already: number; notFound: string[] }

/** A run over every league in the database (FootballLifeModing.Api/BadgeJob.cs). */
export interface BadgeProgress {
  running: boolean;
  error: string | null;
  leagues: number;
  leaguesDone: number;
  clubs: number;
  found: number;
  missing: number;
  doing: string | null;
  log: string[];
  have: { nations: number; competitions: number; clubs: number; cups: number };
}

export interface BadgeWhere {
  dir: string;
  index: string;
  aliases: string;
  unmatched: string;
  have: { nations: number; competitions: number; clubs: number; cups: number };
  count: number;
}

export interface ClubChoice { id: number; name: string; players: number; strength: number; squadValue: number; expectation: string }

// ---- the world's competitions (FootballLifeModing.Api/WorldCalendarEndpoints.cs) ----

export type CompetitionState = 'underway' | 'upcoming' | 'finished';

/** One competition of the structure files, and where it stands on the career's day. */
export interface WorldCompetition {
  id: string;
  name: string;
  /** league, cup, super_cup, continental or national_team. */
  kind: string;
  /** The country or confederation it belongs to. */
  scope: string;
  scopeId: string;
  /** The confederation it is played under ("uefa"), or "fifa"; empty when nothing says. */
  bodyId: string;
  body: string;
  /** "confederation", or "world" for FIFA's own competitions. */
  bodyKind: string;
  /** Our own nation id, for the flag; null for a confederation. */
  nationId: number | null;
  /** Our own competition id, for the league's logo; null for a cup, which lives only in the structure files. */
  competitionId: number | null;
  /** Which folder of data/badges holds this competition's logo, and the id there. */
  badgeKind: 'competitions' | 'cups';
  badgeId: number;
  level: number | null;
  starts: string;
  ends: string;
  state: CompetitionState;
  /** The round being played, or the one just gone. */
  stage: string | null;
  stageNumber: number | null;
  stages: number;
  /** A match of it is on today. */
  playingToday: boolean;
  nextStage: string | null;
  nextDate: string | null;
}

export interface WorldScope { id: string; name: string; underway: number }

export interface WorldCalendarView { date: string; underway: number; competitions: WorldCompetition[]; scopes: WorldScope[] }

export interface WorldStage { id: string; name: string; date: string; endDate: string | null; state: CompetitionState }

export interface WorldCompetitionView { competition: WorldCompetition; stages: WorldStage[] }

// ---- a world competition's own season (FootballLifeModing.Engine/CareerGame.WorldSeason.cs, .Cups.cs) ----

/** A league of the structure files as the career plays it. */
export interface WorldLeague {
  id: string;
  competitionId: number;
  name: string;
  country: string;
  level: number;
  rounds: number;
  played: number;
  matches: number;
  yours: boolean;
  /** The tournaments a league played in tournaments is made of; empty for one season-long table. */
  tournaments: string[];
  /** Who its champion play-offs have crowned so far this season. */
  champions: LeagueChampion[];
}

/** A champion a play-off has decided: of a tournament, or of the season when it has no name. */
export interface LeagueChampion {
  /** The tournament it ended, or null when it was played over the season. */
  tournament: string | null;
  clubId: number;
  club: string;
}

/** A place of a league that leads into a continental competition. */
export interface PlaceMark {
  position: number;
  /** The competition's full name, and the short one for the table's own column. */
  competition: string;
  short: string;
  stage: string;
  label: string;
  /**
   * What the place leads to, which the table colours it by: a continental competition's own id,
   * or promotion | playoff | relegation | group.
   */
  kind: string;
  /** The group whose table the place is read from (Liga 1's Relegation Group); null for the league's own table. */
  group?: string | null;
  /** A play-off's direction for this table's clubs: up (promotion play-off), down (relegation play-off), or none. */
  way?: 'up' | 'down' | null;
}

export interface WorldTableView { league: WorldLeague | null; table: StandingRow[]; places: PlaceMark[] | null }

/** One association in a confederation's ranking, as the career has it now. */
export interface NationRankRow {
  rank: number;
  code: string;
  nation: string;
  /** Our own nation id, for the flag; 0 when the database has no such country. */
  nationId: number;
  /** One coefficient per season the ranking counts, oldest first. */
  values: number[];
  total: number;
  /** Places gained since the season before the one shown; negative when it has fallen. */
  moved: number;
  yours: boolean;
  /** What the rank is worth: its places in each of the body's club competitions. */
  places: CupPlaces[] | null;
}

/** A club competition of the confederation, named for the column that counts its places. */
export interface CupRef { id: string; name: string; short: string }

/** One place: where it comes from, and where it enters. */
export interface CupEntry {
  /** As the access list writes it: CH, N2, N3, CW, or EXTRA for a place given by a rule. */
  slot: string;
  /** The same in words: "Champions", "2nd", "Cup winners". */
  label: string;
  /** Where it enters: "League phase", "Third qualifying round". */
  stage: string;
}

/** What an association's rank is worth in one competition. */
export interface CupPlaces {
  competitionId: string;
  competition: string;
  short: string;
  /** How many clubs of the association the competition takes. */
  count: number;
  entries: CupEntry[];
}

/** One club in a confederation's ranking of its clubs. */
export interface ClubRankRow {
  rank: number;
  /** Null for a club of the published table the database does not have. */
  clubId: number | null;
  club: string;
  code: string;
  nation: string;
  nationId: number;
  /** A season's points; null where the club did not play in the body's competitions that season. */
  values: (number | null)[];
  total: number;
  /** The total is its association's share (UEFA's 20%), not its own points. */
  floored: boolean;
  /** Places gained (+) or lost since the season before the one shown. */
  moved: number;
  yours: boolean;
}

export interface ClubRankingView {
  bodyId: string;
  bodyName: string;
  rankingId: string;
  name: string;
  /** Counted from the career's matches; otherwise the file's table as published. */
  live: boolean;
  columns: string[];
  rows: ClubRankRow[];
  /** For a ranking the career keeps: the seasons it can be shown as it stood after, newest first. */
  seasons: string[] | null;
  /** Which of `seasons` is shown: 0 the latest. */
  back: number;
}

export interface NationRankingView {
  bodyId: string;
  bodyName: string;
  rankingId: string;
  name: string;
  region: string | null;
  columns: string[];
  rows: NationRankRow[];
  /** The club competitions the ranking hands places out to, in the file's own order; none for a past season. */
  competitions: CupRef[];
  /** The seasons the ranking can be shown as it stood after, newest first, back to the file's published table. */
  seasons: string[] | null;
  /** Which of `seasons` is shown: 0 the latest. */
  back: number;
}

/** A season the FIFA ranking was kept at the end of; 0 is today's. */
export interface FifaSeason { season: number; label: string }

/** One country in FIFA's world ranking, as the career's internationals have moved it. */
export interface FifaRankRow {
  rank: number;
  /** The country's national side (a club row of kind 1). */
  id: number;
  team: string;
  confederation: string;
  points: number;
  played: number;
  code: string;
  /** Our own nation id, for the flag. */
  nationId: number;
  /** Places gained since the season before (the published table, for the first); negative when it has fallen. */
  moved: number;
  yours: boolean;
}

export interface WorldFixturesView { league: WorldLeague | null; fixtures: Fixture[] }

/** One tie: a match, two legs, or a bye (no opponent). */
export interface CupTie {
  slot: number;
  date: string;
  secondDate: string | null;
  homeId: number;
  home: string;
  awayId: number | null;
  away: string | null;
  homeGoals: number | null;
  awayGoals: number | null;
  secondHomeGoals: number | null;
  secondAwayGoals: number | null;
  /**
   * What extra time added, the tie's way round (CareerGame.Deciding.PlayTieMatch). The goals above
   * are the ninety minutes only, so a score is not the score of the tie until these are in it.
   */
  extraHomeGoals: number | null;
  extraAwayGoals: number | null;
  winnerId: number | null;
  /** penalties, extra time or replay, when the football left it level. */
  decidedBy: string | null;
  bye: boolean;
  /** The shoot-out, when it came to one; null when it didn't. */
  pensHome: number | null;
  pensAway: number | null;
}

export interface CupRound {
  id: string;
  name: string;
  date: string;
  secondDate: string | null;
  legs: number;
  entering: number;
  matches: number;
  ties: CupTie[];
  /** Whether the round keeps the board the round before it left (CareerGame.Cups). */
  bracketed: boolean;
  /** A round not drawn yet: the day it is expected to be drawn (CareerGame.ExpectedCupDraw). */
  drawDate: string | null;
  /** The round it waits for, when it is drawn once that one is over. */
  drawAfter: string | null;
}

/** One competition your own club is in this season, for the Competition screen's picker. */
export interface MyCompetition {
  id: string;
  name: string;
  kind: 'league' | 'cup' | 'continental' | 'finance';
  badgeKind: 'competitions' | 'cups';
  badgeId: number;
}

export interface CupView {
  id: string; name: string; country: string; rounds: CupRound[]; winner: string | null;
  /** The season being read, and every season the career has, newest first. */
  year: number;
  seasons: SeasonName[];
}

// ---- a continental competition's season (FootballLifeModing.Engine/CareerGame.Continental.cs) ----

export interface ContStanding {
  group: number;
  position: number;
  clubId: number;
  club: string;
  played: number;
  won: number;
  drawn: number;
  lost: number;
  goalsFor: number;
  goalsAgainst: number;
  points: number;
}

export interface ContMatch {
  group: number;
  matchday: number;
  /** Which tie of a knockout stage the match belongs to; both legs share it. */
  tie: number;
  leg: number;
  date: string;
  homeId: number;
  home: string;
  awayId: number;
  away: string;
  homeGoals: number | null;
  awayGoals: number | null;
  /** The shoot-out, when it came to one; null when it didn't. */
  pensHome: number | null;
  pensAway: number | null;
  /** Of the score, the goals scored in extra time: already in homeGoals/awayGoals, never added to them. */
  extraHome: number;
  extraAway: number;
  winnerId: number | null;
  decidedBy: string | null;
}

export interface ContStage {
  id: string;
  name: string;
  /** groups, league_phase, column_league, knockout or final. */
  kind: string;
  from: string | null;
  to: string | null;
  legs: number;
  groups: number;
  matches: ContMatch[];
  table: ContStanding[];
  /** Whether the stage keeps the board the stage before it left (CareerGame.Continental). */
  bracketed: boolean;
  /** What each run of places in the table is worth; empty for a stage that has no table. */
  zones: ContPlaceZone[];
  /** Which way through a round split in two it belongs to: champions, league or main; null for everybody's. */
  path: string | null;
  /** One place of every group ranked against the others, where only its best or worst go on. */
  rankings: ContRanking[] | null;
  /** A stage not drawn yet: the day it is expected to be drawn (CareerGame.ExpectedDraw). */
  drawDate: string | null;
  /** The round it waits for, when it is drawn once that one is over. */
  drawAfter: string | null;
}

/** The teams of one place in every group, ranked as the draw ranks them (CareerGame.Continental, RankingsOf). */
export interface ContRanking {
  place: number;
  title: string;
  /** How it is counted, where that is not the group tables' points: results against a fifth left out. */
  note: string | null;
  rows: ContRankedRow[];
}

export interface ContRankedRow {
  rank: number;
  group: number;
  clubId: number;
  club: string;
  played: number;
  won: number;
  drawn: number;
  lost: number;
  goalsFor: number;
  goalsAgainst: number;
  points: number;
  /** Where its rank took it, named as the table's zones name it; kind is the zone's. */
  leads: string | null;
  kind: string | null;
}

/**
 * What a run of places in a cup table leads to (CareerGame.Continental, ContPlaceZone): the
 * stage's own out rules read for the screen, so a group table can say that its top two reach the
 * last sixteen and its third drops into another competition.
 */
export interface ContPlaceZone {
  /** The first place of the run, and `to` the last, in each group. */
  from: number;
  to: number;
  /** Where they go, named: "Last 16", "Knockout play-off", "Europa League". */
  leads: string;
  /** through, playoff or drop. Places no rule mentions are out, which the screen says itself. */
  kind: string;
  /** Only the best this many across the groups, where the rule says so. */
  best: number | null;
  /** Only the worst this many across the groups (League A's two worst fourth-placed teams). */
  worst: number | null;
}

/** A country in a continental competition: our nation id (for the flag), its name, and its clubs taking part. */
export interface ContCountry { nationId: number; name: string; clubs: number[] }

export interface ContinentalView {
  id: string; name: string; body: string; edition: string; stages: ContStage[]; winner: string | null;
  /** The countries whose clubs take part; empty for national teams. */
  countries: ContCountry[];
  /** The edition being read, as the career counts them. */
  year: number;
  /** Every edition this save holds, newest first. */
  editions: ContEdition[];
}

/** One edition of a competition: the year the career counts it by, and what it is called. */
export interface ContEdition { year: number; label: string }

/** A saved career: one database a save (Api.SaveStore). */
export interface SaveInfo {
  /** The file name, which is how the API refers to it. */
  file: string;
  name: string;
  manager: string | null;
  club: string | null;
  season: number | null;
  date: string | null;
  /** When it was last written, as an ISO instant. */
  played: string;
  megabytes: number;
  open: boolean;
}

// ---- how a season ended (FootballLifeModing.Engine/CareerGame.SeasonOutcome.cs) ----

/** One thing a season did to a club: won it, went up, went down, or earned a European place. */
export interface SeasonOutcomeRow {
  clubId: number;
  club: string;
  position: number | null;
  kind: 'champion' | 'promotion' | 'relegation' | 'continental';
  label: string;
  /** Why it moved, or the stage it enters at; null when there is nothing to add. */
  detail: string | null;
}

// ---- the dressing room (FootballLifeModing.Engine/CareerGame.Dressing.cs) ----

/** One player, and what he feels about being here. */
export interface DressingRoomPlayer {
  id: number;
  name: string;
  position: string;
  age: number;
  level: number;
  status: string;
  /** 0-100; 65 is settled and changes nothing on the pitch. */
  morale: number;
  /** His morale in the squad's own words: settled, restless, furious. */
  mood: string;
  /** What the staff say about him: "ambitious", "a model professional". */
  person: string;
  /** The share of the minutes he could have played, against the share his standing expects. */
  share: number;
  expected: number;
  /** Unhappy enough to say so, which is not the same as having said it. */
  unhappy: boolean;
  /** He has asked for a move and is waiting on your answer. */
  asked: boolean;
}

export interface DressingRoomView { morale: number; mood: string; players: DressingRoomPlayer[] }

/** Something you told a player, and the day it has to be true by. */
export interface PromiseView {
  id: number;
  playerId: number;
  player: string;
  kind: 'playing_time' | 'sell';
  detail: string;
  made: string;
  due: string;
  status: 'open' | 'kept' | 'broken';
}

/** How one player took what you said before the match. */
export interface TalkReaction { playerId: number; player: string; person: string; took: string }

export interface TalkView { fixtureId: number; tone: string; title: string; reactions: TalkReaction[] }

/** One thing you could say, and how the room would take it. */
export interface TalkOption {
  tone: string;
  title: string;
  /** When this one works, in the words a coach would use. */
  what: string;
  lifted: number;
  unmoved: number;
  stung: number;
  /** Your assistant's read of it, by name: who it lifts, who takes it badly. */
  read: string;
}

/** The room as it is this week, and everything you could say to it. */
export interface TalkOptionsView {
  fixtureId: number;
  opponent: string;
  underdog: boolean;
  home: boolean;
  /** The last five, newest first: "WWDLW"; empty before a ball is kicked. */
  form: string;
  /** How many are there to hear it: the eleven and the bench, and nobody else. */
  inTheRoom: number;
  options: TalkOption[];
  /** What you have already said, when you have. */
  said: TalkView | null;
}

export interface SeasonOutcomeView {
  /** Whether the season has been settled; until then there is nothing to show. */
  finished: boolean;
  rows: SeasonOutcomeRow[];
}

// ---- a country's whole season (FootballLifeModing.Engine/CareerGame.CountrySeason.cs) ----

/** One division of a country, and what became of it. */
export interface CountryDivision {
  competitionId: number;
  leagueId: string;
  name: string;
  level: number;
  finished: boolean;
  /** How many clubs go up out of it, and how many go down. */
  up: number;
  down: number;
  rows: SeasonOutcomeRow[];
  /** How many clubs it has, for the pyramid. */
  clubs?: number;
}

/** A season of a country: the year it starts in, and what the country calls it ("2026", "2026/27"). */
export interface SeasonName { year: number; label: string }

export interface CountrySeason {
  country: number;
  name: string;
  nationId: number | null;
  season: number;
  /** Every season the career has, newest first, named the way this country names them. */
  seasons: SeasonName[];
  divisions: CountryDivision[];
}

/** A part of a league's season that has a table of its own: a regular phase, a championship group. */
export interface LeaguePhase {
  /** Which league of the family holds it, for a division played in groups. */
  competitionId: number;
  /** What a fixture of this part carries; null for the regular phase. */
  phase: string | null;
  name: string;
  clubs: number;
  played: number;
  matches: number;
}

/** One league of the world, as the world screen's list reads it. */
export interface WorldLeagueRow {
  id: string;
  name: string;
  country: string;
  countryId: string;
  nationId: number | null;
  competitionId: number;
  tier: number;
  clubs: number;
  leaderId: number;
  leader: string;
  /** 0–100: what your staff know of the players there, on average. */
  scouted: number;
  yours: boolean;
  badgeKind: 'competitions' | 'cups';
  badgeId: number;
  state: CompetitionState;
  stage: string | null;
  /** The leader's points so far. */
  leaderPoints: number;
  /** The furthest round with a result (0 before it starts), out of the rounds its season has. */
  round: number;
  rounds: number;
  /** Its clubs' strengths this season, on average; 0 when the world season keeps none. */
  strength: number;
}

export interface ClubRank {
  rank: number; clubId: number; club: string; nationId: number; country: string; strength: number; yours: boolean;
}

export interface WorldOverviewView { leagues: WorldLeagueRow[]; ranking: ClubRank[]; you: ClubRank | null }

/** The Transfer Centre: every move in the world in one window (CareerGame.TransferCentre.cs). */
export interface TransferSide { id: number; name: string; nationId: number; country: string; confederation: string; leagueId: number | null; league: string | null }
export interface TransferDeal {
  id: number; date: string; playerId: number; player: string; position: string; line: string; age: number;
  nation: string | null; nationId: number | null;
  /** How your scouts read him: "68" for a man you know, "61–75" for one you do not. */
  level: string; fee: number; type: 'Transfer' | 'Free' | 'Loan' | 'Fell through';
  /** Null when he came as a free agent. */
  from: TransferSide | null; to: TransferSide; yours: boolean; tags: string[];
  /** For a deal that fell through: where it broke (seller, player, money) and why. */
  stage: string | null; reason: string | null; wage: number;
}
export interface TransferFacet { key: string; name: string; deals: number }
export interface TransferCentreView {
  period: string; periodLabel: string; periods: { key: string; label: string }[]; window: string | null; daysLeft: number | null;
  confederations: TransferFacet[]; countries: TransferFacet[]; leagues: TransferFacet[];
  summary: { spent: number; paid: number; deals: number; loans: number; free: number; average: number; record: TransferDeal | null };
  headlines: TransferDeal[];
  rows: TransferDeal[]; total: number; page: number; pages: number; topFee: number;
  byLeague: { id: number; name: string; spent: number }[];
  net: { club: TransferSide; net: number }[];
  /** The deals that fell through in this part of the world, and how many broke at each stage. */
  fellThrough: number; fellStages: TransferFacet[];
}
export interface TransferCentreQuery {
  period?: string; confederation?: string; country?: number; league?: number; type?: string; line?: string;
  q?: string; mine?: boolean; sort?: string; asc?: boolean; page?: number;
}
/** What a club did in a window; net is what it took in less what it paid. */
export interface TransferClubTotals {
  club: TransferSide; spent: number; received: number; net: number; in: number; out: number; biggestBuy: TransferDeal | null;
  overspending: boolean;
}
/** A club spending past its means in the window that is open. */
export interface TransferOverspend { over: boolean; spent: number; budget: number; wageBill: number; wageBudget: number; balance: number }
export interface TransferLeagueTotals {
  id: number; name: string; nationId: number; country: string; confederation: string;
  spent: number; received: number; net: number; in: number; out: number; clubs: number; biggestBuy: TransferDeal | null;
}
export interface TransferLeaguesView { period: string; leagues: TransferLeagueTotals[] }
export interface TransferClubsView { period: string; rows: TransferClubTotals[]; total: number; page: number; pages: number }
export interface TransferLeagueDetail {
  period: string; periodLabel: string; totals: TransferLeagueTotals;
  buys: TransferDeal[]; sales: TransferDeal[]; clubs: TransferClubTotals[];
}
export interface TransferClubDetail {
  period: string; periodLabel: string; totals: TransferClubTotals; ins: TransferDeal[]; outs: TransferDeal[];
  overspend: TransferOverspend | null;
}

/** Any club of the world, as its own page heads it (CareerGame.Team). */
export interface TeamView {
  id: number;
  name: string;
  nationId: number | null;
  nation: string | null;
  competitionId: number | null;
  competition: string | null;
  /** Its line in its league's table, once the league has played. */
  standing: StandingRow | null;
  players: number;
  averageAge: number;
  squadValue: number;
  wageBill: number;
  balance: number;
  stadium: number;
  /** The club you manage. */
  yours: boolean;
  /** Appearances and ratings this season count every match; when not, the squad list leaves them out. */
  statsComplete: boolean;
}

// ---- the manager's honours (CareerGame.Trophies) ----

/** One trophy: what, when, and with whom. */
export interface TrophyView { competition: string; kind: HonourRow['kind']; season: string; club: string; clubId: number; date: string }

/** One season of one competition under you. */
export interface HonourEntry {
  season: string; club: string; clubId: number;
  /** "Champions", "3rd of 16", "Winners", "Runners-up", "Semi-final", "In the quarter-final". */
  result: string;
  /** Higher is better, against the other seasons of the same competition. */
  rank: number; won: boolean; live: boolean;
  /** Promoted or Relegated, for a league season. */
  note: string | null;
  /** What the season's detail is asked for with (CareerGame.SeasonDetail). */
  ref: string;
  /** The day the spell it was played in began: tells two clubs of one year apart. */
  since: string;
}

/** A competition you have been in: your best in it, how often you won it, and every season. */
export interface HonourRow {
  competition: string; kind: 'league' | 'cup' | 'continental' | 'international';
  best: string; won: boolean; titles: number; entered: number; seasons: HonourEntry[];
  /** "UEFA", "CONMEBOL", … "FIFA"; empty where the database does not say. */
  confederation: string;
  /** The country for its league and cups; "Continental" / "National" for a confederation's own, "Clubs" / "National" for FIFA's. */
  area: string;
}

/** One match of a season of a competition, as the season's detail lists it. */
export interface SeasonMatchView {
  fixtureId: number | null; date: string; stage: string; homeId: number; home: string; awayId: number; away: string;
  homeGoals: number | null; awayGoals: number | null; pensHome: number | null; pensAway: number | null;
  /** W, D or L for you; null while still to be played. */
  outcome: 'W' | 'D' | 'L' | null;
}

export interface SeasonRecordView { played: number; won: number; drawn: number; lost: number; goalsFor: number; goalsAgainst: number; cleanSheets: number }

export interface SeasonPlayerView { id: number; name: string; apps: number; goals: number; assists: number; rating: number | null; minutes: number }

/** One season of one competition under you (CareerGame.SeasonDetail). */
export interface SeasonDetailView {
  competition: string; kind: string; club: string; clubId: number;
  matches: SeasonMatchView[]; record: SeasonRecordView; players: SeasonPlayerView[];
  /** The final table, for a league season. */
  table: StandingRow[] | null;
}

/** A trophy there is to win, and where it belongs (CareerGame.WorldTrophies). */
export interface WorldTrophy { competition: string; kind: HonourRow['kind']; confederation: string; country: string | null; order: number }
export interface TrophiesView { trophies: TrophyView[]; competitions: HonourRow[]; world: WorldTrophy[] }

/** One campaign's ask by your country's association, and once it is over what became of it (CareerGame.NationBoard). */
export interface NationObjective {
  id: number;
  kind: 'qualifying' | 'finals' | 'nations-league';
  name: string;
  text: string;
  detail: string;
  setOn: string;
  outcome: 'met' | 'missed' | null;
  resultText: string | null;
  /** What it still counts against you, faded; below 0 a credit; null when it was before your time or is open. */
  weight: number | null;
  /** For an ask still open: what falling short would do to you, as things stand today. */
  stakes: string | null;
}

export interface NationBoardView {
  team: number;
  name: string;
  confidence: number;
  mood: string;
  disappointment: number;
  patience: number;
  since: string;
  objectives: NationObjective[];
}

/** A club asking for a pre-season friendly on one date (docs/pre-season.md). */
export interface FriendlyOffer {
  id: number;
  clubId: number;
  club: string;
  league: string;
  country: string;
  /** near, country, continent or world. */
  region: string;
  home: boolean;
  money: number;
  reason: string;
  /** fans, youth, money, test. */
  gives: string[];
  suggested: boolean;
  picked: boolean;
}

export interface FriendlyDate {
  date: string;
  offers: FriendlyOffer[];
}

/** The pre-season: the free dates, who asked for each, and what is picked now. */
export interface FriendliesView {
  season: number;
  firstMatch: string;
  answered: boolean;
  room: number;
  regions: { id: string; name: string }[];
  dates: FriendlyDate[];
  picked: number;
  money: number;
  home: number;
  away: number;
  asked: number;
}

// ---- history (docs/history.md) ----

/** One thing a match meant beyond its score: a run, a debut, a first goal, a record. */
export interface HistoryNote {
  /** run, ended, scoring, debut, start, goal, record */
  kind: string;
  text: string;
  /** Good news for your side. */
  good: boolean;
  /** Big enough to have gone out as news. */
  news: boolean;
  playerId: number | null;
}

/** One of a club's records since the career began. */
export interface ClubRecord {
  /** win, defeat, unbeaten, winning, crowd, scorer, apps, season */
  key: string;
  title: string;
  value: string;
  holder: string | null;
  date: string | null;
  playerId: number | null;
  fixtureId: number | null;
  /** A run still going. */
  live: boolean;
}

export interface ClubRecords {
  clubId: number;
  club: string;
  /** The day the career's world began, which every record is counted from. */
  since: string;
  matches: number;
  records: ClubRecord[];
}

export interface ReviewPlayer { award: string; playerId: number; name: string; value: string; detail: string | null }
export interface ReviewMatch { fixtureId: number; date: string; opponent: string; for: number; against: number; home: boolean }

/** A season of yours, looked back on. */
export interface SeasonReview {
  season: number;
  label: string;
  clubId: number;
  club: string;
  league: string;
  position: number;
  teams: number;
  points: number;
  won: number;
  drawn: number;
  lost: number;
  goalsFor: number;
  goalsAgainst: number;
  /** What the board was told when the league ended. */
  verdict: string | null;
  move: string | null;
  finished: boolean;
  competitions: { competition: string; result: string; won: boolean }[];
  players: ReviewPlayer[];
  debuts: { playerId: number; name: string; age: number; apps: number; goals: number }[];
  runs: string[];
  bestWin: ReviewMatch | null;
  worstDefeat: ReviewMatch | null;
  averageCrowd: number | null;
  highestCrowd: number | null;
  records: ClubRecord[];
  /** The season's storylines, and the ones it ended on (docs/news-and-stories.md). */
  stories?: StoryView[] | null;
  seasonEnd?: StoryView[] | null;
  managerOfTheSeason?: ManagerAward | null;
  /** The board's page (CareerGame.SeasonReviewParts); older servers send none. */
  board?: ReviewBoard | null;
  /** The season in figures, over every competitive match. */
  figures?: ReviewFigures | null;
}

/** A row of a table as the review cuts it, with what its place led to. */
export interface ReviewTableRow {
  position: number; clubId: number; club: string; points: number; goalDifference: number; yours: boolean;
  zone: string | null; zoneKind: string | null; group: string | null;
}

export interface ReviewBoard {
  target: number | null; targetText: string | null; championId: number | null; champion: string | null; championPoints: number | null;
  confidence: number; confidenceWas: number | null; objectives: ObjectiveView[];
  pledges: { to: 'fans' | 'board'; detail: string; kept: boolean }[];
  around: ReviewTableRow[]; nextAsk: string | null; contractEnds: string | null; transferBudget: number | null;
}

export interface ReviewFigures {
  matches: number; won: number; drawn: number; lost: number; goalsFor: number; goalsAgainst: number; cleanSheets: number; playersUsed: number;
}

export interface ReviewAward { award: string; playerId: number; player: string; clubId: number | null; club: string | null; value: string | null; yours: boolean }
export interface ReviewLeader { playerId: number; player: string; clubId: number; club: string; value: number; yours: boolean }

export interface ReviewLeague {
  competitionId: number; league: string; table: ReviewTableRow[]; up: { clubId: number; club: string; from: string }[];
  cups: { cup: string; clubId: number; club: string }[];
  awards: ReviewAward[]; team: ReviewAward[]; scorers: ReviewLeader[]; assists: ReviewLeader[];
  numbers: {
    matches: number; goals: number; homeWins: number; draws: number; awayWins: number;
    bestAttack: string | null; bestAttackGoals: number | null; bestDefence: string | null; bestDefenceConceded: number | null;
    biggestWin: { fixtureId: number; home: string; away: string; homeGoals: number; awayGoals: number } | null;
  };
  records: string[];
}

/** A season of yours the review opens on. */
export interface ReviewSeasonView { season: number; clubId: number; club: string; label: string }

/** A storyline the paper followed. */
export interface StoryView {
  id: number; kind: string; headline: string; text: string | null; ending: string | null; good: boolean; yours: boolean;
  opened: string; closed: string | null; playerId: number | null; clubId: number | null;
}

/** One part of an edition of the paper, as the engine lays it out. */
export type PaperPart =
  | { section: 'lead'; kicker: string; headline: string; text: string | null; fixtureId?: number; club?: CardClub | null;
      score?: { home: CardClub; away: CardClub; homeGoals: number; awayGoals: number };
      notes: { kind: string; text: string; good: boolean; news: boolean }[] }
  | { section: 'world'; items: { tag: string; breaking: boolean; headline: string; text: string | null }[] }
  | { section: 'gotw'; fixtureId: number; date: string; home: CardClub; away: CardClub; homeLine: string | null; awayLine: string | null;
      stakes: string[]; yours: boolean }
  | { section: 'rumours'; items: { source: string; tag: string; yours: boolean; playerId: number; headline: string; text: string }[] }
  | { section: 'stories'; items: { kind: string; headline: string; text: string | null; over: boolean; tag: string }[] }
  | { section: 'said'; quote: string; when: string; headline?: string; followed: string | null; kept: boolean | null }
  | { section: 'awards'; items: { label: string; value: string }[] };

/** An edition of the paper, with where it sits in the archive. */
export interface Edition {
  id: number; date: string; kind: 'weekly' | 'midweek'; covers: string; lead: string; items: PaperPart[];
  number: number; of: number; older: number | null; newer: number | null;
}

export interface Ticker { editionId: number; date: string; kind: string; headlines: string[] }

/** A story on Home's news card (CareerGame.Feed). */
export interface NewsFeedItem {
  id: number; date: string; kind: string; weight: number; headline: string; text: string | null;
  clubId: number | null; club: string | null; playerId: number | null; yours: boolean; breaking: boolean;
}
/** The world's stories from the day you last pressed Continue to today, biggest first. */
export interface NewsFeed { from: string; to: string; count: number; items: NewsFeedItem[] }

export interface GameOfWeek {
  current: {
    fixtureId: number; date: string; home: CardClub; away: CardClub; stakes: string[];
    beat: { home: string; away: string; why: string }[] | null; yours: boolean; homeLine: string | null; awayLine: string | null;
  } | null;
  fixtures: number[];
}

/** A month of the manager's diary. */
export interface DiaryView {
  month: string; label: string; clubId: number; club: string; older: string | null; newer: string | null;
  data: {
    line: string | null;
    results: { items: { date: string; opponent: string; home: boolean; gf: number; ga: number; result: 'W' | 'D' | 'L'; cup: string | null }[];
               won: number; drawn: number; lost: number; goalsFor: number; goalsAgainst: number; place: number | null };
    moves: { playerId: number; name: string; way: 'in' | 'out'; other: string; fee: number }[];
    supporters: { before: number | null; after: number | null; word: string; why: string[] };
    board: { before: number | null; after: number | null; word: string; why: string[] };
    said: { who: string; printed: string }[];
    judged: { detail: string; kept: boolean }[];
    awards: string[];
    stories: { headline: string; ending: string | null }[];
  };
}

export interface DiaryMonth { month: string; label: string; club: string; line: string | null }

export interface WorldAwardLine {
  place: number; playerId: number | null; managerId: number | null; name: string; clubId: number | null; club: string | null;
  score: number; why: string | null; parts: Record<string, number> | null; yours: boolean;
}

export interface WorldAwards {
  season: number; label: string; revealed: boolean; ballon: WorldAwardLine[]; keeper: WorldAwardLine[]; manager: WorldAwardLine[]; seasons: number[];
}

export interface PapersView { saga: 'open' | 'hot' | 'over' | null; ending: string | null; steps: { date: string; source: string; text: string }[] }

/** Any club's past (CareerGame.ClubPast). */
export interface HonourLine { competition: string; kind: 'league' | 'cup' | 'continental'; count: number; seasons: { season: string; before: boolean }[] }
export interface ClubSeasonLine { season: string; league: string; position: number; of: number; move: string | null; trophies: string[]; manager: string | null; before: boolean }
export interface ClubPastView { clubId: number; club: string; since: string; honours: HonourLine[]; seasons: ClubSeasonLine[]; records: ClubRecord[]; owner: string | null; facilities: ClubFacilityView[] | null }
export interface ClubMove { date: string; playerId: number; player: string; in: boolean; otherId: number | null; other: string | null; fee: number; level: number | null }
export interface ClubWindow { window: string; spent: number; received: number; ins: ClubMove[]; outs: ClubMove[] }
export interface ClubTransfersView { clubId: number; club: string; spent: number; received: number; recordSigning: ClubMove | null; recordSale: ClubMove | null; windows: ClubWindow[] }

/** What ending one of your deals would cost (CareerGame.SponsorExit). */
export interface SponsorExit { slot: string; slotName: string; sponsor: string; payable: number; yearsLeft: number; exitPc: number; fee: number; today: number; gain: number; read: string }

/** What stands behind the team besides its staff (CareerGame.Facilities). */
export interface BenefitView { name: string; now: string; next: string }
export interface FacilityNextView { level: number; cost: number; months: number; upkeep: number; starts: string; opens: string; read: string }
export interface FacilityRankView { rank: number; clubId: number; club: string; level: number; yours: boolean }
export interface FacilityWorksView { to: number; starts: string; opens: string; cost: number; paid: number }
export interface FacilityLevelView { kind: string; name: string; level: number; league: number; world: number; where: string; benefits: BenefitView[];
  next: FacilityNextView | null; works: FacilityWorksView | null; ranking: FacilityRankView[]; refused: string | null }
export interface ClubFacilityView { kind: string; name: string; level: number; world: number }
export interface HomeCrowdView { date: string; visitors: string; crowd: number; capacity: number }
export interface StandView { size: string; name: string; seats: number; cost: number; starts: string; opens: string; season: number }
export interface WorksView { size: string; seats: number; starts: string; opens: string; cost: number; paid: number }
export interface FacilitiesView { facilities: FacilityLevelView[]; seats: number; built: number; soldOut: number; of: number; works: WorksView | null;
  stands: StandView[]; crowds: HomeCrowdView[]; leagueSeats: FacilityRankView[]; upkeep: number; busy: boolean }
export interface FacilityAnswer { yes: boolean; said: string; facilities: FacilitiesView }
export interface SkillOptionView { name: string; effort: string; missing: string | null; months: number | null }
export interface PositionOptionView { index: number; name: string; grade: string; distance: string; months: number | null }
export interface LearningView { playerId: number; skill: string | null; skillDone: number; position: number | null; positionName: string | null;
  positionDone: number; groundPc: number; groundLevel: number; skills: SkillOptionView[]; positions: PositionOptionView[] }
