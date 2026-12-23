import { ActivatedRoute } from '@angular/router';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { errorsOf } from '../../core/entities';
import { Fiskalizimi as FiskalizimiData, FiskalizimiApi } from '../../core/fiskalizimi';
import { language } from '../../core/i18n';
import { TranslatePipe } from '../../core/t.pipe';
import { Icon } from '../../ui/icon';
import { FiskalizimiPurchases } from './fiskalizimi-purchases';
import { FiskalizimiRegister } from './fiskalizimi-register';
import { FiskalizimiSettings } from './fiskalizimi-settings';

type Tab = 'settings' | 'register' | 'purchases';

/**
 * Settings › Fiskalizimi (Albania, the founder 2026-12-19): the company's easyPos connection (one token, one device), the codes easyPos needs for the
 * company's VAT groups, payment methods and units, the documents that are fiscalised, the fiscal register with Send again, and the supplier invoices
 * the tax system holds for the company, made into draft purchase documents. Administrators only; only a company of a country the configuration names.
 */
@Component({
  selector: 'app-fiskalizimi',
  imports: [TranslatePipe, Icon, FiskalizimiSettings, FiskalizimiRegister, FiskalizimiPurchases],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="head"><h1>{{ 'Fiskalizimi' | t }}</h1></div>
    <p class="muted intro">{{ 'Every bill and invoice of a fiscalised type is reported to the tax authority through easyPos when it is posted, whatever the payment method; the printed bill carries the QR code easyPos returns. A reversal of a fiscalised bill cancels or corrects it there.' | t }}</p>
    @if (message()) { <p class="message" role="alert"><ui-icon name="critical" [size]="16" />{{ message() }}</p> }
    @if (data(); as d) {
      @if (!d.available) {
        <p class="message" role="alert">{{ d.unavailable }}</p>
      } @else {
        <nav class="tabs" role="tablist">
          @for (x of tabs; track x.id) {
            <button type="button" role="tab" [attr.aria-selected]="tab() === x.id" [class.current]="tab() === x.id" (click)="open(x.id)">{{ x.label | t }}</button>
          }
        </nav>

        @switch (tab()) {
          @case ('settings') { <app-fiskalizimi-settings [data]="d" (changed)="changed($event)" /> }
          @case ('register') { <app-fiskalizimi-register /> }
          @case ('purchases') { <app-fiskalizimi-purchases /> }
        }
      }
    }
  `,
  styles: `
    :host { display: block; padding: var(--space-5) var(--space-6) var(--space-6); }
    h1 { font-size: var(--title-l); }
    .head { display: flex; align-items: center; gap: var(--space-3); }
    .intro { max-width: 80ch; }
    .tabs { display: flex; gap: var(--space-2); margin: var(--space-3) 0; border-bottom: 1px solid var(--line); }
    .tabs button { background: none; border: 0; padding: var(--space-2) var(--space-3); cursor: pointer; color: var(--ink-muted); border-bottom: 2px solid transparent; }
    .tabs button.current { color: var(--ink); border-bottom-color: var(--primary); }
    @media (max-width: 720px) { :host { padding: var(--space-4); } }
    .message { display: flex; align-items: center; gap: var(--space-2); padding: var(--space-3); border-radius: var(--radius); background: var(--critical-bg); color: var(--critical); }
  `,
})
export class Fiskalizimi {
  private readonly api = inject(FiskalizimiApi);

  protected readonly tabs: { id: Tab; label: string }[] = [
    { id: 'settings', label: 'Settings' }, { id: 'register', label: 'Fiscal register' }, { id: 'purchases', label: 'Supplier invoices' },
  ];
  protected readonly data = signal<FiskalizimiData | null>(null);
  protected readonly tab = signal<Tab>('settings');
  protected readonly message = signal<string | null>(null);

  constructor() {
    const asked = inject(ActivatedRoute).snapshot.queryParamMap.get('tab');
    this.tab.set(this.tabs.find(x => x.id === asked)?.id ?? 'settings');
    void this.load();
  }

  protected open(tab: Tab): void {
    this.tab.set(tab);
    this.message.set(null);
  }

  /** After a save the answer is the new state; after a switch-off it is read again. */
  protected changed(saved: FiskalizimiData | null): void {
    if (saved) {
      this.data.set(saved);
    } else {
      void this.load();
    }
  }

  private async load(): Promise<void> {
    try {
      this.data.set(await this.api.get(language()));
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }
}
