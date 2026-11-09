import { provideHttpClient } from '@angular/common/http';
import { ApplicationConfig, provideBrowserGlobalErrorListeners } from '@angular/core';
import { provideNativeDateAdapter } from '@angular/material/core';
import { MAT_FORM_FIELD_DEFAULT_OPTIONS } from '@angular/material/form-field';
import { provideRouter, withComponentInputBinding, withNavigationErrorHandler } from '@angular/router';
import { routes } from './app.routes';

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
    provideNativeDateAdapter(),
    { provide: MAT_FORM_FIELD_DEFAULT_OPTIONS, useValue: { appearance: 'outline' } },
  ],
};
