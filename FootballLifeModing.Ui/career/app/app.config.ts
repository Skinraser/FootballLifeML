import { provideHttpClient } from '@angular/common/http';
import { ApplicationConfig, inject, provideBrowserGlobalErrorListeners } from '@angular/core';
import { MAT_FORM_FIELD_DEFAULT_OPTIONS } from '@angular/material/form-field';
import { provideRouter, withComponentInputBinding, withNavigationErrorHandler } from '@angular/router';
import { PAD_SECTIONS } from '@ui/core/pad';
import { CAREER_SECTIONS, CLUB_SECTIONS, routes } from './app.routes';
import { CareerState } from './core/career-state';

/**
 * A section's code is loaded when you first open it, and a rebuild gives every file a new name.
 * A window left open across one is then asking for files that are gone, and every section it
 * hasn't opened yet simply does nothing when clicked. The page is stale, not broken, so it is
 * loaded again — once, in case the files really are missing.
 */
function staleBuild(e: { error: unknown }) {
  const message = e.error instanceof Error ? e.error.message : String(e.error ?? '');
  if (!/Failed to fetch dynamically imported module|error loading dynamically imported module|Importing a module script failed/i.test(message)) return;
  if (sessionStorage.getItem(RELOADED) === location.pathname) return;
  sessionStorage.setItem(RELOADED, location.pathname);
  location.reload();
}

const RELOADED = 'fl26-reloaded-for';

export const appConfig: ApplicationConfig = {
  providers: [
    provideBrowserGlobalErrorListeners(),
    provideRouter(routes, withComponentInputBinding(), withNavigationErrorHandler(staleBuild)),
    provideHttpClient(),
    { provide: MAT_FORM_FIELD_DEFAULT_OPTIONS, useValue: { appearance: 'outline' } },
    // no sections to step through until a career is started
    {
      provide: PAD_SECTIONS,
      useFactory: () => {
        const state = inject(CareerState);
        return () => {
          const info = state.info();
          if (!info?.started) return [];
          // and no club's own sections while you are between jobs, as the top bar shows them
          return info.managing === false ? CAREER_SECTIONS.filter(s => !CLUB_SECTIONS.has(s.path)) : CAREER_SECTIONS;
        };
      },
    },
  ],
};
