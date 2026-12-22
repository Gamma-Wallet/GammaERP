import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { TranslatePipe } from '../../core/t.pipe';
import { Button } from '../../ui/controls';
import { Icon } from '../../ui/icon';
import { PosStore } from './pos-store';

/** Point of sale › Tables: the halls and the floor plan with each table's open bills; administrators arrange it. */
@Component({
  selector: 'app-pos-floor',
  imports: [TranslatePipe, Button, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './pos-floor.scss',
  template: `
    <div class="floor-head">
      <div class="halls" role="tablist" [attr.aria-label]="'Halls' | t">
        @for (h of pos.halls(); track  h.id) {
          <button type="button" role="tab" [attr.aria-selected]="h === pos.hall()" [class.current]="h === pos.hall()" (click)="pos.hallId.set(h.id)">{{ h.name }}</button>
        }
      </div>
      <span class="spacer"></span>
      <span class="muted">{{ 'Open {0}' | t: (pos.n(pos.openTotal())) }}</span>
      <button type="button" class="toggle" [class.on]="pos.onlyMine()" [attr.aria-pressed]="pos.onlyMine()" (click)="pos.onlyMine.set(!pos.onlyMine())">{{ 'My tables' | t }}</button>
      @if (pos.me()?.isAdministrator) {
        @if (pos.arranging()) {
          <button uiButton (click)="pos.cancelArrangement()">{{ 'Cancel' | t }}</button>
          <button uiButton variant="primary" [disabled]="pos.busy()" (click)="pos.saveArrangement()">{{ 'Save the plan' | t }}</button>
        } @else {
          <button uiButton variant="quiet" (click)="pos.arranging.set(true)"><ui-icon name="settings" [size]="16" />{{ 'Arrange' | t }}</button>
        }
      }
    </div>
    @if (pos.arranging()) { <p class="muted">{{ 'Drag the tables to where they stand, then save the plan.' | t }}</p> }
    @if (pos.tables().length) {
      <div class="plan" [class.arranging]="pos.arranging()" [style.height.px]="pos.planHeight()" (pointermove)="pos.move($event)" (pointerup)="pos.drop()" (pointercancel)="pos.drop()">
        @for (t of pos.tables(); track  t.place.id) {
          <button type="button" class="table" [class.busy]="t.place.open > 0" [class.mine]="t.place.waiters.some(w => w.id === pos.me()?.id)"
            [style.left.px]="t.x" [style.top.px]="t.y" (pointerdown)="pos.grab($event, t.place.id, t.x, t.y)" (click)="pos.openTable(t.place)"
            [attr.aria-label]="(t.place.name ?? '') + (t.place.open > 0 ? ', open ' + pos.n(t.place.open) : ', free')">
            <span class="name">{{ t.place.name }}</span>
            @if (t.place.open > 0) {
              <span class="amount">{{ pos.n(t.place.open) }}</span>
              <span class="waiters">@for (w of t.place.waiters; track  w.id; let last = $last) { {{ w.name }}@if (!last) {, } }</span>
            } @else {
              <span class="free">{{ 'Free' | t }}@if (t.seats) { {{ '· {0} seats' | t: (t.seats) }} }</span>
            }
          </button>
        }
      </div>
    } @else {
      <section class="card center">
        <p>{{ pos.onlyMine() ? ('You have no open tables.' | t) : ('There are no tables here yet.' | t) }}</p>
        @if (!pos.onlyMine()) { <p class="muted">{{ 'Add halls and tables below this point of sale in Company › Cost centres.' | t }}</p> }
      </section>
    }
  `,
})
export class PosFloor {
  protected readonly pos = inject(PosStore);
}
