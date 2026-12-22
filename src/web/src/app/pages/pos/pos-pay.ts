import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslatePipe } from '../../core/t.pipe';
import { Button } from '../../ui/controls';
import { textOf } from '../../ui/events';
import { Icon } from '../../ui/icon';
import { PosStore } from './pos-store';

/** Point of sale › Pay: the bills to pay, splitting them, the method, cash with change, a bank or Gamma QR, a card. */
@Component({
  selector: 'app-pos-pay',
  imports: [TranslatePipe, Button, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './pos-pay.scss',
  template: `
    <section class="pay">
      <div class="bills">
        <h1>{{ 'Pay' | t }}</h1>
        <ul>
          @for (b of pos.payBills(); track  b.id) {
            <li>
              <label>
                <input type="checkbox" [checked]="pos.chosen().has(b.id)" [disabled]="b.id === '__to-issue__'" (change)="pos.toggle(b.id)" />
                <span>{{ b.code }}@if (b.table) { · {{ b.table }} }</span><strong>{{ pos.n(b.id === '__to-issue__' && pos.itemsMode() ? pos.pickedTotal() : b.open) }}</strong>
              </label>
            </li>
          }
        </ul>
        @if (pos.settings()?.splitBills) {
          @if (pos.pending() === 'table') {
            <div class="methods">
              <button type="button" [class.current]="pos.itemsMode()" [attr.aria-pressed]="pos.itemsMode()" [disabled]="pos.busy()" (click)="pos.toggleItems()">{{ 'Split by items' | t }}</button>
            </div>
            @if (pos.itemsMode()) {
              <ul class="split-items" [attr.aria-label]="'Items to bill' | t">
                @for (i of pos.items(); track  i.lineId) {
                  <li>
                    <span>{{ i.product }} <small class="muted">{{ pos.n(i.unitTotal) }}</small></span>
                    <button type="button" [attr.aria-label]="'One less' | t" (click)="pos.pick(i, -1)">−</button>
                    <strong>{{ pos.picked().get(i.lineId) ?? 0 }} / {{ i.left }}</strong>
                    <button type="button" [attr.aria-label]="'One more' | t" (click)="pos.pick(i, 1)">+</button>
                  </li>
                }
              </ul>
            }
          }
          @if (pos.payBills().length === 1 && !pos.itemsMode()) {
            <div class="methods split" role="group" [attr.aria-label]="'Split the bill' | t">
              @for (k of pos.shareKeys; track  k) {
                <button type="button" [class.current]="pos.shareCount() === k" [attr.aria-pressed]="pos.shareCount() === k" (click)="pos.share(k)">{{ 'Split' | t }} {{ k }}</button>
              }
              <input type="number" inputmode="decimal" min="0" step="0.01" [value]="pos.part() ?? ''" [placeholder]="'Part to pay' | t" [attr.aria-label]="'Part to pay' | t"
                (change)="pos.setPart(textOf($event))" />
              @if (pos.part() !== null) { <button type="button" (click)="pos.whole()">{{ 'Whole bill' | t }}</button> }
            </div>
            @if (pos.shareNote()) { <p class="muted">{{ pos.shareNote() }}</p> }
          }
        }
        <div class="total"><span>{{ 'To pay' | t }}</span><strong>{{ pos.n(pos.due()) }}</strong></div>
        <div class="methods" role="radiogroup" [attr.aria-label]="'Payment method' | t">
          @for (m of pos.methods(); track  m.id) {
            <button type="button" role="radio" [attr.aria-checked]="pos.methodId() === m.id" [class.current]="pos.methodId() === m.id" [disabled]="pos.methodLocked() && pos.methodId() !== m.id"
              (click)="pos.methodId.set(m.id)">{{ m.name }}</button>
          }
        </div>
        @if (pos.pending()) {
          <p class="muted">{{ 'The bill is issued, and fiscalised, with the method chosen here: press Pay, or Issue the bill first for a bank or Gamma QR.' | t }}</p>
          <button uiButton size="touch" [disabled]="pos.busy() || !pos.methodId()" (click)="pos.issue()">{{ 'Issue the bill' | t }}</button>
        }
      </div>
      @if (pos.bankQr(); as qr) {
      <div class="cash bank-qr">
        @if (qr.svg) { <img class="qr" [src]="pos.bankQrImage()" [alt]="'Payment QR code' | t" width="260" height="260" /> }
        <p>{{ qr.holder }}<br />{{ qr.iban }}<br /><strong>{{ qr.currency }} {{ pos.n(qr.amount) }}</strong> · {{ qr.reference }}</p>
        @if (qr.provider === 'GammaApp') {
          <p class="muted">{{ 'Sent to the Gamma app of this point of sale: the customer scans it there (or here) and pays from their bank in Gamma Wallet. The bill is paid when the bank confirms.' | t }}</p>
          @if (qr.note) { <p class="message" role="alert">{{ qr.note }}</p> }
        } @else {
          <p class="muted">{{ 'The customer scans the code with their banking app and pays.' | t }}</p>
        }
        @if (pos.linkNote()) { <p class="message" role="alert">{{ pos.linkNote() }}</p> }
        @if (qr.canCheck) {
          @if (pos.bankNotices().length) {
            <ul class="bank-lines confirmed" aria-live="polite">
              @for (l of pos.bankNotices(); track  l.externalId) {
                <li>
                  <span><strong>{{ (l.kind === 'card' ? 'Card paid' : 'Bank confirmed') | t }}</strong> · {{ l.counterpartyName ?? ('Unknown payer' | t) }} · {{ pos.n(l.amount) }} @if (!l.booked) { <em>({{ 'pending' | t }})</em> }</span>
                  <button uiButton size="touch" variant="primary" [disabled]="pos.busy()" (click)="pos.paidByBank(l)">{{ 'Paid' | t }}</button>
                </li>
              }
            </ul>
          }
          @if (pos.bankLines(); as lines) {
            <ul class="bank-lines">
              @for (l of lines; track  $index) {
                <li>
                  <span>{{ l.counterpartyName ?? ('Unknown payer' | t) }} · {{ pos.n(l.amount) }} · {{ l.text }} @if (!l.booked) { <em>({{ 'pending' | t }})</em> }</span>
                  <button uiButton size="touch" variant="primary" [disabled]="pos.busy()" (click)="pos.paidByBank(l)">{{ 'Paid' | t }}</button>
                </li>
              } @empty {
                <li class="muted">{{ 'Not in the bank yet. Check again in a moment.' | t }}</li>
              }
            </ul>
          }
          <div class="actions">
            @if (qr.provider === 'Jcc') {
              <button uiButton size="touch" [disabled]="pos.busy()" (click)="pos.checkCard()">{{ pos.busy() ? ('Checking…' | t) : ('Check card' | t) }}</button>
            } @else {
              <button uiButton size="touch" [disabled]="pos.busy()" (click)="pos.checkBank()">{{ pos.busy() ? ('Checking…' | t) : ('Check bank' | t) }}</button>
            }
          </div>
        } @else {
          <p class="muted">{{ 'The bank account is not connected: check the bank app, then press Received.' | t }}</p>
          <div class="actions">
            <button uiButton size="touch" variant="primary" [disabled]="!pos.chosen().size || pos.busy()" (click)="pos.pay()">{{ 'Received' | t }} {{ pos.n(pos.due()) }}</button>
          </div>
        }
      </div>
      } @else {
      <div class="cash">
        <div class="readout"><span>{{ 'Received' | t }}</span><strong>{{ pos.received() || '0' }}</strong></div>
        <div class="readout" [class.short]="pos.received() !== '' && pos.change() === null">
          <span>{{ 'Change (money back)' | t }}</span><strong>{{ pos.change() === null ? (pos.received() === '' ? '—' : ('Not enough' | t)) : pos.n(pos.change()) }}</strong>
        </div>
        <div class="keypad">
          @for (k of pos.keys; track  k) {
            <button type="button" (click)="pos.press(k, 'received')" [attr.aria-label]="k === 'back' ? 'Delete' : k">
              @if (k === 'back') { <ui-icon name="chevron-left" [size]="22" /> } @else { {{ k }} }
            </button>
          }
        </div>
        <div class="actions">
          <button uiButton size="touch" (click)="pos.exact()">{{ 'Exact' | t }}</button>
          <button uiButton size="touch" variant="primary" [disabled]="!pos.chosen().size || pos.busy() || (pos.received() !== '' && pos.change() === null)" (click)="pos.pay()">
            {{ pos.busy() ? ('Paying…' | t) : ('Pay ' | t) + pos.n(pos.due()) }}
          </button>
        </div>
      </div>
      }
    </section>
  `,
})
export class PosPay {
  protected readonly textOf = textOf;
  protected readonly pos = inject(PosStore);
}
