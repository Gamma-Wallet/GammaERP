import { TranslatePipe } from '../core/t.pipe';
import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, firstValueFrom, map } from 'rxjs';
import { AuthService } from '../core/auth';
import { DocumentApi } from '../core/documents';
import { inSentence, language, languageName, t } from '../core/i18n';
import { HELP_URL } from '../core/links';
import { MenuNode, itemAt, itemsOf, routeOf } from '../core/menu';
import { FavouriteStore, RecentPages, SideRow, moduleOf, sideRows } from '../core/navigation';
import { SessionService } from '../core/session';
import { text } from '../core/text';
import { Dialogs } from '../ui/dialog';
import { Icon } from '../ui/icon';
import { Toasts } from '../ui/toast';
import { AppFooter } from './app-footer';
import { Launcher } from './launcher';
import { Palette } from './palette';
import { PasswordDialog } from './password-dialog';
import { TokensDialog } from './tokens-dialog';
import { textOf } from '../ui/events';
import { reportPartFailed } from '../core/async';

const MORE_OPEN = 'gamma-erp.more-types';

/**
 * The frame of every screen (the 2026-12-22 redesign). The top bar: the module launcher, the product, the module shown (a switcher), the search
 * (Ctrl+K), "New", the approvals waiting, the company, the language, files, help and the account. The side menu: the user's favourites, then the
 * items of one module, its folders as headings, and at the foot the workplace and "All menus" (the whole tree). Below 1024 px the side menu is a
 * rail of icons; below 720 px a drawer opened from the top bar.
 */
@Component({
  selector: 'app-shell',
  imports: [AppFooter, TranslatePipe, RouterOutlet, RouterLink, RouterLinkActive, Icon, CdkMenuTrigger, CdkMenu, CdkMenuItem],
  templateUrl: './shell.html',
  styleUrls: ['./shell.scss', './shell-sidebar.scss'],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown)': 'shortcut($event)' },
})
export class Shell {
  protected readonly textOf = textOf;
  protected readonly text = text;
  protected readonly t = t;
  protected readonly helpUrl = HELP_URL;
  protected readonly session = inject(SessionService);
  protected readonly favourites = inject(FavouriteStore);
  protected readonly language = language;
  protected readonly languageName = languageName;
  private readonly recent = inject(RecentPages);
  private readonly auth = inject(AuthService);
  private readonly documents = inject(DocumentApi);
  private readonly router = inject(Router);
  private readonly dialogs = inject(Dialogs);
  private readonly http = inject(HttpClient);
  private readonly toasts = inject(Toasts);
  /** A document type's link is active only on its own list: the same page with its own filter. */
  protected readonly exactLink = { paths: 'exact', queryParams: 'exact', fragment: 'ignored', matrixParams: 'ignored' } as const;

  private readonly url = toSignal(
    this.router.events.pipe(filter(e => e instanceof NavigationEnd), map(() => this.router.url)),
    { initialValue: this.router.url },
  );
  protected readonly menu = this.session.menu;
  protected readonly filesRoute = computed(() => this.findScreen('files'));
  private readonly approvalsRoute = computed(() => this.findScreen('approvals'));

  /** The module whose items the side menu shows: the one holding the page, else the last one shown, else the first. */
  private readonly lastModule = signal<string | null>(null);
  protected readonly module = computed<MenuNode | null>(() => {
    const menu = this.menu();
    const here = moduleOf(menu, itemAt(menu, this.url()));
    return here ?? menu.find(m => m.id === this.lastModule()) ?? menu.find(m => !m.isElement) ?? menu[0] ?? null;
  });
  private readonly moreOpen = signal<ReadonlySet<string>>(this.restore());
  protected readonly rows = computed(() => sideRows(this.module(), this.moreOpen()));
  protected readonly drawer = signal(false);
  protected readonly waiting = signal(0);
  private checkedAt = 0;

  /** "New": the document types of the module shown, or of every category when it holds none. */
  protected readonly newChoices = computed(() => {
    const categories = (nodes: readonly MenuNode[]) => itemsOf(nodes).filter(n => n.documentCategoryId && n.documentTypes.length);
    const mod = this.module();
    const here = mod ? categories(mod.isElement ? [mod] : mod.children) : [];
    return (here.length ? here : categories(this.menu())).map(node => ({
      node,
      types: node.documentTypes.map(type => ({ id: type.id, code: type.code, label: t('New {0}', inSentence(type.name ?? type.code ?? '')), route: `${routeOf(node)}/new/${type.id}` })),
    }));
  });

  protected readonly initials = computed(() => {
    const name = (this.session.me()?.name ?? this.session.me()?.username ?? '?').trim();
    return name.split(/\s+/).slice(0, 2).map(w => w[0]?.toUpperCase() ?? '').join('') || '?';
  });

  constructor() {
    effect(() => {
      const module = moduleOf(this.menu(), itemAt(this.menu(), this.url()));
      if (module) {
        this.lastModule.set(module.id);
      }
    });
    effect(() => {
      const url = this.url();
      this.drawer.set(false);
      this.recent.visit(this.menu(), url);
      void this.checkApprovals();
    });
  }

  /** Ctrl+K (or "/" outside a field) opens the search. */
  protected shortcut(event: KeyboardEvent): void {
    const target = event.target as HTMLElement | null;
    const typing = !!target && (target.isContentEditable || ['INPUT', 'TEXTAREA', 'SELECT'].includes(target.tagName));
    if ((event.key === 'k' || event.key === 'K') && (event.ctrlKey || event.metaKey)) {
      event.preventDefault();
      this.search();
    } else if (event.key === '/' && !typing && !event.ctrlKey && !event.metaKey && !event.altKey) {
      event.preventDefault();
      this.search();
    } else if (event.key === 'Escape' && this.drawer()) {
      this.drawer.set(false);
    }
  }

  protected search(): void {
    if (document.querySelector('app-palette')) {
      return;
    }
    this.dialogs.open(Palette, undefined, { panelClass: ['dialog-panel', 'palette-panel'], ariaLabel: t('Search or jump to') });
  }

  protected launcher(): void {
    this.dialogs.open(Launcher);
  }

  /** The skip link moves the focus to the page without changing the address. */
  protected skip(event: Event): void {
    event.preventDefault();
    document.getElementById('main')?.focus();
  }

  protected toggleMore(row: SideRow): void {
    const next = new Set(this.moreOpen());
    if (next.has(row.folder!)) next.delete(row.folder!);
    else next.add(row.folder!);
    this.moreOpen.set(next);
    try {
      localStorage.setItem(MORE_OPEN, JSON.stringify([...next]));
    } catch {
      // Remembering is a convenience only.
    }
  }

  protected address(row: SideRow): string {
    return row.queryParams ? `${row.route}?${new URLSearchParams(row.queryParams).toString()}` : row.route ?? '';
  }

  /** The name a favourite keeps: a type shows its category too. */
  protected favouriteTitle(row: SideRow): string {
    if (row.kind !== 'type') return row.label;
    const head = [...this.rows()].reverse().find(r => r.kind === 'head' && r.route === row.route && this.rows().indexOf(r) < this.rows().indexOf(row));
    return row.label === 'All' ? head?.label ?? row.label : `${head?.label ?? ''} › ${row.label}`;
  }

  protected async star(row: SideRow, event: Event): Promise<void> {
    event.preventDefault();
    event.stopPropagation();
    try {
      await this.favourites.toggle(this.address(row), this.favouriteTitle(row));
    } catch {
      this.toasts.critical(t('The favourites could not be changed. Try again.'));
    }
  }

  protected favouriteLink(route: string): { path: string; queryParams: Record<string, string> | null } {
    const [path, query] = route.split('?');
    return { path, queryParams: query ? Object.fromEntries(new URLSearchParams(query)) : null };
  }

  protected tokens(): void {
    this.dialogs.open(TokensDialog, undefined, { width: '600px' });
  }

  protected changePassword(): void {
    this.dialogs.open(PasswordDialog);
  }

  protected chooseLanguage(code: string): void {
    void this.session.chooseLanguage(code);
  }

  protected async signOut(): Promise<void> {
    // The drafts the user holds are let go, so no one waits for a hold to run out.
    await this.documents.releaseAll().catch(reportPartFailed);
    this.auth.signOut();
  }

  /** The approvals waiting, read when a page opens (at most once a minute) and only for a user who has the approvals screen: no polling. */
  private async checkApprovals(): Promise<void> {
    if (!this.approvalsRoute() || Date.now() - this.checkedAt < 60_000) {
      return;
    }
    this.checkedAt = Date.now();
    try {
      this.waiting.set((await firstValueFrom(this.http.get<unknown[]>('/api/v1/approvals'))).length);
    } catch {
      this.waiting.set(0);
    }
  }

  protected approvals(): string | null {
    return this.approvalsRoute();
  }

  private findScreen(screen: string): string | null {
    const node = itemsOf(this.menu()).find(n => n.screen === screen);
    return node ? routeOf(node) : null;
  }

  private restore(): ReadonlySet<string> {
    try {
      return new Set(JSON.parse(localStorage.getItem(MORE_OPEN) ?? '[]') as string[]);
    } catch {
      return new Set();
    }
  }
}
