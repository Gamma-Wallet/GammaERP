import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslatePipe } from '../../core/t.pipe';
import { Button } from '../../ui/controls';
import { textOf } from '../../ui/events';
import { PosStore } from './pos-store';

/** Point of sale: open a shift (after the last one closed, with its count). */
@Component({
  selector: 'app-pos-open-shift',
  imports: [TranslatePipe, Button],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './pos-open-shift.scss',
  template: `
    @if (pos.closedShift(); as c) {
      <h1>{{ 'Shift closed' | t }}</h1>
      <dl>
        <dt>{{ 'Expected cash' | t }}</dt><dd>{{ pos.n(c.shift.expectedCash ?? 0) }}</dd>
        <dt>{{ 'Counted cash' | t }}</dt><dd>{{ pos.n(c.shift.countedCash ?? 0) }}</dd>
        <dt>{{ 'Difference' | t }}</dt><dd>{{ pos.n(c.shift.difference ?? 0) }}</dd>
      </dl>
    } @else {
      <h1>{{ 'Open a shift' | t }}</h1>
    }
    <label>{{ 'Cash in the drawer' | t }}<input class="control" type="number" min="0" step="0.01" [value]="pos.openingCash()" (input)="pos.openingCash.set(textOf($event))" /></label>
    <button uiButton size="touch" variant="primary" [disabled]="pos.openingCash() === '' || pos.busy()" (click)="pos.openShift()">{{ 'Open the shift' | t }}</button>
  `,
})
export class PosOpenShift {
  protected readonly textOf = textOf;
  protected readonly pos = inject(PosStore);
}
