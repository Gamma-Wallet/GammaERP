import { CdkMenu, CdkMenuItem, CdkMenuTrigger } from '@angular/cdk/menu';
import { DIALOG_DATA, DialogRef } from '@angular/cdk/dialog';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { errorsOf } from '../core/entities';
import { t } from '../core/i18n';
import { TranslatePipe } from '../core/t.pipe';
import { Button, Field, Input } from './controls';
import { DialogFrame, Dialogs } from './dialog';
import { Icon } from './icon';
import { Toasts } from './toast';
import { checkedOf, textOf } from './events';

/** A saved view as the API gives it. */
export interface SavedView {
  id: string;
  list: string;
  name: string;
  query: string;
  shared: boolean;
  mine: boolean;
}

/** The query of an address without its order: two addresses with the same filters are the same view. */
export function sameQuery(a: string, b: string): boolean {
  const norm = (q: string) => [...new URLSearchParams(q.replace(/^\?/, '')).entries()].filter(([, v]) => v !== '').map(([k, v]) => `${k}=${v}`).sort().join('&');
  return norm(a) === norm(b);
}

interface SaveAnswer { name: string; shared: boolean }

@Component({
  selector: 'ui-save-view',
  imports: [TranslatePipe, Button, DialogFrame, Field, Input],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <ui-dialog [title]="'Save the current view' | t" width="420px">
      <form id="save-view" (submit)="$event.preventDefault(); done()">
        <ui-field [label]="'Name' | t" [required]="true">
          <input uiInput [value]="name()" maxlength="200" (input)="name.set(textOf($event))" />
        </ui-field>
        <label class="shared"><input type="checkbox" [checked]="shared()" (change)="shared.set(checkedOf($event))" />
          {{ 'Share it with the company\\'s users' | t }}</label>
        <p class="hint">{{ 'A view keeps the filters, the sort, the grouping and the columns shown. A view of the same name is replaced.' | t }}</p>
      </form>
      <ng-container dialog-footer>
        <button uiButton type="button" (click)="ref.close()">{{ 'Cancel' | t }}</button>
        <button uiButton variant="primary" type="submit" form="save-view" [disabled]="!name().trim()">{{ 'Save' | t }}</button>
      </ng-container>
    </ui-dialog>
  `,
  styles: `
    form { display: grid; gap: var(--space-3); }
    .shared { display: flex; align-items: center; gap: var(--space-2); }
    .shared input { accent-color: var(--brand); }
    .hint { margin: 0; color: var(--muted); font-size: var(--text-s); }
  `,
})
export class SaveViewDialog {
  protected readonly checkedOf = checkedOf;
  protected readonly textOf = textOf;
  protected readonly ref = inject<DialogRef<SaveAnswer>>(DialogRef);
  private readonly data = inject<{ name: string }>(DIALOG_DATA);
  protected readonly name = signal(this.data.name);
  protected readonly shared = signal(false);

  protected done(): void {
    if (this.name().trim()) {
      this.ref.close({ name: this.name().trim(), shared: this.shared() });
    }
  }
}

/**
 * The saved views of a list (the 2026-12-22 redesign): the user's own and those the company's users shared. Choosing one opens the list with
 * its query; the current filters can be saved under a name. A view is the list's address query, so it holds whatever the list keeps there.
 */
@Component({
  selector: 'ui-saved-views',
  imports: [TranslatePipe, Button, CdkMenu, CdkMenuItem, CdkMenuTrigger, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <button uiButton [cdkMenuTriggerFor]="viewMenu"><ui-icon name="bookmark" [size]="15" />{{ label() }}<ui-icon name="chevron-down" [size]="13" /></button>
    <ng-template #viewMenu>
      <div class="menu-panel" cdkMenu>
        <div class="menu-group">{{ 'Saved views' | t }}</div>
        <button class="menu-item" cdkMenuItem [attr.aria-checked]="!current() && !query()" (cdkMenuItemTriggered)="choose(null)">{{ allLabel() }}</button>
        @for (view of views(); track view.id) {
          <div class="view-row">
            <button class="menu-item" cdkMenuItem [attr.aria-checked]="current()?.id === view.id" (cdkMenuItemTriggered)="choose(view)">
              <ui-icon [name]="view.shared ? 'users' : 'bookmark'" [size]="14" />{{ view.name }}
              @if (!view.mine) { <span class="menu-code">{{ 'shared' | t }}</span> }
            </button>
            @if (view.mine) {
              <button class="menu-item remove" cdkMenuItem [attr.aria-label]="t('Remove {0}', view.name)" (cdkMenuItemTriggered)="remove(view)"><ui-icon name="close" [size]="13" /></button>
            }
          </div>
        }
        <hr />
        <button class="menu-item" cdkMenuItem (cdkMenuItemTriggered)="save()"><ui-icon name="plus" [size]="14" />{{ 'Save the current view…' | t }}</button>
      </div>
    </ng-template>
  `,
  styles: `
    .view-row { display: flex; }
    .view-row .menu-item:first-child { flex: 1; }
    .remove { width: auto; color: var(--muted); }
  `,
})
export class SavedViews {
  protected readonly t = t;
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly dialogs = inject(Dialogs);
  private readonly toasts = inject(Toasts);

  /** The list's address without its query, e.g. /documents/{category}. */
  readonly list = input.required<string>();
  /** The list's current query (without "?"), to show which view is open and to save it. */
  readonly query = input<string>('');
  /** The name of the list with no filters, e.g. "All sales". */
  readonly allLabel = input<string>(t('All'));

  protected readonly views = signal<SavedView[]>([]);
  protected readonly current = computed(() => this.views().find(v => sameQuery(v.query, this.query())) ?? null);
  protected readonly label = computed(() => t('View: {0}', this.current()?.name ?? (this.query() ? t('Filtered') : this.allLabel())));

  constructor() {
    effect(() => {
      const list = this.list();
      untracked(() => void this.load(list));
    });
  }

  private async load(list: string): Promise<void> {
    try {
      this.views.set(await firstValueFrom(this.http.get<SavedView[]>('/api/v1/account/views', { params: { list } })));
    } catch {
      this.views.set([]);
    }
  }

  protected choose(view: SavedView | null): void {
    const params = Object.fromEntries(new URLSearchParams(view?.query ?? '').entries());
    void this.router.navigate([this.list()], { queryParams: params });
  }

  protected async save(): Promise<void> {
    const ref = this.dialogs.open<SaveAnswer, { name: string }, SaveViewDialog>(SaveViewDialog, { name: this.current()?.name ?? '' });
    const answer = await firstValueFrom(ref.closed);
    if (!answer) {
      return;
    }
    try {
      await firstValueFrom(this.http.post<SavedView>('/api/v1/account/views', { list: this.list(), name: answer.name, query: this.query(), shared: answer.shared }));
      this.toasts.good(t('View {0} saved.', answer.name));
      await this.load(this.list());
    } catch (error) {
      this.toasts.critical(errorsOf(error).message);
    }
  }

  protected async remove(view: SavedView): Promise<void> {
    try {
      await firstValueFrom(this.http.delete(`/api/v1/account/views/${view.id}`));
      this.toasts.info(t('View {0} removed.', view.name));
      await this.load(this.list());
    } catch (error) {
      this.toasts.critical(errorsOf(error).message);
    }
  }
}
