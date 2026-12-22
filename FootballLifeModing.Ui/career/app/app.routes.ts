import { Routes } from '@angular/router';
import { Section } from '@ui/core/pad';

export const routes: Routes = [
  { path: '', loadComponent: () => import('./pages/home').then(m => m.HomePage) },
  { path: 'new', loadComponent: () => import('./pages/new-career').then(m => m.NewCareerPage) },
  { path: 'saves', loadComponent: () => import('./pages/saves').then(m => m.SavesPage) },
  { path: 'inbox', loadComponent: () => import('./pages/inbox').then(m => m.InboxPage) },
  { path: 'squad', loadComponent: () => import('./pages/squad').then(m => m.SquadPage) },
  // one of your players, full page: what you can do with him, the sale and the release as popups over it
  { path: 'squad/player/:id', loadComponent: () => import('./pages/squad-player').then(m => m.SquadPlayerPage) },
  { path: 'tactics', loadComponent: () => import('./pages/tactics').then(m => m.TacticsPage) },
  { path: 'calendar', loadComponent: () => import('./pages/calendar').then(m => m.CalendarPage) },
  { path: 'fixtures', loadComponent: () => import('./pages/fixtures').then(m => m.FixturesPage) },
  { path: 'match', loadComponent: () => import('./pages/match').then(m => m.MatchPage) },
  { path: 'matchday', loadComponent: () => import('./pages/match-day').then(m => m.MatchDayPage) },
  { path: 'match/report', loadComponent: () => import('./pages/match-report').then(m => m.MatchReportPage) },
  // the Season tab's Competition is the country screen, opened on the league you are in: one
  // screen reads every competition of the world, yours among them
  { path: 'competition', loadComponent: () => import('./pages/world-country').then(m => m.WorldCountryPage) },
  // a continental competition of yours — your club's European nights, your country's qualifiers
  // and tournaments — drawn by the confederation screen but kept in the Season section, so the
  // Champions League is one click from your league table rather than three tabs away in the World
  { path: 'competition/continental', loadComponent: () => import('./pages/world-body').then(m => m.WorldBodyPage) },
  // another competition of your country, drawn by the World screen's component but kept inside the
  // Competition section, so opening the division below yours does not move the rail to the World
  // the World screen's five tabs are pages of their own, so the row under the bar carries them
  { path: 'world', loadComponent: () => import('./pages/world').then(m => m.WorldPage), data: { tab: 0 } },
  { path: 'world/leagues', loadComponent: () => import('./pages/world').then(m => m.WorldPage), data: { tab: 1 } },
  { path: 'world/countries', loadComponent: () => import('./pages/world').then(m => m.WorldPage), data: { tab: 2 } },
  { path: 'world/confederations', loadComponent: () => import('./pages/world').then(m => m.WorldPage), data: { tab: 3 } },
  { path: 'world/rankings', loadComponent: () => import('./pages/world').then(m => m.WorldPage), data: { tab: 4 } },
  { path: 'world/clubs', loadComponent: () => import('./pages/club-rankings').then(m => m.ClubRankingsPage) },
  { path: 'world/managers', loadComponent: () => import('./pages/managers').then(m => m.ManagersPage) },
  { path: 'world/manager', loadComponent: () => import('./pages/manager-profile').then(m => m.ManagerProfilePage) },
  { path: 'world/body', loadComponent: () => import('./pages/world-body').then(m => m.WorldBodyPage) },
  { path: 'world/country', loadComponent: () => import('./pages/world-country').then(m => m.WorldCountryPage) },
  { path: 'transfer-centre', loadComponent: () => import('./pages/transfer-centre').then(m => m.TransferCentrePage) },
  // Transfers is a run of screens, each asking one thing, made for the pad (docs/mockups/transfers-gamepad.html)
  { path: 'transfers', loadComponent: () => import('./pages/transfers/home').then(m => m.TransfersHomePage) },
  { path: 'transfers/search', loadComponent: () => import('./pages/transfers/search').then(m => m.TransfersSearchPage) },
  { path: 'transfers/refine', loadComponent: () => import('./pages/transfers/refine').then(m => m.TransfersRefinePage) },
  { path: 'transfers/results', loadComponent: () => import('./pages/transfers/results').then(m => m.TransfersResultsPage) },
  { path: 'transfers/player/:id', loadComponent: () => import('./pages/transfers/player').then(m => m.TransfersPlayerPage) },
  { path: 'transfers/shortlist', loadComponent: () => import('./pages/transfers/shortlist').then(m => m.TransfersShortlistPage) },
  { path: 'transfers/bids', loadComponent: () => import('./pages/transfers/bids').then(m => m.TransfersBidsPage) },
  { path: 'transfers/selling', loadComponent: () => import('./pages/transfers/selling').then(m => m.TransfersSellingPage) },
  { path: 'transfers/loans', loadComponent: () => import('./pages/transfers/loans').then(m => m.TransfersLoansPage) },
  { path: 'scouting', loadComponent: () => import('./pages/scouting').then(m => m.ScoutingPage) },
  { path: 'development', loadComponent: () => import('./pages/development').then(m => m.DevelopmentPage) },
  { path: 'staff', loadComponent: () => import('./pages/staff').then(m => m.StaffPage) },
  { path: 'academy', loadComponent: () => import('./pages/academy').then(m => m.AcademyPage) },
  { path: 'dressing-room', loadComponent: () => import('./pages/dressing-room').then(m => m.DressingRoomPage) },
  // the club is three screens, not one scroll: what the board asks of you, the money, and the
  // people around it. They share the hero strip (shared/club-hero) and nothing else
  // any club of the world, from its name or crest wherever it appears (shared/team-link.ts)
  { path: 'team', loadComponent: () => import('./pages/team').then(m => m.TeamPage) },
  { path: 'club', loadComponent: () => import('./pages/club').then(m => m.ClubPage) },
  { path: 'club/finances', loadComponent: () => import('./pages/club-finances').then(m => m.ClubFinancesPage) },
  { path: 'club/support', loadComponent: () => import('./pages/club-support').then(m => m.ClubSupportPage) },
  { path: 'club/facilities', loadComponent: () => import('./pages/club-facilities').then(m => m.ClubFacilitiesPage) },
  { path: 'manager', loadComponent: () => import('./pages/manager').then(m => m.ManagerPage) },
  { path: 'manager/trophies', loadComponent: () => import('./pages/trophies').then(m => m.TrophiesPage) },
  { path: 'manager/watching', redirectTo: 'jobs/watching' },
  // Jobs is a home and a run of screens, each asking one thing, made for the pad (the "Jobs on a pad" mockup)
  { path: 'jobs', loadComponent: () => import('./pages/jobs/home').then(m => m.JobsHomePage) },
  { path: 'jobs/open', loadComponent: () => import('./pages/jobs/open').then(m => m.JobsOpenPage) },
  { path: 'jobs/open/:id', loadComponent: () => import('./pages/jobs/job').then(m => m.JobPage) },
  { path: 'jobs/talking', loadComponent: () => import('./pages/jobs/talking').then(m => m.JobsTalkingPage) },
  { path: 'jobs/watching', loadComponent: () => import('./pages/watching').then(m => m.WatchingPage) },
  { path: 'jobs/career', loadComponent: () => import('./pages/jobs/career').then(m => m.JobsCareerPage) },
  { path: 'country', loadComponent: () => import('./pages/country').then(m => m.CountryPage) },
  { path: 'association', loadComponent: () => import('./pages/association').then(m => m.AssociationPage) },
  { path: 'link', loadComponent: () => import('./pages/link').then(m => m.LinkPage) },
  { path: '**', redirectTo: '' },
];

/**
 * The sections that are a club's own work. Between jobs there is no club to do it for, so the
 * rail leaves them out rather than offering screens with nothing on them (the engine answers
 * them with nothing either: CareerGame.Jobs, MyClub).
 */
export const CLUB_SECTIONS = new Set(['/squad', '/tactics', '/dressing-room', '/transfers', '/development', '/staff', '/academy', '/club', '/club/finances', '/club/support']);

/**
 * One screen in the top bar's second row: the pages of whichever section you are in.
 */
export interface RailItem extends Section {
  /** The key of its glyph in app.ts' ICONS. */
  icon: string;
  /** Kept for the screens that are reached from another page rather than named in the bar. */
  child?: boolean;
}

/**
 * The seven sections across the top bar, each with the pages that belong to it and the colour its
 * dot carries, as the design canvas draws them. The bar replaced a rail of sixteen screens: six
 * things to choose from, and the ones that matter to the screen you are on under it.
 */
export interface NavSection {
  id: string;
  title: string;
  /** The dot beside the section's name, and the tone its pages carry. */
  colour: string;
  pages: RailItem[];
}

export const CAREER_NAV: NavSection[] = [
  {
    id: 'home', title: 'Home', colour: '#F5B83D',
    pages: [
      { path: '/', title: 'Overview', icon: 'home' },
      { path: '/inbox', title: 'Inbox', icon: 'inbox' },
    ],
  },
  {
    id: 'team', title: 'Team', colour: '#3DD9C1',
    pages: [
      { path: '/squad', title: 'Squad', icon: 'squad' },
      { path: '/tactics', title: 'Tactics', icon: 'tactics' },
      { path: '/dressing-room', title: 'Dressing room', icon: 'squad' },
      { path: '/development', title: 'Development', icon: 'development' },
      { path: '/academy', title: 'Academy', icon: 'squad' },
    ],
  },
  {
    id: 'transfers', title: 'Transfers', colour: '#8B7CFF',
    pages: [
      // the world's deals first: it is there between jobs too, when the club's own pages are not
      { path: '/transfer-centre', title: 'Transfer Centre', icon: 'transfers' },
      { path: '/transfers', title: 'Transfers', icon: 'transfers' },
      { path: '/scouting', title: 'Scouting', icon: 'transfers' },
    ],
  },
  {
    // the club itself rather than the man in charge of it: who runs it, its money, its crowd, its staff
    id: 'club', title: 'Club', colour: '#FFA27A',
    pages: [
      { path: '/club', title: 'Board', icon: 'club' },
      // your country's board: there only while you manage one
      { path: '/association', title: 'Association', icon: 'country' },
      { path: '/club/finances', title: 'Finances', icon: 'club' },
      { path: '/club/support', title: 'Supporters', icon: 'country' },
      // the backroom: people the club employs and pays, weighed against the board's wage budget
      { path: '/staff', title: 'Staff', icon: 'development' },
      // the training ground, medical and the ground itself
      { path: '/club/facilities', title: 'Facilities', icon: 'club' },
    ],
  },
  {
    id: 'season', title: 'Season', colour: '#5AA9FF',
    pages: [
      { path: '/fixtures', title: 'Fixtures', icon: 'fixtures' },
      { path: '/calendar', title: 'Calendar', icon: 'calendar' },
      { path: '/competition', title: 'Competition', icon: 'competition' },
    ],
  },
  {
    id: 'world', title: 'World', colour: '#7FD18B',
    pages: [
      { path: '/world', title: 'Map', icon: 'world' },
      { path: '/world/leagues', title: 'Leagues', icon: 'world' },
      { path: '/world/countries', title: 'Countries', icon: 'world' },
      { path: '/world/confederations', title: 'Confederations', icon: 'world' },
      { path: '/world/rankings', title: 'Rankings', icon: 'world' },
      { path: '/world/clubs', title: 'Club coefficients', icon: 'world' },
      { path: '/world/managers', title: 'Managers', icon: 'world' },
    ],
  },
  {
    id: 'career', title: 'Career', colour: '#FF8C97',
    pages: [
      { path: '/manager', title: 'Manager', icon: 'manager' },
      { path: '/manager/trophies', title: 'Trophies', icon: 'manager' },
      { path: '/jobs', title: 'Jobs', icon: 'jobs' },
      { path: '/link', title: 'FL26 link', icon: 'club' },
      { path: '/saves', title: 'Saves', icon: 'club' },
    ],
  },
];

/**
 * The Team section while the country you manage is on show: the club's own screens where a
 * country has the same thing — its squad and its tactics, read and set the same way — and the
 * call-ups, which only a country has. A country has no contracts, training ground, staff or
 * academy, so those stay the club's.
 */
export const NATION_TEAM_PAGES: RailItem[] = [
  { path: '/squad', title: 'Squad', icon: 'squad' },
  { path: '/tactics', title: 'Tactics', icon: 'tactics' },
  { path: '/country', title: 'Call-ups', icon: 'country' },
];

/**
 * The B team's Team screens: its squad, where you move men between the sides. Its coach picks
 * its side, so it has no tactics of yours (docs/b-team-plan.md).
 */
export const RESERVE_TEAM_PAGES: RailItem[] = [
  { path: '/squad', title: 'Squad', icon: 'squad' },
];

/** The B team's Season screens: its matches, and who plays them. */
export const RESERVE_SEASON_PAGES = new Set(['/fixtures']);

/** The club's Team screens that a country has a version of, so the switch leaves you on them. */
export const SHARED_TEAM_PAGES = new Set(['/squad', '/tactics']);

/** Every screen the bar names, in the order it names them. */
export const CAREER_RAIL: RailItem[] = [...CAREER_NAV.flatMap(s => s.pages), ...NATION_TEAM_PAGES];

export const CAREER_SECTIONS: Section[] = CAREER_RAIL.map(r => ({ path: r.path, title: r.title }));
