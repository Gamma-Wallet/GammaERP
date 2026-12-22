import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslatePipe } from '../../core/t.pipe';
import { Button } from '../../ui/controls';
import { textOf } from '../../ui/events';
import { Icon } from '../../ui/icon';
import { PosStore } from './pos-store';

/** Point of sale › Money in / out: cash put into or taken from the cash desk, to or from whom and why. */
@Component({
  selector: 'app-pos-cash',
  imports: [TranslatePipe, Button, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './pos-cash.scss',
  template: `
    <section class="pay">
      <div class="bills">
        <div class="methods" role="radiogroup" [attr.aria-label]="'Money in or out' | t">
          <button type="button" role="radio" [attr.aria-checked]="pos.cashKind() === 'in'" [class.current]="pos.cashKind() === 'in'" (click)="pos.chooseCashKind('in')">{{ 'Money in' | t }}</button>
          <button type="button" role="radio" [attr.aria-checked]="pos.cashKind() === 'out'" [class.current]="pos.cashKind() === 'out'" (click)="pos.chooseCashKind('out')">{{ 'Money out' | t }}</button>
        </div>
        @if (pos.cashType(); as t) {
          <p class="muted">{{ t.form.name }} · {{ pos.settings()?.cashDesk }}</p>
          <h2>{{ t.form.from ? ('From' | t) : ('To' | t) }} {{ (t.form.from ?? t.form.to)?.name }}</h2>
          <div class="parties">
            @for (p of pos.parties(); track  p.id) {
              <button type="button" [class.current]="pos.partyId() === p.id" (click)="pos.partyId.set(p.id)">{{ p.name || p.code }}</button>
            } @empty {
              <p class="muted">{{ 'There is no one to choose.' | t }}</p>
            }
          </div>
          <label class="reason">{{ 'Reason' | t }} <input class="control" [value]="pos.reason()" (input)="pos.reason.set(textOf($event))" [placeholder]="'e.g. ice from the shop' | t" /></label>
        } @else {
          <p class="muted">{{ 'No document type is set for money {0}.' | t: (pos.cashKind()) }}</p>
        }
      </div>
      <div class="cash">
        <div class="readout"><span>{{ 'Amount' | t }}</span><strong>{{ pos.amount() || '0' }}</strong></div>
        <div class="keypad">
          @for (k of pos.keys; track  k) {
            <button type="button" (click)="pos.press(k, 'amount')" [attr.aria-label]="k === 'back' ? 'Delete' : k">
              @if (k === 'back') { <ui-icon name="chevron-left" [size]="22" /> } @else { {{ k }} }
            </button>
          }
        </div>
        <div class="actions">
          <button uiButton size="touch" variant="primary" [disabled]="!pos.cashType() || !pos.partyId() || !(+pos.amount() > 0) || pos.busy()" (click)="pos.recordCash()">
            {{ 'Record {0}' | t: (pos.cashKind() === 'in' ? 'money in' : 'money out') }}
          </button>
        </div>
      </div>
    </section>
  `,
})
export class PosCash {
  protected readonly textOf = textOf;
  protected readonly pos = inject(PosStore);
}
