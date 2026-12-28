import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { t } from '../../core/i18n';
import { TranslatePipe } from '../../core/t.pipe';
import { formatDate, formatNumber } from '../../ui/format';
import { Status, StatusKind } from '../../ui/status';

export interface PartnerMatch {
  documentId: string;
  code: string | null;
  date: string | null;
  amount: number;
}

export interface PartnerAccountRow {
  documentId: string;
  code: string | null;
  kind: 'bill' | 'payment' | 'reversal' | 'other';
  type: string | null;
  date: string | null;
  theirNumber: string | null;
  dueDate: string | null;
  debit: number;
  credit: number;
  paid: number | null;
  open: number | null;
  status: 'paid' | 'open' | 'overdue' | 'reversed' | 'matched' | 'partlyMatched' | 'withoutInvoice' | null;
  daysOverdue: number;
  before: boolean;
  matches: PartnerMatch[];
}

/** A bill or payment of the system used before: in no total. Covered, open and status are null where no old payments were brought in. */
export interface PartnerOldRow {
  documentId: string;
  code: string | null;
  part: string;
  kind: 'bill' | 'payment' | 'reversal' | 'other';
  type: string | null;
  date: string | null;
  theirNumber: string | null;
  dueDate: string | null;
  amount: number;
  paid: number | null;
  open: number | null;
  status: PartnerAccountRow['status'];
  matches: PartnerMatch[];
}

export interface PartnerAccount {
  partnerId: string;
  code: string | null;
  name: string | null;
  opening: number;
  closing: number;
  from: string;
  to: string;
  parts: { part: 'client' | 'supplier' | 'other'; debit: number; credit: number; rows: PartnerAccountRow[] }[];
  old: PartnerOldRow[];
  matching: { openToReceive: number; openToPay: number; receivedWithoutInvoice: number; paidWithoutInvoice: number; other: number; difference: number; closing: number };
}

const PARTS = { client: t('As client: sales bills and money received'), supplier: t('As supplier: purchase bills and payments made'), other: t('Opening, journals and other') };

/** The balance day by day: the opening one, then after each day's documents. */
export function dailyBalance(account: PartnerAccount): { day: string; balance: number }[] {
  const moved = new Map<string, number>([[account.from, 0]]);
  for (const row of account.parts.flatMap(p => p.rows).filter(r => !r.before && r.date)) {
    moved.set(row.date!, (moved.get(row.date!) ?? 0) + row.debit - row.credit);
  }
  let balance = account.opening;
  return [...moved].sort(([a], [b]) => a.localeCompare(b)).map(([day, amount]) => ({ day, balance: Math.round((balance += amount) * 100) / 100 }));
}

/** What the closing balance is made of, signed; the lines at zero left out. */
export function matchingLines(m: PartnerAccount['matching']): { label: string; amount: number }[] {
  return [{ label: t('Bills open to receive'), amount: m.openToReceive }, { label: t('Bills open to pay'), amount: -m.openToPay },
    { label: t('Money received without an invoice'), amount: -m.receivedWithoutInvoice }, { label: t('Money paid without an invoice'), amount: m.paidWithoutInvoice },
    { label: PARTS.other, amount: m.other }, { label: t('Difference'), amount: m.difference }].filter(l => Math.round(l.amount * 100) !== 0);
}

/**
 * A client's or supplier's account in one report: their bills with what covers each, their payments with what each covers, the rest, and what the closing
 * balance is made of. What came from the system used before stands apart, in no total.
 */
@Component({
  selector: 'app-partner-account',
  imports: [Status, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @let a = account();
    <div class="wrap">
      <table>
        <thead>
          <tr><th>{{ 'Date' | t }}</th><th>{{ 'Document' | t }}</th><th>{{ 'Type' | t }}</th><th>{{ 'Their number' | t }}</th><th>{{ 'Due date' | t }}</th><th class="n">{{ 'Debit' | t }}</th>
            <th class="n">{{ 'Credit' | t }}</th><th class="n">{{ 'Covered' | t }}</th><th class="n">{{ 'Still open' | t }}</th><th>{{ 'Status' | t }}</th></tr>
        </thead>
        <tbody>
          <tr class="total"><td>{{ day(a.from) }}</td><td colspan="4">{{ 'Opening balance' | t }}</td><td class="n">{{ a.opening > 0 ? money(a.opening) : '' }}</td><td class="n">{{ a.opening < 0 ? money(-a.opening) : '' }}</td><td colspan="3"></td></tr>
        </tbody>
        @for (part of shownParts(); track part.part) {
          <tbody>
            <tr class="part"><th colspan="10" scope="rowgroup">{{ parts[part.part] }}</th></tr>
            @for (row of part.rows; track row.documentId) {
              <tr [class.before]="row.before">
                <td>{{ day(row.date) }}</td>
                <td><button type="button" class="link" (click)="openDocument.emit(row.documentId)">{{ row.code || '—' }}</button></td>
                <td>{{ row.type }}@if (row.before) { <span class="muted"> · {{ 'before the period' | t }}</span> }</td>
                <td>{{ row.theirNumber }}</td><td>{{ day(row.dueDate) }}</td>
                <td class="n">{{ row.debit ? money(row.debit) : '' }}</td><td class="n">{{ row.credit ? money(row.credit) : '' }}</td>
                <td class="n">{{ row.paid === null ? '' : money(row.paid) }}</td><td class="n">{{ row.open === null ? '' : money(row.open) }}</td>
                <td>@if (row.status) { <ui-status [kind]="kindOf(row)">{{ statusOf(row) }}</ui-status> }</td>
              </tr>
              @for (match of row.matches; track $index) {
                <tr class="match">
                  <td>{{ day(match.date) }}</td>
                  <td colspan="6">{{ (row.kind === 'payment' ? 'covers' : 'paid by') | t }}
                    @if (match.code) { <button type="button" class="link" (click)="openDocument.emit(match.documentId)">{{ match.code }}</button> } @else { … }</td>
                  <td class="n">{{ money(match.amount) }}</td><td colspan="2"></td>
                </tr>
              }
            }
            <tr class="total"><td></td><td colspan="4">{{ 'Subtotal' | t }}</td><td class="n">{{ money(part.debit) }}</td><td class="n">{{ money(part.credit) }}</td><td colspan="3"></td></tr>
          </tbody>
        }
        <tbody>
          <tr class="total closing"><td>{{ day(a.to) }}</td><td colspan="4">{{ 'Closing balance' | t }}</td><td class="n">{{ a.closing > 0 ? money(a.closing) : '' }}</td><td class="n">{{ a.closing < 0 ? money(-a.closing) : '' }}</td><td colspan="3"></td></tr>
        </tbody>
      </table>
    </div>

    <section class="matching">
      <h2>{{ 'What the closing balance is made of' | t }}</h2>
      <dl>
        @for (line of made(); track line.label) { <dt>{{ line.label }}</dt><dd>{{ money(line.amount) }}</dd> }
        <dt class="sum">{{ 'Closing balance' | t }}</dt><dd class="sum">{{ money(a.matching.closing) }}</dd>
      </dl>
      <p class="muted">{{ 'Above zero: they owe the company. Below zero: the company owes them.' | t }}</p>
    </section>

    @if (a.old.length) {
      <section class="old">
        <h2>{{ (oldMatched() ? 'From the system used before' : 'Bills from the system used before') | t }}</h2>
        <p class="muted">{{ (oldMatched() ? 'To read only: the opening balance already holds these amounts, so they are in no total. A bill is paid or not as it was when the company changed system.'
          : 'To read only: their amounts are already in the opening balance, so they are in no total, and their payments were not brought in.') | t }}</p>
        <div class="wrap">
          <table>
            <thead><tr><th>{{ 'Date' | t }}</th><th>{{ 'Document' | t }}</th><th>{{ 'Type' | t }}</th><th>{{ 'Their number' | t }}</th><th class="n">{{ 'Amount' | t }}</th>
              @if (oldMatched()) { <th class="n">{{ 'Covered' | t }}</th><th class="n">{{ 'Still open' | t }}</th><th>{{ 'Status' | t }}</th> }</tr></thead>
            <tbody>
              @for (row of a.old; track row.documentId) {
                <tr><td>{{ day(row.date) }}</td><td><button type="button" class="link" (click)="openDocument.emit(row.documentId)">{{ row.code || '—' }}</button></td><td>{{ row.type }}</td>
                  <td>{{ row.theirNumber }}</td><td class="n">{{ money(row.amount) }}</td>
                  @if (oldMatched()) {
                    <td class="n">{{ row.paid === null ? '' : money(row.paid) }}</td><td class="n">{{ row.open === null ? '' : money(row.open) }}</td>
                    <td>@if (row.status) { <ui-status [kind]="kindOf(row)">{{ statusOf(row) }}</ui-status> }</td>
                  }</tr>
                @for (match of row.matches; track $index) {
                  <tr class="match"><td>{{ day(match.date) }}</td>
                    <td colspan="4">{{ (row.kind === 'payment' ? 'covers' : 'paid by') | t }} <button type="button" class="link" (click)="openDocument.emit(match.documentId)">{{ match.code || '—' }}</button></td>
                    <td class="n">{{ money(match.amount) }}</td><td colspan="2"></td></tr>
                }
              }
            </tbody>
          </table>
        </div>
      </section>
    }
  `,
  styles: `
    :host { display: grid; gap: var(--space-4); min-width: 0; }
    .wrap { overflow-x: auto; border: 1px solid var(--line); border-radius: var(--radius-l); background: var(--surface); }
    table { width: 100%; border-collapse: collapse; }
    th, td { padding: var(--space-2) var(--space-3); border-bottom: 1px solid var(--line); text-align: left; white-space: nowrap; }
    td:nth-child(3) { white-space: normal; }
    thead th { color: var(--ink-2); font-size: var(--text-xs); font-weight: 600; background: var(--surface-2); }
    .n { text-align: right; font-variant-numeric: tabular-nums; }
    tbody:last-child tr:last-child td { border-bottom: 0; }
    .part th { padding-top: var(--space-4); font-weight: 600; }
    .total td { background: var(--surface-2); font-weight: 600; }
    .before td { color: var(--ink-2); }
    .match td { padding-block: var(--space-1); color: var(--muted); font-size: var(--text-s); }
    .match td:nth-child(2) { padding-left: var(--space-6); }
    .link { padding: 0; border: 0; background: none; color: var(--link); font: inherit; cursor: pointer; }
    .link:hover { text-decoration: underline; }
    section { display: grid; gap: var(--space-2); }
    h2 { margin: 0; font-size: var(--title-s); }
    p { margin: 0; }
    .matching { max-width: 560px; padding: var(--space-4); border: 1px solid var(--line); border-radius: var(--radius-l); background: var(--surface); }
    dl { display: grid; grid-template-columns: 1fr auto; gap: var(--space-2) var(--space-4); margin: 0; }
    dd { margin: 0; text-align: right; font-variant-numeric: tabular-nums; }
    .sum { padding-top: var(--space-2); border-top: 1px solid var(--line); font-weight: 600; }
    .old td, .old .link { color: var(--muted); }
  `,
})
export class PartnerAccountView {
  readonly account = input.required<PartnerAccount>();
  /** A document's id, to open it. */
  readonly openDocument = output<string>();

  protected readonly parts = PARTS;
  protected readonly shownParts = computed(() => this.account().parts.filter(p => p.rows.length));
  /** Whether anything of the old system says what was paid. */
  protected readonly oldMatched = computed(() => this.account().old.some(r => r.status));
  protected readonly made = computed(() => matchingLines(this.account().matching));

  protected statusOf(row: { status: PartnerAccountRow['status']; daysOverdue?: number }): string {
    switch (row.status) {
      case 'paid': return t('Paid');
      case 'open': return t('Not paid');
      case 'overdue': return t('Overdue: {0} days', row.daysOverdue ?? 0);
      case 'reversed': return t('Reversed');
      case 'matched': return t('Matched');
      case 'partlyMatched': return t('Partly matched');
      default: return t('Without an invoice');
    }
  }

  protected kindOf(row: { status: PartnerAccountRow['status'] }): StatusKind {
    return row.status === 'paid' || row.status === 'matched' ? 'good' : row.status === 'overdue' ? 'critical' : row.status === 'reversed' ? 'neutral' : row.status === 'open' ? 'info' : 'warning';
  }

  protected money(value: number): string {
    return formatNumber(value);
  }

  protected day(value: string | null): string {
    return formatDate(value);
  }
}
