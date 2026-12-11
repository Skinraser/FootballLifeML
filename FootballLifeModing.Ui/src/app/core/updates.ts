import { HttpClient } from '@angular/common/http';
import { Injectable, inject, signal } from '@angular/core';
import { MatDialog, MatDialogConfig } from '@angular/material/dialog';
import { firstValueFrom } from 'rxjs';
import { UpdateDialog } from '../shared/update-dialog';

/** Where the app's own update stands (Api.UpdateStatus). */
export interface UpdateStatus {
  current: string;
  /** Whether this copy was installed and so can update itself; one run from Rider can't. */
  installed: boolean;
  state: 'none' | 'checking' | 'downloading' | 'ready' | 'error';
  version?: string;
  notes?: string;
  progress: number;
  error?: string;
}

/**
 * The app's updates. The desktop app looks for a new version on its own and downloads it in the
 * background; this asks it now and then how that is going, and once a version is downloaded,
 * shows the popup that restarts into it — never while the app is busy (a day being played) or
 * another popup is open, and only once a session for a version you said Later to.
 */
@Injectable({ providedIn: 'root' })
export class Updates {
  private readonly http = inject(HttpClient);
  private readonly dialog = inject(MatDialog);

  readonly status = signal<UpdateStatus | null>(null);
  private laterFor: string | null = null;
  private showing = false;

  /**
   * Starts asking.
   * @param busy whether the app is in the middle of something the popup mustn't cut into.
   * @param config how the app dresses its popups (the career's scrim and panel).
   */
  watch(busy: () => boolean = () => false, config: MatDialogConfig = {}) {
    const look = async () => {
      try {
        const s = await firstValueFrom(this.http.get<UpdateStatus>('/api/update'));
        this.status.set(s);
        if (s.state === 'ready' && s.version !== this.laterFor && !this.showing && !busy()
            && !document.querySelector('.cdk-overlay-pane')) await this.offer(s, config);
      } catch {
        // the server is restarting, or an older one without updates: ask again later
      }
    };
    setTimeout(look, 3000);
    setInterval(look, 30_000);
  }

  private async offer(s: UpdateStatus, config: MatDialogConfig) {
    this.showing = true;
    const ref = this.dialog.open<UpdateDialog, UpdateStatus, boolean>(UpdateDialog, {
      data: s,
      width: 'min(560px, 88vw)',
      maxHeight: '82vh',
      autoFocus: 'first-tabbable',   // honours cdkFocusInitial: A restarts
      ...config,
    });
    const restart = await firstValueFrom(ref.afterClosed());
    this.showing = false;
    if (!restart) this.laterFor = s.version ?? null;
  }

  /** Installs the downloaded version: the app closes and opens again on it. */
  apply() {
    return firstValueFrom(this.http.post('/api/update/apply', {}));
  }
}
