import { Routes } from '@angular/router';
import { Section } from '@ui/core/pad';

export const routes: Routes = [
  { path: '', loadComponent: () => import('./pages/home').then(m => m.HomePage) },
  { path: 'new', loadComponent: () => import('./pages/new-career').then(m => m.NewCareerPage) },
  { path: 'saves', loadComponent: () => import('./pages/saves').then(m => m.SavesPage) },
  { path: 'inbox', loadComponent: () => import('./pages/inbox').then(m => m.InboxPage) },
  { path: 'squad', loadComponent: () => import('./pages/squad').then(m => m.SquadPage) },
  { path: 'tactics', loadComponent: () => import('./pages/tactics').then(m => m.TacticsPage) },
  { path: 'calendar', loadComponent: () => import('./pages/calendar').then(m => m.CalendarPage) },
  { path: 'fixtures', loadComponent: () => import('./pages/fixtures').then(m => m.FixturesPage) },
  { path: 'match', loadComponent: () => import('./pages/match').then(m => m.MatchPage) },
  { path: 'competition', loadComponent: () => import('./pages/competition').then(m => m.CompetitionPage) },
  // another competition of your country, drawn by the World screen's component but kept inside the
  // Competition section, so opening the division below yours does not move the rail to the World
  { path: 'competition/other', loadComponent: () => import('./pages/world-competition').then(m => m.WorldCompetitionPage) },
  { path: 'world', loadComponent: () => import('./pages/world').then(m => m.WorldPage) },
  { path: 'world/competition', loadComponent: () => import('./pages/world-competition').then(m => m.WorldCompetitionPage) },
  { path: 'world/country', loadComponent: () => import('./pages/world-country').then(m => m.WorldCountryPage) },
  { path: 'transfers', loadComponent: () => import('./pages/transfers').then(m => m.TransfersPage) },
  { path: 'development', loadComponent: () => import('./pages/development').then(m => m.DevelopmentPage) },
  { path: 'dressing-room', loadComponent: () => import('./pages/dressing-room').then(m => m.DressingRoomPage) },
  { path: 'club', loadComponent: () => import('./pages/club').then(m => m.ClubPage) },
  { path: 'manager', loadComponent: () => import('./pages/manager').then(m => m.ManagerPage) },
  { path: 'jobs', loadComponent: () => import('./pages/jobs').then(m => m.JobsPage) },
  { path: 'country', loadComponent: () => import('./pages/country').then(m => m.CountryPage) },
  { path: 'link', loadComponent: () => import('./pages/link').then(m => m.LinkPage) },
  { path: '**', redirectTo: '' },
];

/**
 * The sections that are a club's own work. Between jobs there is no club to do it for, so the
 * rail leaves them out rather than offering screens with nothing on them (the engine answers
 * them with nothing either: CareerGame.Jobs, MyClub).
 */
export const CLUB_SECTIONS = new Set(['/squad', '/tactics', '/dressing-room', '/transfers', '/development', '/club']);

/**
 * One entry in the left rail. A `child` entry is drawn indented under the one above it — the
 * rail shows every screen at once rather than hiding half of them behind the section you are
 * in, which is what the sidebar in the mockup does.
 */
export interface RailItem extends Section {
  /** The key of its glyph in app.ts' ICONS. */
  icon: string;
  /** Indented under the entry above, in a smaller type. */
  child?: boolean;
}

export const CAREER_RAIL: RailItem[] = [
  { path: '/', title: 'Home', icon: 'home' },
  { path: '/inbox', title: 'Inbox', icon: 'inbox' },
  { path: '/squad', title: 'Squad', icon: 'squad' },
  { path: '/tactics', title: 'Tactics', icon: 'tactics', child: true },
  { path: '/dressing-room', title: 'Dressing room', icon: 'squad', child: true },
  { path: '/development', title: 'Development', icon: 'development', child: true },
  { path: '/transfers', title: 'Transfers', icon: 'transfers' },
  { path: '/calendar', title: 'Calendar', icon: 'calendar' },
  { path: '/fixtures', title: 'Fixtures', icon: 'fixtures', child: true },
  { path: '/competition', title: 'Competition', icon: 'competition' },
  { path: '/world', title: 'World', icon: 'world' },
  { path: '/country', title: 'Country', icon: 'country', child: true },
  { path: '/club', title: 'Board & Club', icon: 'club' },
  { path: '/manager', title: 'Manager', icon: 'manager' },
  { path: '/jobs', title: 'Jobs', icon: 'jobs' },
];

/**
 * The same screens as the pad walks them with LB / RB, in the rail's own order, so stepping
 * through them goes down the sidebar rather than somewhere else.
 */
export const CAREER_SECTIONS: Section[] = CAREER_RAIL.map(r => ({ path: r.path, title: r.title }));
