import { DateInput } from '../../ui/date-input';
import { formatDate, formatNumber } from '../../ui/format';
import { RouterLink } from '@angular/router';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DomSanitizer, SafeUrl } from '@angular/platform-browser';
import { errorsOf } from '../../core/entities';
import {
  Fiskalizimi as FiskalizimiData, FiskalizimiApi, FiskalizimiCodes, FiskalizimiItem, FiskalizimiOperator, FiskalizimiRegisterPage, NotSentDocument, NotSentPage, SupplierInvoiceDetail,
  SupplierInvoiceRow, codesOf,
} from '../../core/fiskalizimi';
import { language, t } from '../../core/i18n';
import { FiscalReceipt } from '../../core/pos';
import { TranslatePipe } from '../../core/t.pipe';
import { Button, Checkbox, Field, Input } from '../../ui/controls';
import { Dialogs } from '../../ui/dialog';
import { Icon } from '../../ui/icon';
import { Toasts } from '../../ui/toast';

type Tab = 'settings' | 'register' | 'purchases';

/** The month so far, as from/to dates. */
function monthSoFar(): { from: string; to: string } {
  const today = new Date();
  const iso = (d: Date) => `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`;
  return { from: iso(new Date(today.getFullYear(), today.getMonth(), 1)), to: iso(today) };
}

/**
 * Settings › Fiskalizimi (Albania, the founder 2026-12-19): the company's easyPos connection (one token, one device), the codes easyPos needs for the
 * company's VAT groups, payment methods and units, the documents that are fiscalised, the fiscal register with Send again, and the supplier invoices
 * the tax system holds for the company, made into draft purchase documents. Administrators only; only a company of a country the configuration names.
 */
@Component({
  selector: 'app-fiskalizimi',
  imports: [DateInput, RouterLink, TranslatePipe, Button, Checkbox, Icon, Field, Input],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head"><h1>{{ 'Fiskalizimi' | t }}</h1></div>
    <p class="muted intro">{{ 'Every bill and invoice of a fiscalised type is reported to the tax authority through easyPos when it is posted, whatever the payment method; the printed bill carries the QR code easyPos returns. A reversal of a fiscalised bill cancels or corrects it there.' | t }}</p>
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
    @if (data(); as d) {
      @if (!d.available) {
        <p class="message" role="alert">{{ d.unavailable }}</p>
      } @else {
        <nav class="tabs" role="tablist">
          @for (x of tabs; track x.id) {
            <button type="button" role="tab" [attr.aria-selected]="tab() === x.id" [class.current]="tab() === x.id" (click)="open(x.id)">{{ x.label | t }}</button>
          }
        </nav>

        @switch (tab()) {
          @case ('settings') {
            @if (d.settings; as s) {
              <dl class="review">
                <dt>{{ 'Server' | t }}</dt><dd>easyPos · {{ s.environment }} · <code>{{ s.apiBase }}</code></dd>
                <dt>{{ 'NIPT' | t }}</dt><dd>{{ s.nipt }}</dd>
                <dt>{{ 'Token' | t }}</dt><dd>@if (s.tokenReadable) { {{ 'Set' | t }} · {{ s.tokenFingerprint }} } @else { <strong>{{ 'Enter it again' | t }}</strong> }</dd>
                @if (s.checkedOn) { <dt>{{ 'Checked' | t }}</dt><dd>{{ when(s.checkedOn) }}</dd> }
              </dl>
            } @else {
              <p>{{ 'The company has no easyPos connection yet. Ask easyPos (ESDP) for the token of the device, then paste it here.' | t }}</p>
            }

            <section class="card">
              <h2>{{ 'Connection' | t }}</h2>
              <ui-field [label]="'Server' | t" [required]="true">
                <select class="control" [value]="environment()" (change)="environment.set($any($event.target).value)">
                  @for (e of d.choices?.environments ?? []; track e.name) { <option [value]="e.name" [selected]="e.name === environment()">{{ e.name }}</option> }
                </select>
              </ui-field>
              <ui-field [label]="'Token' | t" [required]="!d.settings?.tokenSet" [hint]="d.settings?.tokenSet ? ('Set. Paste a new one only to replace it.' | t) : ('The device token easyPos gave. It is tested before it is saved, then never shown again.' | t)">
                <input uiInput type="password" autocomplete="off" [value]="token()" (input)="token.set($any($event.target).value)" />
              </ui-field>
              <ui-field [label]="'Integration name' | t" [hint]="'Sent to easyPos with every call (integration-app).' | t">
                <input uiInput [value]="integrationApp()" (input)="integrationApp.set($any($event.target).value)" />
              </ui-field>
              <ui-field [label]="'Operator' | t" [required]="true" [hint]="'The operator code every bill goes out with (one for the whole company).' | t">
                <div class="row">
                  <select class="control" [value]="codes().operator ?? ''" (change)="setCode({ operator: $any($event.target).value || null })">
                    <option value="">—</option>
                    @if (codes().operator && !hasOperator(codes().operator!)) { <option [value]="codes().operator" selected>{{ codes().operator }}</option> }
                    @for (o of operators(); track o.code) { <option [value]="o.code" [selected]="o.code === codes().operator">{{ o.name }} · {{ o.code }}</option> }
                  </select>
                  @if (d.settings) { <button uiButton variant="quiet" [disabled]="busy()" (click)="loadOperators()">{{ 'Load from easyPos' | t }}</button> }
                </div>
              </ui-field>
              <ui-checkbox [checked]="eInvoicing()" (checkedChange)="eInvoicing.set($event)">{{ 'E-invoicing: a buyer with a NIPT who pays by bank gets an e-invoice' | t }}</ui-checkbox>
              <ui-checkbox [checked]="autoOpeningCash()" (checkedChange)="autoOpeningCash.set($event)">{{ 'easyPos reports the opening cash by itself (the shift does not report it)' | t }}</ui-checkbox>
            </section>

            <section class="card">
              <h2>{{ 'VAT groups' | t }}</h2>
              <div class="map">
                @for (g of d.choices?.vatGroups ?? []; track g.id) {
                  <label>{{ g.name }} @if (g.rate !== null) { <span class="muted">({{ g.rate }}%)</span> }</label>
                  <select class="control" [value]="codes().vat[g.id] ?? ''" (change)="setMap('vat', g.id, $any($event.target).value)">
                    <option value="">—</option>
                    @for (c of d.choices?.vatCodes ?? []; track c.code) { <option [value]="c.code" [selected]="codes().vat[g.id] === c.code">{{ c.code }} · {{ c.label }}</option> }
                  </select>
                }
              </div>
            </section>

            <section class="card">
              <h2>{{ 'Payment methods' | t }}</h2>
              <div class="map">
                @for (m of d.choices?.paymentMethods ?? []; track m.id) {
                  <label>{{ m.name }}</label>
                  <select class="control" [value]="codes().payment[m.id] ?? ''" (change)="setMap('payment', m.id, $any($event.target).value)">
                    <option value="">—</option>
                    @for (c of d.choices?.paymentTypes ?? []; track c) { <option [value]="c" [selected]="codes().payment[m.id] === c">{{ c }}</option> }
                  </select>
                }
                <label>{{ 'A bill not paid yet' | t }}</label>
                <select class="control" [value]="codes().unpaidPayment ?? ''" (change)="setCode({ unpaidPayment: $any($event.target).value || null })">
                  <option value="">—</option>
                  @for (c of d.choices?.paymentTypes ?? []; track c) { <option [value]="c" [selected]="codes().unpaidPayment === c">{{ c }}</option> }
                </select>
              </div>
            </section>

            <section class="card">
              <h2>{{ 'Units' | t }}</h2>
              <div class="map">
                @for (u of d.choices?.units ?? []; track u.id) {
                  <label>{{ u.name }}</label>
                  <select class="control" [value]="codes().unit[u.id] ?? ''" (change)="setMap('unit', u.id, $any($event.target).value)">
                    <option value="">—</option>
                    @for (c of d.choices?.unitCodes ?? []; track c.code) { <option [value]="c.code" [selected]="codes().unit[u.id] === c.code">{{ c.code }} · {{ c.label }}</option> }
                  </select>
                }
                <label>{{ 'Any other unit' | t }}</label>
                <select class="control" [value]="codes().defaultUnit ?? ''" (change)="setCode({ defaultUnit: $any($event.target).value || null })">
                  <option value="">—</option>
                  @for (c of d.choices?.unitCodes ?? []; track c.code) { <option [value]="c.code" [selected]="codes().defaultUnit === c.code">{{ c.code }} · {{ c.label }}</option> }
                </select>
              </div>
            </section>

            <section class="card">
              <h2>{{ 'Bank account on the bill' | t }}</h2>
              <p class="muted">{{ 'Printed on a bill paid by bank transfer (ACCOUNT).' | t }}</p>
              <div class="map">
                @for (f of bankFields; track f.key) {
                  <label>{{ f.label | t }}</label>
                  <input uiInput [value]="bankValue(f.key)" (input)="setBank(f.key, $any($event.target).value)" />
                }
              </div>
            </section>

            <section class="card">
              <h2>{{ 'Documents that are fiscalised' | t }}</h2>
              <div class="ticks">
                @for (x of sales(); track x.id) {
                  <ui-checkbox [checked]="fiscalise().has(x.id)" (checkedChange)="tick(fiscalise, x.id, $event)">{{ x.name }}@if (typeNote(x); as n) { <span class="note">{{ n }}</span> }</ui-checkbox>
                }
              </div>
              <h3>{{ 'Cash put into the till (deposit)' | t }}</h3>
              <div class="ticks">
                @for (x of d.choices?.documentTypes ?? []; track x.id) {
                  @if (!x.isReversal) { <ui-checkbox [checked]="inList('deposit', x.id)" (checkedChange)="setCash('deposit', x.id, $event)">{{ x.name }}@if (typeNote(x); as n) { <span class="note">{{ n }}</span> }</ui-checkbox> }
                }
              </div>
              <h3>{{ 'Cash taken from the till (withdraw)' | t }}</h3>
              <div class="ticks">
                @for (x of d.choices?.documentTypes ?? []; track x.id) {
                  @if (!x.isReversal) { <ui-checkbox [checked]="inList('withdraw', x.id)" (checkedChange)="setCash('withdraw', x.id, $event)">{{ x.name }}@if (typeNote(x); as n) { <span class="note">{{ n }}</span> }</ui-checkbox> }
                }
              </div>
            </section>

            <section class="card">
              <h2>{{ 'Supplier invoices' | t }}</h2>
              <p class="muted">{{ 'What a supplier invoice from the tax system becomes: always a draft, checked and posted by a person.' | t }}</p>
              <div class="map">
                @for (f of purchaseFields; track f.key) {
                  <label>{{ f.label | t }}</label>
                  <select class="control" [value]="purchaseValue(f.key)" (change)="setPurchase(f.key, $any($event.target).value)">
                    <option value="">—</option>
                    @for (x of purchaseChoices(f.key); track x.id) { <option [value]="x.id" [selected]="purchaseValue(f.key) === x.id">{{ x.name }}@if (typeNote(x); as n) { ({{ n }}) }</option> }
                  </select>
                }
              </div>
            </section>

            <footer>
              @if (d.settings) { <button uiButton variant="quiet" [disabled]="busy()" (click)="switchOff()">{{ 'Switch off…' | t }}</button> }
              <span class="spacer"></span>
              <button uiButton variant="primary" [disabled]="busy() || (!d.settings?.tokenSet && !token().trim())" (click)="save()">{{ busy() ? ('Testing…' | t) : ('Test and save' | t) }}</button>
            </footer>
          }

          @case ('register') {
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
                <select class="control" [value]="filter().status" (change)="setFilter({ status: $any($event.target).value })">
                  @for (x of statuses; track x.id) { <option [value]="x.id" [selected]="filter().status === x.id">{{ x.label | t }}</option> }
                </select>
              </ui-field>
              <ui-field [label]="'Kind' | t">
                <select class="control" [value]="filter().operation" (change)="setFilter({ operation: $any($event.target).value })">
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
          }

          @case ('purchases') {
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
                              <input class="control" [placeholder]="'Search a product' | t" [attr.aria-label]="'Search a product' | t" (input)="search(l.index, $any($event.target).value)" />
                              <select class="control" [attr.aria-label]="'Product' | t" (change)="pick(l.index, $any($event.target).value)">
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
          }
        }
      }
    }
    @if (preview(); as img) {
      <section class="card preview">
        <img [src]="img" alt="" />
        <footer><span class="spacer"></span><button uiButton variant="quiet" (click)="preview.set(null)">{{ 'Close' | t }}</button></footer>
      </section>
    }
  `,
  styles: `
    :host { display: block; padding: var(--space-5) var(--space-6) var(--space-6); }
    h1 { font-size: var(--title-l); }
    h2 { font-size: var(--title-s); margin: 0; }
    h3 { margin: var(--space-2) 0 0; }
    .message { display: flex; align-items: center; gap: var(--space-2); padding: var(--space-3); border-radius: var(--radius); background: var(--critical-bg); color: var(--critical); }
    .head { display: flex; align-items: center; gap: var(--space-3); }
    .intro { max-width: 80ch; }
    .card.not-sent { margin-bottom: var(--space-4); border-left: 3px solid var(--warning); }
    .card.not-sent h2 { margin: 0 0 var(--space-2); font-size: var(--text-m, 1rem); }
    .tabs { display: flex; gap: var(--space-2); margin: var(--space-3) 0; border-bottom: 1px solid var(--line); }
    .tabs button { background: none; border: 0; padding: var(--space-2) var(--space-3); cursor: pointer; color: var(--ink-muted); border-bottom: 2px solid transparent; }
    .tabs button.current { color: var(--ink); border-bottom-color: var(--primary); }
    .review { display: grid; grid-template-columns: max-content 1fr; gap: var(--space-cell) var(--space-4); }
    .card { margin-top: var(--space-4); max-width: 760px; display: grid; gap: var(--space-2); padding: var(--space-4) var(--space-5); border: 1px solid var(--line); border-radius: var(--radius-l); background: var(--surface); }
    .card.wide { max-width: none; }
    .map { display: grid; grid-template-columns: minmax(180px, max-content) minmax(220px, 1fr); gap: var(--space-2) var(--space-3); align-items: center; }
    .ticks { display: flex; flex-wrap: wrap; gap: var(--space-2) var(--space-4); }
    .row, .pick { display: flex; gap: var(--space-2); align-items: center; }
    .filters { display: flex; flex-wrap: wrap; gap: var(--space-3); align-items: flex-end; margin-bottom: var(--space-3); }
    .grid { width: 100%; border-collapse: collapse; }
    .grid th, .grid td { text-align: left; padding: var(--space-cell) var(--space-2); border-bottom: 1px solid var(--line); vertical-align: top; }
    .grid .n { text-align: right; }
    .grid tr.current { background: var(--surface-sunken); }
    .grid .bad { color: var(--critical); }
    .actions { white-space: nowrap; text-align: right; }
    .pager { display: flex; gap: var(--space-3); align-items: center; justify-content: flex-end; margin-top: var(--space-2); }
    footer { display: flex; gap: var(--space-2); margin-top: var(--space-3); }
    .spacer { flex: 1; }
    .note { margin-left: var(--space-1); color: var(--ink-muted); font-size: var(--text-sm, 0.85em); }
    .preview img { max-width: 100%; }
    @media (max-width: 720px) { :host { padding: var(--space-4); } }
  `,
})
export class Fiskalizimi {
  private readonly api = inject(FiskalizimiApi);
  private readonly toasts = inject(Toasts);
  private readonly dialogs = inject(Dialogs);
  private readonly sanitizer = inject(DomSanitizer);

  protected readonly tabs: { id: Tab; label: string }[] = [
    { id: 'settings', label: 'Settings' }, { id: 'register', label: 'Fiscal register' }, { id: 'purchases', label: 'Supplier invoices' },
  ];
  protected readonly statuses = [
    { id: '', label: 'All' }, { id: 'Confirmed', label: 'Fiscalised' }, { id: 'NotFiscalised', label: 'Not fiscalised' }, { id: 'Refused', label: 'Refused' },
    { id: 'Cancelled', label: 'Cancelled' }, { id: 'Corrected', label: 'Corrected' },
  ];
  protected readonly operations = [
    { id: '', label: 'All' }, { id: 'Invoice', label: 'Bill or invoice' }, { id: 'Cancellation', label: 'Cancellation' }, { id: 'Correction', label: 'Correction' },
    { id: 'OpeningCash', label: 'Opening cash' }, { id: 'Deposit', label: 'Cash deposit' }, { id: 'Withdraw', label: 'Cash withdrawal' },
    { id: 'SupplierInvoice', label: 'Supplier invoice' },
  ];
  protected readonly bankFields: { key: keyof NonNullable<FiskalizimiCodes['bank']>; label: string }[] = [
    { key: 'iban', label: 'IBAN' }, { key: 'holder', label: 'Account holder' }, { key: 'bankName', label: 'Bank' }, { key: 'swift', label: 'SWIFT' },
    { key: 'country', label: 'Country' }, { key: 'countryCode', label: 'Country code' }, { key: 'currency', label: 'Currency' },
  ];
  protected readonly purchaseFields: { key: keyof NonNullable<FiskalizimiCodes['purchase']>; label: string }[] = [
    { key: 'documentTypeId', label: 'Purchase document type' }, { key: 'creditNoteTypeId', label: 'Supplier credit note type' },
    { key: 'costCenterId', label: 'Warehouse or cost centre' }, { key: 'supplierTypeId', label: 'New supplier: type' },
    { key: 'supplierCategoryId', label: 'New supplier: category' },
  ];

  protected readonly data = signal<FiskalizimiData | null>(null);
  protected readonly tab = signal<Tab>('settings');
  protected readonly busy = signal(false);
  protected readonly message = signal<string | null>(null);

  protected readonly environment = signal('Development');
  protected readonly token = signal('');
  protected readonly integrationApp = signal('');
  protected readonly eInvoicing = signal(false);
  protected readonly autoOpeningCash = signal(false);
  protected readonly codes = signal<FiskalizimiCodes>(codesOf(null));
  protected readonly fiscalise = signal<Set<string>>(new Set());
  protected readonly operators = signal<FiskalizimiOperator[]>([]);
  protected readonly sales = computed(() => (this.data()?.choices?.documentTypes ?? []));
  /** Document types whose name the company uses more than once: they show their folder and code, so they can be told apart. */
  private readonly repeated = computed(() => {
    const types = this.data()?.choices?.documentTypes ?? [];
    const count = new Map<string, number>();
    for (const x of types) { count.set(x.name, (count.get(x.name) ?? 0) + 1); }
    return new Set(types.filter(x => (count.get(x.name) ?? 0) > 1).map(x => x.id));
  });
  protected typeNote(x: FiskalizimiItem): string | null {
    if (!this.repeated().has(x.id)) { return null; }
    return [x.group, x.code].filter(Boolean).join(' · ') || null;
  }

  protected readonly filter = signal({ ...monthSoFar(), status: '', operation: '', page: 1 });
  protected readonly register = signal<FiskalizimiRegisterPage | null>(null);
  protected readonly notSent = signal<NotSentPage | null>(null);

  protected readonly period = signal(monthSoFar());
  protected readonly purchases = signal<{ rows: SupplierInvoiceRow[]; page: number; more: boolean } | null>(null);
  protected readonly detail = signal<SupplierInvoiceDetail | null>(null);
  protected readonly found = signal<Partial<Record<number, FiskalizimiItem[]>>>({});
  protected readonly picked = signal<Partial<Record<number, string>>>({});
  protected readonly allPaired = computed(() => (this.detail()?.lines ?? []).every(l => l.productId || this.picked()[l.index]));
  protected readonly preview = signal<SafeUrl | null>(null);

  constructor() {
    void this.load();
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

  protected hasOperator(code: string): boolean {
    return this.operators().some(o => o.code === code);
  }

  protected open(tab: Tab): void {
    this.tab.set(tab);
    this.message.set(null);
    if (tab === 'register' && !this.register()) {
      void this.loadRegister();
    }
    if (tab === 'register') {
      void this.loadNotSent();
    }
  }

  // ---------- Settings ----------

  private show(d: FiskalizimiData): void {
    this.data.set(d);
    const s = d.settings;
    this.environment.set(s?.environment ?? d.choices?.environments.at(0)?.name ?? 'Development');
    this.token.set('');
    this.integrationApp.set(s?.integrationApp ?? '');
    this.eInvoicing.set(s?.eInvoicing ?? false);
    this.autoOpeningCash.set(s?.autoOpeningCash ?? false);
    this.codes.set(codesOf(s?.codes));
    this.fiscalise.set(new Set((d.choices?.documentTypes ?? []).filter(x => x.fiscalise).map(x => x.id)));
  }

  private async load(): Promise<void> {
    try {
      this.show(await this.api.get(language()));
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  protected setCode(change: Partial<FiskalizimiCodes>): void {
    this.codes.set({ ...this.codes(), ...change });
  }

  protected setMap(map: 'vat' | 'payment' | 'unit', id: string, code: string): void {
    const next = { ...this.codes()[map] };
    if (code) {
      next[id] = code;
    } else {
      delete next[id];
    }
    this.setCode({ [map]: next });
  }

  protected bankValue(key: keyof NonNullable<FiskalizimiCodes['bank']>): string {
    return this.codes().bank?.[key] ?? '';
  }

  protected setBank(key: keyof NonNullable<FiskalizimiCodes['bank']>, value: string): void {
    this.setCode({ bank: { ...this.codes().bank, [key]: value.trim() || null } });
  }

  protected purchaseValue(key: keyof NonNullable<FiskalizimiCodes['purchase']>): string {
    return this.codes().purchase?.[key] ?? '';
  }

  protected setPurchase(key: keyof NonNullable<FiskalizimiCodes['purchase']>, value: string): void {
    this.setCode({ purchase: { ...this.codes().purchase, [key]: value || null } });
  }

  protected purchaseChoices(key: keyof NonNullable<FiskalizimiCodes['purchase']>): FiskalizimiItem[] {
    const c = this.data()?.choices;
    switch (key) {
      case 'costCenterId': return c?.costCenters ?? [];
      case 'supplierTypeId': return c?.partnerTypes ?? [];
      case 'supplierCategoryId': return c?.partnerCategories ?? [];
      default: return (c?.documentTypes ?? []).filter(x => !x.isReversal);
    }
  }

  protected inList(kind: 'deposit' | 'withdraw', id: string): boolean {
    return this.codes().cash?.[kind].includes(id) ?? false;
  }

  protected setCash(kind: 'deposit' | 'withdraw', id: string, on: boolean): void {
    const cash = this.codes().cash ?? { deposit: [], withdraw: [] };
    const list = cash[kind].filter(x => x !== id);
    this.setCode({ cash: { ...cash, [kind]: on ? [...list, id] : list } });
  }

  protected tick(set: typeof this.fiscalise, id: string, on: boolean): void {
    const next = new Set(set());
    if (on) {
      next.add(id);
    } else {
      next.delete(id);
    }
    set.set(next);
  }

  protected async loadOperators(): Promise<void> {
    await this.act(async () => this.operators.set(await this.api.operators()));
  }

  protected async save(): Promise<void> {
    await this.act(async () => {
      this.show(await this.api.save({
        environment: this.environment(), token: this.token().trim() || null, integrationApp: this.integrationApp().trim() || null, codes: this.codes(),
        autoOpeningCash: this.autoOpeningCash(), eInvoicing: this.eInvoicing(), fiscaliseTypeIds: [...this.fiscalise()],
      }));
      this.toasts.good(t('easyPos answered: Fiskalizimi is saved.'));
    });
  }

  protected async switchOff(): Promise<void> {
    const yes = await this.dialogs.confirm({ title: t('Switch Fiskalizimi off?'), message: t('Bills are no longer reported to the tax authority until it is set again. The register and its receipts are kept.'),
      confirmLabel: t('Switch off'), danger: true });
    if (yes) {
      await this.act(async () => {
        await this.api.switchOff();
        await this.load();
        this.toasts.good(t('Fiskalizimi switched off.'));
      });
    }
  }

  // ---------- Register ----------

  protected setFilter(change: Partial<{ from: string; to: string; status: string; operation: string; page: number }>): void {
    this.filter.set({ ...this.filter(), page: 1, ...change });
    void this.loadRegister();
  }

  private async loadRegister(): Promise<void> {
    await this.act(async () => this.register.set(await this.api.register(this.filter())));
  }

  private async loadNotSent(): Promise<void> {
    await this.act(async () => this.notSent.set(await this.api.notSent()));
  }

  protected async sendNotSent(d: NotSentDocument): Promise<void> {
    await this.act(async () => {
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
    await this.act(async () => {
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
    await this.act(async () => {
      const file = await this.api.pdf(r.id, type, type === 'receipt' ? 80 : null, language());
      const url = URL.createObjectURL(file);
      if (file.type.startsWith('image/')) {
        this.preview.set(this.sanitizer.bypassSecurityTrustUrl(url));
      } else {
        window.open(url, '_blank', 'noopener');
      }
    });
  }

  // ---------- Supplier invoices ----------

  protected async loadPurchases(page: number): Promise<void> {
    this.detail.set(null);
    await this.act(async () => this.purchases.set(await this.api.supplierInvoices(this.period().from, this.period().to, page)));
  }

  protected async openInvoice(x: SupplierInvoiceRow): Promise<void> {
    this.found.set({});
    this.picked.set({});
    await this.act(async () => this.detail.set(await this.api.supplierInvoice(x.fic, language())));
  }

  protected async search(index: number, term: string): Promise<void> {
    if (term.trim().length < 2) {
      return;
    }
    const items = await this.api.products(term, language()).catch(() => []);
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
    await this.act(async () => {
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

  private async act(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    try {
      await work();
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }
}
