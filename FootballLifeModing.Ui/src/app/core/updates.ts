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

/** Where the world's update stands on this device (Api.WorldUpdateStatus). */
export interface WorldUpdateStatus {
  /** Whether this copy takes published worlds: an installed app does, the checkout that publishes them doesn't. */
  enabled: boolean;
  installed?: string;
  state: 'none' | 'checking' | 'downloading' | 'ready' | 'needs-app' | 'error';
  version?: string;
  notes?: string;
  progress: number;
  size: number;
  /** Edits made here since this world was published, which the new one replaces; null when that can't be told. */
  localEdits?: number | null;
  /** Why the last install didn't happen (the other app had the world open). */
  error?: string;
}

/** What the popup offers: the app, the world, or both. */
export interface UpdateOffer {
  app: UpdateStatus | null;
  world: WorldUpdateStatus | null;
}

/**
 * The app's updates and the world's. The desktop app looks for both on its own and downloads them
 * in the background; this asks it now and then how that is going, and once something is
 * downloaded, shows the popup that restarts into it — never while the app is busy (a day being
 * played) or another popup is open, and only once a session for what you said Later to.
 */
@Injectable({ providedIn: 'root' })
export class Updates {
  private readonly http = inject(HttpClient);
  private readonly dialog = inject(MatDialog);

  readonly app = signal<UpdateStatus | null>(null);
  readonly world = signal<WorldUpdateStatus | null>(null);
  private laterFor: string | null = null;
  private showing = false;

  /**
   * Starts asking.
   * @param busy whether the app is in the middle of something the popup mustn't cut into.
   * @param config how the app dresses its popups (the career's scrim and panel).
   */
  watch(busy: () => boolean = () => false, config: MatDialogConfig = {}) {
    const look = async () => {
      const [app, world] = await Promise.all([this.get<UpdateStatus>('/api/update'), this.get<WorldUpdateStatus>('/api/world-update')]);
      this.app.set(app);
      this.world.set(world);
      const offer: UpdateOffer = {
        app: app?.state === 'ready' ? app : null,
        // a world for a newer app comes with that app; one that is ready, on its own
        world: world?.state === 'ready' || (world?.state === 'needs-app' && app?.state === 'ready') ? world : null,
      };
      if (!offer.app && offer.world?.state !== 'ready') return;
      const key = `${offer.app?.version ?? ''}|${offer.world?.version ?? ''}`;
      if (key === this.laterFor || this.showing || busy() || document.querySelector('.cdk-overlay-pane')) return;
      await this.offer(offer, key, config);
    };
    setTimeout(look, 3000);
    setInterval(look, 30_000);
  }

  private async get<T>(url: string): Promise<T | null> {
    try {
      return await firstValueFrom(this.http.get<T>(url));
    } catch {
      return null;   // the server is restarting, or an older one without it: asked again later
    }
  }

  private async offer(offer: UpdateOffer, key: string, config: MatDialogConfig) {
    this.showing = true;
    const ref = this.dialog.open<UpdateDialog, UpdateOffer, boolean>(UpdateDialog, {
      data: offer,
      width: 'min(580px, 88vw)',
      maxHeight: '82vh',
      autoFocus: 'first-tabbable',   // honours cdkFocusInitial: A restarts
      ...config,
    });
    const restart = await firstValueFrom(ref.afterClosed());
    this.showing = false;
    if (!restart) this.laterFor = key;
  }

  /** Installs what is downloaded: the app closes and opens again with it. */
  apply() {
    return firstValueFrom(this.http.post('/api/update/apply', {}));
  }
}
