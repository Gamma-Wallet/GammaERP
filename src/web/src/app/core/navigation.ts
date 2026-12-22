// The redesigned navigation (2026-12-22): the modules (the menu's top folders), the side menu of one module as rows, every place the search
// can jump to, the user's favourites (kept on the server) and the pages they opened last (kept in this browser only).

import { HttpClient } from '@angular/common/http';
import { Injectable, computed, effect, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { MenuNode, itemAt, itemsOf, routeOf } from './menu';
import { SessionService } from './session';

/** A row of a module's side menu: a section heading, an item, a document type, or the "more types" switch of a long category. */
export interface SideRow {
  kind: 'head' | 'item' | 'type' | 'more';
  key: string;
  label: string;
  /** How far in it sits: 0 for the module's own items and headings. */
  depth: number;
  icon?: string | null;
  route?: string | null;
  queryParams?: Record<string, string> | null;
  code?: string | null;
  /** The category of a "more" row, and how many types it holds back. */
  folder?: string;
  hidden?: number;
}

/** A place the search can open: a screen, one document type's list, or a new document of a type. */
export interface Destination {
  key: string;
  label: string;
  /** Where it sits: the module and the folders, joined by " › ". */
  path: string;
  icon: string | null;
  route: string;
  queryParams?: Record<string, string> | null;
  code?: string | null;
  action?: boolean;
}

/** How many document types a category shows before "More types". */
export const SHOWN_TYPES = 7;

/** The top folder holding a node, or the node itself when it is at the top. */
export function moduleOf(menu: readonly MenuNode[], node: MenuNode | null): MenuNode | null {
  if (!node) {
    return null;
  }
  const holds = (folder: MenuNode): boolean => folder.children.some(c => c.id === node.id || holds(c));
  return menu.find(top => top.id === node.id || holds(top)) ?? null;
}

/** The rows of one module's side menu: its folders become headings, a category's types are listed under it (the first seven, then "More types"). */
export function sideRows(module: MenuNode | null, opened: ReadonlySet<string>): SideRow[] {
  if (!module) {
    return [];
  }
  if (module.isElement) {
    return [{ kind: 'item', key: module.id, label: module.name ?? '', depth: 0, icon: module.icon, route: routeOf(module) }];
  }
  const rows: SideRow[] = [];
  const walk = (nodes: readonly MenuNode[], depth: number) => {
    for (const node of nodes) {
      if (node.isElement && node.documentTypes.length > 1) {
        const route = routeOf(node);
        rows.push({ kind: 'head', key: `h${node.id}`, label: node.name ?? '', depth, icon: node.icon, route });
        rows.push({ kind: 'type', key: `${node.id}-all`, label: 'All', depth: depth + 1, route });
        const open = opened.has(node.id);
        const types = open ? node.documentTypes : node.documentTypes.slice(0, SHOWN_TYPES);
        for (const type of types) {
          rows.push({ kind: 'type', key: `${node.id}-${type.id}`, label: type.name ?? type.code ?? '', depth: depth + 1, route, queryParams: { type: type.id }, code: type.code });
        }
        if (node.documentTypes.length > SHOWN_TYPES) {
          rows.push({ kind: 'more', key: `${node.id}-more`, label: '', depth: depth + 1, folder: node.id, hidden: open ? 0 : node.documentTypes.length - SHOWN_TYPES });
        }
      } else if (node.isElement) {
        rows.push({ kind: 'item', key: node.id, label: node.name ?? '', depth, icon: node.icon, route: routeOf(node) });
      } else if (node.children.length) {
        rows.push({ kind: 'head', key: `h${node.id}`, label: node.name ?? '', depth, icon: node.icon });
        walk(node.children, depth + 1);
      }
    }
  };
  walk(module.children, 0);
  return rows;
}

/** Every screen and document type of the menu, and a "New …" action per type, for the search. */
export function destinations(menu: readonly MenuNode[], newLabel: (type: string) => string): Destination[] {
  const found: Destination[] = [];
  const walk = (nodes: readonly MenuNode[], path: string[], icon: string | null) => {
    for (const node of nodes) {
      const here = [...path, node.name ?? ''];
      const nodeIcon = node.icon ?? icon;
      if (node.isElement) {
        const route = routeOf(node);
        if (!route) {
          continue;
        }
        found.push({ key: node.id, label: node.name ?? '', path: path.join(' › '), icon: nodeIcon, route });
        for (const type of node.documentTypes) {
          const name = type.name ?? type.code ?? '';
          if (node.documentTypes.length > 1) {
            found.push({ key: `${node.id}-${type.id}`, label: name, path: here.join(' › '), icon: nodeIcon, route, queryParams: { type: type.id }, code: type.code });
          }
          if (node.documentCategoryId) {
            found.push({ key: `${node.id}-${type.id}-new`, label: newLabel(name), path: here.join(' › '), icon: 'plus', route: `${route}/new/${type.id}`, code: type.code, action: true });
          }
        }
      } else {
        walk(node.children, here, nodeIcon);
      }
    }
  };
  walk(menu, [], null);
  return found;
}

/** True when every letter of the query appears in the text in order (case and accents ignored): "sinv" finds "Sales invoice". */
export function fuzzy(text: string, query: string): boolean {
  const plain = (s: string) => s.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase();
  const t = plain(text);
  const q = plain(query).replace(/\s+/g, '');
  let i = 0;
  for (const c of t) {
    if (c === q[i]) {
      i++;
    }
    if (i === q.length) {
      return true;
    }
  }
  return q.length === 0;
}

/** How well a destination matches: a name starting with the query first, then one containing it, then a scattered match. */
export function score(d: Destination, query: string): number {
  const q = query.trim().toLowerCase();
  const name = d.label.toLowerCase();
  if (!q) return 0;
  if (name.startsWith(q) || (d.code ?? '').toLowerCase() === q) return 3;
  if (name.includes(q) || (d.code ?? '').toLowerCase().includes(q)) return 2;
  return fuzzy(`${d.label} ${d.code ?? ''} ${d.path}`, q) ? 1 : -1;
}

export interface Favourite {
  id: string;
  route: string;
  title: string;
  sortOrder: number;
}

/** The signed-in user's favourites in the company they work in, kept on the server. */
@Injectable({ providedIn: 'root' })
export class FavouriteStore {
  private readonly http = inject(HttpClient);
  private readonly session = inject(SessionService);
  readonly list = signal<Favourite[]>([]);
  readonly routes = computed(() => new Set(this.list().map(f => f.route)));
  private company: string | null = null;

  constructor() {
    // Read again when the company changes; a cost centre of the same company keeps them.
    effect(() => {
      const company = this.session.place()?.companyId ?? null;
      if (company && company !== this.company) {
        this.company = company;
        void this.load();
      }
    });
  }

  async load(): Promise<void> {
    try {
      this.list.set(await firstValueFrom(this.http.get<Favourite[]>('/api/v1/account/favourites')));
    } catch {
      this.list.set([]);
    }
  }

  async toggle(route: string, title: string): Promise<void> {
    const found = this.list().find(f => f.route === route);
    if (found) {
      await firstValueFrom(this.http.delete(`/api/v1/account/favourites/${found.id}`));
      this.list.update(list => list.filter(f => f.id !== found.id));
    } else {
      const made = await firstValueFrom(this.http.post<Favourite>('/api/v1/account/favourites', { route, title }));
      this.list.update(list => [...list.filter(f => f.id !== made.id), made]);
    }
  }
}

export interface RecentPage {
  route: string;
  title: string;
}

const RECENT = 'gamma-erp.recent';
const RECENT_MAX = 8;

/** The menu pages the user opened last, newest first: kept in this browser only, per user and company, so opening a page never writes data. */
@Injectable({ providedIn: 'root' })
export class RecentPages {
  private readonly session = inject(SessionService);
  private readonly key = computed(() => `${RECENT}.${this.session.me()?.id ?? ''}.${this.session.place()?.companyId ?? ''}`);
  readonly list = computed(() => {
    this.version();
    try {
      return JSON.parse(localStorage.getItem(this.key()) ?? '[]') as RecentPage[];
    } catch {
      return [];
    }
  });
  private readonly version = signal(0);

  /** Notes the page shown when it is a menu item. */
  visit(menu: readonly MenuNode[], url: string): void {
    const item = itemAt(menu, url);
    if (!item?.name) {
      return;
    }
    const route = url.split('#')[0];
    const typeId = new URLSearchParams(route.split('?')[1] ?? '').get('type');
    const type = typeId ? item.documentTypes.find(t => t.id === typeId) : undefined;
    const page: RecentPage = { route, title: type ? `${item.name} › ${type.name ?? type.code}` : item.name };
    if (this.list()[0]?.route === page.route) {
      return;
    }
    try {
      localStorage.setItem(this.key(), JSON.stringify([page, ...this.list().filter(p => p.route !== page.route)].slice(0, RECENT_MAX)));
      this.version.update(v => v + 1);
    } catch {
      // Remembering is a convenience only.
    }
  }
}

export { itemsOf };
