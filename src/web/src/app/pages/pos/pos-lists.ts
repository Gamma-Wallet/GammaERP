import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslatePipe } from '../../core/t.pipe';
import { Button } from '../../ui/controls';
import { textOf } from '../../ui/events';
import { PosStore } from './pos-store';

/** Point of sale › Unpaid bills and Contracts: the bills waiting to be paid, and taking a running contract's payment. */
@Component({
  selector: 'app-pos-lists',
  imports: [TranslatePipe, Button],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './pos-lists.scss',
  template: `
    @if (pos.view() === 'unpaid') {
      <section class="unpaid">
        <div class="floor-head">
          <h1>{{ 'Unpaid bills' | t }}</h1>
          <span class="spacer"></span>
          <button type="button" class="toggle" [class.on]="pos.unpaidMine()" [attr.aria-pressed]="pos.unpaidMine()" (click)="pos.unpaidMine.set(!pos.unpaidMine())">{{ 'Only mine' | t }}</button>
        </div>
        <table>
          <thead><tr><th>{{ 'Bill' | t }}</th><th>{{ 'Table' | t }}</th><th>{{ 'Waiter' | t }}</th><th>{{ 'Time' | t }}</th><th class="num">{{ 'Open' | t }}</th><th></th></tr></thead>
          <tbody>
            @for (b of pos.unpaidShown(); track  b.id) {
              <tr>
                <td>{{ b.code }}</td><td>{{ b.table ?? '—' }}</td><td>{{ (b.createdBy && pos.waiterNames().get(b.createdBy)) || '—' }}</td>
                <td>{{ pos.time(b.createdOn) }}</td><td class="num">{{ pos.n(b.open) }}</td>
                <td><button uiButton size="small" (click)="pos.startPay([b])">{{ 'Pay' | t }}</button></td>
              </tr>
            } @empty {
              <tr><td colspan="6" class="muted">{{ 'No bill is waiting to be paid.' | t }}</td></tr>
            }
          </tbody>
        </table>
        @if (pos.unpaidShown().length > 1) {
          <div class="actions"><button uiButton size="touch" variant="primary" (click)="pos.startPay(pos.unpaidShown())">{{ 'Pay all shown' | t }}</button></div>
        }
      </section>
    } @else {
      <section class="unpaid">
        <div class="floor-head">
          <h1>{{ 'Contracts' | t }}</h1>
          <span class="spacer"></span>
          <input class="control contract-search" type="search" [attr.aria-label]="'Client or contract' | t" [placeholder]="'Client or contract' | t" [value]="pos.contractSearch()"
            (input)="pos.contractSearch.set(textOf($event))" (keyup.enter)="pos.loadContracts()" />
          <button uiButton size="small" (click)="pos.loadContracts()">{{ 'Search' | t }}</button>
        </div>
        <table>
          <thead><tr><th>{{ 'Contract' | t }}</th><th>{{ 'Client' | t }}</th><th>{{ 'Last paid' | t }}</th><th>{{ 'Ends' | t }}</th><th class="num">{{ 'Amount' | t }}</th><th></th></tr></thead>
          <tbody>
            @for (c of pos.contracts(); track  c.id) {
              <tr>
                <td>{{ c.code }}</td><td>{{ c.client ?? '—' }}</td><td>{{ pos.day(c.lastPayment) }}</td><td>{{ pos.day(c.endDate) }}</td><td class="num">{{ pos.n(c.total) }}</td>
                <td><button uiButton size="small" [disabled]="pos.busy()" (click)="pos.billContract(c)">{{ 'Take payment' | t }}</button></td>
              </tr>
            } @empty {
              <tr><td colspan="6" class="muted">{{ 'No running contract of this shop.' | t }}</td></tr>
            }
          </tbody>
        </table>
      </section>
    }
  `,
})
export class PosLists {
  protected readonly textOf = textOf;
  protected readonly pos = inject(PosStore);
}
