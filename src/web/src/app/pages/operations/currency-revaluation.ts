import { DateInput } from '../../ui/date-input';
import { HttpClient } from '@angular/common/http';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { firstValueFrom } from 'rxjs';
import { errorsOf } from '../../core/entities';
import { t } from '../../core/i18n';
import { TranslatePipe } from '../../core/t.pipe';
import { Button, Field } from '../../ui/controls';
import { formatNumber } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { Toasts } from '../../ui/toast';

interface RevaluationRow {
  documentId: string;
  code: string | null;
  partner: string | null;
  receivable: boolean;
  currencyCode: string | null;
  openInCurrency: number;
  rate: number | null;
  carried: number;
  revalued: number | null;
  difference: number | null;
}

interface Preview {
  date: string;
  documentTypeId: string | null;
  documentType: string | null;
  rows: RevaluationRow[];
}

/**
 * Foreign-currency revaluation: the open invoices in another currency at a chosen day's rate. A person presses the button, which makes a draft of the
 * company's revaluation document to check and post; posting writes the differences as exchange gains or losses. Nothing runs by itself.
 */
@Component({
  selector: 'app-currency-revaluation',
  imports: [DateInput, TranslatePipe, Button, Field, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head"><h1>{{ 'Revalue foreign currency' | t }}</h1></div>
    <section class="form">
      <ui-field [label]="'Day' | t"><ui-date [value]="day()" (valueChange)="choose($event)" /></ui-field>
      <div class="actions"><button uiButton variant="primary" [disabled]="busy() || !changed() || !preview()?.documentTypeId" (click)="make()">{{ 'Make the draft' | t }}</button></div>
    </section>
    <p class="muted">{{ 'The revaluation is made as a draft: check it and post it under Documents. Later payments count from the revalued amount.' | t }}</p>
    @if (preview(); as p) {
      @if (!p.documentTypeId) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ 'No document type of the company revalues foreign currency.' | t }}</p> }
    }
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
    @if (rows().length) {
      <table>
        <thead><tr>
          <th>{{ 'Document' | t }}</th><th>{{ 'Client or supplier' | t }}</th><th>{{ 'Currency' | t }}</th><th class="num">{{ 'Open in currency' | t }}</th>
          <th class="num">{{ 'Rate' | t }}</th><th class="num">{{ 'Carried' | t }}</th><th class="num">{{ 'At the rate' | t }}</th><th class="num">{{ 'Difference' | t }}</th>
        </tr></thead>
        <tbody>
          @for (r of rows(); track r.documentId) {
            <tr>
              <td>{{ r.code }}</td><td>{{ r.partner }} · {{ (r.receivable ? 'Receivable' : 'Payable') | t }}</td><td>{{ r.currencyCode }}</td>
              <td class="num">{{ n(r.openInCurrency) }}</td><td class="num">{{ r.rate === null ? ('No rate' | t) : r.rate }}</td><td class="num">{{ n(r.carried) }}</td>
              <td class="num">{{ r.revalued === null ? '' : n(r.revalued) }}</td><td class="num">{{ r.difference === null ? '' : n(r.difference) }}</td>
            </tr>
          }
        </tbody>
      </table>
    } @else {
      <p class="muted">{{ 'No open invoice in another currency.' | t }}</p>
    }
  `,
  styleUrl: './operations.scss',
})
export class CurrencyRevaluation {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);
  private readonly toasts = inject(Toasts);

  protected readonly n = formatNumber;
  protected readonly day = signal(new Date().toISOString().slice(0, 10));
  protected readonly preview = signal<Preview | null>(null);
  protected readonly rows = computed(() => this.preview()?.rows ?? []);
  protected readonly changed = computed(() => this.rows().some(r => !!r.difference));
  protected readonly message = signal<string | null>(null);
  protected readonly busy = signal(false);

  constructor() {
    void this.load();
  }

  protected choose(day: string): void {
    if (day) {
      this.day.set(day);
      void this.load();
    }
  }

  private async load(): Promise<void> {
    this.message.set(null);
    try {
      this.preview.set(await firstValueFrom(this.http.get<Preview>('/api/v1/currency-revaluation', { params: { date: this.day() } })));
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  protected async make(): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    try {
      const draft = await firstValueFrom(this.http.post<{ id: string; code: string | null; categoryIds?: string[]; lines: number }>('/api/v1/currency-revaluation/draft', null,
        { params: { date: this.day() } }));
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
