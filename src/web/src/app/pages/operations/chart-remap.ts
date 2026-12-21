import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { EntityApi, REGISTERS, errorsOf } from '../../core/entities';
import { t } from '../../core/i18n';
import { TranslatePipe } from '../../core/t.pipe';
import { Button, Field, Input } from '../../ui/controls';
import { formatNumber, textIn } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { Select, SelectOption } from '../../ui/select';
import { Toasts } from '../../ui/toast';

interface RemapRow {
  accountId: string;
  account: string | null;
  accountName: string | null;
  mapped: number;
  held: number;
  difference: number;
}

interface Preview {
  chart: string | null;
  journals: { id: string; code: string | null; name: string }[];
  unmapped: string[];
  mappedTwice: string[];
  pendingDraftId: string | null;
  pendingDraft: string | null;
  rows: RemapRow[];
}

/**
 * Re-map a period: after the company changed its account mapping, a chart's past entries are compared with what today's mapping gives. A person presses
 * the button, which makes a draft of the chart's group adjustment journal with the differences, to check and post. Nothing runs by itself.
 */
@Component({
  selector: 'app-chart-remap',
  imports: [TranslatePipe, Button, Field, Icon, Input, Select],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head"><h1>{{ 'Re-map a period' | t }}</h1></div>
    <section class="form">
      <ui-field [label]="'Chart' | t"><ui-select [options]="charts()" [value]="chartId()" (valueChange)="chartId.set($event); load()" /></ui-field>
      <ui-field [label]="'From' | t"><input uiInput type="date" [value]="from()" (change)="setFrom($any($event.target).value)" /></ui-field>
      <ui-field [label]="'To' | t"><input uiInput type="date" [value]="to()" (change)="setTo($any($event.target).value)" /></ui-field>
      @if (journalOptions().length > 1) {
        <ui-field [label]="'Group adjustment journal' | t"><ui-select [options]="journalOptions()" [value]="journalId()" (valueChange)="journalId.set($event)" /></ui-field>
      }
      <div class="actions"><button uiButton variant="primary" [disabled]="busy() || !ready()" (click)="make()">{{ 'Make the draft' | t }}</button></div>
    </section>
    <p class="muted">{{ 'The current account mapping applied to the statutory entries of the period, compared with what the chart holds from mapping and earlier re-maps. Adjustments posted to the chart by hand are left out. The differences are made as a draft: check it and post it under Documents.' | t }}</p>
    @if (preview(); as p) {
      @if (p.unmapped.length) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ 'Map these accounts first: {0}' | t: p.unmapped.join(', ') }}</p> }
      @if (p.mappedTwice.length) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ 'These accounts are mapped twice: {0}' | t: p.mappedTwice.join(', ') }}</p> }
      @if (p.pendingDraft) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ '{0} is a re-map of this chart not posted yet: post it or delete it first.' | t: p.pendingDraft }}</p> }
      @if (!p.journals.length) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ 'The chart has no group adjustment journal: make one in System settings › Document types.' | t }}</p> }
    }
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
    @if (rows().length) {
      <table>
        <thead><tr>
          <th>{{ 'Account' | t }}</th><th class="num">{{ 'By the current mapping' | t }}</th><th class="num">{{ 'The chart holds' | t }}</th><th class="num">{{ 'Difference' | t }}</th>
        </tr></thead>
        <tbody>
          @for (r of rows(); track r.accountId) {
            <tr><td>{{ r.account }} {{ r.accountName }}</td><td class="num">{{ n(r.mapped) }}</td><td class="num">{{ n(r.held) }}</td><td class="num">{{ n(r.difference) }}</td></tr>
          }
        </tbody>
      </table>
    } @else if (preview()) {
      <p class="muted">{{ 'The chart holds what the current mapping gives.' | t }}</p>
    }
  `,
  styleUrl: './operations.scss',
})
export class ChartRemap {
  private readonly http = inject(HttpClient);
  private readonly entities = inject(EntityApi);
  private readonly router = inject(Router);
  private readonly toasts = inject(Toasts);

  protected readonly n = formatNumber;
  private readonly today = new Date().toISOString().slice(0, 10);
  protected readonly from = signal(`${this.today.slice(0, 4)}-01-01`);
  protected readonly to = signal(this.today);
  protected readonly charts = signal<SelectOption<string | null>[]>([]);
  protected readonly chartId = signal<string | null>(null);
  protected readonly journalId = signal<string | null>(null);
  protected readonly preview = signal<Preview | null>(null);
  protected readonly rows = computed(() => this.preview()?.rows ?? []);
  protected readonly journalOptions = computed<SelectOption<string | null>[]>(() =>
    (this.preview()?.journals ?? []).map(j => ({ value: j.id as string | null, label: `${j.code ?? ''} ${j.name}`.trim() })));
  protected readonly ready = computed(() => {
    const p = this.preview();
    return !!p && p.rows.length > 0 && !p.unmapped.length && !p.mappedTwice.length && !p.pendingDraft && p.journals.length > 0
      && (p.journals.length === 1 || !!this.journalId());
  });
  protected readonly message = signal<string | null>(null);
  protected readonly busy = signal(false);

  constructor() {
    void this.loadCharts();
  }

  private async loadCharts(): Promise<void> {
    const charts = await this.entities.categories(REGISTERS['charts']).catch(() => []);
    this.charts.set(charts.filter(c => !c.idSup && c.id).map(c => ({ value: c.id as string | null, label: `${c.code ?? ''} ${textIn(c.name)}`.trim() })));
  }

  protected setFrom(day: string): void {
    if (day) {
      this.from.set(day);
      void this.load();
    }
  }

  protected setTo(day: string): void {
    if (day) {
      this.to.set(day);
      void this.load();
    }
  }

  protected async load(): Promise<void> {
    const chart = this.chartId();
    this.message.set(null);
    this.preview.set(null);
    if (!chart) {
      return;
    }
    try {
      this.preview.set(await firstValueFrom(this.http.get<Preview>('/api/v1/chart-remap', { params: { chartCategoryId: chart, from: this.from(), to: this.to() } })));
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  protected async make(): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    try {
      const draft = await firstValueFrom(this.http.post<{ id: string; code: string | null; categoryIds?: string[]; lines: number }>('/api/v1/chart-remap/draft',
        { chartCategoryId: this.chartId(), from: this.from(), to: this.to(), journalTypeId: this.journalId() }));
      this.toasts.good(t('{0} made as a draft.', draft.code ?? ''));
      const category = draft.categoryIds?.[0];
      if (category) {
        await this.router.navigate(['/documents', category, draft.id]);
      }
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
