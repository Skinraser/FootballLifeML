import { HttpClient, HttpErrorResponse, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import {
  PublishState,
  AdditionsPlan, AdditionsRow, KitCopyReport, KitReport, BodyCheck, BodyData, BodyRow, BodyStructure, ClubItem, CompetitionItem, CountryData, CountryRow, CountryStructure, DatabaseInfo, EditLogItem, EntitySchema,
  ImportIssue, ImportState, NationItem, PlayerItem, RecordData, RefOption, StructureCatalog, Value,
} from './models';

/**
 * The .NET API (FootballLifeModing.Api). Every call returns a promise; a 400 from the API
 * carries a sentence for the user, which comes back as the Error's message.
 */
@Injectable({ providedIn: 'root' })
export class Api {
  private readonly http = inject(HttpClient);

  private async call<T>(request: () => import('rxjs').Observable<T>): Promise<T> {
    try {
      return await firstValueFrom(request());
    } catch (e) {
      if (e instanceof HttpErrorResponse) throw new Error(e.error?.error ?? `${e.status} ${e.statusText}`);
      throw e;
    }
  }

  private get<T>(url: string, params: Record<string, string | number | boolean | null | undefined> = {}): Promise<T> {
    let p = new HttpParams();
    for (const [k, v] of Object.entries(params)) if (v !== null && v !== undefined && v !== '') p = p.set(k, String(v));
    return this.call(() => this.http.get<T>(`/api${url}`, { params: p }));
  }

  private post<T>(url: string, body: unknown = {}): Promise<T> {
    return this.call(() => this.http.post<T>(`/api${url}`, body));
  }

  private put<T>(url: string, body: unknown): Promise<T> {
    return this.call(() => this.http.put<T>(`/api${url}`, body));
  }

  // database
  database = () => this.get<DatabaseInfo>('/database');
  issues = (kind: string) => this.get<ImportIssue[]>('/issues', { kind });
  startImport = (folder: string, countryBin: string | null) => this.post<void>('/import', { folder, countryBin });
  importState = () => this.get<ImportState>('/import');
  snapshot = () => this.post<{ file: string }>('/snapshot');
  publishWorld = (notes: string | null, token: string | null) => this.post<void>('/world/publish', { notes, token });
  publishState = () => this.get<PublishState>('/world/publish');
  applyNations = (file: string | null) => this.post<{ changed: number }>('/nations/apply', { file });
  openDatabase = (path: string, create: boolean) => this.post<void>('/database/open', { path, create });

  // crests and flags (data/badges). The fetcher finds most of them; these two are for the clubs
  // no source in the world has a picture of, which is a few thousand of them.
  uploadBadge = (kind: string, id: number, file: File) => {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.call(() => this.http.post<{ kind: string; id: number; name: string; bytes: number }>(`/api/badges/${kind}/${id}`, form));
  };
  /** The ids of one kind that have a picture, so a list can be filtered by it. */
  badgesHave = (kind: string) => this.get<number[]>(`/badges/have/${kind}`);
  removeBadge = (kind: string, id: number) =>
    this.call(() => this.http.delete<{ kind: string; id: number; removed: boolean }>(`/api/badges/${kind}/${id}`));

  // the kit of each club: a folder of the game's kit library (the Megapack), kept in the world as club.kit_folder
  assignKits = (overwrite = false, library?: string) =>
    this.post<KitReport>(`/kits/assign?overwrite=${overwrite}${library ? `&library=${encodeURIComponent(library)}` : ''}`);

  /** Copies the game's kit library (Mod Studio's Megapack) into the world data, so kits can be assigned without the game. */
  extractKits = (library?: string) => this.post<KitCopyReport>(`/kits/extract${library ? `?library=${encodeURIComponent(library)}` : ''}`);

  // lists and records
  schemas = () => this.get<EntitySchema[]>('/schemas');
  nations = (text?: string) => this.get<NationItem[]>('/nations', { text });
  competitions = (nationId?: number | null, text?: string) => this.get<CompetitionItem[]>('/competitions', { nationId, text });
  deleteCompetitions = (ids: number[]) => this.post<{ leagues: number; clubs: number; players: number; snapshot: string }>('/competitions/delete', { ids });
  clubs = (q: { text?: string; nationId?: number | null; competitionId?: number | null; limit?: number }) => this.get<ClubItem[]>('/clubs', q);
  players = (q: { text?: string; nationId?: number | null; clubId?: number | null; position?: number | null; freeAgents?: boolean | null; limit?: number }) =>
    this.get<PlayerItem[]>('/players', q);
  record = (entity: string, id: number) => this.get<RecordData>(`/records/${entity}/${id}`);
  saveRecord = (entity: string, id: number, changes: Record<string, Value>) => this.put<void>(`/records/${entity}/${id}`, changes);
  refs = (entity: string, text: string) => this.get<RefOption[]>(`/refs/${entity}`, { text });
  linkReserves = () => this.post<{ linked: string[]; unmatched: string[] }>('/clubs/link-reserves');
  changes = () => this.get<EditLogItem[]>('/changes');
  undo = (id: number) => this.post<void>(`/changes/${id}/undo`);

  // structures
  catalog = () => this.get<StructureCatalog>('/structures/catalog');
  countries = () => this.get<CountryRow[]>('/structures');
  country = (gameId: number) => this.get<CountryData>(`/structures/${gameId}`);
  checkCountry = (gameId: number, s: CountryStructure) => this.post<CountryData>(`/structures/${gameId}/check`, s);
  saveCountry = (gameId: number, s: CountryStructure) => this.put<CountryData>(`/structures/${gameId}`, s);
  startCountry = (gameId: number, draft: boolean) => this.post<CountryData>(`/structures/${gameId}/start`, { draft });

  bodies = () => this.get<BodyRow[]>('/structures/bodies');
  body = (id: string) => this.get<BodyData>(`/structures/bodies/${id}`);
  checkBody = (id: string, b: BodyStructure) => this.post<BodyCheck>(`/structures/bodies/${id}/check`, b);
  saveBody = (id: string, b: BodyStructure) => this.put<BodyData>(`/structures/bodies/${id}`, b);

  // additions
  additions = () => this.get<AdditionsRow[]>('/additions');
  additionsPlan = (country: number) => this.get<AdditionsPlan>(`/additions/${country}`);
  applyAdditions = (country: number, keys: string[]) =>
    this.post<{ clubs: number; players: number; moved: number; snapshot: string; plan: AdditionsPlan }>(`/additions/${country}/apply`, { keys });
  rejectAdditions = (country: number, keys: string[]) => this.post<{ count: number; plan: AdditionsPlan }>(`/additions/${country}/reject`, { keys });
  unrejectAdditions = (country: number, keys: string[]) => this.post<{ count: number; plan: AdditionsPlan }>(`/additions/${country}/unreject`, { keys });

  padStatus = () => this.get<{ status: string }>('/pad');
}
