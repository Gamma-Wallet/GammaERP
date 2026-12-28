import { ChangeDetectionStrategy, Component, ElementRef, computed, effect, inject, input, signal, untracked, viewChild } from '@angular/core';
import { attempt } from '../../core/async';
import { t } from '../../core/i18n';
import { CalculationRate, CalculationRule, CalculationSetup, CalculationsApi, rateOf, TriedCalculation } from '../../core/payroll';
import { TranslatePipe } from '../../core/t.pipe';
import { Button, Field, Input } from '../../ui/controls';
import { DateInput } from '../../ui/date-input';
import { Dialogs } from '../../ui/dialog';
import { textOf } from '../../ui/events';
import { formatDate, formatNumber } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { Select, SelectOption } from '../../ui/select';
import { Status } from '../../ui/status';
import { Tab, Tabs } from '../../ui/tabs';
import { Toasts } from '../../ui/toast';
import { today } from '../operations/register-options';

interface BandTyped {
  from: string;
  value: string;
}

interface AmountTyped {
  item: string | null;
  amount: string;
}

/** The rates (percents, ceilings, tax bands) and the formulas that work out a payslip's lines, each from a day on, and a trial of them on typed earnings. */
@Component({
  selector: 'app-rates-formulas',
  imports: [Button, DateInput, Field, Icon, Input, Select, Status, Tabs, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head"><h1>{{ 'Rates and formulas' | t }}</h1></div>
    <p class="muted">{{ 'What Calculate uses on a draft. A change counts from its day on: posted documents never change.' | t }}</p>
    <ui-tabs [tabs]="tabs()" [(active)]="tab" [ariaLabel]="'Rates and formulas' | t" />
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
    @if (setup(); as s) {
      @if (tab() === 'rates') {
        @if (s.rates.length) {
          <div class="table-wrap"><table>
            <thead><tr><th>{{ 'Code' | t }}</th><th>{{ 'Name' | t }}</th><th>{{ 'Value' | t }}</th><th>{{ 'Starts on' | t }}</th><th></th><th></th></tr></thead>
            <tbody>
              @for (r of s.rates; track r.id) {
                <tr [class.stopped]="!r.inForce && r.validFrom <= now">
                  <td><code>{{ r.code }}</code></td><td>{{ r.name }}</td>
                  <td>
                    @if (r.value !== null) { {{ n(r.value) }} }
                    @for (b of r.bands; track b.fromAmount) { <div>{{ 'from {0}: {1}' | t: n(b.fromAmount) : n(b.value) }}</div> }
                  </td>
                  <td>{{ date(r.validFrom) }}</td>
                  <td>
                    @if (r.inForce) { <ui-status kind="good">{{ 'In force' | t }}</ui-status> }
                    @else if (r.validFrom > now) { <ui-status kind="info">{{ 'To come' | t }}</ui-status> }
                    @else { {{ 'Past' | t }} }
                  </td>
                  <td class="acts">
                    <button uiButton variant="quiet" size="small" (click)="editRate(r)">{{ 'Change' | t }}</button>
                    <button uiButton variant="quiet" size="small" [disabled]="busy()" (click)="removeRate(r)">{{ 'Take out' | t }}</button>
                  </td>
                </tr>
              }
            </tbody>
          </table></div>
        } @else {
          <p class="muted">{{ 'There are no rates yet. Take them from your accountant or the tax authority.' | t }}</p>
        }
        <h2>{{ 'Rate from a day on' | t }}</h2>
        <section class="form">
          <ui-field [label]="'Code' | t" [required]="true"><input uiInput maxlength="40" [value]="code()" (input)="code.set(textOf($event).toUpperCase())" /></ui-field>
          <ui-field [label]="'Name' | t"><input uiInput [value]="name()" (input)="name.set(textOf($event))" /></ui-field>
          <ui-field [label]="'Kind of rate' | t"><ui-select [options]="rateKinds" [value]="banded() ? 'bands' : 'value'" (valueChange)="banded.set($event === 'bands')" /></ui-field>
          @if (!banded()) {
            <ui-field [label]="'Value' | t" [required]="true"><input uiInput [numeric]="true" inputmode="decimal" [value]="value()" (input)="value.set(textOf($event))" /></ui-field>
          }
          <ui-field [label]="'Starts on' | t" [required]="true"><ui-date [value]="rateFrom()" (valueChange)="rateFrom.set($event)" /></ui-field>
          @if (!banded()) { <div class="actions"><button uiButton variant="primary" [disabled]="busy() || !code() || !rateFrom()" (click)="saveRate()">{{ 'Save' | t }}</button></div> }
        </section>
        @if (banded()) {
          @for (b of bands(); track $index; let i = $index) {
            <section class="form">
              <ui-field [label]="'From amount' | t"><input uiInput [numeric]="true" inputmode="decimal" [value]="b.from" [disabled]="i === 0" (input)="band(i, { from: textOf($event) })" /></ui-field>
              <ui-field [label]="'Percent or amount' | t"><input uiInput [numeric]="true" inputmode="decimal" [value]="b.value" (input)="band(i, { value: textOf($event) })" /></ui-field>
              @if (i > 0) { <div class="actions"><button uiButton variant="quiet" size="small" [iconOnly]="true" [attr.aria-label]="'Remove' | t" (click)="dropBand(i)"><ui-icon name="trash" [size]="14" /></button></div> }
            </section>
          }
          <div class="row">
            <button uiButton (click)="addBand()"><ui-icon name="plus" [size]="14" />{{ 'Add band' | t }}</button>
            <button uiButton variant="primary" [disabled]="busy() || !code() || !rateFrom()" (click)="saveRate()">{{ 'Save' | t }}</button>
          </div>
        }
        <p class="muted">{{ 'Write a percent as you say it: 10 for 10%. The formula then uses it with a percent sign.' | t }}</p>
      } @else {
        @if (s.rules.length) {
          <div class="table-wrap"><table>
            <thead><tr><th>{{ 'Pay item' | t }}</th><th>{{ 'Formula' | t }}</th><th>{{ 'For' | t }}</th><th>{{ 'Starts on' | t }}</th><th></th><th></th></tr></thead>
            <tbody>
              @for (r of s.rules; track r.id) {
                <tr [class.stopped]="!r.inForce && r.validFrom <= now">
                  <td>{{ itemOf(r.itemId)?.name }}<small>{{ itemOf(r.itemId)?.kindName }}</small></td>
                  <td>@if (r.formula) { <code>{{ r.formula }}</code> } @else { {{ 'No longer worked out' | t }} }</td>
                  <td>{{ typeOf(r.employeeTypeId) }}</td><td>{{ date(r.validFrom) }}</td>
                  <td>
                    @if (r.inForce) { <ui-status kind="good">{{ 'In force' | t }}</ui-status> }
                    @else if (r.validFrom > now) { <ui-status kind="info">{{ 'To come' | t }}</ui-status> }
                    @else { {{ 'Past' | t }} }
                  </td>
                  <td class="acts">
                    <button uiButton variant="quiet" size="small" (click)="editRule(r)">{{ 'Change' | t }}</button>
                    <button uiButton variant="quiet" size="small" [disabled]="busy()" (click)="removeRule(r)">{{ 'Take out' | t }}</button>
                  </td>
                </tr>
              }
            </tbody>
          </table></div>
        } @else {
          <p class="muted">{{ 'There are no formulas yet: every line of a payslip is typed.' | t }}</p>
        }
        <h2>{{ 'Formula from a day on' | t }}</h2>
        <section class="form">
          <ui-field class="wide" [label]="'Pay item' | t" [required]="true"><ui-select [options]="itemOptions()" [searchable]="true" [value]="item()" (valueChange)="item.set($event)" /></ui-field>
          <ui-field [label]="'For' | t"><ui-select [options]="typeOptions()" [value]="employeeType()" (valueChange)="employeeType.set($event)" /></ui-field>
          <ui-field [label]="'Starts on' | t" [required]="true"><ui-date [value]="ruleFrom()" (valueChange)="ruleFrom.set($event)" /></ui-field>
        </section>
        <ui-field [label]="'Formula' | t"><input #formulaBox uiInput class="formula" spellcheck="false" autocomplete="off" [value]="formula()" (input)="formula.set(textOf($event))" /></ui-field>
        <div class="row">
          <ui-field class="wide" [label]="'Put in' | t"><ui-select [options]="pieces()" [searchable]="true" [value]="null" [placeholder]="'A rate, a pay item, a total…' | t" (valueChange)="insert($event)" /></ui-field>
          <div class="actions"><button uiButton variant="primary" [disabled]="busy() || !item() || !ruleFrom()" (click)="saveRule()">{{ 'Save' | t }}</button></div>
        </div>
        <p class="muted">{{ 'Leave the formula empty to stop working the item out from this day.' | t }}</p>

        <h2>{{ 'Try it' | t }}</h2>
        <p class="muted">{{ 'Type some earnings and see every step, with the formula above even before it is saved. Nothing is saved.' | t }}</p>
        <section class="form">
          <ui-field class="wide" [label]="'Employee' | t"><ui-select [options]="employeeOptions()" [searchable]="true" [value]="employee()" (valueChange)="employee.set($event)" /></ui-field>
          <ui-field [label]="'Date' | t"><ui-date [value]="day()" (valueChange)="day.set($event)" /></ui-field>
        </section>
        @for (a of amounts(); track $index; let i = $index) {
          <section class="form">
            <ui-field class="wide" [label]="'Pay item' | t"><ui-select [options]="itemOptions()" [searchable]="true" [value]="a.item" (valueChange)="amount(i, { item: $event })" /></ui-field>
            <ui-field [label]="'Amount' | t"><input uiInput [numeric]="true" inputmode="decimal" [value]="a.amount" (input)="amount(i, { amount: textOf($event) })" (keydown.enter)="run()" /></ui-field>
          </section>
        }
        <div class="row">
          <button uiButton (click)="amounts.set([...amounts(), { item: null, amount: '' }])"><ui-icon name="plus" [size]="14" />{{ 'Add line' | t }}</button>
          <button uiButton [disabled]="busy() || !day()" (click)="run()">{{ 'Try it' | t }}</button>
        </div>
        @if (tried(); as r) {
          <div class="table-wrap"><table>
            <thead><tr><th>{{ 'Pay item' | t }}</th><th>{{ 'How it was worked out' | t }}</th><th class="num">{{ 'Amount' | t }} {{ s.currency }}</th></tr></thead>
            <tbody>
              @for (l of r.lines; track $index) {
                <tr>
                  <td>{{ l.name }}</td>
                  <td>@if (l.calculation) { <pre>{{ l.calculation }}</pre> } @else { <span class="muted">{{ 'Typed' | t }}</span> }</td>
                  <td class="num">{{ l.sign < 0 ? '−' : '' }}{{ n(l.amount) }}@if (l.sign === 0) { <small>{{ 'Not in the total' | t }}</small> }</td>
                </tr>
              }
              <tr><td colspan="2"><b>{{ 'Total' | t }}</b></td><td class="num"><b>{{ n(r.total) }}</b></td></tr>
            </tbody>
          </table></div>
        }
      }
    }
  `,
  styleUrl: './payroll.scss',
  styles: `
    .table-wrap { overflow-x: auto; }
    td { vertical-align: top; padding-block: var(--space-2); }
    td small { display: block; color: var(--muted); }
    td pre { margin: 0; white-space: pre-wrap; font-size: var(--text-xs); }
    code, pre, .formula { font-family: ui-monospace, Consolas, monospace; }
    code { overflow-wrap: anywhere; }
    .acts { white-space: nowrap; text-align: right; }
    .row { display: flex; flex-wrap: wrap; align-items: flex-end; gap: var(--space-3); }
  `,
})
export class RatesFormulas {
  private readonly api = inject(CalculationsApi);
  private readonly dialogs = inject(Dialogs);
  private readonly toasts = inject(Toasts);
  private readonly formulaBox = viewChild<ElementRef<HTMLInputElement>>('formulaBox');
  protected readonly textOf = textOf;
  protected readonly n = formatNumber;
  protected readonly date = formatDate;
  protected readonly now = today();

  /** The category of documents whose lines are calculated: the menu item names it. */
  readonly category = input.required<string>();

  protected readonly tab = signal<string | null>('rates');
  protected readonly setup = signal<CalculationSetup | null>(null);
  protected readonly message = signal<string | null>(null);
  protected readonly busy = signal(false);

  protected readonly code = signal('');
  protected readonly name = signal('');
  protected readonly banded = signal(false);
  protected readonly value = signal('');
  protected readonly bands = signal<BandTyped[]>([{ from: '0', value: '' }]);
  protected readonly rateFrom = signal(today());

  protected readonly item = signal<string | null>(null);
  protected readonly employeeType = signal<string | null>(null);
  protected readonly ruleFrom = signal(today());
  protected readonly formula = signal('');

  protected readonly employee = signal<string | null>(null);
  protected readonly day = signal(today());
  protected readonly amounts = signal<AmountTyped[]>([{ item: null, amount: '' }]);
  protected readonly tried = signal<TriedCalculation | null>(null);

  protected readonly rateKinds: SelectOption[] = [{ value: 'value', label: t('One value') }, { value: 'bands', label: t('Bands') }];
  protected readonly tabs = computed<Tab[]>(() => [{ id: 'rates', label: t('Rates and bands'), count: this.setup()?.rates.filter(r => r.inForce).length },
    { id: 'formulas', label: t('Formulas'), count: this.setup()?.rules.filter(r => r.inForce && r.formula).length }]);
  protected readonly itemOptions = computed<SelectOption[]>(() => (this.setup()?.items ?? []).map(i => ({ value: i.id, label: i.name, hint: i.code ?? i.kindName })));
  protected readonly typeOptions = computed<SelectOption<string | null>[]>(() => [{ value: null, label: t('Everyone') }, ...(this.setup()?.employeeTypes ?? []).map(e => ({ value: e.id, label: e.name }))]);
  protected readonly employeeOptions = computed<SelectOption<string | null>[]>(() => [{ value: null, label: '–' }, ...(this.setup()?.employees ?? []).map(e => ({ value: e.id, label: e.name, hint: e.code ?? undefined }))]);
  /** What a formula can name, ready to put in. */
  protected readonly pieces = computed<SelectOption[]>(() => {
    const s = this.setup();
    if (!s) {
      return [];
    }
    const rates = [...new Map(s.rates.map(r => [r.code, r])).values()];
    return [
      ...s.categories.map(c => ({ value: `total(${c.code})`, label: `total(${c.code})`, hint: c.name })),
      ...rates.flatMap(r => (r.bands.length ? [`bands(${r.code}; )`, `step(${r.code}; )`] : [`rate(${r.code})`]).map(p => ({ value: p, label: p, hint: r.name }))),
      ...s.items.filter(i => i.code).map(i => ({ value: `item(${i.code})`, label: `item(${i.code})`, hint: i.name })),
      ...s.details.map(d => ({ value: `detail(${d.code})`, label: `detail(${d.code})`, hint: d.name })),
      { value: 'min(; )', label: 'min(; )', hint: t('The smaller') }, { value: 'max(0; )', label: 'max(0; )', hint: t('The larger') }, { value: 'round(; 0)', label: 'round(; 0)', hint: t('Rounded') },
    ];
  });

  constructor() {
    effect(() => {
      this.category();
      untracked(() => void attempt(null, this.message, () => this.load()));
    });
  }

  private async load(): Promise<void> {
    this.setup.set(await this.api.setup(this.category(), today()));
  }

  protected itemOf(id: string) {
    return this.setup()?.items.find(i => i.id === id);
  }

  protected typeOf(id: string | null): string {
    return id ? (this.setup()?.employeeTypes.find(e => e.id === id)?.name ?? '') : t('Everyone');
  }

  // ---------- Rates ----------

  protected editRate(rate: CalculationRate): void {
    this.code.set(rate.code);
    this.name.set(rate.name);
    this.banded.set(rate.bands.length > 0);
    this.value.set(rate.value?.toString() ?? '');
    this.bands.set(rate.bands.length ? rate.bands.map(b => ({ from: String(b.fromAmount), value: String(b.value) })) : [{ from: '0', value: '' }]);
    this.rateFrom.set(rate.validFrom);
  }

  protected band(at: number, change: Partial<BandTyped>): void {
    this.bands.update(bands => bands.map((b, i) => (i === at ? { ...b, ...change } : b)));
  }

  protected addBand(): void {
    this.bands.update(bands => [...bands, { from: '', value: '' }]);
  }

  protected dropBand(at: number): void {
    this.bands.update(bands => bands.filter((_, i) => i !== at));
  }

  protected async saveRate(): Promise<void> {
    const typed = this.banded() ? this.bands().flatMap(b => [b.from, b.value]) : [this.value()];
    const wrong = typed.find(text => typeof rateOf(text) !== 'number');
    if (wrong !== undefined) {
      this.message.set(t('"{0}" is not a number.', wrong));
      return;
    }
    await attempt(this.busy, this.message, async () => {
      await this.api.saveRate({ code: this.code(), name: this.name() || null, validFrom: this.rateFrom(), value: this.banded() ? null : rateOf(this.value())!,
        bands: this.banded() ? this.bands().map(b => ({ fromAmount: rateOf(b.from)!, value: rateOf(b.value)! })) : null });
      this.toasts.good(t('{0} saved.', this.code()));
      this.code.set('');
      this.name.set('');
      this.value.set('');
      this.bands.set([{ from: '0', value: '' }]);
      await this.load();
    });
  }

  protected async removeRate(rate: CalculationRate): Promise<void> {
    if (await this.confirmed(`${rate.code}, ${formatDate(rate.validFrom)}`)) {
      await attempt(this.busy, this.message, async () => {
        await this.api.removeRate(rate.id);
        await this.load();
      });
    }
  }

  // ---------- Formulas ----------

  protected editRule(rule: CalculationRule): void {
    this.item.set(rule.itemId);
    this.employeeType.set(rule.employeeTypeId);
    this.ruleFrom.set(rule.validFrom);
    this.formula.set(rule.formula ?? '');
  }

  /** Puts a piece where the cursor is, and the cursor where its amount goes. */
  protected insert(piece: string | null): void {
    const box = this.formulaBox()?.nativeElement;
    if (!piece || !box) {
      return;
    }
    const at = box.selectionStart ?? this.formula().length;
    this.formula.set(this.formula().slice(0, at) + piece + this.formula().slice(box.selectionEnd ?? at));
    const gap = piece.startsWith('min(') || piece.startsWith('round(') ? piece.indexOf('(') + 1 : piece.includes('; )') ? piece.length - 1 : piece.length;
    setTimeout(() => {
      box.focus();
      box.setSelectionRange(at + gap, at + gap);
    });
  }

  protected async saveRule(): Promise<void> {
    await attempt(this.busy, this.message, async () => {
      await this.api.saveRule(this.category(), { itemId: this.item()!, employeeTypeId: this.employeeType(), validFrom: this.ruleFrom(), formula: this.formula().trim() || null, sortOrder: null });
      this.toasts.good(t('{0} saved.', this.itemOf(this.item()!)?.name ?? ''));
      await this.load();
    });
  }

  protected async removeRule(rule: CalculationRule): Promise<void> {
    if (await this.confirmed(`${this.itemOf(rule.itemId)?.name ?? ''}, ${formatDate(rule.validFrom)}`)) {
      await attempt(this.busy, this.message, async () => {
        await this.api.removeRule(this.category(), rule.id);
        await this.load();
      });
    }
  }

  private confirmed(what: string): Promise<boolean> {
    return this.dialogs.confirm({ title: t('Take out this row?'), message: `${what}. ${t('The one before it is in force again. Posted documents do not change.')}`, confirmLabel: t('Take out'), danger: true });
  }

  // ---------- Try it ----------

  protected amount(at: number, change: Partial<AmountTyped>): void {
    this.amounts.update(amounts => amounts.map((a, i) => (i === at ? { ...a, ...change } : a)));
  }

  protected async run(): Promise<void> {
    const typed = this.amounts().filter(a => a.item && a.amount.trim());
    const wrong = typed.find(a => typeof rateOf(a.amount) !== 'number');
    if (wrong) {
      this.message.set(t('"{0}" is not a number.', wrong.amount));
      return;
    }
    this.tried.set(null);
    await attempt(this.busy, this.message, async () => {
      this.tried.set(await this.api.try(this.category(), { day: this.day(), employeeId: this.employee(), amounts: typed.map(a => ({ itemId: a.item!, amount: rateOf(a.amount)! })),
        formula: this.item() && this.formula().trim() ? { itemId: this.item()!, formula: this.formula().trim() } : null }));
    });
  }
}
