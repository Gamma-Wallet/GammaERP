import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { t } from '../../core/i18n';
import { MenuNode, routeOf } from '../../core/menu';
import { FavouriteStore } from '../../core/navigation';
import { SessionService } from '../../core/session';
import { TranslatePipe } from '../../core/t.pipe';
import { Icon } from '../../ui/icon';
import { Toasts } from '../../ui/toast';
import { textOf } from '../../ui/events';

interface Entry {
  key: string;
  label: string;
  code: string | null;
  route: string;
  queryParams: Record<string, string> | null;
  depth: number;
  /** The section above it, for the filter. */
  section: string;
}

interface Heading {
  key: string;
  label: string;
  depth: number;
}

/**
 * All menus (the 2026-12-22 redesign): the user's whole menu, every module with its folders and document types, filtered by a word; a star pins an
 * item to the favourites. The side menu shows one module; nothing is left out here.
 */
@Component({
  selector: 'app-all-menus',
  imports: [TranslatePipe, Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="page-head">
      <h1>{{ 'All menus' | t }}</h1>
      <span class="count">{{ t('{0} of {1} items', shownCount(), total()) }}</span>
    </div>
    <label class="filter">
      <ui-icon name="search" [size]="16" />
      <input type="search" [placeholder]="t('Filter {0} items, e.g. reversal, VAT', total())" [attr.aria-label]="'Filter the menus' | t"
        [value]="query()" (input)="query.set(textOf($event))" />
    </label>
    <div class="allm">
      @for (module of shown(); track module.node.id) {
        <section>
          <h2><ui-icon [name]="module.node.icon ?? 'folder'" [size]="18" />{{ module.node.name }}</h2>
          @for (row of module.rows; track row.key) {
            @if ('route' in row) {
              <div class="entry" [style.padding-left.px]="row.depth * 14">
                <button type="button" class="star" [class.on]="favourites.routes().has(address(row))" (click)="star(row)"
                  [attr.aria-pressed]="favourites.routes().has(address(row))" [attr.aria-label]="t(favourites.routes().has(address(row)) ? 'Remove {0} from favourites' : 'Add {0} to favourites', row.label)">
                  <ui-icon name="star" [size]="14" />
                </button>
                <a [routerLink]="row.route" [queryParams]="row.queryParams">{{ row.label }}</a>
                @if (row.code) { <span class="code">{{ row.code }}</span> }
              </div>
            } @else {
              <div class="sec" [style.padding-left.px]="row.depth * 14">{{ row.label }}</div>
            }
          }
        </section>
      } @empty {
        <p class="muted">{{ 'No item matches.' | t }}</p>
      }
    </div>
  `,
  styles: `
    :host { display: block; padding: var(--space-5) var(--space-6); }
    .page-head { display: flex; align-items: baseline; gap: var(--space-3); margin-bottom: var(--space-4); }
    .page-head h1 { flex: 1; }
    .count, .muted { color: var(--muted); }
    .filter { display: flex; align-items: center; gap: var(--space-2); max-width: 420px; height: var(--control-h, 36px); padding: 0 var(--space-3);
      border: 1px solid var(--line-strong, var(--line)); border-radius: var(--radius); background: var(--surface); color: var(--muted); margin-bottom: var(--space-5); }
    .filter input { flex: 1; min-width: 0; border: 0; outline: 0; background: transparent; color: var(--ink); font: inherit; }
    .filter:focus-within { outline: 2px solid var(--brand); outline-offset: 1px; }
    .allm { columns: 280px; column-gap: var(--space-6); }
    section { break-inside: avoid; margin-bottom: var(--space-5); }
    h2 { display: flex; align-items: center; gap: var(--space-2); font-size: var(--text-l); font-weight: 600; margin: 0 0 var(--space-1); }
    .sec { font: 600 var(--text-xs) / 1 var(--font-text); letter-spacing: .04em; text-transform: uppercase; color: var(--muted); padding-top: var(--space-3); padding-bottom: 4px; }
    .entry { display: flex; align-items: center; gap: 6px; min-height: 28px; }
    .entry a { color: var(--ink); }
    .code { color: var(--muted); font-size: var(--text-xs); }
    .star { display: grid; place-items: center; width: 24px; height: 24px; border: 0; border-radius: var(--radius-s); background: none; color: var(--muted); cursor: pointer; opacity: .55; }
    .star:hover, .star:focus-visible { opacity: 1; background: var(--hover); }
    .star.on { opacity: 1; color: var(--warning, #b7791f); }
    .star.on ::ng-deep svg { fill: currentColor; }
    @media (max-width: 719px) { :host { padding: var(--space-4); } }
  `,
})
export class AllMenus {
  protected readonly textOf = textOf;
  protected readonly t = t;
  protected readonly favourites = inject(FavouriteStore);
  private readonly session = inject(SessionService);
  private readonly toasts = inject(Toasts);
  protected readonly query = signal('');

  private readonly modules = computed(() => this.session.menu().map(node => ({ node, rows: this.rowsOf(node) })));
  protected readonly total = computed(() => this.modules().reduce((n, m) => n + m.rows.filter(r => 'route' in r).length, 0));
  protected readonly shown = computed(() => {
    const q = this.query().trim().toLowerCase();
    if (!q) {
      return this.modules();
    }
    return this.modules().map(m => {
      const moduleHit = (m.node.name ?? '').toLowerCase().includes(q);
      const keep = m.rows.filter(r => 'route' in r && (moduleHit || [r.label, r.code ?? '', r.section].some(s => s.toLowerCase().includes(q)))) as Entry[];
      const headings = m.rows.filter((r): r is Heading => !('route' in r) && keep.some(e => e.section === r.label));
      // Headings stay above their entries, in the menu's order.
      return { node: m.node, rows: m.rows.filter(r => keep.includes(r as Entry) || headings.includes(r as Heading)) };
    }).filter(m => m.rows.some(r => 'route' in r));
  });
  protected readonly shownCount = computed(() => this.shown().reduce((n, m) => n + m.rows.filter(r => 'route' in r).length, 0));

  protected address(row: Entry): string {
    return row.queryParams ? `${row.route}?${new URLSearchParams(row.queryParams).toString()}` : row.route;
  }

  protected async star(row: Entry): Promise<void> {
    try {
      await this.favourites.toggle(this.address(row), row.label);
    } catch {
      this.toasts.critical(t('The favourites could not be changed. Try again.'));
    }
  }

  private rowsOf(module: MenuNode): (Entry | Heading)[] {
    const rows: (Entry | Heading)[] = [];
    const walk = (nodes: readonly MenuNode[], depth: number, section: string) => {
      for (const node of nodes) {
        const route = routeOf(node);
        if (node.isElement && route) {
          rows.push({ key: node.id, label: node.name ?? '', code: null, route, queryParams: null, depth, section });
          if (node.documentTypes.length > 1) {
            for (const type of node.documentTypes) {
              rows.push({ key: `${node.id}-${type.id}`, label: type.name ?? type.code ?? '', code: type.code, route, queryParams: { type: type.id }, depth: depth + 1, section: node.name ?? section });
            }
          }
        } else if (!node.isElement) {
          rows.push({ key: `h${node.id}`, label: node.name ?? '', depth });
          walk(node.children, depth + 1, node.name ?? section);
        }
      }
    };
    walk(module.isElement ? [module] : module.children, 0, module.name ?? '');
    return rows;
  }
}
