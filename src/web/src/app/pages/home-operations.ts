import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { reportPartFailed } from '../core/async';
import { routeOf } from '../core/menu';
import { TranslatePipe } from '../core/t.pipe';
import { formatNumber } from '../ui/format';
import { Icon } from '../ui/icon';

/** Where a button leads: a screen of the menu, or with newTypeId an empty document of that type. */
export interface HomeTarget {
  screen: string | null;
  parameter: string | null;
  documentCategoryId: string | null;
  newTypeId: string | null;
  query: Record<string, string>;
}
export interface HomeTile { id: string; code: string | null; name: string | null; icon: string | null; opens: HomeTarget }
export interface HomePanel { id: string; code: string | null; name: string | null; icon: string | null; tiles: HomeTile[] }
export interface HomeToDo {
  id: string; code: string | null; name: string | null; detail: string | null; kind: string; icon: string | null; count: number; amount: number | null; opens: HomeTarget;
}

/** How many buttons a panel shows before "More". */
export const SHOWN_TILES = 8;

/** The address a button opens; a menu folder (Reports) opens All menus. */
export function targetRoute(target: HomeTarget): string {
  if (target.newTypeId) {
    return `/documents/${target.documentCategoryId}/new/${target.newTypeId}`;
  }
  return routeOf({ id: '', code: null, name: null, icon: null, documentTypes: [], children: [], isElement: true, screen: target.screen, parameter: target.parameter,
    documentCategoryId: target.documentCategoryId }) ?? '/menus';
}

/**
 * The home page's operations (the founder, 2026-12-23): what waits today, then a panel per area with the buttons the user may use. The panels, buttons and
 * figures are the company's own rows (Home page buttons); the server leaves out what the user has no right to. Pressing a button only opens a screen.
 */
@Component({
  selector: 'app-home-operations',
  imports: [Icon, RouterLink, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (toDo().length) {
      <section class="today" [attr.aria-label]="'To do today' | t">
        <h2>{{ 'To do today' | t }}</h2>
        <ul>
          @for (item of toDo(); track item.id + (item.detail ?? '')) {
            <li><a [class.late]="item.kind === 'OverdueClients' || item.kind === 'NotFiscalised'" [routerLink]="route(item.opens)" [queryParams]="queryOf(item)">
              <strong>{{ item.count }}</strong>
              <span>{{ item.name }}@if (item.detail) { <small>{{ item.detail }}</small> } @if (item.amount !== null) { <small>{{ money(item.amount) }}</small> }</span>
            </a></li>
          }
        </ul>
      </section>
    }
    @if (panels().length) {
      <section class="panels" [attr.aria-label]="'Operations' | t">
        @for (panel of panels(); track panel.id) {
          <section class="panel">
            <h2><ui-icon [name]="panel.icon" [size]="18" />{{ panel.name }}</h2>
            <ul>
              @for (tile of shownOf(panel); track tile.id) {
                <li><a [class.new]="tile.opens.newTypeId" [routerLink]="route(tile.opens)" [queryParams]="tile.opens.query">
                  <ui-icon [name]="tile.opens.newTypeId ? 'plus' : tile.icon" [size]="16" /><span>{{ tile.name }}</span></a></li>
              }
            </ul>
            @if (panel.tiles.length > limit) {
              <button type="button" class="more" [attr.aria-expanded]="opened().has(panel.id)" (click)="toggle(panel.id)">
                <ui-icon [name]="opened().has(panel.id) ? 'chevron-up' : 'chevron-down'" [size]="14" />
                {{ opened().has(panel.id) ? ('Less' | t) : ('More' | t) + ' (' + (panel.tiles.length - limit) + ')' }}</button>
            }
          </section>
        }
      </section>
    }
  `,
  styles: `
    :host { display: block; }
    ul { margin: 0; padding: 0; list-style: none; }
    h2 { display: flex; align-items: center; gap: var(--space-2); margin: 0; font-size: var(--title-s); }
    a { color: inherit; text-decoration: none; }
    .today { display: flex; flex-wrap: wrap; align-items: center; gap: var(--space-3) var(--space-4); margin-bottom: var(--space-4); padding: var(--space-3) var(--space-5);
      border: 1px solid var(--line); border-left: 4px solid var(--brand); border-radius: var(--radius-l); background: var(--surface); }
    .today ul { display: flex; flex-wrap: wrap; gap: var(--space-2); }
    .today a { display: flex; align-items: center; gap: var(--space-2); padding: var(--space-2) var(--space-3); border: 1px solid var(--line); border-radius: var(--radius-l); }
    .today a:hover { border-color: var(--brand); }
    .today strong { font-size: var(--title-s); font-variant-numeric: tabular-nums; }
    .today .late strong { color: var(--critical); }
    .today small { display: block; color: var(--muted); }
    .panels { display: grid; grid-template-columns: repeat(auto-fill, minmax(340px, 1fr)); gap: var(--space-4); margin-bottom: var(--space-4); align-items: start; }
    .panel { padding: var(--space-4); border: 1px solid var(--line); border-radius: var(--radius-l); background: var(--surface); }
    .panel h2 { margin-bottom: var(--space-3); }
    .panel h2 ui-icon { color: var(--link); }
    .panel ul { display: grid; grid-template-columns: repeat(2, minmax(0, 1fr)); gap: var(--space-2); }
    .panel li { display: grid; }
    .panel a { display: flex; align-items: center; gap: var(--space-2); min-height: 44px; padding: var(--space-2) var(--space-3); border: 1px solid var(--line);
      border-radius: var(--radius-m, 8px); color: var(--ink-2); line-height: 1.25; }
    .panel a:hover { border-color: var(--brand); color: var(--ink); }
    .panel a ui-icon { color: var(--muted); }
    .panel a.new ui-icon { color: var(--link); }
    .panel span { min-width: 0; overflow-wrap: anywhere; }
    .more { display: flex; align-items: center; gap: var(--space-1); margin-top: var(--space-2); padding: var(--space-1) 0; border: 0; background: none; color: var(--link); font: inherit; cursor: pointer; }
    @media (max-width: 420px) { .panels { grid-template-columns: minmax(0, 1fr); } }
  `,
})
export class HomeOperations {
  private readonly http = inject(HttpClient);
  protected readonly limit = SHOWN_TILES;
  protected readonly panels = signal<HomePanel[]>([]);
  protected readonly opened = signal<ReadonlySet<string>>(new Set());
  private readonly currency = signal<string | null>(null);
  protected readonly toDo = signal<HomeToDo[]>([]);
  /** The figures the user has, whatever they count: the page leaves out a card that would repeat one. */
  readonly figures = signal<readonly string[] | null>(null);

  constructor() {
    void this.load();
  }

  private async load(): Promise<void> {
    const page = firstValueFrom(this.http.get<{ panels: HomePanel[]; toDo: string[] }>('/api/v1/home'))
      .then(home => { this.panels.set(home.panels); this.figures.set(home.toDo); }).catch(error => { reportPartFailed(error); this.figures.set([]); });
    const waiting = firstValueFrom(this.http.get<{ currency: string | null; items: HomeToDo[] }>('/api/v1/home/to-do'))
      .then(list => { this.currency.set(list.currency); this.toDo.set(list.items); }).catch(reportPartFailed);
    await Promise.all([page, waiting]);
  }

  protected money(value: number): string {
    return `${formatNumber(value, 2)} ${this.currency() ?? ''}`.trim();
  }

  protected route(target: HomeTarget): string {
    return targetRoute(target);
  }

  /** A figure of drafts opens its list on the drafts. */
  protected queryOf(item: HomeToDo): Record<string, string> {
    return item.kind === 'Drafts' ? { posted: 'false', ...item.opens.query } : item.opens.query;
  }

  protected shownOf(panel: HomePanel): HomeTile[] {
    return this.opened().has(panel.id) ? panel.tiles : panel.tiles.slice(0, SHOWN_TILES);
  }

  protected toggle(id: string): void {
    this.opened.update(open => {
      const next = new Set(open);
      if (!next.delete(id)) {
        next.add(id);
      }
      return next;
    });
  }
}
