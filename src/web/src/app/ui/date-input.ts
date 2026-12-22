import { ChangeDetectionStrategy, Component, computed, input, output, signal } from '@angular/core';
import { t } from '../core/i18n';
import { Input } from './controls';
import { formatDate, formatLocale, parseDate } from './format';
import { Icon } from './icon';

/**
 * A day, written and read the way the workplace's company writes dates (22.12.2026 in Albania, 22/12/2026 in Ireland), whatever the
 * browser is set to. The value in and out is always "2026-12-22" ('' when emptied). Typed text counts when the field is left or Enter
 * is pressed; the calendar button opens the browser's own calendar to pick a day.
 */
@Component({
  selector: 'ui-date',
  imports: [Input, Icon],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <input uiInput #box [value]="shown()" [placeholder]="pattern()" [disabled]="disabled()" [attr.aria-label]="label()" inputmode="numeric"
      autocomplete="off" [class.wrong]="wrong()" [attr.title]="wrong() ? hint() : null" (input)="wrong.set(false)" (blur)="commit(box); touched.emit()"
      (keydown.enter)="commit(box)" />
    <button type="button" class="pick" [disabled]="disabled()" [attr.aria-label]="pickLabel" [attr.title]="pickLabel" (click)="open(picker)">
      <ui-icon name="calendar" />
    </button>
    <input #picker class="picker" type="date" tabindex="-1" aria-hidden="true" [value]="value() ?? ''" [min]="min() ?? ''" [max]="max() ?? ''"
      (change)="choose(picker.value, box)" />
  `,
  styles: `
    :host { position: relative; display: inline-flex; align-items: center; min-width: 9.5rem; }
    input.control { width: 100%; padding-right: 2rem; }
    input.wrong { border-color: var(--danger, #c0392b); }
    .pick {
      position: absolute; right: 2px; top: 50%; transform: translateY(-50%); display: inline-flex; padding: 4px; border: 0; border-radius: var(--radius-xs);
      background: transparent; color: var(--ink-soft, inherit); cursor: pointer;
    }
    .pick:hover:not(:disabled) { color: var(--ink, inherit); }
    .pick:focus-visible { outline: 2px solid var(--focus); outline-offset: 1px; }
    .pick:disabled { opacity: 0.4; cursor: default; }
    .picker { position: absolute; right: 0; bottom: 0; width: 1px; height: 1px; opacity: 0; pointer-events: none; border: 0; padding: 0; }
  `,
})
export class DateInput {
  /** The day as "2026-12-22"; empty for none. */
  readonly value = input<string | null | undefined>(null);
  readonly disabled = input(false);
  /** For a field with no visible label (a table cell). */
  readonly label = input<string | null>(null);
  readonly min = input<string | null | undefined>(null);
  readonly max = input<string | null | undefined>(null);
  /** The day chosen, as "2026-12-22"; '' when the field is emptied. */
  readonly valueChange = output<string>();
  /** The field was left (after any change it made). */
  readonly touched = output<void>();

  protected readonly wrong = signal(false);
  protected readonly pickLabel = t('Choose a date');
  protected readonly shown = computed(() => formatDate(this.value()));
  /** The way to write a day here, e.g. dd.mm.yyyy. */
  protected readonly pattern = computed(() => {
    const names: Record<string, string> = { day: t('dd'), month: t('mm'), year: t('yyyy') };
    return new Intl.DateTimeFormat(formatLocale(), { day: '2-digit', month: '2-digit', year: 'numeric' }).formatToParts(new Date(2033, 10, 22))
      .map(p => names[p.type] ?? p.value).join('');
  });
  protected readonly hint = computed(() => t('Write the date as {0}.', this.pattern()));

  protected commit(box: HTMLInputElement): void {
    const text = box.value.trim();
    if (!text) {
      this.wrong.set(false);
      if (this.value()) {
        this.valueChange.emit('');
      }
      return;
    }
    const day = parseDate(text);
    if (!day || (this.min() && day < this.min()!) || (this.max() && day > this.max()!)) {
      this.wrong.set(true);
      return;
    }
    this.wrong.set(false);
    box.value = formatDate(day);
    if (day !== this.value()) {
      this.valueChange.emit(day);
    }
  }

  protected open(picker: HTMLInputElement): void {
    try {
      picker.showPicker();
    } catch {
      picker.focus();
      picker.click();
    }
  }

  protected choose(day: string, box: HTMLInputElement): void {
    this.wrong.set(false);
    box.value = formatDate(day);
    if (day !== (this.value() ?? '')) {
      this.valueChange.emit(day);
    }
  }
}
