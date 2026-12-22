import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { attempt } from '../../core/async';
import { Fiskalizimi as FiskalizimiData, FiskalizimiApi, FiskalizimiCodes, FiskalizimiItem, FiskalizimiOperator, codesOf } from '../../core/fiskalizimi';
import { t } from '../../core/i18n';
import { TranslatePipe } from '../../core/t.pipe';
import { Button, Checkbox, Field, Input } from '../../ui/controls';
import { Dialogs } from '../../ui/dialog';
import { textOf } from '../../ui/events';
import { formatDate } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { Toasts } from '../../ui/toast';

/** Fiskalizimi › Settings: the easyPos connection, the codes easyPos needs, the documents that are fiscalised and what supplier invoices become. */
@Component({
  selector: 'app-fiskalizimi-settings',
  imports: [TranslatePipe, Button, Checkbox, Icon, Field, Input],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './fiskalizimi-shared.css',
  template: `
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
    @if (data(); as d) {
          @if (d.settings; as s) {
            <dl class="review">
              <dt>{{ 'Server' | t }}</dt><dd>easyPos · {{ s.environment }} · <code>{{ s.apiBase }}</code></dd>
              <dt>{{ 'NIPT' | t }}</dt><dd>{{ s.nipt }}</dd>
              <dt>{{ 'Token' | t }}</dt><dd>@if (s.tokenReadable) { {{ 'Set' | t }} · {{ s.tokenFingerprint }} } @else { <strong>{{ 'Enter it again' | t }}</strong> }</dd>
              @if (s.checkedOn) { <dt>{{ 'Checked' | t }}</dt><dd>{{ when(s.checkedOn) }}</dd> }
            </dl>
          } @else {
            <p>{{ 'The company has no easyPos connection yet. Ask easyPos (ESDP) for the token of the device, then paste it here.' | t }}</p>
          }

          <section class="card">
            <h2>{{ 'Connection' | t }}</h2>
            <ui-field [label]="'Server' | t" [required]="true">
              <select class="control" [value]="environment()" (change)="environment.set(textOf($event))">
                @for (e of d.choices?.environments ?? []; track e.name) { <option [value]="e.name" [selected]="e.name === environment()">{{ e.name }}</option> }
              </select>
            </ui-field>
            <ui-field [label]="'Token' | t" [required]="!d.settings?.tokenSet" [hint]="d.settings?.tokenSet ? ('Set. Paste a new one only to replace it.' | t) : ('The device token easyPos gave. It is tested before it is saved, then never shown again.' | t)">
              <input uiInput type="password" autocomplete="off" [value]="token()" (input)="token.set(textOf($event))" />
            </ui-field>
            <ui-field [label]="'Integration name' | t" [hint]="'Sent to easyPos with every call (integration-app).' | t">
              <input uiInput [value]="integrationApp()" (input)="integrationApp.set(textOf($event))" />
            </ui-field>
            <ui-field [label]="'Operator' | t" [required]="true" [hint]="'The operator code every bill goes out with (one for the whole company).' | t">
              <div class="row">
                <select class="control" [value]="codes().operator ?? ''" (change)="setCode({ operator: textOf($event) || null })">
                  <option value="">—</option>
                  @if (codes().operator && !hasOperator(codes().operator!)) { <option [value]="codes().operator" selected>{{ codes().operator }}</option> }
                  @for (o of operators(); track o.code) { <option [value]="o.code" [selected]="o.code === codes().operator">{{ o.name }} · {{ o.code }}</option> }
                </select>
                @if (d.settings) { <button uiButton variant="quiet" [disabled]="busy()" (click)="loadOperators()">{{ 'Load from easyPos' | t }}</button> }
              </div>
            </ui-field>
            <ui-checkbox [checked]="eInvoicing()" (checkedChange)="eInvoicing.set($event)">{{ 'E-invoicing: a buyer with a NIPT who pays by bank gets an e-invoice' | t }}</ui-checkbox>
            <ui-checkbox [checked]="autoOpeningCash()" (checkedChange)="autoOpeningCash.set($event)">{{ 'easyPos reports the opening cash by itself (the shift does not report it)' | t }}</ui-checkbox>
          </section>

          <section class="card">
            <h2>{{ 'VAT groups' | t }}</h2>
            <div class="map">
              @for (g of d.choices?.vatGroups ?? []; track g.id) {
                <label>{{ g.name }} @if (g.rate !== null) { <span class="muted">({{ g.rate }}%)</span> }</label>
                <select class="control" [value]="codes().vat[g.id] ?? ''" (change)="setMap('vat', g.id, textOf($event))">
                  <option value="">—</option>
                  @for (c of d.choices?.vatCodes ?? []; track c.code) { <option [value]="c.code" [selected]="codes().vat[g.id] === c.code">{{ c.code }} · {{ c.label }}</option> }
                </select>
              }
            </div>
          </section>

          <section class="card">
            <h2>{{ 'Payment methods' | t }}</h2>
            <div class="map">
              @for (m of d.choices?.paymentMethods ?? []; track m.id) {
                <label>{{ m.name }}</label>
                <select class="control" [value]="codes().payment[m.id] ?? ''" (change)="setMap('payment', m.id, textOf($event))">
                  <option value="">—</option>
                  @for (c of d.choices?.paymentTypes ?? []; track c) { <option [value]="c" [selected]="codes().payment[m.id] === c">{{ c }}</option> }
                </select>
              }
              <label>{{ 'A bill not paid yet' | t }}</label>
              <select class="control" [value]="codes().unpaidPayment ?? ''" (change)="setCode({ unpaidPayment: textOf($event) || null })">
                <option value="">—</option>
                @for (c of d.choices?.paymentTypes ?? []; track c) { <option [value]="c" [selected]="codes().unpaidPayment === c">{{ c }}</option> }
              </select>
            </div>
          </section>

          <section class="card">
            <h2>{{ 'Units' | t }}</h2>
            <div class="map">
              @for (u of d.choices?.units ?? []; track u.id) {
                <label>{{ u.name }}</label>
                <select class="control" [value]="codes().unit[u.id] ?? ''" (change)="setMap('unit', u.id, textOf($event))">
                  <option value="">—</option>
                  @for (c of d.choices?.unitCodes ?? []; track c.code) { <option [value]="c.code" [selected]="codes().unit[u.id] === c.code">{{ c.code }} · {{ c.label }}</option> }
                </select>
              }
              <label>{{ 'Any other unit' | t }}</label>
              <select class="control" [value]="codes().defaultUnit ?? ''" (change)="setCode({ defaultUnit: textOf($event) || null })">
                <option value="">—</option>
                @for (c of d.choices?.unitCodes ?? []; track c.code) { <option [value]="c.code" [selected]="codes().defaultUnit === c.code">{{ c.code }} · {{ c.label }}</option> }
              </select>
            </div>
          </section>

          <section class="card">
            <h2>{{ 'Bank account on the bill' | t }}</h2>
            <p class="muted">{{ 'Printed on a bill paid by bank transfer (ACCOUNT).' | t }}</p>
            <div class="map">
              @for (f of bankFields; track f.key) {
                <label>{{ f.label | t }}</label>
                <input uiInput [value]="bankValue(f.key)" (input)="setBank(f.key, textOf($event))" />
              }
            </div>
          </section>

          <section class="card">
            <h2>{{ 'Documents that are fiscalised' | t }}</h2>
            <div class="ticks">
              @for (x of sales(); track x.id) {
                <ui-checkbox [checked]="fiscalise().has(x.id)" (checkedChange)="tick(fiscalise, x.id, $event)">{{ x.name }}@if (typeNote(x); as n) { <span class="note">{{ n }}</span> }</ui-checkbox>
              }
            </div>
            <h3>{{ 'Cash put into the till (deposit)' | t }}</h3>
            <div class="ticks">
              @for (x of d.choices?.documentTypes ?? []; track x.id) {
                @if (!x.isReversal) { <ui-checkbox [checked]="inList('deposit', x.id)" (checkedChange)="setCash('deposit', x.id, $event)">{{ x.name }}@if (typeNote(x); as n) { <span class="note">{{ n }}</span> }</ui-checkbox> }
              }
            </div>
            <h3>{{ 'Cash taken from the till (withdraw)' | t }}</h3>
            <div class="ticks">
              @for (x of d.choices?.documentTypes ?? []; track x.id) {
                @if (!x.isReversal) { <ui-checkbox [checked]="inList('withdraw', x.id)" (checkedChange)="setCash('withdraw', x.id, $event)">{{ x.name }}@if (typeNote(x); as n) { <span class="note">{{ n }}</span> }</ui-checkbox> }
              }
            </div>
          </section>

          <section class="card">
            <h2>{{ 'Supplier invoices' | t }}</h2>
            <p class="muted">{{ 'What a supplier invoice from the tax system becomes: always a draft, checked and posted by a person.' | t }}</p>
            <div class="map">
              @for (f of purchaseFields; track f.key) {
                <label>{{ f.label | t }}</label>
                <select class="control" [value]="purchaseValue(f.key)" (change)="setPurchase(f.key, textOf($event))">
                  <option value="">—</option>
                  @for (x of purchaseChoices(f.key); track x.id) { <option [value]="x.id" [selected]="purchaseValue(f.key) === x.id">{{ x.name }}@if (typeNote(x); as n) { ({{ n }}) }</option> }
                </select>
              }
            </div>
          </section>

          <footer>
            @if (d.settings) { <button uiButton variant="quiet" [disabled]="busy()" (click)="switchOff()">{{ 'Switch off…' | t }}</button> }
            <span class="spacer"></span>
            <button uiButton variant="primary" [disabled]="busy() || (!d.settings?.tokenSet && !token().trim())" (click)="save()">{{ busy() ? ('Testing…' | t) : ('Test and save' | t) }}</button>
          </footer>
    }
  `,
})
export class FiskalizimiSettings {
  protected readonly textOf = textOf;
  private readonly api = inject(FiskalizimiApi);
  private readonly toasts = inject(Toasts);
  private readonly dialogs = inject(Dialogs);

  /** The company's Fiskalizimi as last read; changed gives it back after a save or a switch-off. */
  readonly data = input.required<FiskalizimiData>();
  readonly changed = output<FiskalizimiData | null>();

  protected readonly bankFields: { key: keyof NonNullable<FiskalizimiCodes['bank']>; label: string }[] = [
    { key: 'iban', label: 'IBAN' }, { key: 'holder', label: 'Account holder' }, { key: 'bankName', label: 'Bank' }, { key: 'swift', label: 'SWIFT' },
    { key: 'country', label: 'Country' }, { key: 'countryCode', label: 'Country code' }, { key: 'currency', label: 'Currency' },
  ];
  protected readonly purchaseFields: { key: keyof NonNullable<FiskalizimiCodes['purchase']>; label: string }[] = [
    { key: 'documentTypeId', label: 'Purchase document type' }, { key: 'creditNoteTypeId', label: 'Supplier credit note type' },
    { key: 'costCenterId', label: 'Warehouse or cost centre' }, { key: 'supplierTypeId', label: 'New supplier: type' },
    { key: 'supplierCategoryId', label: 'New supplier: category' },
  ];

  protected readonly busy = signal(false);
  protected readonly message = signal<string | null>(null);
  protected readonly environment = signal('Development');
  protected readonly token = signal('');
  protected readonly integrationApp = signal('');
  protected readonly eInvoicing = signal(false);
  protected readonly autoOpeningCash = signal(false);
  protected readonly codes = signal<FiskalizimiCodes>(codesOf(null));
  protected readonly fiscalise = signal<Set<string>>(new Set());
  protected readonly operators = signal<FiskalizimiOperator[]>([]);
  protected readonly sales = computed(() => (this.data().choices?.documentTypes ?? []));
  /** Document types whose name the company uses more than once: they show their folder and code, so they can be told apart. */
  private readonly repeated = computed(() => {
    const types = this.data().choices?.documentTypes ?? [];
    const count = new Map<string, number>();
    for (const x of types) { count.set(x.name, (count.get(x.name) ?? 0) + 1); }
    return new Set(types.filter(x => (count.get(x.name) ?? 0) > 1).map(x => x.id));
  });

  constructor() {
    effect(() => this.show(this.data()));
  }

  protected typeNote(x: FiskalizimiItem): string | null {
    if (!this.repeated().has(x.id)) { return null; }
    return [x.group, x.code].filter(Boolean).join(' · ') || null;
  }

  protected when(value: string | null | undefined): string {
    return formatDate(value, true);
  }

  protected hasOperator(code: string): boolean {
    return this.operators().some(o => o.code === code);
  }

  private show(d: FiskalizimiData): void {
    const s = d.settings;
    this.environment.set(s?.environment ?? d.choices?.environments.at(0)?.name ?? 'Development');
    this.token.set('');
    this.integrationApp.set(s?.integrationApp ?? '');
    this.eInvoicing.set(s?.eInvoicing ?? false);
    this.autoOpeningCash.set(s?.autoOpeningCash ?? false);
    this.codes.set(codesOf(s?.codes));
    this.fiscalise.set(new Set((d.choices?.documentTypes ?? []).filter(x => x.fiscalise).map(x => x.id)));
  }

  protected setCode(change: Partial<FiskalizimiCodes>): void {
    this.codes.set({ ...this.codes(), ...change });
  }

  protected setMap(map: 'vat' | 'payment' | 'unit', id: string, code: string): void {
    const next = { ...this.codes()[map] };
    if (code) {
      next[id] = code;
    } else {
      delete next[id];
    }
    this.setCode({ [map]: next });
  }

  protected bankValue(key: keyof NonNullable<FiskalizimiCodes['bank']>): string {
    return this.codes().bank?.[key] ?? '';
  }

  protected setBank(key: keyof NonNullable<FiskalizimiCodes['bank']>, value: string): void {
    this.setCode({ bank: { ...this.codes().bank, [key]: value.trim() || null } });
  }

  protected purchaseValue(key: keyof NonNullable<FiskalizimiCodes['purchase']>): string {
    return this.codes().purchase?.[key] ?? '';
  }

  protected setPurchase(key: keyof NonNullable<FiskalizimiCodes['purchase']>, value: string): void {
    this.setCode({ purchase: { ...this.codes().purchase, [key]: value || null } });
  }

  protected purchaseChoices(key: keyof NonNullable<FiskalizimiCodes['purchase']>): FiskalizimiItem[] {
    const c = this.data().choices;
    switch (key) {
      case 'costCenterId': return c?.costCenters ?? [];
      case 'supplierTypeId': return c?.partnerTypes ?? [];
      case 'supplierCategoryId': return c?.partnerCategories ?? [];
      default: return (c?.documentTypes ?? []).filter(x => !x.isReversal);
    }
  }

  protected inList(kind: 'deposit' | 'withdraw', id: string): boolean {
    return this.codes().cash?.[kind].includes(id) ?? false;
  }

  protected setCash(kind: 'deposit' | 'withdraw', id: string, on: boolean): void {
    const cash = this.codes().cash ?? { deposit: [], withdraw: [] };
    const list = cash[kind].filter(x => x !== id);
    this.setCode({ cash: { ...cash, [kind]: on ? [...list, id] : list } });
  }

  protected tick(set: typeof this.fiscalise, id: string, on: boolean): void {
    const next = new Set(set());
    if (on) {
      next.add(id);
    } else {
      next.delete(id);
    }
    set.set(next);
  }

  protected async loadOperators(): Promise<void> {
    await attempt(this.busy, this.message, async () => this.operators.set(await this.api.operators()));
  }

  protected async save(): Promise<void> {
    await attempt(this.busy, this.message, async () => {
      this.changed.emit(await this.api.save({
        environment: this.environment(), token: this.token().trim() || null, integrationApp: this.integrationApp().trim() || null, codes: this.codes(),
        autoOpeningCash: this.autoOpeningCash(), eInvoicing: this.eInvoicing(), fiscaliseTypeIds: [...this.fiscalise()],
      }));
      this.toasts.good(t('easyPos answered: Fiskalizimi is saved.'));
    });
  }

  protected async switchOff(): Promise<void> {
    const yes = await this.dialogs.confirm({ title: t('Switch Fiskalizimi off?'), message: t('Bills are no longer reported to the tax authority until it is set again. The register and its receipts are kept.'),
      confirmLabel: t('Switch off'), danger: true });
    if (yes) {
      await attempt(this.busy, this.message, async () => {
        await this.api.switchOff();
        this.changed.emit(null);
        this.toasts.good(t('Fiskalizimi switched off.'));
      });
    }
  }
}
