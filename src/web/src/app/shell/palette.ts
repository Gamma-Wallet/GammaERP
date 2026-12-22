import { DialogRef } from '@angular/cdk/dialog';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, signal, viewChild } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { inSentence, t } from '../core/i18n';
import { itemsOf } from '../core/menu';
import { Destination, RecentPages, destinations, score } from '../core/navigation';
import { SessionService } from '../core/session';
import { EntityApi } from '../core/entities';
import { TranslatePipe } from '../core/t.pipe';
import { formatNumber } from '../ui/format';
import { Icon } from '../ui/icon';
import { textOf } from '../ui/events';

interface Found {
  documentId?: string;
  label: string;
  path: string;
  icon: string | null;
  route: string;
  queryParams?: Record<string, string> | null;
}

interface DocumentFound {
  categoryId: string;
  document: { id: string; code: string | null; fromName: string | null; toName: string | null; total: number; posted: boolean };
}

/**
 * Search or jump to (Ctrl+K, the 2026-12-22 redesign): every screen and document type of the user's menu, a "New …" per type, the pages opened
 * last and documents by number or partner. "/" searches only the menu, "#" only documents. Arrow keys move, Enter opens, Escape closes.
 */
@Component({
  selector: 'app-palette',
  imports: [TranslatePipe, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="palette" role="dialog" [attr.aria-label]="'Search or jump to' | t">
      <div class="pin">
        <ui-icon name="search" [size]="18" />
        <input #box type="text" role="combobox" aria-expanded="true" aria-controls="palette-results" [attr.aria-activedescendant]="'palette-row-' + active()"
          [attr.aria-label]="'Search' | t" [placeholder]="'Search menus, actions and documents… (/ menus · # documents · @ partners)' | t"
          [value]="query()" (input)="type(textOf($event))" (keydown)="key($event)" autocomplete="off" spellcheck="false" />
        <kbd>Esc</kbd>
      </div>
      <div class="res" id="palette-results" role="listbox">
        @for (group of groups(); track group.name) {
          <div class="grp" role="presentation">{{ group.name }}</div>
          @for (row of group.rows; track row.index) {
            <div class="row" role="option" [id]="'palette-row-' + row.index" [class.act]="row.index === active()" [attr.aria-selected]="row.index === active()"
              (mousemove)="active.set(row.index)" (click)="open(row.found)">
              <ui-icon [name]="row.found.icon ?? 'circle'" [size]="16" />
              <span class="lbl">{{ row.found.label }}</span>
              <span class="path">{{ row.found.path }}</span>
            </div>
          }
        } @empty {
          <div class="none">{{ searching() ? ('Searching…' | t) : ('No results' | t) }}</div>
        }
      </div>
      <div class="ft"><span>↑↓ {{ 'move' | t }}</span><span>Enter {{ 'open' | t }}</span><span>/ {{ 'menus' | t }}</span><span># {{ 'documents' | t }}</span></div>
    </div>
  `,
  styles: `
    .palette { width: min(640px, 92vw); background: var(--surface); color: var(--ink); border: 1px solid var(--line); border-radius: var(--radius-l);
      box-shadow: var(--shadow-pop); overflow: hidden; }
    .pin { display: flex; align-items: center; gap: var(--space-3); height: 52px; padding: 0 var(--space-4); border-bottom: 1px solid var(--line); color: var(--muted); }
    .pin input { flex: 1; min-width: 0; border: 0; outline: 0; background: transparent; color: var(--ink); font: inherit; font-size: var(--text-l); }
    kbd { font: 500 var(--text-xs) / 1 var(--font-text); padding: 3px 6px; border: 1px solid var(--line); border-radius: var(--radius-s); color: var(--muted); }
    .res { max-height: 56vh; overflow: auto; padding: 6px; }
    .grp { font: 600 var(--text-xs) / 1 var(--font-text); letter-spacing: .04em; text-transform: uppercase; color: var(--muted); padding: 12px 10px 6px; }
    .row { display: flex; align-items: center; gap: 10px; padding: 8px 10px; border-radius: var(--radius); cursor: pointer; }
    .row.act { background: var(--selected); }
    .lbl { min-width: 0; overflow: hidden; text-overflow: ellipsis; white-space: nowrap; }
    .path { margin-left: auto; padding-left: var(--space-3); font-size: var(--text-xs); color: var(--muted); white-space: nowrap; overflow: hidden;
      text-overflow: ellipsis; max-width: 45%; }
    .none { padding: var(--space-4) 10px; color: var(--muted); }
    .ft { display: flex; flex-wrap: wrap; gap: 14px; padding: 8px 16px; border-top: 1px solid var(--line); font-size: var(--text-xs); color: var(--muted); }
  `,
})
export class Palette {
  protected readonly textOf = textOf;
  private readonly ref = inject(DialogRef);
  private readonly router = inject(Router);
  private readonly http = inject(HttpClient);
  private readonly session = inject(SessionService);
  private readonly recent = inject(RecentPages);
  private readonly box = viewChild.required<ElementRef<HTMLInputElement>>('box');

  protected readonly query = signal('');
  protected readonly active = signal(0);
  protected readonly searching = signal(false);
  private readonly documents = signal<Found[]>([]);
  private readonly mine = signal<Found[]>([]);
  private readonly partners = signal<Found[]>([]);
  private readonly entities = inject(EntityApi);
  private timer: ReturnType<typeof setTimeout> | undefined;
  private asked = 0;

  private readonly all = computed(() => destinations(this.session.menu(), name => t('New {0}', inSentence(name))));
  private readonly categories = computed(() => [...new Set(itemsOf(this.session.menu()).map(n => n.documentCategoryId).filter((c): c is string => !!c))]);

  protected readonly groups = computed(() => {
    const raw = this.query();
    const mode = /^[/#@]/.test(raw) ? raw[0] : '';
    const q = (mode ? raw.slice(1) : raw).trim();
    const groups: { name: string; rows: Found[] }[] = [];
    if (!q && !mode) {
      groups.push({ name: t('Recent'), rows: this.recent.list().map(p => this.page(p.route, p.title)) });
      groups.push({ name: t('Your last documents'), rows: this.mine() });
    } else {
      if (mode === '@') {
        groups.push({ name: t('Clients and suppliers'), rows: this.partners() });
      } else if (mode !== '#') {
        const ranked = this.all().map(d => ({ d, s: score(d, q) })).filter(x => x.s >= 0)
          .sort((a, b) => b.s - a.s || Number(a.d.action ?? false) - Number(b.d.action ?? false));
        groups.push({ name: t('Menus'), rows: ranked.filter(x => !x.d.action).slice(0, mode ? 40 : 8).map(x => this.destination(x.d)) });
        if (!mode) {
          groups.push({ name: t('Actions'), rows: ranked.filter(x => x.d.action).slice(0, 5).map(x => this.destination(x.d)) });
        }
      }
      if (mode !== '/' && mode !== '@') {
        groups.push({ name: t('Documents'), rows: this.documents() });
      }
    }
    let index = 0;
    return groups.filter(g => g.rows.length).map(g => ({ name: g.name, rows: g.rows.map(found => ({ found, index: index++ })) }));
  });
  private readonly rows = computed(() => this.groups().flatMap(g => g.rows.map(r => r.found)));

  constructor() {
    void this.find('', true);
  }

  protected type(value: string): void {
    this.query.set(value);
    this.active.set(0);
    clearTimeout(this.timer);
    const q = value.replace(/^[/#@]/, '').trim();
    this.documents.set([]);
    this.partners.set([]);
    if (value.startsWith('@')) {
      // "@" finds clients and suppliers by code or name, as their register's lookup does (with its rights); a row opens it in its register.
      this.searching.set(q.length >= 1);
      if (q.length >= 1) {
        this.timer = setTimeout(() => void this.findPartners(q), 250);
      }
      return;
    }
    if (value.startsWith('/') || q.length < 2) {
      this.searching.set(false);
      return;
    }
    this.searching.set(true);
    this.timer = setTimeout(() => void this.find(q, false), 250);
  }

  protected key(event: KeyboardEvent): void {
    const count = this.rows().length;
    if (event.key === 'ArrowDown' && count) {
      event.preventDefault();
      this.active.set((this.active() + 1) % count);
    } else if (event.key === 'ArrowUp' && count) {
      event.preventDefault();
      this.active.set((this.active() - 1 + count) % count);
    } else if (event.key === 'Enter') {
      event.preventDefault();
      const row = this.rows()[this.active()];
      if (row) {
        this.open(row);
      }
    }
    queueMicrotask(() => this.box().nativeElement.ownerDocument.getElementById(`palette-row-${this.active()}`)?.scrollIntoView({ block: 'nearest' }));
  }

  protected open(found: Found): void {
    this.ref.close();
    void this.router.navigate([found.route], found.queryParams ? { queryParams: found.queryParams } : {});
  }

  private async find(search: string, mine: boolean): Promise<void> {
    const categories = this.categories();
    if (!categories.length) {
      this.searching.set(false);
      return;
    }
    const asked = ++this.asked;
    try {
      const params: Record<string, string> = { categories: categories.join(','), limit: mine ? '5' : '8' };
      if (mine) params['mine'] = 'true';
      else params['search'] = search;
      const found = await firstValueFrom(this.http.get<DocumentFound[]>('/api/v1/documents/find', { params }));
      const rows = found.map(f => ({
        documentId: f.document.id,
        label: [f.document.code ?? t('Draft'), f.document.toName ?? f.document.fromName].filter(Boolean).join('  ·  '),
        path: `${formatNumber(f.document.total)} · ${f.document.posted ? t('Posted') : t('Draft')}`,
        icon: 'file-text',
        route: `/documents/${f.categoryId}/${f.document.id}`,
      }));
      if (mine) this.mine.set(rows);
      else if (asked === this.asked) this.documents.set(rows);
    } catch {
      // The menu results stay; documents simply do not show.
    } finally {
      if (asked === this.asked) this.searching.set(false);
    }
  }

  private async findPartners(search: string): Promise<void> {
    const asked = ++this.asked;
    try {
      const scope = (await this.entities.lookupScopes()).find(s => s.table === 'tbl_partner' && !s.categoryId && !s.typeId);
      const found = scope ? (await this.entities.lookup(scope.id, search, 10)).items : [];
      if (asked === this.asked) {
        this.partners.set(found.map(o => ({ label: o.code ? `${o.name || o.code}  ·  ${o.code}` : o.name || '', path: t('Clients and suppliers'), icon: 'users',
          route: '/entities/partners', queryParams: { element: o.id } })));
      }
    } catch {
      // Nothing found shows as nothing found.
    } finally {
      if (asked === this.asked) this.searching.set(false);
    }
  }

  private destination(d: Destination): Found {
    // A type's code still finds it (see score) but is not shown: the name says what it is.
    return { label: d.label, path: d.path, icon: d.icon, route: d.route, queryParams: d.queryParams };
  }

  private page(route: string, title: string): Found {
    const [path, query] = route.split('?');
    const params = query ? Object.fromEntries(new URLSearchParams(query)) : null;
    return { label: title, path: t('Opened lately'), icon: 'clock', route: path, queryParams: params };
  }
}
