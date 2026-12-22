import { DateInput } from '../../ui/date-input';
import { ListTools } from '../../ui/list-tools';
import { SavedViews } from '../../ui/saved-views';
import { Dialogs } from '../../ui/dialog';
import { Toasts } from '../../ui/toast';
import { Latest } from '../../core/latest';
import { TranslatePipe } from '../../core/t.pipe';
import { inSentence, t } from '../../core/i18n';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { ActivatedRoute, NavigationEnd, ParamMap, Router } from '@angular/router';
import { filter, map } from 'rxjs';
import { DocumentApi, DocumentFilter, DocumentListItem } from '../../core/documents';
import { save } from '../../core/operations';
import { ElementType, EntityApi, errorsOf } from '../../core/entities';
import { itemAt } from '../../core/menu';
import { SessionService } from '../../core/session';
import { Chip, Chips } from '../../ui/chips';
import { Button, Field, Input } from '../../ui/controls';
import { textIn } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { Select, SelectOption } from '../../ui/select';
import { Status } from '../../ui/status';
import { CellTemplate, Column, Sort, Table } from '../../ui/table';
import { textOf } from '../../ui/events';

/** The list's columns by the API's sort keys (DocumentQuery.SortColumns); the others are not sortable. */
export const SORT_KEYS: Record<string, string> = { code: 'code', postingDate: 'postingDate', fromName: 'from', toName: 'to', externalNumber: 'externalNumber', total: 'total' };

/** The API's sort for a column sort of the list: by its key, or the newest first. */
export function apiSort(sort: Sort | null): { sort: string | null; descending: boolean } {
  return sort && SORT_KEYS[sort.key] ? { sort: SORT_KEYS[sort.key], descending: sort.direction === 'desc' } : { sort: null, descending: false };
}

type Posted = 'draft' | 'posted';

/** The address's names for the list's filters (kept short: they show in the address and in saved views). */
const PARAMS: Record<string, keyof DocumentFilter> = {
  type: 'type', search: 'search', code: 'code', from: 'from', to: 'to', ext: 'externalNumber', pf: 'postedFrom', pt: 'postedTo',
  df: 'datedFrom', dt: 'datedTo', tf: 'totalFrom', tt: 'totalTo', by: 'createdBy', sort: 'sort',
};
const BY_FIELD = Object.fromEntries(Object.entries(PARAMS).map(([k, v]) => [v, k])) as Record<string, string>;
export const PAGE_SIZE = 50;

/** The list's filter as the address holds it (the 2026-12-22 redesign: Back keeps the list, a list can be shared or saved as a view). */
export function filterOf(params: ParamMap): DocumentFilter {
  const filter: DocumentFilter = { page: Math.max(1, Number(params.get('page')) || 1), pageSize: PAGE_SIZE };
  for (const [name, field] of Object.entries(PARAMS)) {
    const value = params.get(name);
    if (value) {
      (filter as unknown as Record<string, unknown>)[field] = value;
    }
  }
  const posted = params.get('posted');
  if (posted === 'true' || posted === 'false') {
    filter.posted = posted === 'true';
  }
  if (params.get('desc') === '1') {
    filter.descending = true;
  }
  return filter;
}

/** The address's query for a change of the filter: empty values leave the address. */
export function paramsOf(change: Partial<DocumentFilter>): Record<string, string | null> {
  const params: Record<string, string | null> = {};
  for (const [field, value] of Object.entries(change)) {
    const name = field === 'posted' ? 'posted' : field === 'descending' ? 'desc' : field === 'page' ? 'page' : BY_FIELD[field];
    if (!name) {
      continue;
    }
    if (field === 'descending') {
      params[name] = value ? '1' : null;
    } else if (field === 'page') {
      params[name] = Number(value) > 1 ? String(value) : null;
    } else {
      params[name] = value === null || value === undefined || value === '' ? null : String(value);
    }
  }
  return params;
}

/**
 * The documents of a category: its types as chips, filters on the columns, the API's sort and pages,
 * and a new document of one of the types the user was given.
 */
@Component({
  selector: 'app-document-list',
  imports: [DateInput, TranslatePipe, Button, CdkMenu, CdkMenuItem, CdkMenuTrigger, CellTemplate, Chips, Field, Icon, Input, ListTools, SavedViews, Select, Status, Table],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head">
      <h1>{{ title() }}</h1>
      <span class="spacer"></span>
      <ui-saved-views [list]="listPath()" [query]="viewQuery()" [allLabel]="'All' | t" />
      <button uiButton variant="quiet" [disabled]="!lastQuery()" (click)="excel()"><ui-icon name="file-text" />{{ 'Excel' | t }}</button>
      @if (types().length === 1) {
        <button uiButton variant="primary" (click)="create(types()[0])"><ui-icon name="plus" />{{ 'New {0}' | t: (nameOf(types()[0])) }}</button>
      } @else if (types().length > 1) {
        <button uiButton variant="primary" [cdkMenuTriggerFor]="newMenu"><ui-icon name="plus" />{{ 'New' | t }}<ui-icon name="chevron-down" [size]="14" /></button>
        <ng-template #newMenu>
          <div class="menu-panel" cdkMenu>
            @for (t of types(); track t.id) {
              <button class="menu-item" cdkMenuItem (cdkMenuItemTriggered)="create(t)"><span class="code">{{ t.code }}</span>{{ nameOf(t) }}</button>
            }
          </div>
        </ng-template>
      }
    </div>

    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }

    <div class="filters">
      @if (typeChips().length > 6) {
        <!-- Many types: one choice instead of a row of chips that wraps. -->
        <ui-field class="type-pick" [label]="'Type' | t">
          <ui-select [options]="typeOptions()" [searchable]="true" [value]="typeFilter()[0] ?? null" (valueChange)="chooseType($event ? [$event] : [])" />
        </ui-field>
      } @else if (typeChips().length > 1) {
        <ui-chips [chips]="typeChips()" [multiple]="false" [showAll]="true" [chosen]="typeFilter()" (chosenChange)="chooseType($event)" [ariaLabel]="'Type' | t" />
      }
      <ui-chips [chips]="postedChips" [multiple]="false" [showAll]="true" [chosen]="postedFilter()" (chosenChange)="choosePosted($event)" [ariaLabel]="'State' | t" />
      <button uiButton variant="quiet" size="small" [attr.aria-expanded]="more()" (click)="toggleMore()"><ui-icon name="filter" [size]="15" />{{ more() ? ('Fewer filters' | t) : moreLabel() }}</button>
      <span class="spacer"></span>
      <ui-list-tools [columns]="columns" [groupKeys]="groupKeys" [groupBy]="groupBy()" [hidden]="hidden()" (groupByChange)="setView({ group: $event })"
        (hiddenChange)="setView({ hide: $event.join(',') || null })" />
    </div>
    <div class="filters fields">
      <ui-field [label]="'Search' | t"><input uiInput type="search" [placeholder]="'Number or name' | t" [value]="query().search ?? ''" (input)="typed({ search: textOf($event) })" /></ui-field>
      <ui-field [label]="'From (party)' | t"><input uiInput [value]="query().from ?? ''" (input)="typed({ from: textOf($event) })" /></ui-field>
      <ui-field [label]="'To (party)' | t"><input uiInput [value]="query().to ?? ''" (input)="typed({ to: textOf($event) })" /></ui-field>
      <ui-field [label]="'Posting date from' | t"><ui-date [value]="query().postedFrom ?? ''" (valueChange)="set({ postedFrom: $event })" /></ui-field>
      <ui-field [label]="'Posting date to' | t"><ui-date [value]="query().postedTo ?? ''" (valueChange)="set({ postedTo: $event })" /></ui-field>
    </div>
    <div class="filters fields" [style.display]="more() ? null : 'none'">
      <ui-field [label]="'Number' | t"><input uiInput [value]="query().code ?? ''" (input)="typed({ code: textOf($event) })" /></ui-field>
      <ui-field [label]="'Their number' | t"><input uiInput [value]="query().externalNumber ?? ''" (input)="typed({ externalNumber: textOf($event) })" /></ui-field>
      <ui-field [label]="'Dated from' | t"><ui-date [value]="query().datedFrom ?? ''" (valueChange)="set({ datedFrom: $event })" /></ui-field>
      <ui-field [label]="'Dated to' | t"><ui-date [value]="query().datedTo ?? ''" (valueChange)="set({ datedTo: $event })" /></ui-field>
      <ui-field [label]="'Total from' | t"><input uiInput type="number" [value]="query().totalFrom ?? ''" (input)="typed({ totalFrom: textOf($event) })" /></ui-field>
      <ui-field [label]="'Total to' | t"><input uiInput type="number" [value]="query().totalTo ?? ''" (input)="typed({ totalTo: textOf($event) })" /></ui-field>
      <ui-field [label]="'Written by' | t"><ui-select [options]="users()" [searchable]="true" [value]="query().createdBy ?? null" (valueChange)="set({ createdBy: $event })" /></ui-field>
    </div>

    @if (chosen().length) {
      <!-- What can be done with several documents at once: print them, post the drafts among them. -->
      <div class="selbar" role="region" [attr.aria-label]="'Selected documents' | t">
        <strong>{{ '{0} selected' | t: chosen().length }}</strong>
        <span class="spacer"></span>
        <button uiButton size="small" [disabled]="busy()" (click)="printChosen()"><ui-icon name="printer" [size]="14" />{{ 'Print' | t }}</button>
        @if (chosenDrafts().length) {
          <button uiButton size="small" variant="primary" [disabled]="busy()" (click)="postChosen()"><ui-icon name="check" [size]="14" />{{ 'Post {0} drafts' | t: chosenDrafts().length }}</button>
        }
        <button uiButton size="small" variant="quiet" (click)="chosen.set([])"><ui-icon name="close" [size]="14" />{{ 'Clear the selection' | t }}</button>
      </div>
    }
    <ui-table class="table" [columns]="columns" [rows]="rows()" [total]="total()" [page]="query().page" (pageChange)="set({ page: $event }, false)"
      [selectable]="true" [(selected)]="chosen" [hidden]="hidden()" [groupBy]="groupBy()"
      [pageSize]="query().pageSize" [sortLocally]="false" [sort]="sort()" (sortChange)="sortBy($event)" [loading]="loading()" [ariaLabel]="title()"
      [emptyText]="emptyText()" [emptyAction]="emptyAction()" [emptyActionVariant]="filtered() ? 'default' : 'primary'" (emptyActionClick)="emptyStep()"
      [rowLink]="linkOf" (rowClick)="open($event)">
      <ng-template uiCell="state" let-row>
        @if ($any(row).reversedDocumentCode) {
          <ui-status kind="good">{{ 'Reversal of {0}' | t: ($any(row).reversedDocumentCode) }}</ui-status>
        } @else if ($any(row).posted) {
          <ui-status kind="good">{{ 'Posted' | t }}</ui-status>
        } @else {
          <ui-status kind="info">{{ 'Draft' | t }}</ui-status>
        }
      </ng-template>
    </ui-table>
  `,
  styles: `
    :host { display: flex; flex-direction: column; gap: var(--space-3); height: 100%; min-height: 0; padding: var(--space-5) var(--space-6); }
    .head { display: flex; flex-wrap: wrap; align-items: center; gap: var(--space-3); }
    .spacer { flex: 1; }
    .selbar { display: flex; flex-wrap: wrap; align-items: center; gap: var(--space-2); padding: var(--space-2) var(--space-3); border: 1px solid var(--line);
      border-radius: var(--radius); background: var(--chosen, var(--surface-2)); }
    h1 { font-size: var(--title-l); }
    .message { display: flex; align-items: center; gap: var(--space-2); margin: 0; padding: var(--space-3); border-radius: var(--radius);
      background: var(--critical-bg); color: var(--critical); }
    .filters { display: flex; flex-wrap: wrap; align-items: center; gap: var(--space-3); }
    .filters.fields { align-items: flex-end; }
    ui-chips + ui-chips { margin-left: var(--space-3); }
    .fields ui-field { width: 180px; }
    .type-pick { width: 280px; }
    .table { flex: 1; }
    .code { min-width: 48px; color: var(--muted); font-size: var(--text-s); }
  `,
})
export class DocumentList {
  protected readonly textOf = textOf;
  private readonly api = inject(DocumentApi);
  private readonly entities = inject(EntityApi);
  private readonly session = inject(SessionService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);
  private readonly dialogs = inject(Dialogs);
  private readonly toasts = inject(Toasts);

  /** The category's id (documents/:category). */
  readonly category = input.required<string>();
  /** The document type the menu's tree opened (query parameter type): the list shows only it. */
  readonly type = input<string>();
  protected readonly users = signal<SelectOption[]>([]);

  private readonly url = toSignal(this.router.events.pipe(filter(e => e instanceof NavigationEnd), map(() => this.router.url)), {
    initialValue: this.router.url,
  });
  protected readonly title = computed(() => itemAt(this.session.menu(), this.url())?.name ?? 'Documents');

  /** Everything the list shows is read from its address: filters, sort, page, grouping and hidden columns (the 2026-12-22 redesign). */
  private readonly params = toSignal(this.route.queryParamMap, { initialValue: this.route.snapshot.queryParamMap });
  protected readonly query = computed(() => filterOf(this.params()));
  protected readonly sort = computed<Sort | null>(() => {
    const q = this.query();
    const key = q.sort ? Object.entries(SORT_KEYS).find(([, v]) => v === q.sort)?.[0] : null;
    return key ? { key, direction: q.descending ? 'desc' : 'asc' } : null;
  });
  protected readonly typeFilter = computed(() => (this.query().type ? [this.query().type!] : []));
  protected readonly postedFilter = computed<Posted[]>(() => (this.query().posted === true ? ['posted'] : this.query().posted === false ? ['draft'] : []));
  protected readonly groupBy = computed(() => this.params().get('group'));
  protected readonly hidden = computed(() => (this.params().get('hide') ?? '').split(',').filter(Boolean));
  /** The list's address without its query, and the query a saved view keeps (the page is not part of a view). */
  protected readonly listPath = computed(() => `/documents/${this.category()}`);
  protected readonly viewQuery = computed(() => {
    const params = this.params();
    const kept = new URLSearchParams();
    for (const key of params.keys.filter(k => k !== 'page').sort()) {
      kept.set(key, params.get(key) ?? '');
    }
    return kept.toString();
  });

  protected readonly more = signal(false);
  /** The closed panel says how many of its filters still apply. */
  protected readonly moreLabel = computed(() => {
    const query = this.query();
    const applied = [query.code, query.externalNumber, query.datedFrom, query.datedTo, query.totalFrom, query.totalTo, query.createdBy].filter(Boolean).length;
    return applied ? t('More filters ({0})', applied) : t('More filters');
  });

  protected readonly types = signal<ElementType[]>([]);
  protected readonly rows = signal<DocumentListItem[]>([]);
  protected readonly total = signal(0);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal<string | null>(null);
  /** The rows ticked, for the selection bar. */
  protected readonly chosen = signal<string[]>([]);
  protected readonly chosenDrafts = computed(() => this.rows().filter(r => this.chosen().includes(r.id) && !r.posted));
  protected readonly postedChips: Chip<Posted>[] = [{ value: 'draft', label: t('Drafts') }, { value: 'posted', label: t('Posted') }];
  // The type's name, with its code muted beside it and the full name on hover.
  protected readonly typeChips = computed<Chip[]>(() =>
    this.types().map(t => ({ value: t.id!, label: textIn(t.name) || (t.code ?? ''), code: t.code ?? undefined, title: textIn(t.name) || undefined })));
  protected readonly typeOptions = computed<SelectOption[]>(() => this.types().map(t => ({ value: t.id!, label: t.code ? `${t.code} · ${textIn(t.name)}` : textIn(t.name) })));
  /** Any filter beyond the menu's own type. */
  protected readonly filtered = computed(() => {
    const q = this.query();
    return [q.search, q.from, q.to, q.postedFrom, q.postedTo, q.code, q.externalNumber, q.datedFrom, q.datedTo, q.totalFrom, q.totalTo, q.createdBy]
      .some(v => v !== null && v !== undefined && v !== '') || q.posted !== undefined && q.posted !== null;
  });
  protected readonly emptyText = computed(() => (this.filtered() ? t('Nothing matches these filters.') : t('No documents yet.')));
  protected readonly emptyAction = computed(() => {
    if (this.filtered()) {
      return t('Clear filters');
    }
    const types = this.types();
    const only = types.length === 1 ? types[0] : types.find(x => x.id === this.query().type);
    return only ? t('New {0}', inSentence(this.nameOf(only))) : null;
  });
  protected readonly linkOf = (row: DocumentListItem) => ['/documents', this.category(), row.id];
  protected readonly columns: Column<DocumentListItem>[] = [
    { key: 'code', label: t('Number'), width: '120px', sortable: true },
    { key: 'postingDate', label: t('Posting date'), format: 'date', width: '120px', sortable: true },
    { key: 'fromName', label: t('From'), sortable: true },
    { key: 'toName', label: t('To'), sortable: true },
    { key: 'externalNumber', label: t('Their number'), width: '130px', sortable: true },
    { key: 'currencyCode', label: t('Currency'), width: '90px' },
    { key: 'exchangeRate', label: t('Rate'), format: 'number', decimals: 4, width: '100px' },
    { key: 'value', label: t('Net'), format: 'number', width: '120px' },
    { key: 'vat', label: t('VAT'), format: 'number', width: '110px' },
    { key: 'total', label: t('Total'), format: 'number', width: '130px', sortable: true },
    { key: 'state', label: t('State'), width: '170px', value: row => (row.reversedDocumentCode ? t('Reversal') : row.posted ? t('Posted') : t('Draft')) },
  ];
  /** The columns the rows group by: the parties, the day, the currency and the state. */
  protected readonly groupKeys = ['postingDate', 'fromName', 'toName', 'currencyCode', 'state'];

  private timer: ReturnType<typeof setTimeout> | undefined;

  constructor() {
    effect(() => {
      const category = this.category();
      untracked(() => {
        this.chosen.set([]);
        void this.loadTypes(category);
      });
    });
    effect(() => {
      const category = this.category();
      const query = this.query();
      untracked(() => void this.load(category, query));
    });
    // The further filters open by themselves when the address holds one of them.
    effect(() => {
      const q = this.query();
      if ([q.code, q.externalNumber, q.datedFrom, q.datedTo, q.totalFrom, q.totalTo, q.createdBy].some(Boolean)) {
        untracked(() => {
          this.more.set(true);
          if (!this.users().length) {
            void this.loadUsers();
          }
        });
      }
    });
  }

  private readonly typeLoads = new Latest();
  private readonly loads = new Latest();

  private async loadTypes(category: string): Promise<void> {
    const current = this.typeLoads.start();
    try {
      // The top-level types, as the menu offers them (document types do not use is_element).
      const types = (await this.api.allowedTypes(category)).filter(t => !t.idSup);
      if (current()) {
        this.types.set(types);
      }
    } catch (error) {
      if (current()) {
        this.message.set(errorsOf(error).message);
      }
    }
  }

  /** The list as last shown, for its Excel sheet. */
  protected readonly lastQuery = signal<{ category: string; query: DocumentFilter } | null>(null);

  protected async excel(): Promise<void> {
    const last = this.lastQuery();
    if (!last) {
      return;
    }
    try {
      save(await this.api.excel(last.category, last.query), `${this.title() || 'documents'}.xlsx`);
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  private async load(category: string, query: DocumentFilter): Promise<void> {
    const current = this.loads.start();
    this.lastQuery.set({ category, query });
    this.loading.set(true);
    try {
      const page = await this.api.list(category, query);
      if (!current()) {
        return;
      }
      this.rows.set(page.items);
      this.total.set(page.total);
      this.message.set(null);
    } catch (error) {
      if (current()) {
        this.message.set(errorsOf(error).message);
      }
    } finally {
      if (current()) {
        this.loading.set(false);
      }
    }
  }

  /** The further filters, and the users they choose from (read the first time they open). */
  protected toggleMore(): void {
    this.more.update(open => !open);
    if (this.more() && !this.users().length) {
      void this.loadUsers();
    }
  }

  private async loadUsers(): Promise<void> {
    try {
      const scope = (await this.entities.lookupScopes()).find(s => s.table === 'tbl_user' && !s.categoryId && !s.typeId);
      if (scope) {
        this.users.set((await this.entities.lookup(scope.id, '', 500)).items.map(o => ({ value: o.id, label: o.name || o.code || o.id })));
      }
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  /** A filter changed: it goes into the address (back to the first page, unless only the page changed); typing replaces the entry. */
  protected set(change: Partial<DocumentFilter>, firstPage = true, replace = false): void {
    const params = paramsOf({ ...change, ...(firstPage ? { page: 1 } : {}) });
    void this.router.navigate([], { relativeTo: this.route, queryParams: params, queryParamsHandling: 'merge', replaceUrl: replace });
  }

  /** The grouping and the hidden columns, also kept in the address. */
  protected setView(change: { group?: string | null; hide?: string | null }): void {
    void this.router.navigate([], { relativeTo: this.route, queryParams: change, queryParamsHandling: 'merge', replaceUrl: true });
  }

  protected typed(change: Partial<DocumentFilter>): void {
    clearTimeout(this.timer);
    this.timer = setTimeout(() => this.set(change, true, true), 300);
  }

  protected chooseType(chosen: string[]): void {
    this.set({ type: chosen.at(0) ?? null });
  }

  protected choosePosted(chosen: Posted[]): void {
    this.set({ posted: chosen[0] === 'posted' ? true : chosen[0] === 'draft' ? false : null });
  }

  protected sortBy(sort: Sort | null): void {
    const api = apiSort(sort);
    this.set({ sort: api.sort, descending: api.descending });
  }

  protected nameOf(type: ElementType): string {
    return textIn(type.name);
  }

  protected create(type: ElementType): void {
    void this.router.navigate(['/documents', this.category(), 'new', type.id]);
  }

  /** The empty list's step: clear the filters (the type the menu opened stays), or start the only type. */
  protected emptyStep(): void {
    if (this.filtered()) {
      const type = this.query().type;
      void this.router.navigate([], { relativeTo: this.route, queryParams: type ? { type } : {} });
      return;
    }
    const types = this.types();
    const only = types.length === 1 ? types[0] : types.find(x => x.id === this.query().type);
    if (only) {
      this.create(only);
    }
  }

  protected open(row: DocumentListItem): void {
    void this.router.navigate(['/documents', this.category(), row.id]);
  }

  /** The PDFs of the documents ticked, downloaded one by one. */
  protected async printChosen(): Promise<void> {
    const rows = this.rows().filter(r => this.chosen().includes(r.id));
    this.busy.set(true);
    try {
      for (const row of rows) {
        save(await this.api.pdf(row.id), `${row.code ?? row.id}.pdf`);
      }
    } catch (error) {
      this.toasts.critical(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  /** Posts the drafts ticked, one after another; one that is refused stops nothing, and the message says which. */
  protected async postChosen(): Promise<void> {
    const drafts = this.chosenDrafts();
    const yes = await this.dialogs.confirm({
      title: t('Post {0} drafts?', drafts.length),
      message: t('Each draft is posted on its own: one that is refused stays a draft. Posting is final; a posted document is corrected by its reversal.'),
      confirmLabel: t('Post'),
    });
    if (!yes) {
      return;
    }
    this.busy.set(true);
    const refused: string[] = [];
    let posted = 0;
    for (const draft of drafts) {
      try {
        await this.api.post(draft.id);
        posted++;
      } catch (error) {
        refused.push(`${draft.code ?? ''}: ${errorsOf(error).message}`);
      }
    }
    this.busy.set(false);
    this.chosen.set([]);
    if (posted) {
      this.toasts.good(t('{0} posted.', posted));
    }
    if (refused.length) {
      this.message.set(t('Not posted: {0}', refused.join(' · ')));
    }
    void this.load(this.category(), this.query());
  }
}
