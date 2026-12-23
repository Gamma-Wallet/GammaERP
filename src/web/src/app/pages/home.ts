import { TranslatePipe } from '../core/t.pipe';
import { t } from '../core/i18n';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal, viewChild } from '@angular/core';
import { DashboardItem, chartOf, changeOf, linkOf } from './reports/dashboard';
import { thisMonth } from './reports/report-page';
import { DocumentApi, DocumentListItem } from '../core/documents';
import { Button } from '../ui/controls';
import { Dialogs } from '../ui/dialog';
import { RepeatDialog, RepeatResult } from './documents/document-dialogs';
import { HomeOperations } from './home-operations';
import { FavouriteStore } from '../core/navigation';
import { itemsOf } from '../core/menu';
import { Chart } from '../ui/chart';
import { ChartSpec } from '../ui/chart-option';
import { formatDate, formatNumber } from '../ui/format';
import { Kpi, Status } from '../ui/status';
import { CellTemplate, Column, Table } from '../ui/table';
import { Router, RouterLink } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { routeOf } from '../core/menu';
import { SessionService } from '../core/session';
import { text } from '../core/text';
import { Icon } from '../ui/icon';
import { Select, SelectOption } from '../ui/select';
import { Toasts } from '../ui/toast';
import { COUNTRY_NAMES, SetupApi, SetupCountry } from './setup/setup-parts';
import { attempt, reportPartFailed, orElse } from '../core/async';

/** A document of the user's, as the home page lists it. */
interface RecentRow extends DocumentListItem { categoryId: string }

/**
 * The first page, work first: what waits today and the operations by panel (Home page buttons, 2026-12-23), then the company's dashboard cards
 * (configured under Dashboard items, each opening its report or list), the user's last documents, their favourites and the first dashboard
 * chart. Nothing here is policy: the buttons, figures, cards and chart are the company's own rows.
 */
@Component({
  selector: 'app-home',
  imports: [TranslatePipe, RouterLink, Button, HomeOperations, CellTemplate, Chart, Icon, Kpi, Select, Status, Table],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head">
      <p class="crumb">{{ today }}@if (company()) { · {{ company() }} }</p>
      <h1>{{ greeting() }}</h1>
    </div>
    @if (groupBooks()) {
      <section class="finish">
        <div>
          <h2>{{ 'Set up the group\\'s books' | t }}</h2>
          <p>{{ 'The group works as a company of its own: its chart of accounts, document types, units and VAT, from a country\\'s starter pack. What passes between the group and its companies goes by documents. This is done once.' | t }}</p>
          @if (groupMessage()) { <p class="error" role="alert">{{ groupMessage() }}</p> }
        </div>
        <ui-select class="country" [options]="countryOptions()" [searchable]="true" [value]="groupCountry()" [placeholder]="'Country' | t" [ariaLabel]="'Country' | t"
          (valueChange)="groupCountry.set($event)" />
        <button type="button" class="button primary" [disabled]="!groupCountry() || settingUp()" (click)="setUpGroup()">
          {{ settingUp() ? ('Setting up…' | t) : ('Set up the group\\'s books' | t) }}</button>
      </section>
    }
    @if (session.me()?.isAdministrator && !finished()) {
      <section class="finish">
        <div>
          <h2>{{ 'Finish your company' | t }}</h2>
          <p>{{ 'Add its tax number, trade name, address, phone and logo: they print on every document.' | t }}</p>
        </div>
        <a class="button primary" routerLink="/entities/cost-centers">{{ 'Open the company' | t }}</a>
        <button type="button" class="button quiet" (click)="dismiss()">{{ 'Later' | t }}</button>
      </section>
    }
    <app-home-operations />
    @if (approvalsCard() || cards().length) {
      <section class="kpis" [attr.aria-label]="'Your work' | t">
        @if (approvalsCard(); as route) {
          <a class="kpi-link" [routerLink]="route"><ui-kpi [label]="'To approve' | t" [value]="waiting() === null ? '…' : n(waiting()!, 0)" [caption]="'Waiting for you' | t" /></a>
        }
        @for (item of cards(); track item.id) {
          <a class="kpi-link" [routerLink]="link(item)?.path ?? null" [queryParams]="link(item)?.params ?? null">
            @if (item.kind === 'Drafts') {
              <ui-kpi [label]="item.name ?? ''" [value]="n(item.value, 0)" [caption]="'Not posted yet' | t" />
            } @else if (item.kind === 'Balance' || item.kind === 'Overdue') {
              <ui-kpi [label]="item.name ?? ''" [value]="n(item.value)" [unit]="currency()" [caption]="'Today' | t" />
            } @else {
              <ui-kpi [label]="item.name ?? ''" [value]="n(item.value)" [unit]="currency()" [change]="change(item)" [upIsGood]="!item.negate"
                [comparedTo]="'the month before' | t" [caption]="'This month' | t" />
            }
          </a>
        }
      </section>
    }
    <div class="home-grid">
      <div class="main">
      <section class="card">
        <header class="card-h"><h2>{{ 'Your last documents' | t }}</h2></header>
        <ui-table [columns]="recentColumns" [rows]="recent()" [pageSize]="8" [loading]="recentLoading()" [rowLink]="recentLink" (rowClick)="openRecent($event)"
          [ariaLabel]="'Your last documents' | t" [emptyText]="'Documents you write show here.' | t">
          <ng-template uiCell="state" [uiCellOf]="recent()" let-row>
            @if (row.posted) { <ui-status kind="good">{{ 'Posted' | t }}</ui-status> } @else { <ui-status kind="info">{{ 'Draft' | t }}</ui-status> }
          </ng-template>
          <ng-template uiCell="repeat" [uiCellOf]="recent()" let-row>
            <button uiButton variant="quiet" [disabled]="repeating()" (click)="$event.stopPropagation(); $event.preventDefault(); repeat(row)"><ui-icon name="repeat" [size]="14" />{{ 'Repeat' | t }}</button>
          </ng-template>
        </ui-table>
      </section>
      @if (chart(); as c) { <ui-chart [title]="c.title" [spec]="c.spec" [height]="240" /> }
      </div>
      <div class="side">
        <section class="card">
          <header class="card-h"><h2>{{ 'Favourites' | t }}</h2><a routerLink="/menus">{{ 'All menus' | t }}</a></header>
          @if (favourites.list().length) {
            <ul class="favs">
              @for (f of favourites.list(); track f.id) { <li><a [routerLink]="path(f.route)" [queryParams]="params(f.route)"><ui-icon name="star" [size]="14" />{{ f.title }}</a></li> }
            </ul>
          } @else {
            <p class="muted">{{ 'Star a screen in the side menu or in All menus to keep it here.' | t }}</p>
          }
        </section>
      </div>
    </div>
  `,
  styles: `
    :host { display: block; padding: var(--space-5) var(--space-6); }
    .head { margin-bottom: var(--space-4); }
    h1 { font-size: var(--title-l); }
    .crumb { margin: 0 0 var(--space-1); color: var(--muted); font-size: var(--text-s); }
    .kpis { display: grid; grid-template-columns: repeat(auto-fit, minmax(170px, 1fr)); gap: var(--space-3); margin-bottom: var(--space-4); }
    .kpi-link { display: grid; color: inherit; text-decoration: none; }
    .home-grid { display: grid; grid-template-columns: minmax(0, 2fr) minmax(280px, 1fr); gap: var(--space-4); align-items: start; }
    .main, .side { display: grid; gap: var(--space-4); min-width: 0; }
    .card-h { display: flex; align-items: center; justify-content: space-between; gap: var(--space-2); margin-bottom: var(--space-3); }
    .card-h h2 { margin: 0; }
    .favs { display: grid; gap: var(--space-1); }
    .favs a { display: flex; align-items: center; gap: var(--space-2); color: var(--ink-2); }
    .favs ui-icon { color: var(--warning, #e0a400); }
    .muted { color: var(--muted); }
    @media (max-width: 1023px) { .home-grid { grid-template-columns: minmax(0, 1fr); } }
    .card { padding: var(--space-4) var(--space-5); border: 1px solid var(--line); border-radius: var(--radius-l); background: var(--surface); }
    h2 { display: flex; align-items: center; gap: var(--space-2); margin-bottom: var(--space-3); font-size: var(--title-s); }
    ul { display: grid; gap: var(--space-1); margin: 0; padding: 0; list-style: none; }
    .card a { color: var(--ink-2); }
    .card a:hover { color: var(--link); }
    .finish { display: flex; flex-wrap: wrap; align-items: center; gap: var(--space-3); margin-bottom: var(--space-4); padding: var(--space-4) var(--space-5);
      border: 1px solid var(--line); border-left: 4px solid var(--brand); border-radius: var(--radius-l); background: var(--surface); }
    .finish div { flex: 1; min-width: 260px; } .finish p { margin: var(--space-1) 0 0; color: var(--muted); }
    .finish .error { color: var(--critical); } .country { width: 220px; }
  `,
})
export class Home {
  protected readonly text = text;
  protected readonly session = inject(SessionService);
  /** The "finish your company" card, put away per user on this browser. */
  protected readonly finished = signal(readFinished(this.session.me()?.id));
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly setup = inject(SetupApi);
  private readonly toasts = inject(Toasts);
  /** At a group with no books of its own yet (the founder, 2026-10-31: a group behaves as a company): the card that sets them up once. */
  protected readonly groupBooks = signal(false);
  protected readonly countries = signal<SetupCountry[]>([]);
  protected readonly countryOptions = computed<SelectOption[]>(() => this.countries().map(c => ({ value: c.code, label: COUNTRY_NAMES[c.code] ?? c.code }))
    .sort((a, b) => a.label.localeCompare(b.label)));
  protected readonly groupCountry = signal<string | null>(null);

  protected readonly favourites = inject(FavouriteStore);
  private readonly operations = viewChild(HomeOperations);
  private readonly documents = inject(DocumentApi);
  private readonly dialogs = inject(Dialogs);
  protected readonly repeating = signal(false);
  protected readonly n = (value: number | null, decimals = 2) => formatNumber(value, decimals);
  protected readonly today = formatDate(new Date());
  protected readonly company = computed(() => this.session.place()?.companyName ?? this.session.place()?.name ?? null);
  protected readonly greeting = computed(() => {
    const hour = new Date().getHours();
    const name = this.session.me()?.name || this.session.me()?.username || '';
    const text = hour < 12 ? 'Good morning, {0}' : hour < 18 ? 'Good afternoon, {0}' : 'Good evening, {0}';
    return t(text, name);
  });
  private readonly screenRoute = (screen: string) => {
    const node = itemsOf(this.session.menu()).find(x => x.screen === screen);
    return node ? routeOf(node) : null;
  };
  protected readonly approvalsRoute = computed(() => this.screenRoute('approvals'));
  /** The approvals card, unless the "To do today" figures count them already. */
  protected readonly approvalsCard = computed(() => {
    const figures = this.operations()?.figures();
    return figures && !figures.includes('ToApprove') ? this.approvalsRoute() : null;
  });
  private readonly dashboardRoute = computed(() => this.screenRoute('dashboard'));
  protected readonly waiting = signal<number | null>(null);
  private readonly items = signal<DashboardItem[]>([]);
  protected readonly currency = signal<string | null>(null);
  private readonly period = thisMonth();
  protected readonly cards = computed(() => this.items().filter(i => ['Total', 'Balance', 'Drafts', 'Overdue', 'GrossProfit'].includes(i.kind ?? '')).slice(0, 5));
  protected readonly chart = computed<{ title: string; spec: ChartSpec } | null>(() => {
    const item = this.items().find(i => i.kind === 'Monthly');
    return item ? { title: item.name ?? '', spec: chartOf(item, this.currency()) } : null;
  });
  protected readonly recent = signal<RecentRow[]>([]);
  protected readonly recentLoading = signal(true);
  protected readonly recentColumns: Column<RecentRow>[] = [
    { key: 'code', label: t('Number'), width: '120px', value: row => row.code ?? t('Draft') },
    { key: 'party', label: t('Client or supplier'), value: row => row.toName ?? row.fromName ?? '' },
    { key: 'total', label: t('Total'), format: 'number', width: '120px' },
    { key: 'state', label: t('State'), width: '110px' },
    { key: 'repeat', label: '', width: '130px' },
  ];
  protected readonly recentLink = (row: RecentRow) => ['/documents', row.categoryId, row.id];
  protected readonly groupMessage = signal<string | null>(null);
  protected readonly settingUp = signal(false);

  constructor() {
    if (this.session.me()?.isAdministrator) {
      void this.checkGroupBooks();
    }
    void this.loadWork();
  }

  /** Everything the page shows, each part on its own: one the user may not see is simply left out. */
  private async loadWork(): Promise<void> {
    const categories = [...new Set(itemsOf(this.session.menu()).map(x => x.documentCategoryId).filter((c): c is string => !!c))];
    const jobs: Promise<unknown>[] = [];
    if (categories.length) {
      jobs.push(firstValueFrom(this.http.get<{ categoryId: string; document: DocumentListItem }[]>('/api/v1/documents/find',
        { params: { categories: categories.join(','), mine: 'true', limit: '8' } }))
        .then(found => this.recent.set(found.map(f => ({ ...f.document, categoryId: f.categoryId }))))
        .catch(error => (reportPartFailed(error), this.recent.set([]))).finally(() => this.recentLoading.set(false)));
    } else {
      this.recentLoading.set(false);
    }
    if (this.approvalsRoute()) {
      jobs.push(firstValueFrom(this.http.get<unknown[]>('/api/v1/approvals')).then(list => this.waiting.set(list.length)).catch(error => (reportPartFailed(error), this.waiting.set(null))));
    }
    if (this.dashboardRoute()) {
      jobs.push(firstValueFrom(this.http.get<{ currency: string | null; items: DashboardItem[] }>('/api/v1/dashboard', { params: { from: this.period.from, to: this.period.to } }))
        .then(answer => { this.items.set(answer.items); this.currency.set(answer.currency); }).catch(error => (reportPartFailed(error), this.items.set([]))));
    }
    await Promise.all(jobs);
  }

  protected link(item: DashboardItem) {
    return linkOf(item, this.period.from, this.period.to, null);
  }

  protected change(item: DashboardItem): number | null {
    return changeOf(item);
  }

  protected openRecent(row: RecentRow): void {
    void this.router.navigate(['/documents', row.categoryId, row.id]);
  }

  /** The document again on another date, as its own Repeat button does: a draft unless the user ticks "Post it straight away". */
  protected async repeat(row: RecentRow): Promise<void> {
    const chosen = await firstValueFrom(this.dialogs.open<RepeatResult, string, RepeatDialog>(RepeatDialog, row.code ?? '').closed);
    if (!chosen) {
      return;
    }
    const message = signal<string | null>(null);
    await attempt(this.repeating, message, async () => {
      const copy = await this.documents.repeat(row.id, chosen.date, chosen.post);
      this.toasts.good(t('{0} repeated as {1}.', row.code ?? '', copy.code));
      await this.router.navigate(['/documents', row.categoryId, copy.id]);
    });
    if (message()) {
      this.toasts.critical(message()!);
    }
  }

  protected path(route: string): string {
    return route.split('?')[0];
  }

  protected params(route: string): Record<string, string> | null {
    const query = route.split('?')[1];
    return query ? Object.fromEntries(new URLSearchParams(query)) : null;
  }

  private async checkGroupBooks(): Promise<void> {
    const state = await firstValueFrom(this.http.get<{ needed: boolean }>('/api/v1/group-books')).catch(orElse(null));
    if (state?.needed) {
      this.countries.set(await this.setup.countries().catch(orElse([])));
      this.groupBooks.set(true);
    }
  }

  protected async setUpGroup(): Promise<void> {
    await attempt(this.settingUp, this.groupMessage, async () => {
      const made = await firstValueFrom(this.http.post<{ rows: number }>('/api/v1/group-books', { country: this.groupCountry() }));
      this.toasts.good(t('The group\'s books are set up ({0} configuration rows).', made.rows));
      this.groupBooks.set(false);
      await this.session.loadMenu();
    });
  }

  protected dismiss(): void {
    this.finished.set(true);
    try {
      localStorage.setItem(`gamma-erp.finished.${this.session.me()?.id}`, '1');
    } catch {
      // Without storage the card comes back next time.
    }
  }
}

function readFinished(userId: string | undefined): boolean {
  try {
    return !!userId && localStorage.getItem(`gamma-erp.finished.${userId}`) === '1';
  } catch {
    return false;
  }
}
