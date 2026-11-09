import { Routes } from '@angular/router';

export const routes: Routes = [
  { path: '', loadComponent: () => import('./pages/database').then(m => m.DatabasePage) },
  { path: 'nations', loadComponent: () => import('./pages/nations').then(m => m.NationsPage) },
  { path: 'leagues', loadComponent: () => import('./pages/leagues').then(m => m.LeaguesPage) },
  { path: 'clubs', loadComponent: () => import('./pages/clubs').then(m => m.ClubsPage) },
  { path: 'players', loadComponent: () => import('./pages/players').then(m => m.PlayersPage) },
  { path: 'structures', loadComponent: () => import('./pages/structures/structures').then(m => m.StructuresPage) },
  { path: 'additions', loadComponent: () => import('./pages/additions/additions').then(m => m.AdditionsPage) },
  { path: 'changes', loadComponent: () => import('./pages/changes').then(m => m.ChangesPage) },
  { path: '**', redirectTo: '' },
];

/** The page that edits a kind of record, for opening one from anywhere (/players?id=12). */
export const RECORD_PAGES: Record<string, string> = {
  nation: '/nations',
  competition: '/leagues',
  club: '/clubs',
  player: '/players',
};
