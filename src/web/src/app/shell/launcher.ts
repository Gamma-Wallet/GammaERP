import { DialogRef } from '@angular/cdk/dialog';
import { ChangeDetectionStrategy, Component, computed, inject } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { MenuNode, itemsOf, routeOf } from '../core/menu';
import { SessionService } from '../core/session';
import { TranslatePipe } from '../core/t.pipe';
import { DialogFrame } from '../ui/dialog';
import { Icon } from '../ui/icon';

/** The modules (the menu's top folders, in the menu's order) as tiles: opening one shows its first screen and its side menu (the 2026-12-22 redesign). */
@Component({
  selector: 'app-launcher',
  imports: [TranslatePipe, DialogFrame, Icon, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ui-dialog [title]="'Modules' | t" width="min(860px, 94vw)">
      <div class="grid">
        @for (tile of tiles(); track tile.node.id) {
          <button type="button" class="mod" (click)="open(tile.node)">
            <span class="ic"><ui-icon [name]="tile.node.icon ?? 'folder'" [size]="20" /></span>
            <span class="txt"><b>{{ tile.node.name }}</b>@if (tile.hint) {<small>{{ tile.hint }}</small>}</span>
          </button>
        }
      </div>
      <p class="hint">{{ 'The search (Ctrl+K) finds every screen.' | t }} <a routerLink="/menus" (click)="ref.close()">{{ 'All menus' | t }}</a></p>
    </ui-dialog>
  `,
  styles: `
    .grid { display: grid; grid-template-columns: repeat(auto-fill, minmax(200px, 1fr)); gap: var(--space-2); }
    .mod { display: flex; align-items: flex-start; gap: var(--space-3); padding: var(--space-3); border: 1px solid var(--line); border-radius: var(--radius);
      background: var(--surface); color: var(--ink); text-align: left; cursor: pointer; }
    .mod:hover { background: var(--hover); border-color: var(--line-strong, var(--line)); }
    .mod:focus-visible { outline: 2px solid var(--brand); outline-offset: 1px; }
    .ic { display: grid; place-items: center; width: 36px; height: 36px; flex: none; border-radius: var(--radius); background: var(--selected); color: var(--ink); }
    .txt { display: grid; gap: 2px; min-width: 0; }
    b { font-weight: 600; }
    small { color: var(--muted); font-size: var(--text-xs); display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; overflow: hidden; }
    .hint { margin: var(--space-4) 0 0; color: var(--muted); font-size: var(--text-s); }
  `,
})
export class Launcher {
  protected readonly ref = inject(DialogRef);
  private readonly router = inject(Router);
  private readonly session = inject(SessionService);

  protected readonly tiles = computed(() =>
    this.session.menu().map(node => ({ node, hint: node.isElement ? '' : node.children.slice(0, 3).map(c => c.name).filter(Boolean).join(' · ') })));

  protected open(node: MenuNode): void {
    const first = node.isElement ? node : itemsOf(node.children).find(n => routeOf(n) !== null);
    const route = first ? routeOf(first) : null;
    this.ref.close();
    if (route) {
      void this.router.navigateByUrl(route);
    }
  }
}
