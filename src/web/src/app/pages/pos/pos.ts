import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { RouterLink } from '@angular/router';
import { TranslatePipe } from '../../core/t.pipe';
import { Button } from '../../ui/controls';
import { Icon } from '../../ui/icon';
import { PosCash } from './pos-cash';
import { PosEvents } from './pos-events';
import { PosFloor } from './pos-floor';
import { PosLists } from './pos-lists';
import { PosOpenShift } from './pos-open-shift';
import { PosPay } from './pos-pay';
import { PosSale } from './pos-sale';
import { PosShiftPanel } from './pos-shift';
import { PosStays } from './pos-stays';
import { PosStore } from './pos-store';

/**
 * The touch point of sale. A shop (the founder, 2026-10-31) scans barcodes or taps the buttons of its sale menus, and is paid at once; a bar or
 * restaurant has the floor plan of the place the user works at with each
 * table's open bills and waiters; taking an order from the menus open now and sending it as a posted bill; paying a table's or chosen
 * bills in cash or otherwise with the change shown; the bills not yet paid; money into and out of the cash desk. What it writes, where the
 * money goes and to whom a bill is written all come from the point of sale's settings (B13).
 */
@Component({
  selector: 'app-pos',
  imports: [TranslatePipe, Button, Icon, RouterLink, PosEvents, PosStays, PosOpenShift, PosShiftPanel, PosFloor, PosSale, PosPay, PosLists, PosCash],
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: [PosStore],
  templateUrl: './pos.html',
  styleUrl: './pos.scss',
})
export class Pos {
  /** The screen's state and actions (pos-store.ts); the bar, the receipts and the views read it. */
  protected readonly pos = inject(PosStore);
}
