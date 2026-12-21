import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { errorsOf } from '../../core/entities';
import { t } from '../../core/i18n';
import { downloadSepa } from '../../core/sepa';
import { TranslatePipe } from '../../core/t.pipe';
import { Button, Checkbox, Field, Input } from '../../ui/controls';
import { formatDate, formatNumber } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { Select, SelectOption } from '../../ui/select';
import { Toasts } from '../../ui/toast';

interface RunRow {
  documentId: string;
  code: string | null;
  date: string | null;
  dueDate: string | null;
  daysOverdue: number;
  partnerId: string;
  partner: string | null;
  currencyCode: string | null;
  open: number;
  openLcu: number;
  iban: string | null;
  bic: string | null;
}

interface Draft {
  id: string;
  code: string | null;
  categoryIds: string[];
  partner: string | null;
  lines: number;
  total: number;
  currencyCode: string | null;
}

/**
 * Payment run: the open supplier invoices due by a day. The person ticks the ones to pay and the bank account; the run makes one draft payment per supplier,
 * to check and post under Documents. Posted payments give the SEPA file for the bank. Nothing is posted or sent by itself.
 */
@Component({
  selector: 'app-payment-run',
  imports: [TranslatePipe, Button, Checkbox, Field, Icon, Input, Select],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head"><h1>{{ 'Payment run' | t }}</h1></div>
    <section class="form">
      <ui-field [label]="'Due by' | t"><input uiInput type="date" [value]="dueBy()" (change)="chooseDue($any($event.target).value)" /></ui-field>
      <ui-field [label]="'Bank' | t" [required]="true"><ui-select [options]="banks()" [value]="bank()" (valueChange)="bank.set($event)" /></ui-field>
      <ui-field [label]="'Payment day' | t"><input uiInput type="date" [value]="day()" (change)="day.set($any($event.target).value || day())" /></ui-field>
      <div class="actions"><button uiButton variant="primary" [disabled]="busy() || !bank() || !ticked().length" (click)="make()">{{ 'Make the draft payments' | t }}</button></div>
    </section>
    <p class="muted">{{ 'One draft payment per supplier, one line per invoice. Check and post them under Documents, then download the SEPA file for the bank (euro only).' | t }}</p>
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
    @if (drafts().length) {
      <h2>{{ 'Draft payments made' | t }}</h2>
      <table>
        <thead><tr><th>{{ 'Document' | t }}</th><th>{{ 'Client or supplier' | t }}</th><th class="num">{{ 'Lines' | t }}</th><th class="num">{{ 'Total' | t }}</th></tr></thead>
        <tbody>
          @for (d of drafts(); track d.id) {
            <tr><td><button uiButton variant="quiet" size="small" (click)="open(d)">{{ d.code }}</button></td><td>{{ d.partner }}</td><td class="num">{{ d.lines }}</td>
              <td class="num">{{ n(d.total) }} {{ d.currencyCode }}</td></tr>
          }
        </tbody>
      </table>
      <div class="actions"><button uiButton [disabled]="busy()" (click)="sepa()">{{ 'SEPA file' | t }}</button></div>
    }
    @if (rows().length) {
      <table>
        <thead><tr>
          <th><ui-checkbox [checked]="allTicked()" (checkedChange)="tickAll($event)" [attr.aria-label]="'All' | t" /></th>
          <th>{{ 'Document' | t }}</th><th>{{ 'Client or supplier' | t }}</th><th>{{ 'Due' | t }}</th><th class="num">{{ 'Days overdue' | t }}</th>
          <th class="num">{{ 'Open' | t }}</th><th>{{ 'Currency' | t }}</th><th>{{ 'IBAN' | t }}</th>
        </tr></thead>
        <tbody>
          @for (r of rows(); track r.documentId) {
            <tr>
              <td><ui-checkbox [checked]="isTicked(r.documentId)" (checkedChange)="tick(r.documentId, $event)" [attr.aria-label]="r.code" /></td>
              <td>{{ r.code }}</td><td>{{ r.partner }}</td><td>{{ d(r.dueDate ?? r.date) }}</td><td class="num">{{ r.daysOverdue }}</td>
              <td class="num">{{ n(r.open) }}</td><td>{{ r.currencyCode }}</td><td>{{ r.iban ?? ('None' | t) }}</td>
            </tr>
          }
        </tbody>
      </table>
      <p class="muted">{{ '{0} ticked.' | t: ticked().length }}</p>
    } @else {
      <p class="muted">{{ 'No open supplier invoice is due by then.' | t }}</p>
    }
  `,
  styleUrl: './operations.scss',
})
export class PaymentRun {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly toasts = inject(Toasts);

  protected readonly n = formatNumber;
  protected readonly d = formatDate;
  protected readonly dueBy = signal(new Date().toISOString().slice(0, 10));
  protected readonly day = signal(new Date().toISOString().slice(0, 10));
  protected readonly banks = signal<SelectOption[]>([]);
  protected readonly bank = signal<string | null>(null);
  protected readonly rows = signal<RunRow[]>([]);
  protected readonly chosen = signal<ReadonlySet<string>>(new Set());
  protected readonly ticked = computed(() => this.rows().filter(r => this.chosen().has(r.documentId)).map(r => r.documentId));
  protected readonly allTicked = computed(() => this.rows().length > 0 && this.ticked().length === this.rows().length);
  protected readonly drafts = signal<Draft[]>([]);
  protected readonly message = signal<string | null>(null);
  protected readonly busy = signal(false);

  constructor() {
    void this.loadBanks();
    void this.load();
  }

  protected chooseDue(day: string): void {
    if (day) {
      this.dueBy.set(day);
      void this.load();
    }
  }

  protected isTicked(id: string): boolean {
    return this.chosen().has(id);
  }

  protected tick(id: string, on: boolean): void {
    const next = new Set(this.chosen());
    if (on) {
      next.add(id);
    } else {
      next.delete(id);
    }
    this.chosen.set(next);
  }

  protected tickAll(on: boolean): void {
    this.chosen.set(on ? new Set(this.rows().map(r => r.documentId)) : new Set());
  }

  private async loadBanks(): Promise<void> {
    try {
      const banks = await firstValueFrom(this.http.get<{ id: string; name: string | null }[]>('/api/v1/bank-statements/banks'));
      this.banks.set(banks.map(b => ({ value: b.id, label: b.name ?? '' })));
      if (banks.length === 1) {
        this.bank.set(banks[0].id);
      }
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  private async load(): Promise<void> {
    this.message.set(null);
    try {
      const preview = await firstValueFrom(this.http.get<{ rows: RunRow[] }>('/api/v1/payment-run', { params: { dueBy: this.dueBy() } }));
      this.rows.set(preview.rows);
      const still = new Set(preview.rows.map(r => r.documentId));
      this.chosen.set(new Set([...this.chosen()].filter(id => still.has(id))));
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  protected async make(): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    try {
      const drafts = await firstValueFrom(this.http.post<Draft[]>('/api/v1/payment-run/drafts', { bankId: this.bank(), date: this.day(), documentIds: this.ticked() }));
      this.drafts.set(drafts);
      this.chosen.set(new Set());
      this.toasts.good(t('{0} draft payments made.', drafts.length));
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  protected async open(draft: Draft): Promise<void> {
    const category = draft.categoryIds?.[0];
    if (category) {
      await this.router.navigate(['/documents', category, draft.id]);
    }
  }

  protected async sepa(): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    try {
      await downloadSepa(this.http, this.drafts().map(d => d.id), `SEPA-${this.day()}.xml`);
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
