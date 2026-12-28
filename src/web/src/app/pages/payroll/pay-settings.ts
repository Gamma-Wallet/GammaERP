import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { RouterLink } from '@angular/router';
import { attempt } from '../../core/async';
import { t } from '../../core/i18n';
import { filled, PayEmployee, PayItem, PayRateGrid, PayRateInForce, PayRateInput, PayrollApi, PayUnit, rateOf } from '../../core/payroll';
import { TranslatePipe } from '../../core/t.pipe';
import { Button, Checkbox, Field, Input } from '../../ui/controls';
import { DateInput } from '../../ui/date-input';
import { textOf } from '../../ui/events';
import { formatDate, formatNumber } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { Select, SelectOption } from '../../ui/select';
import { Toasts } from '../../ui/toast';
import { today } from '../operations/register-options';

interface PayColumn {
  key: string;
  item: PayItem;
  unit: PayUnit;
}

/** Every employee against every pay item: what each is paid for a shift, an hour or a month, in force on a day; what is changed starts on that day. */
@Component({
  selector: 'app-pay-settings',
  imports: [Button, Checkbox, DateInput, Field, Icon, Input, RouterLink, Select, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(window:beforeunload)': 'beforeUnload($event)' },
  template: `
    <div class="head">
      <h1>{{ 'Pay settings' | t }}</h1>
      <button uiButton variant="primary" [disabled]="busy() || !changes()" (click)="save()">{{ 'Save' | t }}{{ changes() ? ' (' + changes() + ')' : '' }}</button>
    </div>
    <section class="form">
      <ui-field [label]="'In force on' | t"><ui-date [value]="day()" (valueChange)="choose($event)" /></ui-field>
      <ui-field [label]="'Pay items' | t"><ui-select [options]="categories()" [value]="group()" (valueChange)="group.set($event)" /></ui-field>
      <ui-field [label]="'Search' | t"><input uiInput type="search" [value]="search()" (input)="search.set(textOf($event))" /></ui-field>
      <ui-checkbox [(checked)]="onlyEmpty">{{ 'Only employees with nothing set' | t }}</ui-checkbox>
    </section>
    <p class="muted">{{ 'The grid shows what is in force on this day. What you change starts on it.' | t }}</p>
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
    @if (ticked().size) {
      <section class="form">
        <p>{{ 'Ticked employees: {0}' | t: ticked().size }}</p>
        <ui-field [label]="'Pay item' | t"><ui-select [options]="columnOptions()" [value]="fillColumn()" (valueChange)="fillColumn.set($event)" /></ui-field>
        <ui-field class="wide" [label]="'Rate, or a raise such as +5%' | t"><input uiInput [numeric]="true" [value]="fillText()" (input)="fillText.set(textOf($event))" (keydown.enter)="fill()" /></ui-field>
        <div class="actions"><button uiButton [disabled]="!fillColumn()" (click)="fill()">{{ 'Fill in' | t }}</button></div>
      </section>
    }
    @if (grid(); as g) {
      @if (!g.items.length) {
        <p class="muted">{{ 'There are no pay items yet: add them under Products and services.' | t }}</p>
      } @else {
        <div class="grid-wrap">
          <table>
            <thead>
              <tr>
                <th class="tick"><ui-checkbox [checked]="allTicked()" (checkedChange)="tickAll($event)" [ariaLabel]="'All' | t" /></th>
                <th class="who">{{ 'Employee' | t }}</th>
                @for (c of columns(); track c.key) { <th class="num">{{ c.item.name }}<small>{{ g.currency }} / {{ c.unit.name }}</small></th> }
              </tr>
            </thead>
            <tbody>
              @for (e of employees(); track e.id) {
                <tr>
                  <td class="tick"><ui-checkbox [checked]="ticked().has(e.id)" (checkedChange)="tick(e.id, $event)" [ariaLabel]="e.name" /></td>
                  <td class="who">
                    <a [routerLink]="['/pay-rates', category(), e.id]" [title]="'Contract' | t">{{ e.name }}</a>
                    @if (!paid().has(e.id)) { <span class="flag">{{ 'Nothing set' | t }}</span> }
                    <small>{{ e.code && e.typeName ? e.code + ' · ' + e.typeName : (e.code ?? e.typeName) }}</small>
                  </td>
                  @for (c of columns(); track c.key) {
                    @let key = e.id + '|' + c.key;
                    <td class="rate" [class.changed]="edits()[key] !== undefined" [class.wrong]="wrong(key)">
                      <input class="control number" inputmode="decimal" [attr.aria-label]="e.name + ': ' + c.item.name" [value]="shown(key)" (input)="type(key, textOf($event))" />
                      @if (rates().get(key)?.nextFrom) { <small>{{ next(rates().get(key)!) }}</small> }
                    </td>
                  }
                </tr>
              } @empty {
                <tr><td [attr.colspan]="columns().length + 2" class="muted">{{ 'No employees.' | t }}</td></tr>
              }
            </tbody>
          </table>
        </div>
      }
    }
  `,
  styleUrl: './payroll.scss',
})
export class PaySettings {
  private readonly api = inject(PayrollApi);
  private readonly toasts = inject(Toasts);
  protected readonly textOf = textOf;

  /** The category of products that are the pay items: the menu item names it. */
  readonly category = input.required<string>();

  protected readonly day = signal(today());
  protected readonly grid = signal<PayRateGrid | null>(null);
  protected readonly group = signal<string | null>(null);
  protected readonly search = signal('');
  protected readonly onlyEmpty = signal(false);
  protected readonly edits = signal<Record<string, string>>({});
  protected readonly ticked = signal<ReadonlySet<string>>(new Set());
  protected readonly fillColumn = signal<string | null>(null);
  protected readonly fillText = signal('');
  protected readonly message = signal<string | null>(null);
  protected readonly busy = signal(false);

  protected readonly rates = computed(() => new Map((this.grid()?.rates ?? []).map(r => [`${r.employeeId}|${r.productId}|${r.unitId}`, r])));
  /** Who has something in force. */
  protected readonly paid = computed(() => new Set((this.grid()?.rates ?? []).filter(r => r.rate !== null).map(r => r.employeeId)));
  protected readonly categories = computed<SelectOption<string | null>[]>(() => {
    const seen = new Map((this.grid()?.items ?? []).filter(i => i.categoryId).map(i => [i.categoryId!, i.categoryName ?? '']));
    return [{ value: null, label: t('All') }, ...[...seen].map(([value, label]) => ({ value, label }))];
  });
  /** A column for each pay item in its first unit, and in any other unit somebody is paid in. */
  protected readonly columns = computed<PayColumn[]>(() => {
    const grid = this.grid();
    const used = new Set((grid?.rates ?? []).map(r => `${r.productId}|${r.unitId}`));
    return (grid?.items ?? []).filter(i => !this.group() || i.categoryId === this.group())
      .flatMap(item => item.units.filter((u, n) => n === 0 || used.has(`${item.id}|${u.id}`)).map(unit => ({ key: `${item.id}|${unit.id}`, item, unit })));
  });
  protected readonly columnOptions = computed<SelectOption[]>(() => this.columns().map(c => ({ value: c.key, label: c.item.name, hint: c.unit.name })));
  protected readonly employees = computed<PayEmployee[]>(() => {
    const text = this.search().trim().toLowerCase();
    return (this.grid()?.employees ?? []).filter(e => (!this.onlyEmpty() || !this.paid().has(e.id))
      && (!text || `${e.name} ${e.code ?? ''} ${e.typeName ?? ''}`.toLowerCase().includes(text)));
  });
  protected readonly allTicked = computed(() => this.employees().length > 0 && this.employees().every(e => this.ticked().has(e.id)));
  protected readonly changes = computed(() => Object.keys(this.edits()).length);

  constructor() {
    effect(() => {
      this.category();
      untracked(() => void this.load());
    });
  }

  hasUnsavedChanges(): boolean {
    return this.changes() > 0;
  }

  protected beforeUnload(event: BeforeUnloadEvent): void {
    if (this.hasUnsavedChanges()) {
      event.preventDefault();
    }
  }

  private async load(): Promise<void> {
    await attempt(null, this.message, async () => this.grid.set(await this.api.grid(this.category(), this.day())));
  }

  /** Another day: what is in force on it; what was typed and not saved stays, and starts on the new day. */
  protected choose(day: string): void {
    if (day) {
      this.day.set(day);
      void this.load();
    }
  }

  protected shown(key: string): string {
    return this.edits()[key] ?? this.rates().get(key)?.rate?.toString() ?? '';
  }

  protected wrong(key: string): boolean {
    const typed = this.edits()[key];
    return typed !== undefined && rateOf(typed) === undefined;
  }

  protected next(rate: PayRateInForce): string {
    return rate.nextRate === null ? t('Stops {0}', formatDate(rate.nextFrom)) : t('{0} from {1}', formatNumber(rate.nextRate), formatDate(rate.nextFrom));
  }

  protected type(key: string, text: string): void {
    this.edits.update(edits => {
      const rest = { ...edits };
      if (rateOf(text) === (this.rates().get(key)?.rate ?? null)) {
        delete rest[key];
      } else {
        rest[key] = text;
      }
      return rest;
    });
  }

  protected tick(id: string, on: boolean): void {
    this.ticked.update(ticked => {
      const next = new Set(ticked);
      if (on) {
        next.add(id);
      } else {
        next.delete(id);
      }
      return next;
    });
  }

  protected tickAll(on: boolean): void {
    this.ticked.set(new Set(on ? this.employees().map(e => e.id) : []));
  }

  /** The typed rate, or a raise of what each has, for the ticked employees; saved with the rest. */
  protected fill(): void {
    const column = this.fillColumn();
    if (!column) {
      return;
    }
    this.message.set(null);
    for (const id of this.ticked()) {
      const key = `${id}|${column}`;
      const value = filled(this.fillText(), rateOf(this.shown(key)) ?? null);
      if (value !== undefined) {
        this.type(key, value === null ? '' : String(value));
      } else if (rateOf(this.shown(key)) !== null || !this.fillText().includes('%')) {
        // Somebody without a rate has nothing to raise: passed over. Anything else is a typing mistake.
        this.message.set(t('"{0}" is not a pay rate.', this.fillText()));
        return;
      }
    }
  }

  protected async save(): Promise<void> {
    const rates: PayRateInput[] = [];
    for (const [key, text] of Object.entries(this.edits())) {
      const rate = rateOf(text);
      if (rate === undefined) {
        this.message.set(t('"{0}" is not a pay rate.', text));
        return;
      }
      const [employeeId, productId, unitId] = key.split('|');
      rates.push({ employeeId, productId, unitId, rate });
    }
    await attempt(this.busy, this.message, async () => {
      const { saved } = await this.api.save(this.category(), this.day(), rates);
      this.edits.set({});
      this.toasts.good(t('Pay settings saved: {0}.', saved));
      await this.load();
    });
  }
}
