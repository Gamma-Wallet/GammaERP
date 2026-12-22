import { ChangeDetectionStrategy, Component, ElementRef, effect, inject, viewChild } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { TranslatePipe } from '../../core/t.pipe';
import { Button } from '../../ui/controls';
import { Icon } from '../../ui/icon';
import { PosStore } from './pos-store';

/** Point of sale › Sale (a shop: scan or tap, then pay) and a table's order (send it as a bill, or pay the table). */
@Component({
  selector: 'app-pos-sale',
  imports: [TranslatePipe, Button, Icon, NgTemplateOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  styleUrl: './pos-sale.scss',
  template: `
    @if (pos.view() === 'shop') {
      <section class="menu" [attr.aria-label]="'Products' | t">
        <form class="scan" (submit)="$event.preventDefault(); pos.scan(scanBox)">
          <ui-icon name="search" [size]="22" />
          <input #scanBox type="text" inputmode="numeric" autocomplete="off" [attr.aria-label]="'Scan a barcode' | t" [placeholder]="'Scan a barcode' | t" />
        </form>
        <ng-container *ngTemplateOutlet="menuButtons" />
      </section>
      <aside class="ticket" [attr.aria-label]="'Basket' | t">
        <header><h1>{{ 'Basket' | t }}</h1></header>
        <ng-container *ngTemplateOutlet="orderLines" />
        <div class="total"><span>{{ 'To pay, VAT included' | t }}</span><strong>{{ pos.n(pos.orderTotal()) }}</strong></div>
        <div class="actions">
          <button uiButton size="touch" [disabled]="!pos.order().length || pos.busy()" (click)="pos.order.set([])">{{ 'Clear' | t }}</button>
          <button uiButton size="touch" variant="primary" [disabled]="!pos.order().length || pos.busy()" (click)="pos.charge()">{{ pos.busy() ? ('Saving…' | t) : ('Pay' | t) }}</button>
        </div>
      </aside>
    } @else {
      <section class="menu" [attr.aria-label]="'Menu' | t">
        <ng-container *ngTemplateOutlet="menuButtons" />
      </section>
      <aside class="ticket" [attr.aria-label]="'Order' | t">
        <header>
          <button type="button" class="back" (click)="pos.show('floor')" [attr.aria-label]="'Back to the tables' | t"><ui-icon name="chevron-left" [size]="22" /></button>
          <h1>{{ pos.table()?.name }}</h1>
        </header>
        @if (pos.tableBills().length) {
          <div class="earlier">
            <span>{{ '{0} open bill(s)' | t: (pos.tableBills().length) }}</span><strong>{{ pos.n(pos.tableOpen()) }}</strong>
          </div>
        }
        @for (o of pos.tableOrders(); track  o.id) {
          <div class="earlier">
            <span>{{ o.code }}</span><strong>{{ pos.n(o.open) }}</strong>
            <button uiButton size="small" [disabled]="pos.busy()" (click)="pos.cancelOrder(o)">{{ 'Cancel' | t }}</button>
          </div>
        }
        <ng-container *ngTemplateOutlet="orderLines" />
        <div class="total"><span>{{ 'This order, VAT included' | t }}</span><strong>{{ pos.n(pos.orderTotal()) }}</strong></div>
        <div class="actions">
          <button uiButton size="touch" [disabled]="(!pos.tableBills().length && !pos.tableOrders().length) || pos.busy()" (click)="pos.payTable()">{{ 'Pay {0}' | t: (pos.n(pos.tableOpen())) }}</button>
          <button uiButton size="touch" variant="primary" [disabled]="!pos.order().length || pos.busy()" (click)="pos.send()">{{ pos.busy() ? ('Sending…' | t) : ('Send' | t) }}</button>
        </div>
      </aside>
    }

    <ng-template #menuButtons>
      <div class="categories" role="tablist" [attr.aria-label]="'Categories' | t">
        @for (c of pos.categories(); track  c.categoryId) {
          <button type="button" role="tab" [attr.aria-selected]="c === pos.category()" [class.current]="c === pos.category()" (click)="pos.categoryId.set(c.categoryId)">{{ c.name }}</button>
        } @empty {
          <p class="muted">{{ 'No menu is open now. Sale menus are set in Products and services › Sale menus.' | t }}</p>
        }
      </div>
      <div class="products">
        @for (p of pos.category()?.products ?? []; track  p.productId) {
          <button type="button" class="product" [disabled]="p.price === null" (click)="pos.add(p)">
            <span class="name">{{ p.name }}</span>
            <span class="price">{{ p.price === null ? ('No price' | t) : pos.n(pos.gross(p.price, p.productId)) }}</span>
          </button>
        }
      </div>
    </ng-template>

    <ng-template #orderLines>
      <ul class="lines">
        @for (l of pos.order(); track  l.productId + (l.lot ?? '')) {
          <li>
            <span class="name">{{ l.name }}@if (l.lot) { <small> · {{ l.lot }}</small> }</span>
            <span class="qty">
              <button type="button" (click)="pos.step(l.productId, -1, l.lot ?? null)" [attr.aria-label]="'One less ' + l.name"><ui-icon name="minus" [size]="18" /></button>
              <strong>{{ l.quantity }}</strong>
              <button type="button" (click)="pos.step(l.productId, 1, l.lot ?? null)" [attr.aria-label]="'One more ' + l.name"><ui-icon name="plus" [size]="18" /></button>
            </span>
            <span class="value">{{ pos.n(pos.gross(l.price * l.quantity, l.productId)) }}</span>
          </li>
        } @empty {
          <li class="muted empty">{{ 'Tap the products to order.' | t }}</li>
        }
      </ul>
    </ng-template>
  `,
})
export class PosSale {
  protected readonly pos = inject(PosStore);
  private readonly scanBox = viewChild<ElementRef<HTMLInputElement>>('scanBox');

  constructor() {
    // The scanner types into the scan box, so it takes the focus when the shop opens and after every line.
    effect(() => {
      this.pos.scanFocus();
      setTimeout(() => this.scanBox()?.nativeElement.focus());
    });
  }
}
