import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { DomSanitizer, SafeUrl } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { attempt } from '../../core/async';
import { FiskalizimiApi, FiskalizimiRegisterPage, NotSentDocument, NotSentPage } from '../../core/fiskalizimi';
import { language, t } from '../../core/i18n';
import { FiscalReceipt } from '../../core/pos';
import { TranslatePipe } from '../../core/t.pipe';
import { Button, Field } from '../../ui/controls';
import { DateInput } from '../../ui/date-input';
import { textOf } from '../../ui/events';
import { formatDate, formatNumber } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { Toasts } from '../../ui/toast';
import { monthSoFar } from './fiskalizimi-period';

/** Fiskalizimi › Fiscal register: what went to the tax system, Send again, the easyPos PDFs, and the posted documents that never reached it. */
@Component({
  selector: 'app-fiskalizimi-register',
  imports: [DateInput, RouterLink, TranslatePipe, Button, Icon, Field],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './fiskalizimi-shared.css',
  template: `
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
        @if (notSent(); as ns) {
          @if (ns.total > 0) {
            <section class="card not-sent" role="region" [attr.aria-label]="'Posted, never sent' | t">
              <h2>{{ 'Posted, never sent' | t }} <span class="muted">{{ ns.total }}</span></h2>
              <p class="muted">{{ 'The server stopped after these were posted and before they reached the tax system, so they have no receipt. Send each one: it goes as its posting would have, and can never make a second fiscal bill.' | t }}</p>
              <table class="grid">
                <thead><tr><th>{{ 'Number' | t }}</th><th>{{ 'Posting date' | t }}</th><th>{{ 'Client or supplier' | t }}</th><th class="n">{{ 'Total' | t }}</th><th></th></tr></thead>
                <tbody>
                  @for (d of ns.rows; track d.id) {
                    <tr>
                      <td>@if (d.categoryId) { <a [routerLink]="['/documents', d.categoryId, d.id]">{{ d.code }}</a> } @else { {{ d.code }} }</td>
                      <td>{{ day(d.postingDate) }}</td>
                      <td>{{ d.party }}</td>
                      <td class="n">{{ amount(d.total) }}</td>
                      <td class="actions"><button uiButton size="small" [disabled]="busy()" (click)="sendNotSent(d)">{{ 'Send' | t }}</button></td>
                    </tr>
                  }
                </tbody>
              </table>
              @if (ns.total > ns.rows.length) { <p class="muted">{{ 'The first {0} are shown; send them and the next ones follow.' | t: ns.rows.length }}</p> }
            </section>
          }
        }
        <div class="filters">
          <ui-field [label]="'From' | t"><ui-date [value]="filter().from" (valueChange)="setFilter({ from: $event })" /></ui-field>
          <ui-field [label]="'To' | t"><ui-date [value]="filter().to" (valueChange)="setFilter({ to: $event })" /></ui-field>
          <ui-field [label]="'Status' | t">
            <select class="control" [value]="filter().status" (change)="setFilter({ status: textOf($event) })">
              @for (x of statuses; track x.id) { <option [value]="x.id" [selected]="filter().status === x.id">{{ x.label | t }}</option> }
            </select>
          </ui-field>
          <ui-field [label]="'Kind' | t">
            <select class="control" [value]="filter().operation" (change)="setFilter({ operation: textOf($event) })">
              @for (x of operations; track x.id) { <option [value]="x.id" [selected]="filter().operation === x.id">{{ x.label | t }}</option> }
            </select>
          </ui-field>
        </div>
        @if (register(); as r) {
          <table class="grid">
            <thead><tr><th>{{ 'Sent' | t }}</th><th>{{ 'Document' | t }}</th><th>{{ 'Kind' | t }}</th><th>{{ 'Status' | t }}</th><th>{{ 'Fiscal number' | t }}</th><th>NIVF</th><th class="n">{{ 'Amount' | t }}</th><th></th></tr></thead>
            <tbody>
              @for (x of r.rows; track x.id) {
                <tr>
                  <td>{{ when(x.declaredOn) }}</td>
                  <td>{{ x.bill }}</td>
                  <td>{{ operationLabel(x.operation) | t }}</td>
                  <td [class.bad]="x.status === 'Refused' || x.status === 'Declared'">{{ statusLabel(x.status) | t }}@if (x.errors) { <br /><small class="muted">{{ x.errors }}</small> }</td>
                  <td>{{ x.invoiceNumber }}</td>
                  <td><code>{{ x.authorityCode }}</code></td>
                  <td class="n">{{ x.amount ?? '' }}</td>
                  <td class="actions">
                    @if (x.status === 'Declared' || x.status === 'Refused') {
                      <button uiButton size="small" [disabled]="busy()" (click)="sendAgain(x)">{{ 'Send again' | t }}</button>
                    } @else if (x.hash) {
                      <button uiButton size="small" variant="quiet" [disabled]="busy()" (click)="easyPosPdf(x, x.eic ? 'eInvoice' : 'A4')">PDF</button>
                      <button uiButton size="small" variant="quiet" [disabled]="busy()" (click)="easyPosPdf(x, 'receipt')">{{ 'Receipt' | t }}</button>
                    }
                  </td>
                </tr>
              } @empty {
                <tr><td colspan="8" class="muted">{{ 'Nothing in this period.' | t }}</td></tr>
              }
            </tbody>
          </table>
          <div class="pager">
            <button uiButton variant="quiet" [disabled]="r.page <= 1 || busy()" (click)="setFilter({ page: r.page - 1 })">{{ 'Previous' | t }}</button>
            <span>{{ r.page }} / {{ pages(r) }} · {{ r.total }}</span>
            <button uiButton variant="quiet" [disabled]="r.page >= pages(r) || busy()" (click)="setFilter({ page: r.page + 1 })">{{ 'Next' | t }}</button>
          </div>
        }
        @if (preview(); as img) {
          <section class="card preview">
            <img [src]="img" alt="" />
            <footer><span class="spacer"></span><button uiButton variant="quiet" (click)="preview.set(null)">{{ 'Close' | t }}</button></footer>
          </section>
        }
  `,
})
export class FiskalizimiRegister {
  protected readonly textOf = textOf;
  private readonly api = inject(FiskalizimiApi);
  private readonly toasts = inject(Toasts);
  private readonly sanitizer = inject(DomSanitizer);

  protected readonly statuses = [
    { id: '', label: 'All' }, { id: 'Confirmed', label: 'Fiscalised' }, { id: 'NotFiscalised', label: 'Not fiscalised' }, { id: 'Refused', label: 'Refused' },
    { id: 'Cancelled', label: 'Cancelled' }, { id: 'Corrected', label: 'Corrected' },
  ];
  protected readonly operations = [
    { id: '', label: 'All' }, { id: 'Invoice', label: 'Bill or invoice' }, { id: 'Cancellation', label: 'Cancellation' }, { id: 'Correction', label: 'Correction' },
    { id: 'OpeningCash', label: 'Opening cash' }, { id: 'Deposit', label: 'Cash deposit' }, { id: 'Withdraw', label: 'Cash withdrawal' },
    { id: 'SupplierInvoice', label: 'Supplier invoice' },
  ];

  protected readonly busy = signal(false);
  protected readonly message = signal<string | null>(null);
  protected readonly filter = signal({ ...monthSoFar(), status: '', operation: '', page: 1 });
  protected readonly register = signal<FiskalizimiRegisterPage | null>(null);
  protected readonly notSent = signal<NotSentPage | null>(null);
  protected readonly preview = signal<SafeUrl | null>(null);

  constructor() {
    void this.loadRegister();
    void this.loadNotSent();
  }

  protected when(value: string | null | undefined): string {
    return formatDate(value, true);
  }

  protected day(value: string | null | undefined): string {
    return formatDate(value);
  }

  protected amount(value: number): string {
    return formatNumber(value);
  }

  protected statusLabel(status: string): string {
    return status === 'Confirmed' ? 'Fiscalised' : status === 'Declared' ? 'Not fiscalised' : status;
  }

  protected operationLabel(operation: string | undefined): string {
    return this.operations.find(o => o.id === operation)?.label ?? operation ?? '';
  }

  protected pages(r: FiskalizimiRegisterPage): number {
    return Math.max(1, Math.ceil(r.total / r.pageSize));
  }

  protected setFilter(change: Partial<{ from: string; to: string; status: string; operation: string; page: number }>): void {
    this.filter.set({ ...this.filter(), page: 1, ...change });
    void this.loadRegister();
  }

  private async loadRegister(): Promise<void> {
    await attempt(this.busy, this.message, async () => this.register.set(await this.api.register(this.filter())));
  }

  private async loadNotSent(): Promise<void> {
    await attempt(this.busy, this.message, async () => this.notSent.set(await this.api.notSent()));
  }

  protected async sendNotSent(d: NotSentDocument): Promise<void> {
    await attempt(this.busy, this.message, async () => {
      const sent = await this.api.sendNotSent(d.id);
      this.notSent.set(await this.api.notSent());
      this.register.set(await this.api.register(this.filter()));
      if (sent.status === 'Confirmed') {
        this.toasts.good(t('Fiscalised: {0}', sent.authorityCode ?? ''));
      } else {
        this.message.set(sent.errors ?? t('Not fiscalised'));
      }
    });
  }

  protected async sendAgain(r: FiscalReceipt): Promise<void> {
    await attempt(this.busy, this.message, async () => {
      const again = await this.api.sendAgain(r.id);
      const page = this.register();
      if (page) {
        this.register.set({ ...page, rows: page.rows.map(x => x.id === again.id ? again : x) });
      }
      if (again.status === 'Confirmed') {
        this.toasts.good(t('Fiscalised: {0}', again.authorityCode ?? ''));
      } else {
        this.message.set(again.errors ?? t('Not fiscalised'));
      }
    });
  }

  protected async easyPosPdf(r: FiscalReceipt, type: 'A4' | 'receipt' | 'eInvoice'): Promise<void> {
    await attempt(this.busy, this.message, async () => {
      const file = await this.api.pdf(r.id, type, type === 'receipt' ? 80 : null, language());
      const url = URL.createObjectURL(file);
      if (file.type.startsWith('image/')) {
        this.preview.set(this.sanitizer.bypassSecurityTrustUrl(url));
      } else {
        window.open(url, '_blank', 'noopener');
      }
    });
  }
}
