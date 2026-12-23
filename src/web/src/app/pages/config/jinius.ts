import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { attempt } from '../../core/async';
import { language, t } from '../../core/i18n';
import { JiniusApi, JiniusCodes, JiniusItem, JiniusNumbers, JiniusSetup, jiniusCodesOf } from '../../core/jinius';
import { TranslatePipe } from '../../core/t.pipe';
import { Button, Checkbox, Field, Input } from '../../ui/controls';
import { Dialogs } from '../../ui/dialog';
import { textOf } from '../../ui/events';
import { Icon } from '../../ui/icon';
import { Toasts } from '../../ui/toast';

/**
 * Currencies and payments › Jinius (Cyprus only, the founder 2026-12-23): the company's connection to the e-invoicing network and the codes it needs: VAT
 * groups, units, the properties holding the tax numbers, the invoices that can be sent and the payment booked when one is paid there. Administrators only;
 * only a company of a country the configuration names. The secret is sent, never shown again.
 */
@Component({
  selector: 'app-jinius',
  imports: [TranslatePipe, Button, Checkbox, Icon, Field, Input],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './fiskalizimi-shared.css',
  styles: `
    :host { padding: var(--space-5) var(--space-6) var(--space-6); }
    h1 { font-size: var(--title-l); margin: 0; }
    .intro { max-width: 80ch; }
    @media (max-width: 720px) { :host { padding: var(--space-4); } }
  `,
  template: `
    <h1>Jinius</h1>
    <p class="muted intro">{{ 'Invoices to other businesses in Cyprus go through Jinius: a posted sales invoice is sent when a person presses Send, and Check reads its state there. The company needs its own Jinius account.' | t }}</p>
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
    @if (data(); as d) {
      @if (!d.available) {
        <p class="message" role="alert">{{ d.unavailable }}</p>
      } @else if (d.choices) {
        @let c = d.choices;
        @if (!d.settings) { <p>{{ 'The company has no Jinius connection yet. Make an API client in Jinius (Settings › Developer), then enter it here.' | t }}</p> }

        <section class="card">
          <h2>{{ 'Connection' | t }}</h2>
          <ui-field [label]="'Server' | t" [required]="true">
            <select class="control" [value]="environment()" (change)="chooseServer(textOf($event))">
              @for (e of c.environments; track e.name) { <option [value]="e.name" [selected]="e.name === environment()">{{ e.name }}</option> }
            </select>
          </ui-field>
          <ui-field [label]="'API address' | t" [required]="true" [hint]="environment() === 'Production' ? ('Ask Jinius for the production address.' | t) : ''">
            <input uiInput [value]="apiBase()" (input)="apiBase.set(textOf($event))" />
          </ui-field>
          <ui-field [label]="'Client id' | t" [required]="true">
            <input uiInput autocomplete="off" [value]="clientId()" (input)="clientId.set(textOf($event))" />
          </ui-field>
          <ui-field [label]="'Client secret' | t" [required]="!d.settings?.secretSet" [hint]="d.settings?.secretSet ? ('Set. Type a new one only to replace it.' | t) : ''">
            <input uiInput type="password" autocomplete="off" [value]="clientSecret()" (input)="clientSecret.set(textOf($event))" />
          </ui-field>
        </section>

        <section class="card">
          <h2>{{ 'Tax numbers' | t }}</h2>
          <p class="muted">{{ 'Jinius needs two of these three numbers. Choose the property that holds each one.' | t }}</p>
          @for (side of sides; track side.key) {
            <h3>{{ side.label | t }}</h3>
            <div class="map">
              @for (n of numbers; track n.key) {
                <label>{{ n.label | t }}</label>
                <select class="control" [value]="codes()[side.key][n.key] ?? ''" (change)="setNumber(side.key, n.key, textOf($event))">
                  <option value="">—</option>
                  @for (p of side.key === 'company' ? c.companyProperties : c.partnerProperties; track p.code) { <option [value]="p.code" [selected]="codes()[side.key][n.key] === p.code">{{ p.name }}</option> }
                </select>
              }
            </div>
          }
        </section>

        <section class="card">
          <h2>{{ 'VAT groups' | t }}</h2>
          <div class="map">
            @for (g of c.vatGroups; track g.id) {
              <label>{{ g.name }}</label>
              <select class="control" [value]="codes().vat[g.id] ?? ''" (change)="setMap('vat', g.id, textOf($event))">
                <option value="">—</option>
                @for (x of c.vatCodes; track x.code) { <option [value]="x.code" [selected]="codes().vat[g.id] === x.code">{{ x.code }}</option> }
              </select>
            }
          </div>
        </section>

        <section class="card">
          <h2>{{ 'Units' | t }}</h2>
          <div class="map">
            @for (u of c.units; track u.id) {
              <label>{{ u.name }}</label>
              <select class="control" [value]="codes().unit[u.id] ?? ''" (change)="setMap('unit', u.id, textOf($event))">
                <option value="">—</option>
                @for (x of c.unitCodes; track x.code) { <option [value]="x.code" [selected]="codes().unit[u.id] === x.code">{{ x.code }}</option> }
              </select>
            }
            <label>{{ 'Any other unit' | t }}</label>
            <select class="control" [value]="codes().defaultUnit ?? ''" (change)="set({ defaultUnit: textOf($event) || null })">
              <option value="">—</option>
              @for (x of c.unitCodes; track x.code) { <option [value]="x.code" [selected]="codes().defaultUnit === x.code">{{ x.code }}</option> }
            </select>
          </div>
        </section>

        <section class="card">
          <h2>{{ 'Invoices that can be sent' | t }}</h2>
          <div class="ticks">
            @for (x of c.documentTypes; track x.id) {
              <ui-checkbox [checked]="codes().documentTypes.includes(x.id)" (checkedChange)="tick(x.id, $event)">{{ x.name }}<span class="note">{{ note(x) }}</span></ui-checkbox>
            }
          </div>
          <ui-field [label]="'Days to pay when an invoice has no due date' | t">
            <input uiInput type="number" min="0" max="365" [value]="codes().dueDays" (input)="set({ dueDays: days(textOf($event)) })" />
          </ui-field>
        </section>

        <section class="card">
          <h2>{{ 'Paid on Jinius' | t }}</h2>
          <p class="muted">{{ 'When Check finds the invoice paid there, the ERP books this payment.' | t }}</p>
          <ui-field [label]="'Payment document' | t">
            <select class="control" [value]="codes().payment.documentTypeId ?? ''" (change)="setPayment('documentTypeId', textOf($event))">
              <option value="">—</option>
              @for (x of c.paymentTypes; track x.id) { <option [value]="x.id" [selected]="codes().payment.documentTypeId === x.id">{{ x.name }} · {{ note(x) }}</option> }
            </select>
          </ui-field>
          <ui-field [label]="'Bank' | t">
            <select class="control" [value]="codes().payment.bankId ?? ''" (change)="setPayment('bankId', textOf($event))">
              <option value="">—</option>
              @for (x of c.costCenters; track x.id) { <option [value]="x.id" [selected]="codes().payment.bankId === x.id">{{ x.name }} · {{ note(x) }}</option> }
            </select>
          </ui-field>
          <footer>
            @if (d.settings) {
              <button uiButton variant="quiet" [disabled]="busy()" (click)="switchOff()">{{ 'Switch off…' | t }}</button>
              <button uiButton variant="quiet" [disabled]="busy()" (click)="test()">{{ 'Test the connection' | t }}</button>
            }
            <span class="spacer"></span>
            <button uiButton variant="primary" [disabled]="busy() || !ready()" (click)="save()">{{ 'Save' | t }}</button>
          </footer>
        </section>
      }
    }
  `,
})
export class Jinius {
  protected readonly textOf = textOf;
  private readonly api = inject(JiniusApi);
  private readonly toasts = inject(Toasts);
  private readonly dialogs = inject(Dialogs);

  protected readonly sides = [{ key: 'company', label: 'Company' }, { key: 'partner', label: 'Client' }] as const;
  protected readonly numbers = [{ key: 'vat', label: 'VAT number' }, { key: 'tin', label: 'Tax identification number' }, { key: 'registration', label: 'Registration number' }] as const;

  protected readonly data = signal<JiniusSetup | null>(null);
  protected readonly busy = signal(false);
  protected readonly message = signal<string | null>(null);
  protected readonly environment = signal('Integration');
  protected readonly apiBase = signal('');
  protected readonly clientId = signal('');
  protected readonly clientSecret = signal('');
  protected readonly codes = signal<JiniusCodes>(jiniusCodesOf(null, null));

  constructor() {
    void this.load();
  }

  private async load(): Promise<void> {
    await attempt(this.busy, this.message, async () => {
      const d = await this.api.get(language());
      const first = d.choices?.environments.at(0);
      this.environment.set(d.settings?.environment ?? first?.name ?? 'Integration');
      this.apiBase.set(d.settings?.apiBase ?? first?.apiBase ?? '');
      this.clientId.set(d.settings?.clientId ?? '');
      this.clientSecret.set('');
      this.codes.set(jiniusCodesOf(d.settings?.codes, d.choices));
      this.data.set(d);
    });
  }

  protected ready(): boolean {
    return !!this.apiBase().trim() && !!this.clientId().trim() && (!!this.data()?.settings?.secretSet || !!this.clientSecret().trim());
  }

  protected note(x: JiniusItem): string {
    return [x.group, x.code].filter(Boolean).join(' · ');
  }

  protected days(value: string): number {
    const n = Math.trunc(Number(value));
    return Number.isFinite(n) && n >= 0 ? n : 30;
  }

  protected chooseServer(name: string): void {
    this.environment.set(name);
    this.apiBase.set(this.data()?.choices?.environments.find(e => e.name === name)?.apiBase ?? '');
  }

  protected set(change: Partial<JiniusCodes>): void {
    this.codes.set({ ...this.codes(), ...change });
  }

  protected setMap(map: 'vat' | 'unit', id: string, code: string): void {
    const next = { ...this.codes()[map] };
    if (code) {
      next[id] = code;
    } else {
      delete next[id];
    }
    this.set({ [map]: next });
  }

  protected setNumber(side: 'company' | 'partner', key: keyof JiniusNumbers, code: string): void {
    this.set({ [side]: { ...this.codes()[side], [key]: code || null } });
  }

  protected setPayment(key: 'documentTypeId' | 'bankId', id: string): void {
    this.set({ payment: { ...this.codes().payment, [key]: id || null } });
  }

  protected tick(id: string, on: boolean): void {
    const rest = this.codes().documentTypes.filter(x => x !== id);
    this.set({ documentTypes: on ? [...rest, id] : rest });
  }

  protected async save(): Promise<void> {
    await attempt(this.busy, this.message, async () => {
      await this.api.save({ environment: this.environment(), apiBase: this.apiBase().trim(), clientId: this.clientId().trim(), clientSecret: this.clientSecret().trim() || null, codes: this.codes() });
      this.toasts.good(t('Jinius: saved.'));
    });
    if (!this.message()) {
      await this.load();
    }
  }

  protected async test(): Promise<void> {
    await attempt(this.busy, this.message, async () => {
      const answer = await this.api.test();
      if (answer.problem || !answer.tokenOk) {
        this.message.set(t('Jinius answered: {0}', answer.problem ?? '—'));
      } else if (answer.companyFound) {
        this.toasts.good(t('Jinius answered and knows the company.'));
      } else {
        this.message.set(t('Jinius answered, but does not know the company by these numbers.'));
      }
    });
  }

  protected async switchOff(): Promise<void> {
    const yes = await this.dialogs.confirm({ title: t('Switch Jinius off?'), message: t('Invoices can no longer be sent or checked until it is set again. Those already sent are kept.'),
      confirmLabel: t('Switch off'), danger: true });
    if (yes) {
      await attempt(this.busy, this.message, async () => {
        await this.api.switchOff();
        this.toasts.good(t('Jinius: switched off.'));
      });
      if (!this.message()) {
        await this.load();
      }
    }
  }
}
