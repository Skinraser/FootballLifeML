import { Injectable, inject } from '@angular/core';
import { Api } from './api';
import { EntitySchema } from './models';

/** The entity schemas (every editable field), loaded once. */
@Injectable({ providedIn: 'root' })
export class Schemas {
  private readonly api = inject(Api);
  private all?: Promise<EntitySchema[]>;

  async get(name: string): Promise<EntitySchema> {
    this.all ??= this.api.schemas();
    const s = (await this.all).find(x => x.name === name);
    if (!s) throw new Error(`no schema '${name}'`);
    return s;
  }
}
