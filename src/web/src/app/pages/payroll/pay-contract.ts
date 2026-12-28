import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { attempt } from '../../core/async';
import { t } from '../../core/i18n';
import { PayContract, PayEmployee, PayRateRow, PayrollApi, rateOf } from '../../core/payroll';
import { TranslatePipe } from '../../core/t.pipe';
import { Button, Field, Input } from '../../ui/controls';
import { DateInput } from '../../ui/date-input';
import { Dialogs } from '../../ui/dialog';
import { textOf } from '../../ui/events';
import { formatDate, formatNumber } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { Select, SelectOption } from '../../ui/select';
import { Status } from '../../ui/status';
import { Toasts } from '../../ui/toast';
import { today } from '../operations/register-options';

type When = 'now' | 'past' | 'later';

/** One employee's contract: the same rows as the pay settings grid, with everything that was and will be in force. */
@Component({
  selector: 'app-pay-contract',
  imports: [Button, DateInput, Field, Icon, Input, RouterLink, Select, Status, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <a [routerLink]="['/pay-rates', category()]">← {{ 'Pay settings' | t }}</a>
    <div class="head"><h1>{{ 'Contract' | t }}{{ contract() ? ': ' + contract()!.employee.name : '' }}</h1></div>
    <section class="form">
      <ui-field class="wide" [label]="'Employee' | t"><ui-select [options]="employeeOptions()" [searchable]="true" [value]="employee()" (valueChange)="open($event)" /></ui-field>
    </section>
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
    @if (contract(); as c) {
      @if (c.rates.length) {
        <table>
          <thead><tr><th>{{ 'Pay item' | t }}</th><th>{{ 'Unit' | t }}</th><th class="num">{{ 'Pay rate' | t }} {{ c.currency }}</th><th>{{ 'Starts on' | t }}</th><th></th><th></th></tr></thead>
          <tbody>
            @for (r of rows(); track r.row.id) {
              <tr [class.stopped]="r.when === 'past'">
                <td>{{ r.name }}</td><td>{{ r.row.unitName }}</td>
                <td class="num">{{ r.row.rate === null ? ('No longer paid' | t) : n(r.row.rate) }}</td>
                <td>{{ date(r.row.validFrom) }}</td>
                <td>
                  @switch (r.when) {
                    @case ('now') { <ui-status kind="good">{{ 'In force' | t }}</ui-status> }
                    @case ('later') { <ui-status kind="info">{{ 'To come' | t }}</ui-status> }
                    @default { {{ 'Past' | t }} }
                  }
                </td>
                <td><button uiButton variant="quiet" size="small" [disabled]="busy()" (click)="remove(r.row, r.name)">{{ 'Take out' | t }}</button></td>
              </tr>
            }
          </tbody>
        </table>
      } @else {
        <p class="muted">{{ 'This employee has no pay settings yet.' | t }}</p>
      }
      <h2>{{ 'New pay setting' | t }}</h2>
      <section class="form">
        <ui-field [label]="'Pay item' | t" [required]="true"><ui-select [options]="itemOptions()" [value]="item()" (valueChange)="pick($event)" /></ui-field>
        <ui-field [label]="'Unit' | t" [required]="true"><ui-select [options]="unitOptions()" [value]="unit()" (valueChange)="unit.set($event)" /></ui-field>
        <ui-field [label]="'Pay rate' | t">
          <input uiInput [numeric]="true" inputmode="decimal" [value]="rate()" (input)="rate.set(textOf($event))" />
        </ui-field>
        <ui-field [label]="'Starts on' | t" [required]="true"><ui-date [value]="from()" (valueChange)="from.set($event)" /></ui-field>
        <div class="actions"><button uiButton variant="primary" [disabled]="busy() || !item() || !unit() || !from()" (click)="add()">{{ 'Save' | t }}</button></div>
      </section>
      <p class="muted">{{ 'Leave the pay rate empty to stop paying the item from this day.' | t }}</p>
    }
  `,
  styleUrl: './payroll.scss',
})
export class PayContractPage {
  private readonly api = inject(PayrollApi);
  private readonly router = inject(Router);
  private readonly dialogs = inject(Dialogs);
  private readonly toasts = inject(Toasts);
  protected readonly textOf = textOf;
  protected readonly n = formatNumber;
  protected readonly date = formatDate;

  readonly category = input.required<string>();
  readonly employee = input.required<string>();

  protected readonly contract = signal<PayContract | null>(null);
  private readonly employees = signal<PayEmployee[]>([]);
  protected readonly item = signal<string | null>(null);
  protected readonly unit = signal<string | null>(null);
  protected readonly rate = signal('');
  protected readonly from = signal(today());
  protected readonly message = signal<string | null>(null);
  protected readonly busy = signal(false);

  protected readonly employeeOptions = computed<SelectOption[]>(() => this.employees().map(e => ({ value: e.id, label: e.name, hint: e.code ?? undefined })));
  protected readonly itemOptions = computed<SelectOption[]>(() => (this.contract()?.items ?? []).map(i => ({ value: i.id, label: i.name, hint: i.categoryName ?? undefined })));
  protected readonly unitOptions = computed<SelectOption[]>(() => (this.contract()?.items.find(i => i.id === this.item())?.units ?? []).map(u => ({ value: u.id, label: u.name })));
  /** The settings by pay item, the newest first, each past, in force or to come. */
  protected readonly rows = computed(() => {
    const contract = this.contract();
    const order = new Map((contract?.items ?? []).map((i, n) => [i.id, n]));
    const running = new Set<string>();
    const now = today();
    return (contract?.rates ?? []).map(row => {
      const key = `${row.productId}|${row.unitId}`;
      const when: When = row.validFrom > now ? 'later' : running.has(key) ? 'past' : 'now';
      if (when === 'now') {
        running.add(key);
      }
      return { row, when, name: contract?.items.find(i => i.id === row.productId)?.name ?? '' };
    }).sort((a, b) => (order.get(a.row.productId) ?? 0) - (order.get(b.row.productId) ?? 0) || a.row.unitId.localeCompare(b.row.unitId));
  });

  constructor() {
    effect(() => {
      const [category, employee] = [this.category(), this.employee()];
      untracked(() => void this.load(category, employee));
    });
  }

  private async load(category: string, employee: string): Promise<void> {
    await attempt(null, this.message, async () => {
      if (!this.employees().length) {
        this.employees.set((await this.api.grid(category, today())).employees);
      }
      this.contract.set(await this.api.contract(category, employee));
    });
  }

  protected open(employee: string | null): void {
    if (employee && employee !== this.employee()) {
      void this.router.navigate(['/pay-rates', this.category(), employee]);
    }
  }

  protected pick(item: string | null): void {
    this.item.set(item);
    this.unit.set(this.unitOptions()[0]?.value ?? null);
  }

  protected async add(): Promise<void> {
    const rate = rateOf(this.rate());
    if (rate === undefined) {
      this.message.set(t('"{0}" is not a pay rate.', this.rate()));
      return;
    }
    await attempt(this.busy, this.message, async () => {
      const { saved } = await this.api.save(this.category(), this.from(), [{ employeeId: this.employee(), productId: this.item()!, unitId: this.unit()!, rate }]);
      this.toasts.good(t('Pay settings saved: {0}.', saved));
      this.rate.set('');
      this.contract.set(await this.api.contract(this.category(), this.employee()));
    });
  }

  protected async remove(row: PayRateRow, name: string): Promise<void> {
    if (await this.dialogs.confirm({ title: t('Take out this pay setting?'),
      message: `${name}, ${formatDate(row.validFrom)}. ${t('The setting before it is in force again. Payslips already made do not change.')}`, confirmLabel: t('Take out'), danger: true })) {
      await attempt(this.busy, this.message, async () => {
        await this.api.remove(row.id);
        this.contract.set(await this.api.contract(this.category(), this.employee()));
      });
    }
  }
}
