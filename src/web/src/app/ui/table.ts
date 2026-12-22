import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, Directive, ElementRef, TemplateRef, afterRenderEffect, computed, contentChildren, effect, inject, input, model, output, signal,
} from '@angular/core';
import { text } from '../core/text';
import { RouterLink } from '@angular/router';
import { Button, Checkbox } from './controls';
import { formatDate, formatNumber } from './format';
import { Icon } from './icon';

/** How a column shows its value: amounts with 2 decimals, quantities with the column's decimals, dates in the screens' format. */
export type ColumnFormat = 'text' | 'number' | 'date' | 'datetime';

export interface Column<T> {
  key: string;
  label: string;
  /** The value shown and sorted by; default row[key]. */
  value?: (row: T) => unknown;
  format?: ColumnFormat;
  /** Decimals for a number column (default 2). */
  decimals?: number;
  /** Numbers line up on the right by default; everything else on the left. */
  align?: 'start' | 'end' | 'center';
  /** A CSS width: "120px", "20%". */
  width?: string;
  sortable?: boolean;
}

export interface Sort {
  key: string;
  direction: 'asc' | 'desc';
}

export function cellValue<T>(row: T, column: Column<T>): unknown {
  return column.value ? column.value(row) : (row as Record<string, unknown>)[column.key];
}

export function cellText<T>(row: T, column: Column<T>): string {
  const value = cellValue(row, column);
  switch (column.format) {
    case 'number':
      return formatNumber(value as number | string | null, column.decimals ?? 2);
    case 'date':
      return formatDate(value as string | null);
    case 'datetime':
      return formatDate(value as string | null, true);
    default:
      return value === null || value === undefined ? '' : String(value);
  }
}

export function alignOf<T>(column: Column<T>): 'start' | 'end' | 'center' {
  return column.align ?? (column.format === 'number' ? 'end' : 'start');
}

const collator = new Intl.Collator('en', { numeric: true, sensitivity: 'base' });

/** The rows in the sort's order: numbers by value, texts as people read them (A2 before A10), empty values always last. */
export function sortRows<T>(rows: readonly T[], columns: readonly Column<T>[], sort: Sort | null): T[] {
  const column = sort && columns.find(c => c.key === sort.key);
  if (!sort || !column) {
    return [...rows];
  }
  const sign = sort.direction === 'asc' ? 1 : -1;
  const numeric = column.format === 'number';
  return rows
    .map((row, index) => ({ row, index, value: cellValue(row, column) }))
    .sort((a, b) => {
      const empty = (v: unknown) => v === null || v === undefined || v === '';
      if (empty(a.value) || empty(b.value)) {
        return empty(a.value) === empty(b.value) ? a.index - b.index : empty(a.value) ? 1 : -1;
      }
      const order = numeric ? Number(a.value) - Number(b.value) : collator.compare(String(a.value), String(b.value));
      return order * sign || a.index - b.index;
    })
    .map(x => x.row);
}

/** The next sort when a column's heading is clicked: ascending, then descending, then the rows' own order. */
export function nextSort(sort: Sort | null, key: string): Sort | null {
  if (sort?.key !== key) {
    return { key, direction: 'asc' };
  }
  return sort.direction === 'asc' ? { key, direction: 'desc' } : null;
}

/** What a cell template is given: its row and the cell's value. */
export interface CellContext<T> {
  $implicit: T;
  value: unknown;
}

/**
 * A cell drawn by the screen: <ng-template uiCell="amount" let-row let-value="value">…</ng-template> inside a table. Give the table's rows as
 * [uiCellOf] (<ng-template uiCell="state" [uiCellOf]="rows()" let-row>) and row is typed as one of them; without it, row is untyped.
 */
@Directive({ selector: 'ng-template[uiCell]' })
export class CellTemplate<T = any> {
  readonly key = input.required<string>({ alias: 'uiCell' });
  /** Only for the template's types: the rows the cell is drawn for. */
  readonly rowsOf = input<readonly T[] | null | undefined>(undefined, { alias: 'uiCellOf' });
  readonly template = inject<TemplateRef<CellContext<T>>>(TemplateRef);

  static ngTemplateContextGuard<T>(_dir: CellTemplate<T>, context: unknown): context is CellContext<T> {
    return true;
  }
}

const DEFAULT_ROW_ID = (row: unknown) => String((row as { id?: unknown }).id ?? '');

/** Rows under one value of the grouping column, with the sums of its number columns. */
export interface RowGroup<T> {
  key: string;
  label: string;
  rows: T[];
  sums: Record<string, string>;
}

/** The rows grouped by a column's shown text, in the order the groups first appear; number columns are summed per group. */
export function groupRows<T>(rows: readonly T[], columns: readonly Column<T>[], key: string, emptyLabel: string): RowGroup<T>[] {
  const column = columns.find(c => c.key === key);
  if (!column) {
    return [];
  }
  const groups = new Map<string, T[]>();
  for (const row of rows) {
    const text = cellText(row, column);
    const list = groups.get(text) ?? [];
    list.push(row);
    groups.set(text, list);
  }
  const numbers = columns.filter(c => c.format === 'number' && c.key !== key);
  return [...groups.entries()].map(([text, list]) => ({
    key: text,
    label: text || emptyLabel,
    rows: list,
    sums: Object.fromEntries(numbers.map(c => [c.key, formatNumber(list.reduce((sum, row) => sum + (Number(cellValue(row, c)) || 0), 0), c.decimals ?? 2)])),
  }));
}

/**
 * A dense data table. Sorting by a heading click ([(sort)]): the table sorts the rows itself, or with [sortLocally]="false" only reports the
 * sort so the API can. Paging: with [total] the rows are one page from the API and [(page)] tells it which; without, the table pages them.
 * [selectable] adds row checkboxes ([(selected)] holds the row ids); [footer] is a totals row (column key → text).
 */
@Component({
  selector: 'ui-table',
  imports: [NgTemplateOutlet, RouterLink, Button, Checkbox, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './table.html',
  styleUrl: './table.scss',
})
export class Table<T> {
  protected readonly text = text;
  protected readonly cellText = cellText;
  protected readonly alignOf = alignOf;

  readonly columns = input.required<readonly Column<T>[]>();
  readonly rows = input<readonly T[]>([]);
  readonly rowId = input<(row: T) => string>(DEFAULT_ROW_ID);
  readonly sort = model<Sort | null>(null);
  readonly sortLocally = input(true);
  readonly selectable = input(false);
  readonly selected = model<string[]>([]);
  readonly page = model(1);
  readonly pageSize = input(50);
  /** All the rows there are, when the rows given are one page from the API. */
  readonly total = input<number | null>(null);
  readonly loading = input(false);
  readonly emptyText = input<string | null>(null);
  readonly footer = input<Record<string, string | undefined> | null>(null);
  /** The row shown as current (the one open beside the list). */
  readonly activeId = input<string | null>(null);
  readonly ariaLabel = input<string | null>(null);
  readonly rowClick = output<T>();
  /** Where a row's record lives, for lists whose rows open a page of their own: the first cell becomes a real link (new tab with Ctrl+click). */
  readonly rowLink = input<((row: T) => string | unknown[]) | null>(null);
  /** The next step offered when the table is empty, e.g. "New sales invoice" or "Clear filters". */
  readonly emptyAction = input<string | null>(null);
  readonly emptyActionVariant = input<'default' | 'primary'>('default');
  readonly emptyActionClick = output<void>();
  /** Columns the user hid with the column chooser (their keys). */
  readonly hidden = input<readonly string[]>([]);
  /** A column whose values group the rows shown (the page shown, when the API pages), with a heading and sums per group. */
  readonly groupBy = input<string | null>(null);

  private readonly cells = contentChildren(CellTemplate);
  protected readonly templates = computed(() => new Map(this.cells().map(c => [c.key(), c.template])));
  protected readonly visible = computed(() => this.columns().filter(c => !this.hidden().includes(c.key)));
  protected readonly groups = computed(() => {
    const key = this.groupBy();
    return key ? groupRows(this.shownRows(), this.columns(), key, text.ui.noValue) : null;
  });

  /** Whether the table scrolls sideways and has more to the left or right: the edges fade there. */
  private readonly host = inject(ElementRef<HTMLElement>);
  protected readonly moreLeft = signal(false);
  protected readonly moreRight = signal(false);

  protected edges(): void {
    const wrap = (this.host.nativeElement as HTMLElement).querySelector('.wrap') as HTMLElement | null;
    if (!wrap) {
      return;
    }
    this.moreLeft.set(wrap.scrollLeft > 1);
    this.moreRight.set(wrap.scrollLeft + wrap.clientWidth < wrap.scrollWidth - 1);
  }

  /** Enter opens the focused row; the arrow keys move to the row above or below. */
  protected rowKey(event: KeyboardEvent, row: T): void {
    if (event.target !== event.currentTarget) {
      return;
    }
    const tr = event.currentTarget as HTMLElement;
    if (event.key === 'Enter') {
      event.preventDefault();
      this.rowClick.emit(row);
    } else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      const next = (event.key === 'ArrowDown' ? tr.nextElementSibling : tr.previousElementSibling) as HTMLElement | null;
      next?.focus();
    }
  }

  private readonly sorted = computed(() => (this.sortLocally() ? sortRows(this.rows(), this.columns(), this.sort()) : [...this.rows()]));
  protected readonly count = computed(() => this.total() ?? this.rows().length);
  protected readonly pages = computed(() => Math.max(1, Math.ceil(this.count() / this.pageSize())));
  protected readonly shownRows = computed(() => {
    if (this.total() !== null) {
      return this.sorted();
    }
    const start = (this.page() - 1) * this.pageSize();
    return this.sorted().slice(start, start + this.pageSize());
  });
  protected readonly range = computed(() => {
    const from = this.count() ? (this.page() - 1) * this.pageSize() + 1 : 0;
    return text.ui.rowsOf(from, Math.min(this.page() * this.pageSize(), this.count()), this.count());
  });
  protected readonly allChosen = computed(() => {
    const ids = this.shownRows().map(this.rowId());
    return ids.length > 0 && ids.every(id => this.selected().includes(id));
  });
  protected readonly someChosen = computed(() => !this.allChosen() && this.shownRows().some(r => this.selected().includes(this.rowId()(r))));

  constructor() {
    // The fades follow the rows and the columns shown.
    afterRenderEffect(() => {
      this.shownRows();
      this.visible();
      this.edges();
    });
    // Rows that shrink (a new filter) never leave the table on a page past the end.
    effect(() => {
      if (this.page() > this.pages()) {
        this.page.set(this.pages());
      }
    });
  }

  protected sortBy(column: Column<T>): void {
    if (!column.sortable) {
      return;
    }
    this.sort.set(nextSort(this.sort(), column.key));
    if (this.total() === null) {
      this.page.set(1);
    }
  }

  protected ariaSort(column: Column<T>): string | null {
    if (!column.sortable) {
      return null;
    }
    const sort = this.sort();
    return sort?.key === column.key ? (sort.direction === 'asc' ? 'ascending' : 'descending') : 'none';
  }

  protected isChosen(row: T): boolean {
    return this.selected().includes(this.rowId()(row));
  }

  protected choose(row: T, chosen: boolean): void {
    const id = this.rowId()(row);
    const rest = this.selected().filter(x => x !== id);
    this.selected.set(chosen ? [...rest, id] : rest);
  }

  protected chooseAll(chosen: boolean): void {
    const ids = this.shownRows().map(this.rowId());
    const rest = this.selected().filter(id => !ids.includes(id));
    this.selected.set(chosen ? [...rest, ...ids] : rest);
  }

  protected goTo(page: number): void {
    this.page.set(Math.min(Math.max(page, 1), this.pages()));
  }
}

/** One row of a tree as shown: its depth and whether it has children. */
export interface TreeLine<T> {
  row: T;
  id: string;
  depth: number;
  hasChildren: boolean;
  expanded: boolean;
}

/** The rows a tree shows: every top row, and the children of each expanded row under it, depth first. */
export function flattenTree<T>(rows: readonly T[], idOf: (row: T) => string, childrenOf: (row: T) => readonly T[] | null | undefined,
  expanded: ReadonlySet<string>, depth = 0): TreeLine<T>[] {
  const lines: TreeLine<T>[] = [];
  for (const row of rows) {
    const id = idOf(row);
    const children = childrenOf(row) ?? [];
    const open = expanded.has(id);
    lines.push({ row, id, depth, hasChildren: children.length > 0, expanded: open });
    if (open && children.length) {
      lines.push(...flattenTree(children, idOf, childrenOf, expanded, depth + 1));
    }
  }
  return lines;
}

/** The ids of every row with children: to expand a whole tree. */
export function parentIds<T>(rows: readonly T[], idOf: (row: T) => string, childrenOf: (row: T) => readonly T[] | null | undefined): string[] {
  return rows.flatMap(row => {
    const children = childrenOf(row) ?? [];
    return children.length ? [idOf(row), ...parentIds(children, idOf, childrenOf)] : [];
  });
}

const DEFAULT_CHILDREN = (row: unknown) => (row as { children?: unknown[] }).children ?? [];

/**
 * A table of a tree (a chart of accounts, categories): the first column is indented by depth with a toggle; [(expanded)] holds the open
 * rows' ids. Same columns, cell templates and footer as ui-table; it keeps the tree's own order.
 */
@Component({
  selector: 'ui-tree-table',
  imports: [NgTemplateOutlet, Button, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="wrap">
      <table role="treegrid" [attr.aria-label]="ariaLabel()">
        <thead>
          <tr>
            @for (column of columns(); track column.key) {
              <th scope="col" [style.width]="column.width" [class]="alignOf(column)">{{ column.label }}</th>
            }
          </tr>
        </thead>
        <tbody>
          @for (line of lines(); track line.id) {
            <tr [attr.aria-level]="line.depth + 1" [attr.aria-expanded]="line.hasChildren ? line.expanded : null"
              tabindex="0" [class.active]="line.id === activeId()" [class.parent]="line.hasChildren" (click)="rowClick.emit(line.row)"
              (keydown)="rowKey($event, line)">
              @for (column of columns(); track column.key; let first = $first) {
                <td [class]="alignOf(column)">
                  @if (first) {
                    <span class="tree-cell" [style.padding-left.px]="line.depth * 20">
                      @if (line.hasChildren) {
                        <button type="button" class="toggle" [attr.aria-label]="line.expanded ? text.ui.collapse : text.ui.expand"
                          (click)="$event.stopPropagation(); toggle(line.id)">
                          <ui-icon [name]="line.expanded ? 'chevron-down' : 'chevron-right'" [size]="14" />
                        </button>
                      } @else if (hasTree()) {
                        <span class="toggle-space"></span>
                      }
                      <ng-container *ngTemplateOutlet="cell; context: { line, column }" />
                    </span>
                  } @else {
                    <ng-container *ngTemplateOutlet="cell; context: { line, column }" />
                  }
                </td>
              }
            </tr>
          } @empty {
            <tr>
              <td class="empty" [attr.colspan]="columns().length">
                @if (loading()) {
                  {{ text.ui.loading }}
                } @else {
                  <p class="empty-text">{{ emptyText() ?? text.ui.noRows }}</p>
                  @if (emptyAction(); as action) {
                    <button uiButton size="small" (click)="emptyActionClick.emit()">{{ action }}</button>
                  }
                }
              </td>
            </tr>
          }
        </tbody>
        @if (footer(); as footer) {
          <tfoot>
            <tr>
              @for (column of columns(); track column.key) { <td [class]="alignOf(column)">{{ footer[column.key] ?? '' }}</td> }
            </tr>
          </tfoot>
        }
      </table>
    </div>
    <ng-template #cell let-line="line" let-column="column">
      @if (templates().get(column.key); as template) {
        <ng-container *ngTemplateOutlet="template; context: { $implicit: line.row, value: cellText(line.row, column) }" />
      } @else {
        {{ cellText(line.row, column) }}
      }
    </ng-template>
  `,
  styleUrl: './table.scss',
})
export class TreeTable<T> {
  /** Enter opens the focused row, the arrows move up and down; right and left open and close a branch. */
  protected rowKey(event: KeyboardEvent, line: { row: T; id: string; hasChildren: boolean; expanded: boolean }): void {
    if (event.target !== event.currentTarget) {
      return;
    }
    const tr = event.currentTarget as HTMLElement;
    if (event.key === 'Enter') {
      event.preventDefault();
      this.rowClick.emit(line.row);
    } else if (event.key === 'ArrowDown' || event.key === 'ArrowUp') {
      event.preventDefault();
      ((event.key === 'ArrowDown' ? tr.nextElementSibling : tr.previousElementSibling) as HTMLElement | null)?.focus();
    } else if ((event.key === 'ArrowRight' && line.hasChildren && !line.expanded) || (event.key === 'ArrowLeft' && line.expanded)) {
      event.preventDefault();
      this.toggle(line.id);
    }
  }

  protected readonly text = text;
  protected readonly cellText = cellText;
  protected readonly alignOf = alignOf;

  readonly columns = input.required<readonly Column<T>[]>();
  readonly rows = input<readonly T[]>([]);
  readonly rowId = input<(row: T) => string>(DEFAULT_ROW_ID);
  readonly childrenOf = input<(row: T) => readonly T[] | null | undefined>(DEFAULT_CHILDREN as (row: T) => readonly T[]);
  readonly expanded = model<string[]>([]);
  readonly loading = input(false);
  readonly emptyText = input<string | null>(null);
  readonly emptyAction = input<string | null>(null);
  readonly emptyActionClick = output<void>();
  readonly footer = input<Record<string, string | undefined> | null>(null);
  readonly activeId = input<string | null>(null);
  readonly ariaLabel = input<string | null>(null);
  readonly rowClick = output<T>();

  private readonly cells = contentChildren(CellTemplate);
  protected readonly templates = computed(() => new Map(this.cells().map(c => [c.key(), c.template])));
  protected readonly lines = computed(() => flattenTree(this.rows(), this.rowId(), this.childrenOf(), new Set(this.expanded())));
  /** Whether any row has children: a flat list keeps no indent for a toggle. */
  protected readonly hasTree = computed(() => this.rows().some(row => (this.childrenOf()(row)?.length ?? 0) > 0));

  protected toggle(id: string): void {
    const open = this.expanded();
    this.expanded.set(open.includes(id) ? open.filter(x => x !== id) : [...open, id]);
  }

  /** Opens every row, or closes them all. */
  expandAll(open: boolean): void {
    this.expanded.set(open ? parentIds(this.rows(), this.rowId(), this.childrenOf()) : []);
  }
}
