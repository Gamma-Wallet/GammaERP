import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { attempt, orElse } from '../../core/async';
import { FiskalizimiApi, FiskalizimiItem, SupplierInvoiceDetail, SupplierInvoiceRow } from '../../core/fiskalizimi';
import { language, t } from '../../core/i18n';
import { TranslatePipe } from '../../core/t.pipe';
import { Button, Field } from '../../ui/controls';
import { DateInput } from '../../ui/date-input';
import { textOf } from '../../ui/events';
import { Icon } from '../../ui/icon';
import { Toasts } from '../../ui/toast';
import { monthSoFar } from './fiskalizimi-period';

/** Fiskalizimi › Supplier invoices: what the tax system holds for the company, paired to products and made into draft purchase documents. */
@Component({
  selector: 'app-fiskalizimi-purchases',
  imports: [DateInput, TranslatePipe, Button, Icon, Field],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './fiskalizimi-shared.css',
  template: `
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
        <div class="filters">
          <ui-field [label]="'From' | t"><ui-date [value]="period().from" (valueChange)="period.set({ from: $event, to: period().to })" /></ui-field>
          <ui-field [label]="'To' | t"><ui-date [value]="period().to" (valueChange)="period.set({ from: period().from, to: $event })" /></ui-field>
          <button uiButton variant="primary" [disabled]="busy()" (click)="loadPurchases(1)">{{ busy() ? ('Asking…' | t) : ('Fetch from the tax system' | t) }}</button>
        </div>
        @if (purchases(); as p) {
          <table class="grid">
            <thead><tr><th>{{ 'Date' | t }}</th><th>{{ 'Number' | t }}</th><th>{{ 'Supplier' | t }}</th><th>NIPT</th><th class="n">{{ 'VAT' | t }}</th><th class="n">{{ 'Total' | t }}</th><th></th></tr></thead>
            <tbody>
              @for (x of p.rows; track x.fic) {
                <tr [class.current]="detail()?.invoice?.fic === x.fic">
                  <td>{{ x.issuedOn?.slice(0, 10) }}</td>
                  <td>{{ x.number }} @if (x.isEinvoice) { <small class="muted">e-invoice</small> } @if (x.isCorrective) { <small class="muted">{{ 'credit note' | t }}</small> }</td>
                  <td>{{ x.supplierName }}</td>
                  <td>{{ x.supplierNipt }}</td>
                  <td class="n">{{ x.vat }}</td>
                  <td class="n">{{ x.total }}</td>
                  <td class="actions">
                    @if (x.importedCode) { <span class="muted">{{ 'In the ERP as {0}' | t: x.importedCode }}</span> }
                    @else { <button uiButton size="small" [disabled]="busy()" (click)="openInvoice(x)">{{ 'Open' | t }}</button> }
                  </td>
                </tr>
              } @empty {
                <tr><td colspan="7" class="muted">{{ 'No supplier invoices in this period.' | t }}</td></tr>
              }
            </tbody>
          </table>
          @if (p.more || p.page > 1) {
            <div class="pager">
              <button uiButton variant="quiet" [disabled]="p.page <= 1 || busy()" (click)="loadPurchases(p.page - 1)">{{ 'Previous' | t }}</button>
              <span>{{ p.page }}</span>
              <button uiButton variant="quiet" [disabled]="!p.more || busy()" (click)="loadPurchases(p.page + 1)">{{ 'Next' | t }}</button>
            </div>
          }
        }
        @if (detail(); as v) {
          <section class="card wide">
            <h2>{{ v.invoice.supplierName }} · {{ v.invoice.number }}</h2>
            <p>@if (v.supplierFound) { {{ 'Supplier: {0}' | t: v.supplierFound }} } @else { {{ 'A new supplier: it is created from the invoice (NIPT, address, city).' | t }} }</p>
            <table class="grid">
              <thead><tr><th>{{ 'Supplier item' | t }}</th><th class="n">{{ 'Quantity' | t }}</th><th class="n">{{ 'Price' | t }}</th><th class="n">{{ 'VAT' | t }}</th><th class="n">{{ 'Total' | t }}</th><th>{{ 'Product' | t }}</th></tr></thead>
              <tbody>
                @for (l of v.lines; track l.index) {
                  <tr>
                    <td>{{ l.name }} @if (l.code) { <small class="muted">{{ l.code }}</small> }</td>
                    <td class="n">{{ l.quantity }} {{ l.unit }}</td>
                    <td class="n">{{ l.unitPriceNet }}</td>
                    <td class="n">{{ l.vatRate }}%</td>
                    <td class="n">{{ l.totalGross }}</td>
                    <td>
                      @if (l.productId) { {{ l.productName }} }
                      @else {
                        <div class="pick">
                          <input class="control" [placeholder]="'Search a product' | t" [attr.aria-label]="'Search a product' | t" (input)="search(l.index, textOf($event))" />
                          <select class="control" [attr.aria-label]="'Product' | t" (change)="pick(l.index, textOf($event))">
                            <option value="">—</option>
                            @for (o of found()[l.index] ?? []; track o.id) { <option [value]="o.id" [selected]="picked()[l.index] === o.id">{{ o.name }} @if (o.code) { ({{ o.code }}) }</option> }
                          </select>
                        </div>
                      }
                    </td>
                  </tr>
                }
              </tbody>
            </table>
            <footer>
              <button uiButton variant="quiet" (click)="detail.set(null)">{{ 'Close' | t }}</button>
              <span class="spacer"></span>
              <button uiButton variant="primary" [disabled]="busy() || !allPaired()" (click)="createDraft(v)">{{ 'Make a draft' | t }}</button>
            </footer>
          </section>
        }
  `,
})
export class FiskalizimiPurchases {
  protected readonly textOf = textOf;
  private readonly api = inject(FiskalizimiApi);
  private readonly toasts = inject(Toasts);

  protected readonly busy = signal(false);
  protected readonly message = signal<string | null>(null);
  protected readonly period = signal(monthSoFar());
  protected readonly purchases = signal<{ rows: SupplierInvoiceRow[]; page: number; more: boolean } | null>(null);
  protected readonly detail = signal<SupplierInvoiceDetail | null>(null);
  protected readonly found = signal<Partial<Record<number, FiskalizimiItem[]>>>({});
  protected readonly picked = signal<Partial<Record<number, string>>>({});
  protected readonly allPaired = computed(() => (this.detail()?.lines ?? []).every(l => l.productId || this.picked()[l.index]));

  protected async loadPurchases(page: number): Promise<void> {
    this.detail.set(null);
    await attempt(this.busy, this.message, async () => this.purchases.set(await this.api.supplierInvoices(this.period().from, this.period().to, page)));
  }

  protected async openInvoice(x: SupplierInvoiceRow): Promise<void> {
    this.found.set({});
    this.picked.set({});
    await attempt(this.busy, this.message, async () => this.detail.set(await this.api.supplierInvoice(x.fic, language())));
  }

  protected async search(index: number, term: string): Promise<void> {
    if (term.trim().length < 2) {
      return;
    }
    const items = await this.api.products(term, language()).catch(orElse([]));
    this.found.set({ ...this.found(), [index]: items });
    if (items.length === 1) {
      this.pick(index, items[0].id);
    }
  }

  protected pick(index: number, productId: string): void {
    const next = { ...this.picked() };
    if (productId) {
      next[index] = productId;
    } else {
      delete next[index];
    }
    this.picked.set(next);
  }

  protected async createDraft(v: SupplierInvoiceDetail): Promise<void> {
    await attempt(this.busy, this.message, async () => {
      const draft = await this.api.createDraft(v.invoice.fic, Object.entries(this.picked())
        .flatMap(([index, productId]) => productId ? [{ index: Number(index), productId }] : []));
      this.toasts.good(t('Draft {0} made: check it in the documents and post it.', draft.code ?? ''));
      this.detail.set(null);
      const list = this.purchases();
      if (list) {
        this.purchases.set({ ...list, rows: list.rows.map(r => r.fic === v.invoice.fic ? { ...r, importedDocumentId: draft.id, importedCode: draft.code } : r) });
      }
    });
  }
}
