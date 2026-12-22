import { CdkMenu, CdkMenuItem, CdkMenuItemRadio, CdkMenuTrigger } from '@angular/cdk/menu';
import { ChangeDetectionStrategy, Component, computed, inject, input, output } from '@angular/core';
import { DensityService } from '../core/density';
import { t } from '../core/i18n';
import { TranslatePipe } from '../core/t.pipe';
import { Button } from './controls';
import { Icon } from './icon';
import { Column } from './table';

/**
 * A list's own tools (the 2026-12-22 redesign): group the rows by a column, choose the columns shown, and the screens' density. The list keeps
 * what is chosen (in its address, so a saved view holds it); the density is the user's, for every screen.
 */
@Component({
  selector: 'ui-list-tools',
  imports: [TranslatePipe, Button, CdkMenu, CdkMenuItem, CdkMenuItemRadio, CdkMenuTrigger, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (groupable().length) {
      <button uiButton variant="quiet" size="small" [cdkMenuTriggerFor]="groupMenu" [class.on]="!!groupBy()">
        <ui-icon name="rows" [size]="15" />{{ groupLabel() }}<ui-icon name="chevron-down" [size]="13" />
      </button>
      <ng-template #groupMenu>
        <div class="menu-panel" cdkMenu>
          <div class="menu-group">{{ 'Group by' | t }}</div>
          <button class="menu-item" cdkMenuItemRadio [cdkMenuItemChecked]="!groupBy()" [attr.aria-checked]="!groupBy()" (cdkMenuItemTriggered)="groupByChange.emit(null)">
            {{ 'No grouping' | t }}</button>
          @for (column of groupable(); track column.key) {
            <button class="menu-item" cdkMenuItemRadio [cdkMenuItemChecked]="groupBy() === column.key" [attr.aria-checked]="groupBy() === column.key"
              (cdkMenuItemTriggered)="groupByChange.emit(column.key)">{{ column.label }}</button>
          }
        </div>
      </ng-template>
    }
    <button uiButton variant="quiet" size="small" [cdkMenuTriggerFor]="columnMenu" [class.on]="hidden().length > 0">
      <ui-icon name="columns" [size]="15" />{{ hidden().length ? ('Columns ({0} hidden)' | t: hidden().length) : ('Columns' | t) }}<ui-icon name="chevron-down" [size]="13" />
    </button>
    <ng-template #columnMenu>
      <!-- Plain check boxes, not menu items: the panel stays open while several columns are switched. -->
      <div class="menu-panel columns-panel" cdkMenu>
        <div class="menu-group">{{ 'Columns shown' | t }}</div>
        @for (column of columns(); track column.key; let first = $first) {
          <label class="menu-item check">
            <input type="checkbox" [checked]="!hidden().includes(column.key)" [disabled]="first" (change)="toggle(column.key)" />{{ column.label }}
          </label>
        }
        @if (hidden().length) {
          <hr />
          <button class="menu-item" cdkMenuItem (cdkMenuItemTriggered)="hiddenChange.emit([])">{{ 'Show every column' | t }}</button>
        }
      </div>
    </ng-template>
    <button uiButton variant="quiet" size="small" [attr.aria-pressed]="density.density() === 'compact'" (click)="density.toggle()"
      [title]="'Density: comfortable or compact, for every screen' | t">
      <ui-icon name="density" [size]="15" />{{ density.density() === 'compact' ? ('Compact' | t) : ('Comfortable' | t) }}
    </button>
  `,
  styles: `
    :host { display: inline-flex; flex-wrap: wrap; align-items: center; gap: var(--space-1); }
    .on { color: var(--link); }
    .check { cursor: pointer; }
    .check input { accent-color: var(--brand); }
  `,
})
export class ListTools<T> {
  protected readonly density = inject(DensityService);

  readonly columns = input.required<readonly Column<T>[]>();
  /** The columns the rows may be grouped by; default: every column that is not a number. */
  readonly groupKeys = input<readonly string[] | null>(null);
  readonly groupBy = input<string | null>(null);
  readonly hidden = input<readonly string[]>([]);
  readonly groupByChange = output<string | null>();
  readonly hiddenChange = output<string[]>();

  protected readonly groupable = computed(() => {
    const keys = this.groupKeys();
    return this.columns().filter(c => (keys ? keys.includes(c.key) : c.format !== 'number'));
  });
  protected readonly groupLabel = computed(() => {
    const column = this.columns().find(c => c.key === this.groupBy());
    return column ? t('Group: {0}', column.label) : t('Group');
  });

  protected toggle(key: string): void {
    const hidden = this.hidden();
    this.hiddenChange.emit(hidden.includes(key) ? hidden.filter(k => k !== key) : [...hidden, key]);
  }
}
