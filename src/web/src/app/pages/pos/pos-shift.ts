import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslatePipe } from '../../core/t.pipe';
import { Button } from '../../ui/controls';
import { textOf } from '../../ui/events';
import { PosStore } from './pos-store';
import { PosOpenShift } from './pos-open-shift';

/** Point of sale › Shift: the open shift, its takings, and closing it with the counted cash. */
@Component({
  selector: 'app-pos-shift',
  imports: [TranslatePipe, Button, PosOpenShift],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './pos-shift.scss',
  template: `
    <section class="card shift">
      @if (pos.shift(); as s) {
        <h1>{{ 'Shift' | t }}</h1>
        <p class="muted">{{ 'Opened by {0}' | t : s.openedBy }} · {{ 'Opening cash' | t }} {{ pos.n(s.openingCash) }}</p>
        @if (pos.shiftSummary(); as x) {
          <dl>
            <dt>{{ 'Bills' | t }}</dt><dd>{{ x.bills }}</dd>
            <dt>{{ 'Sales' | t }}</dt><dd>{{ pos.n(x.sales) }}</dd>
            @for (p of x.payments; track  p.methodId) { <dt>{{ p.method ?? ('Cash desk' | t) }}</dt><dd>{{ pos.n(p.amount) }}</dd> }
            <dt>{{ 'Money in' | t }}</dt><dd>{{ pos.n(x.moneyIn) }}</dd>
            <dt>{{ 'Money out' | t }}</dt><dd>{{ pos.n(x.moneyOut) }}</dd>
          </dl>
        }
        <label>{{ 'Counted cash' | t }}<input class="control" type="number" min="0" step="0.01" [value]="pos.countedCash()" (input)="pos.countedCash.set(textOf($event))" /></label>
        <label>{{ 'Note' | t }}<input class="control" [value]="pos.shiftNote()" (input)="pos.shiftNote.set(textOf($event))" /></label>
        <button uiButton size="touch" variant="primary" [disabled]="pos.countedCash() === '' || pos.busy()" (click)="pos.closeShift()">{{ 'Close the shift' | t }}</button>
      } @else {
        <app-pos-open-shift />
      }
    </section>
  `,
})
export class PosShiftPanel {
  protected readonly textOf = textOf;
  protected readonly pos = inject(PosStore);
}
