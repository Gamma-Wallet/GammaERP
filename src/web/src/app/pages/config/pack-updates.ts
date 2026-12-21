import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { errorsOf } from '../../core/entities';
import { t } from '../../core/i18n';
import { TranslatePipe } from '../../core/t.pipe';
import { Button } from '../../ui/controls';
import { Dialogs } from '../../ui/dialog';
import { formatDate } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { Toasts } from '../../ui/toast';

interface UpdateInfo {
  name: string;
  title: string;
  country: string;
  rows: number;
  appliedOn: string | null;
}

interface PlanRow {
  op: string;
  model: string;
  key: string;
  what: string;
  outcome: string;
  reason: string | null;
}

interface Plan {
  name: string;
  title: string;
  applied: boolean;
  add: number;
  change: number;
  off: number;
  leftOut: number;
  rows: PlanRow[];
}

/**
 * Configuration updates: new and changed configuration rows of the company's pack (posting scenarios, line types, menu items…) for a company made
 * before them. An administrator opens one, reads what it would do row by row, and applies it: all or nothing, once. Rows the company changed
 * itself, or that need rows it lacks, are left out and listed. The page has a fixed address, so it opens before its own menu item arrives.
 */
@Component({
  selector: 'app-pack-updates',
  imports: [TranslatePipe, Button, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head"><h1>{{ 'Configuration updates' | t }}</h1></div>
    <p class="muted">{{ 'New and changed configuration of your country pack, for a company made before it. Nothing changes until you apply an update.' | t }}</p>
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
    @if (updates().length) {
      <table>
        <thead><tr><th>{{ 'Update' | t }}</th><th class="num">{{ 'Rows' | t }}</th><th>{{ 'Applied' | t }}</th><th></th></tr></thead>
        <tbody>
          @for (u of updates(); track u.name) {
            <tr>
              <td>{{ u.title }}<br /><span class="muted">{{ u.name }}</span></td><td class="num">{{ u.rows }}</td>
              <td>{{ u.appliedOn ? date(u.appliedOn) : ('Not yet' | t) }}</td>
              <td><button uiButton (click)="open(u.name)">{{ 'Show' | t }}</button></td>
            </tr>
          }
        </tbody>
      </table>
    } @else if (!message()) {
      <p class="muted">{{ 'Your country pack has no updates.' | t }}</p>
    }
    @if (plan(); as p) {
      <h2>{{ p.title }}</h2>
      <p>{{ '{0} to add, {1} to change, {2} to switch off, {3} left out, {4} there already.' | t: p.add : p.change : p.off : p.leftOut : there() }}</p>
      @if (p.applied) {
        <p class="muted">{{ 'This update was applied to the company.' | t }}</p>
      } @else {
        <div class="actions"><button uiButton variant="primary" [disabled]="busy()" (click)="apply(p.name)">{{ 'Apply the update' | t }}</button></div>
      }
      <table>
        <thead><tr><th>{{ 'What' | t }}</th><th>{{ 'Kind' | t }}</th><th>{{ 'Outcome' | t }}</th><th>{{ 'Why' | t }}</th></tr></thead>
        <tbody>
          @for (r of shown(); track r.key) {
            <tr><td>{{ r.what || r.key }}</td><td>{{ r.model }}</td><td>{{ outcome(r.outcome) }}</td><td>{{ r.reason }}</td></tr>
          }
        </tbody>
      </table>
    }
  `,
  styleUrl: '../operations/operations.scss',
})
export class PackUpdates {
  private readonly http = inject(HttpClient);
  private readonly toasts = inject(Toasts);
  private readonly dialogs = inject(Dialogs);

  protected readonly date = formatDate;
  protected readonly updates = signal<UpdateInfo[]>([]);
  protected readonly plan = signal<Plan | null>(null);
  protected readonly message = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly there = computed(() => this.plan()?.rows.filter(r => r.outcome === 'exists').length ?? 0);
  /** The rows that do something or are left out first; those already there last. */
  protected readonly shown = computed(() => [...(this.plan()?.rows ?? [])].sort((a, b) => Number(a.outcome === 'exists') - Number(b.outcome === 'exists')));

  constructor() {
    void this.load();
  }

  protected outcome(outcome: string): string {
    const words: Record<string, string> = {
      add: t('Added'), exists: t('There already'), change: t('Changed'), off: t('Switched off'), 'left out': t('Left out'), nothing: t('Nothing to do'),
    };
    return words[outcome] ?? outcome;
  }

  private async load(): Promise<void> {
    this.message.set(null);
    try {
      this.updates.set(await firstValueFrom(this.http.get<UpdateInfo[]>('/api/v1/pack-updates')));
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  protected async open(name: string): Promise<void> {
    this.message.set(null);
    try {
      this.plan.set(await firstValueFrom(this.http.get<Plan>(`/api/v1/pack-updates/${encodeURIComponent(name)}`)));
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  protected async apply(name: string): Promise<void> {
    const yes = await this.dialogs.confirm({ title: t('Apply the update'), message: t('Apply this update to the company? It adds and changes configuration rows as listed.'),
      confirmLabel: t('Apply the update') });
    if (!yes) {
      return;
    }
    this.busy.set(true);
    this.message.set(null);
    try {
      const plan = await firstValueFrom(this.http.post<Plan>(`/api/v1/pack-updates/${encodeURIComponent(name)}/apply`, null));
      this.toasts.good(t('Update applied: {0} added, {1} changed, {2} switched off.', plan.add, plan.change, plan.off));
      this.plan.set({ ...plan, applied: true });
      await this.load();
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
