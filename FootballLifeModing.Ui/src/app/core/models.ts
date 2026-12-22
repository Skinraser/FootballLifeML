// The shapes the .NET API sends (FootballLifeModing.Api/ApiHost.cs), camelCased.

export interface Counts {
  nations: number;
  competitions: number;
  clubs: number;
  players: number;
  freeAgents: number;
  edits: number;
}

export interface DatabaseInfo {
  path: string;
  counts: Counts;
  imported: string | null;
  issueKinds: { kind: string; count: number }[];
  defaults: { newLife: string | null; nationsFile: string };
}

export interface ImportState {
  running: boolean;
  error: string | null;
  result: { parts: number; nations: number; competitions: number; clubs: number; players: number; issues: number; took: string } | null;
  log: string[];
}

/** Publishing the world to the GitHub release the devices update from. */
export interface PublishState {
  running: boolean;
  log: string[];
  error: string | null;
  /** The version published, once it is. */
  version: string | null;
  /** A GitHub token was pasted and kept on this machine. */
  tokenSaved: boolean;
}

export interface ImportIssue {
  id: number;
  kind: string;
  entity: string;
  entityId: number | null;
  message: string;
}

export type FieldKind = 'text' | 'int' | 'date' | 'bool' | 'choice' | 'ref';

export interface FieldDef {
  column: string;
  label: string;
  group: string;
  kind: FieldKind;
  min: number;
  max: number;
  nullable: boolean;
  readOnly: boolean;
  choices: string[] | null;
  refEntity: string | null;
}

export interface EntitySchema {
  name: string;
  title: string;
  fields: FieldDef[];
}

export type Value = string | number | null;

export interface RecordData {
  id: number;
  entity: string;
  title: string;
  values: Record<string, Value>;
  refNames: Record<string, string | null>;
}

export interface RefOption {
  id: number | null;
  name: string;
}

export interface NationItem {
  id: number;
  gameId: number;
  name: string;
  code: string | null;
  confederationName: string;
  clubs: number;
  players: number;
}

export interface CompetitionItem {
  id: number;
  name: string;
  sourceName: string;
  nationId: number;
  nation: string;
  clubs: number;
  players: number;
  /** Made-up players in the league's clubs. */
  madeUp: number;
  structureId: string | null;
  /** Why the league can't be played as it is (too few clubs, or clubs too small); empty when it can. */
  problems: string[];
}

export interface ClubItem {
  id: number;
  name: string;
  nation: string;
  league: string | null;
  players: number;
  /** Made-up players in the squad. */
  madeUp: number;
  /** The kit-library folder the game dresses the club in, "League\Club". */
  kit: string | null;
}

export interface PlayerItem {
  id: number;
  name: string;
  birthDate: string;
  age: number;
  position: string;
  club: string | null;
  nation: string | null;
  level: number;
  madeUp: boolean;
}

export interface EditLogItem {
  id: number;
  at: string;
  origin: string;
  entity: string;
  entityId: number;
  entityName: string | null;
  field: string;
  oldValue: string | null;
  newValue: string | null;
  undone: boolean;
}

// ---- league structures (FootballLifeModing.Career/Structures) ----

export interface TransferWindow { opens: string; closes: string; }
export interface Movement { to: string; places: number[]; group?: string | null; in?: string | null; }
export interface PlayoffOpponent { league: string; place: number; /** A group of that league whose table the place is read from. */ group?: string | null; }
export interface StageSource {
  league: string | null; group: string | null; places: number[];
  stage: string | null; of: string | null;
  /** A continental play-off's clubs: the best of the table with no continental place yet. */
  best?: number | null;
}

export interface PlayoffStage {
  id: string; name: string; legs: number; date: string | null;
  from: StageSource[]; winnersTo: string | null; losersTo: string | null;
}

export interface Playoff {
  /** promotion, relegation or continental. */
  for: string; to: string; places: number[]; format: string;
  /** The name a continental place points at it by. */
  id?: string | null;
  /** A continental play-off played by the best clubs with no place yet, rather than fixed places. */
  best?: number | null;
  /** "last": the last place a ranked body gives off the table; none when a country's rule names it. */
  takes?: string | null;
  /** The rounds written out, each saying where its winners and its losers go. */
  stages?: PlayoffStage[];
  /** seeded or drawn. */
  seeding?: string;
  final?: string | null; against?: PlayoffOpponent | null;
  /** The group whose table the places are read off, rather than the league's own. */
  group?: string | null;
  /** The league that group belongs to, when it is not this one. */
  in?: string | null;
  /** Further runs of places joining the same bracket, from other groups or leagues. */
  join?: GroupEntry[];
}

/** Clubs another league sends into a group: the places of its regular table, inclusive. */
export interface PhaseJoin { league: string; places: number[]; }

export interface PhaseGroup {
  name: string;
  places: number[];
  rounds: number;
  /** Clubs of another league that play this group too; empty for a group of this league alone. */
  join: PhaseJoin[];
  /** Only the matches among this group's own clubs count towards what it carries in. */
  among?: boolean;
  /** Its own carry rule, where it differs from the stage's; null leaves it to the stage. */
  carry?: string | null;
}

export interface SeasonTournament { name: string; rounds: number; dates: { first: string; last: string }; }

/** Where a group of a stage takes its clubs from: a run of places, of this league or another. */
export interface GroupEntry { league: string | null; group: string | null; places: number[] }

export interface StageGroup {
  name: string;
  rounds: number;
  /** Empty in the first stage, which deals the league's own clubs into its groups. */
  from: GroupEntry[];
  /** Only the matches among this group's own clubs count towards what it carries in. */
  among?: boolean;
  /** Its own carry rule, where it differs from the stage's; null leaves it to the stage. */
  carry?: string | null;
}

export interface SeasonStage {
  name: string;
  carry: string;
  groups: StageGroup[];
  dates: { first: string; last: string };
}

/** A season that isn't one round robin: a split, two tournaments, or stages written out. */
export interface SeasonPhases {
  kind: 'split' | 'tournaments' | 'stages';
  groups: PhaseGroup[];
  carry: string;
  tournaments: SeasonTournament[];
  stages: SeasonStage[];
  table: string;
  /** Tournaments: the zones the clubs are drawn into for the season (the Liga Profesional's two of fifteen). */
  zones?: string[];
  /** Tournaments in zones: rounds of each tournament against a club of another zone. */
  interzonal?: number;
}

export interface LeagueStructure {
  id: string;
  name: string;
  source: string[];
  level: number;
  clubs: number;
  rounds: number;
  phases?: SeasonPhases | null;
  dates: { first: string; last: string };
  points: { win: number; draw: number; loss: number };
  tiebreakers: string[];
  promotion: Movement[];
  playoffs: Playoff[];
  relegation: Movement[];
  bottom: boolean;
  /** A closed league: nobody goes down from it and nobody comes up into it (the A-League). */
  closed?: boolean;
  /** The region this league is the league of, where its level is one league per region. */
  region?: string | null;
  /** Below the top: its clubs' TV money as a share of a top-division club's (null: 1 / level³). */
  tvOfTop?: number | null;
  /** On a top division: what a relegated club is still paid, a share of a top-division club's TV money per season down. */
  parachute?: number[] | null;
  verify: string[];
}

export interface LeagueGroup {
  id: string;
  level: number;
  leagues: string[];
  allocation: string;
  feeders: Record<string, string[]>;
  keepSizes: boolean;
  verify: string[];
}

export interface CupRound {
  id: string;
  name: string;
  date: string;
  legs: number;
  secondDate?: string | null;
  ifLevel: string;
  venue: string;
  draw: string;
}

/** A league's clubs entering at a round, or (league empty) clubs named one by one from any league: Liechtenstein's. */
export interface CupEntry { round: string; league: string; selection: string; count?: number | null; clubs?: string[]; }
export interface CupSlot { kind: 'league_place' | 'cup_winner'; league?: string | null; place?: number | null; cup?: string | null; }

export interface CupStructure {
  id: string;
  name: string;
  kind: 'knockout' | 'single_match';
  rounds: CupRound[];
  entries: CupEntry[];
  participants: CupSlot[];
  fallback?: CupSlot | null;
  /** Knockout: what the winner earns over the whole run, in euros; empty to estimate it from the clubs in it. */
  prize?: number | null;
  verify: string[];
}

export interface CupRoundPreview { round: string; name: string; entering: number; clubs: number; matches: number; byes: number; through: number; }

export interface CountryStructure {
  country: number;
  name: string;
  /** What a top-flight player really earns a week, in euros, where known. */
  averageWage?: number | null;
  season: { starts: string; ends: string; windows: TransferWindow[]; verify: string[] };
  leagues: LeagueStructure[];
  groups: LeagueGroup[];
  /** The regions the lower leagues are split along, and the clubs of each. */
  regions: ClubRegion[];
  cups: CupStructure[];
  /** Which club takes each continental place, by body id (docs/continental-places.md). */
  continental?: Record<string, CountryContinental>;
  excluded: { source: string; reason: string }[];
  /** How the season before a career's first one really ended (docs/real-past.md). */
  before?: PastSeason | null;
}

/** The real season before a career: final tables (champion first) and cup winners, clubs by their database names. */
export interface PastSeason {
  label: string;
  tables: { league: string; clubs: string[] }[];
  cups: { cup: string; winner: string; runnerUp?: string | null }[];
  verify: string[];
}

// ---- continental places (FootballLifeModing.Domain/Structures/ContinentalPlaces.cs) ----

/** Where the club of a continental place comes from. */
export interface PlaceSource {
  /** table, champion, tournament, cup, playoff, best or competition. */
  kind: string;
  league?: string | null;
  table?: string | null;
  place?: number | null;
  tournament?: string | null;
  result?: string | null;
  cup?: string | null;
  playoff?: string | null;
  competition?: string | null;
}

export interface PlaceRule {
  slots: string[];
  source: PlaceSource;
  ifTaken?: PlaceSource | null;
  ifIneligible?: PlaceSource | null;
  note: string;
}

export interface PlaceOverride { competition: string; slot: string; stage: string; count: number; }

export interface CountryContinental {
  places: PlaceRule[];
  passDown?: PlaceSource | null;
  override: PlaceOverride[];
  seasonsBefore: number;
  feeds: { edition: number; season: number }[];
  verify: string[];
}

export interface SlotDef { id: string; label: string; source?: PlaceSource | null; ifTaken?: PlaceSource | null; ifIneligible?: PlaceSource | null; }
export interface CapRule { competitions: string[]; max: number; holders: boolean; note: string; }

/** A place a body can give the country, from its access rows: which competition, which name, which stage. */
export interface ContinentalSeat {
  competition: string; competitionName: string; slot: string; stage: string; stageName: string; count: number;
  /** "ranks 1–4", "member": the rows that give it. */
  when: string;
  /** Whether the country gets it at its rank in the body's file. */
  now: boolean;
}

/** What a body says about the places it gives a country, for the country's continental editor. */
export interface ContinentalBody {
  id: string; name: string; rank: number | null;
  /** Places given by the body's ranking (UEFA, AFC, CAF): what they mean is the body's, not the country's. */
  byRank: boolean;
  seats: ContinentalSeat[];
  slots: SlotDef[];
  passDown: PlaceSource | null;
  exclude: string[];
  competitions: { id: string; name: string; stages: { id: string; name: string }[] }[];
}

/** A region of a country and its clubs: which league of a split level a club belongs to. */
export interface ClubRegion { id: string; name: string; clubs: string[]; verify: string[]; }

export interface StructureProblem { leagueId: string | null; message: string; }

export interface CountryData {
  structure: CountryStructure | null;
  file: string | null;
  sources: { name: string; clubs: number; strength: number; clubList: { name: string; strength: number }[] }[];
  problems: StructureProblem[];
  cupPreviews: Record<string, CupRoundPreview[]>;
  /** The confederations the country has places in, and the places each can give it. */
  continental?: ContinentalBody[];
  leaguePreviews: Record<string, LeagueGroupPreview[]>;
  playoffPreviews: Record<string, PlayoffStagePreview[]>;
  /** Each club a cup entry names: the league the data has it in, or null where the data lacks it. */
  namedClubs?: Record<string, string | null>;
}

/** One round of one play-off, as its file will play it. */
export interface PlayoffStagePreview {
  playoff: string;
  stage: string;
  from: string;
  clubs: number;
  legs: number;
  date: string | null;
  winners: string;
  losers: string;
  note: string | null;
}

/** One group of one stage of a league's season, as its file will play it. */
export interface LeagueGroupPreview {
  stage: number;
  stageName: string;
  group: string;
  from: string;
  clubs: number;
  rounds: number;
  matches: number;
  perClub: number;
  first: string | null;
  last: string | null;
  note: string | null;
}

export interface CountryRow {
  gameId: number;
  name: string;
  confederation: string;
  clubs: number;
  leagues: number;
  state: 'not-started' | 'in-progress' | 'complete';
  problems: number | null;
}

export interface TiebreakerInfo { key: string; label: string; description: string; }
export interface PlayoffFormat { key: string; label: string; teams: number; description: string; }

export interface Choice { key: string; label: string; description: string; }

export interface StructureCatalog {
  tiebreakers: TiebreakerInfo[];
  presets: { name: string; keys: string[] }[];
  playoffFormats: PlayoffFormat[];
  phaseKinds: Choice[];
  phaseCarries: Choice[];
  phaseTables: Choice[];
  cupKinds: Choice[];
  cupLevelRules: Choice[];
  cupSelections: Choice[];
  cupVenues: Choice[];
  cupDraws: Choice[];
}

// ---- confederations and FIFA (FootballLifeModing.Career/Structures/BodyStructure.cs) ----

export interface BodyRow { id: string; name: string; kind: string; competitions: number; problems: number; verify: number; }

export interface RankingDef {
  id: string;
  name: string;
  of: string;
  method: string;
  region: string | null;
  seasons: number | null;
  decimals: number | null;
  truncate: boolean;
  fixed: string;
  decides: string;
  /** How many seasons on its places are: 2 when a season's ranking sets the season after next. Null is 1. */
  delay?: number | null;
  /** The competitions that each have a column of their own every season (CAF: cl, cc). */
  split?: string[];
  points: Record<string, number>;
  /** The table as the body publishes it: its columns (oldest season first, each weighted) and rows. */
  columns: { label: string; weight: number }[];
  table: RankingRow[];
  verify: string[];
}

export interface RankingRow {
  /** The association, or the association a club or league belongs to. */
  code: string;
  /** The club or league, in a ranking of clubs or leagues. */
  name?: string | null;
  values: (number | null)[];
  /** The published total, used only when no values are known. */
  total?: number | null;
}

export interface SlotPlace { slot: string; stage: string; count: number; }
/** first: for the file's own edition only (the 2027 Asian Cup's real qualifiers). */
/** edition: only for that edition (the 2026 World Cup's real 48); an edition with rows of its own is filled by them alone. */
export interface AccessRow { ranks: number[]; region: string | null; members: string[]; places: SlotPlace[]; first?: boolean; edition?: number | null; clubs?: string[] | null; }
/** years: for FIFA's competitions, the winners of this many editions, each club once (the Club World Cup's four). window: those completed in the years before the edition's year, not the latest decided. */
export interface HolderEntry { of: string; place: string; stage: string; byRegion: boolean; adds: boolean; passesDown?: boolean; vacatedFrom?: string[]; years?: number; window?: boolean; note: string; }

export interface EntryRules {
  ranking: string | null;
  rows: AccessRow[];
  holders: HolderEntry[];
  /** from: another competition of the body whose results fill them when the stage is drawn (the Euro play-offs' Nations League group winners). */
  extra: { name: string; count: number; stage: string; rule: string; from?: string | null; stages?: string[]; places?: number[]; fallback?: string[]; fallbackBy?: string; yearsBefore?: number | null }[];
  members: { code: string; only: string[]; note: string }[];
  /** At most this many clubs of one country, unless more are holders (the Club World Cup's two). */
  countryCap?: number | null;
  /** Countries, by code, that never enter it (non-FIFA members in World Cup qualifying). */
  exclude?: string[];
  notes: string[];
}

/** years: the edition it goes to, in years after this one (the AFC's joint qualifying begun in 2027 fills the 2031 Asian Cup: 4). */
export interface Flow { who: string; places: number[]; best: number | null; worst?: number | null; sameMatches?: boolean; to: string; next: boolean; years?: number | null; }

export interface StageDef {
  id: string;
  name: string;
  kind: string;
  region: string | null;
  path: string | null;
  clubs: number | null;
  advance: number | null;
  legs: number;
  extraTime: boolean;
  awayGoals: boolean;
  penalties: boolean;
  neutral: boolean;
  groups: number | null;
  meetings: number | null;
  matches: number | null;
  pots: number | null;
  points: Record<string, number>;
  tiebreakers: string[];
  draw: string;
  drawRules: string[];
  /** Groups of two sizes: the teams of these stages of another competition go in the smaller ones (stage: older files' one). */
  smallGroups?: { competition: string; stage?: string; stages?: string[] | null; yearsBefore?: number | null } | null;
  /** Groups of countries: the pots come from this tiered competition's overall ranking (Euro qualifying from the Nations League); none: the national-team ranking. */
  seedFrom?: string | null;
  /** Groups: the file's own edition's groups as the real draw made them, by association code; later editions are drawn. */
  firstGroups?: string[][];
  out: Flow[];
  dates: string[];
  venue: string | null;
  notes: string[];
  verify: string[];
}

export interface CompetitionDef {
  id: string;
  name: string;
  short: string;
  kind: string;
  edition: string;
  /** Years between editions of a competition for countries; null: every year. */
  every?: number | null;
  entry: EntryRules;
  stages: StageDef[];
  verify: string[];
  /** Who really won the editions before a career: edition is the year its first stage was played in. */
  pastWinners?: { edition: number; club: string }[] | null;
}

export interface BodyStructure {
  id: string;
  name: string;
  kind: string;
  confederation: string | null;
  reference: string;
  regions: { id: string; name: string; members: string[] }[];
  rankings: RankingDef[];
  competitions: CompetitionDef[];
  /** The names its access lists give places, each with what it means where a country does not say. */
  slots?: SlotDef[];
  /** Where a place goes whose club is in already; null leaves it to the next club down the table. */
  passDown?: PlaceSource | null;
  /** Clubs that may not take a place: relegated. */
  exclude?: string[];
  caps?: CapRule[];
  verify: string[];
}

export interface BodyProblem { competitionId: string | null; stageId: string | null; message: string; }
export interface StageInput { known: number; open: boolean; parts: string[]; }

export interface BodyData {
  structure: BodyStructure;
  file: string;
  problems: BodyProblem[];
  inputs: Record<string, StageInput>;
  /** Association names by code. */
  nations: Record<string, string>;
  /** Other bodies' competitions and stages ("uefa/ucl"), for holders and flows that cross over. */
  references: { competitions: { id: string; name: string }[]; stages: { id: string; name: string }[] };
  catalog: {
    stageKinds: Choice[];
    draws: Choice[];
    drawRules: Choice[];
    rankingMethods: Choice[];
    competitionKinds: Choice[];
    tiebreakers: TiebreakerInfo[];
  };
}

export interface BodyCheck { problems: BodyProblem[]; inputs: Record<string, StageInput>; }

// ---- additions: clubs and players found on the web (docs/additions.md) ----

export type AdditionStatusName = 'pending' | 'added' | 'moved' | 'rejected' | 'exists' | 'invalid';

export interface AdditionsRow {
  file: string;
  /** Set when the file can't be read (research may still be writing it). */
  error?: string;
  country?: number;
  name?: string;
  researched?: string;
  leagues?: number;
  notes?: number;
  leagueProblems?: number;
  clubs?: Partial<Record<AdditionStatusName, number>>;
  players?: Partial<Record<AdditionStatusName, number>>;
}

export interface PlannedPlayer {
  key: string;
  name: string;
  birthDate: string;
  position: string;
  nationality: string;
  age: number;
  status: AdditionStatusName;
  problem: string | null;
  /** The database's player of the same name and birth date at another club, who can be moved here. */
  existingId: number | null;
}

export interface PlannedClub {
  key: string;
  name: string;
  status: AdditionStatusName;
  problem: string | null;
  sources: string[];
  players: PlannedPlayer[];
}

export interface PlannedSquad {
  club: string;
  clubId: number | null;
  problem: string | null;
  sources: string[];
  players: PlannedPlayer[];
}

export interface PlannedLeague {
  league: string;
  level: number;
  realClubs: number;
  clubsInData: number;
  problem: string | null;
  /** The level added players get: the league's average from rated players. */
  estimateLevel: number;
  sources: string[];
  clubs: PlannedClub[];
  squads: PlannedSquad[];
  /** The league isn't in the database yet: accepting a club or a move creates it. */
  new?: boolean;
  /** Clubs the database has elsewhere that move into this league; problem says where they are now. */
  moves?: PlannedClub[];
}

export interface AdditionsPlan {
  country: number;
  name: string;
  researched: string;
  notes: string[];
  leagues: PlannedLeague[];
}

/** What "Assign kits" did to the clubs of the world. */
export interface KitReport {
  library: string;
  folders: number;
  clubs: number;
  assigned: number;
  kept: number;
  ambiguous: number;
  unmatched: number;
  ambiguousSample: string[];
  unmatchedSample: string[];
}

/** What "Extract kits" copied from the game's kit library into the world data. */
export interface KitCopyReport {
  from: string;
  to: string;
  folders: number;
  filesCopied: number;
  filesUnchanged: number;
  bytesCopied: number;
}
