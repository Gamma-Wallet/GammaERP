import { Latest } from '../../core/latest';
import { SkinApi } from '../../core/skins';
import { TranslatePipe } from '../../core/t.pipe';
import { t } from '../../core/i18n';
import { ChangeDetectionStrategy, Component, ElementRef, computed, inject, signal, viewChild, effect, untracked } from '@angular/core';
import { NgTemplateOutlet } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { DocumentApi, DocumentForm, HeldLot } from '../../core/documents';
import { EntityApi, LookupOption, REGISTERS, errorsOf } from '../../core/entities';
import { BankPaymentLine, BankQr, FiscalReceipt, OrderItem, WalletBill, PosApi, PosBarcode, PosPlace, PosSettings, PosStay, SaleMenu, UnpaidBill, PosShift, PosShiftSummary, PosContract } from '../../core/pos';
import { DomSanitizer, SafeUrl } from '@angular/platform-browser';
import { SessionService } from '../../core/session';
import { PosEvents } from './pos-events';
import { PosStays } from './pos-stays';
import { Button } from '../../ui/controls';
import { formatNumber, formatDate } from '../../ui/format';
import { Icon } from '../../ui/icon';
import { Toasts } from '../../ui/toast';
import {
  OrderLine, POSITION_X, POSITION_Y, ProductTerms, SETTING_NAMES, addToOrder, billOf, cashMoveOf, changeDue, changeQuantity, hallsOf, keypad,
  layoutTables, menuCategories, orderTotal, scanned, scopesOf, withVat,
} from './pos-logic';
import { textOf } from '../../ui/events';

type View = 'floor' | 'order' | 'shop' | 'events' | 'stays' | 'pay' | 'unpaid' | 'contracts' | 'cash' | 'shift';

const HOME: Readonly<Record<string, View | undefined>> = { shop: 'shop', events: 'events', stays: 'stays' };

/** A document type the screen writes, with its form and the category it is filed in. */
interface Writes {
  typeId: string;
  categoryId: string;
  form: DocumentForm;
}

/**
 * The touch point of sale. A shop (the founder, 2026-10-31) scans barcodes or taps the buttons of its sale menus, and is paid at once; a bar or
 * restaurant has the floor plan of the place the user works at with each
 * table's open bills and waiters; taking an order from the menus open now and sending it as a posted bill; paying a table's or chosen
 * bills in cash or otherwise with the change shown; the bills not yet paid; money into and out of the cash desk. What it writes, where the
 * money goes and to whom a bill is written all come from the point of sale's settings (B13).
 */
@Component({
  selector: 'app-pos',
  imports: [TranslatePipe, Button, Icon, NgTemplateOutlet, PosEvents, PosStays, RouterLink],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './pos.html',
  styleUrl: './pos.scss',
})
export class Pos {
  protected readonly textOf = textOf;
  private readonly api = inject(PosApi);
  private readonly documents = inject(DocumentApi);
  private readonly entities = inject(EntityApi);
  private readonly router = inject(Router);
  private readonly toasts = inject(Toasts);
  protected readonly session = inject(SessionService);
  protected readonly n = formatNumber;
  protected readonly keys = ['7', '8', '9', '4', '5', '6', '1', '2', '3', '.', '0', 'back'];
  protected readonly settingNames = SETTING_NAMES;

  /** Where the user signed in: a point of sale, or a till below one (the founder, 2026-11-04: a cashier is connected to the till they sign in at). */
  protected readonly signedIn = this.session.place;
  /** The shop a till works as, from its settings; null when the user signed in at the point of sale itself. */
  private readonly shopOf = signal<{ id: string; name: string | null } | null>(null);
  /** The point of sale: its settings, menus, places and stock. */
  protected readonly pointOfSale = computed<{ id: string; name: string | null } | null>(() => this.shopOf() ?? this.signedIn());
  /** The till the user signed in at: it owns the shift and is recorded on each bill. */
  protected readonly till = computed(() => (this.shopOf() ? this.signedIn() : null));
  protected readonly me = computed(() => this.session.me());
  protected readonly view = signal<View>('floor');
  /** The screen it comes back to: its kind's (B2). */
  protected readonly home = computed<View>(() => HOME[this.settings()?.screen ?? ''] ?? 'floor');
  protected readonly date = formatDate;
  protected readonly shift = signal<PosShift | null>(null);
  protected readonly shiftSummary = signal<PosShiftSummary | null>(null);
  /** The shift just closed: its expected cash and difference, shown once the count is in. */
  protected readonly closedShift = signal<PosShiftSummary | null>(null);
  protected readonly openingCash = signal('');
  protected readonly countedCash = signal('');
  protected readonly shiftNote = signal('');
  protected readonly barcodes = signal<PosBarcode[]>([]);
  private readonly lotProducts = signal<ReadonlySet<string>>(new Set());
  protected readonly lotChoice = signal<{ product: { productId: string; name: string | null; price: number | null }; lots: HeldLot[] } | null>(null);
  private readonly scanBox = viewChild<ElementRef<HTMLInputElement>>('scanBox');
  protected readonly message = signal<string | null>(null);
  protected readonly busy = signal(false);
  protected readonly loaded = signal(false);

  protected readonly settings = signal<PosSettings | null>(null);
  protected readonly places = signal<PosPlace[]>([]);
  protected readonly menus = signal<SaleMenu[]>([]);
  /** The document types the screen writes: the bill, money in, money out (from the settings). */
  private readonly writes = signal<{ bill: Writes | null; in: Writes | null; out: Writes | null; order: Writes | null }>({ bill: null, in: null, out: null, order: null });
  private readonly terms = new Map<string, ProductTerms>();

  // Floor plan
  protected readonly halls = computed(() => hallsOf(this.places()));
  protected readonly hallId = signal<string | null | undefined>(undefined);
  protected readonly hall = computed(() => this.halls().find(h => h.id === this.hallId()) ?? this.halls().at(0) ?? null);
  protected readonly onlyMine = signal(false);
  protected readonly arranging = signal(false);
  protected readonly moved = signal<Record<string, { x: number; y: number }>>({});
  protected readonly tables = computed(() => {
    const me = this.me()?.id;
    const moved = this.moved();
    return layoutTables(this.hall()?.tables ?? []).filter(t => !this.onlyMine() || t.place.waiters.some(w => w.id === me))
      .map(t => ({ ...t, ...(moved[t.place.id] ?? {}) }));
  });
  protected readonly planHeight = computed(() => Math.max(480, ...this.tables().map(t => t.y + 160)));
  protected readonly openTotal = computed(() => this.places().reduce((sum, p) => sum + p.open, 0));
  private drag: { id: string; startX: number; startY: number; x: number; y: number } | null = null;

  // Order
  protected readonly table = signal<PosPlace | null>(null);
  protected readonly categories = computed(() => menuCategories(this.menus()));
  protected readonly categoryId = signal<string | null>(null);
  protected readonly category = computed(() => this.categories().find(c => c.categoryId === this.categoryId()) ?? this.categories().at(0) ?? null);
  protected readonly order = signal<OrderLine[]>([]);
  /** The VAT a bill line carries: the bill type's first VAT group, as a new line in the document editor (sale prices are without VAT). */
  protected readonly vatRate = computed(() => this.writes().bill?.form.vatGroups.at(0)?.rate ?? 0);
  /** Each product's own VAT rate, from its line proposal, learned when it is first added; the bill type's first rate until then. */
  private readonly rates = signal<ReadonlyMap<string, number>>(new Map());
  /** The tiles on screen learn their products' own VAT rates at once, so a tile's price is right before it is first added; again once the
   * till's settings and bill type have loaded, as the menu may come first. */
  private readonly tileRates = effect(() => {
    const products = this.category()?.products ?? [];
    if (!this.settings() || !this.writes().bill) {
      return;
    }
    untracked(() => products.forEach(p => void this.learnRate(p.productId)));
  });
  protected readonly orderTotal = computed(() => orderTotal(this.order(), l => this.rateOf(l.productId)));
  protected readonly tableBills = signal<UnpaidBill[]>([]);
  protected readonly tableOrders = signal<UnpaidBill[]>([]);
  protected readonly tableOpen = computed(() => [...this.tableBills(), ...this.tableOrders()].reduce((sum, b) => sum + b.open, 0));

  // Pay
  protected readonly payBills = signal<UnpaidBill[]>([]);
  protected readonly chosen = signal<ReadonlySet<string>>(new Set());
  /**
   * Split bills (the founder, 2026-12-21; where the point of sale's settings allow them): a part of the one bill in the pay list (equal shares or a typed
   * amount; the bill is issued, and fiscalised, with the first part's method and stays open until the parts add up), or a table's items billed apart.
   */
  protected readonly part = signal<number | null>(null);
  protected readonly shareCount = signal(0);
  protected readonly sharesLeft = signal(0);
  protected readonly shareKeys = [2, 3, 4];
  protected readonly shareNote = computed(() => this.sharesLeft() > 0 ? t('Share {0} of {1}', this.shareCount() - this.sharesLeft() + 1, this.shareCount()) : null);
  protected readonly itemsMode = signal(false);
  protected readonly items = signal<OrderItem[]>([]);
  protected readonly picked = signal<ReadonlyMap<string, number>>(new Map());
  protected readonly pickedTotal = computed(() => Math.round(this.items().reduce((sum, i) => sum + (this.picked().get(i.lineId) ?? 0) * i.unitTotal, 0) * 100) / 100);
  /** The bill just issued from chosen items: once paid, Pay opens again with what is left at the table. */
  private afterItems = false;
  protected readonly due = computed(() => this.part()
    ?? (this.itemsMode() && this.pending() === 'table' ? this.pickedTotal()
      : this.payBills().filter(b => this.chosen().has(b.id)).reduce((sum, b) => sum + Math.round(b.open * 100), 0) / 100));
  protected readonly methodId = signal<string | null>(null);
  /**
   * A bill still to issue (Fiskalizimi, 2026-12-19): the basket, or the table's open orders, become a posted bill only when the cashier pays, so the
   * bill carries the chosen payment method and is fiscalised with it. Shown in the pay list as one line; once issued, the method stays.
   */
  protected readonly pending = signal<'basket' | 'table' | 'stay' | null>(null);
  /** The stay being checked out while its bill is still to issue. */
  private pendingStay: PosStay | null = null;
  protected readonly methodLocked = signal(false);
  private static readonly pendingId = '__to-issue__';
  protected readonly received = signal('');
  protected readonly change = computed(() => (this.received() === '' ? null : changeDue(Number(this.received()), this.due())));
  /** The methods the point of sale offers: only those linked to it (all when it has no link). */
  private readonly allowedMethods = signal<string[] | null>(null);
  protected readonly methods = computed(() => {
    const allowed = this.allowedMethods();
    return (this.writes().in?.form.paymentMethods ?? []).filter(m => !allowed || allowed.includes(m.id));
  });
  // Pay by bank (the founder, 2026-11-14): a method that shows a bank QR replaces the keypad with the QR code; Check bank, then Paid on the right line.
  private readonly sanitizer = inject(DomSanitizer);
  protected readonly bankQr = signal<BankQr | null>(null);
  protected readonly bankQrImage = computed<SafeUrl | null>(() => {
    const qr = this.bankQr();
    return qr ? this.sanitizer.bypassSecurityTrustUrl(`data:image/svg+xml;charset=utf-8,${encodeURIComponent(qr.svg)}`) : null;
  });
  protected readonly bankLines = signal<BankPaymentLine[] | null>(null);
  /** The chosen bills' codes: the payment's reference. */
  protected readonly payReference = computed(() => this.payBills().filter(b => this.chosen().has(b.id)).map(b => b.code ?? '').filter(c => c).join(' ').slice(0, 140));
  private readonly loadBankQr = effect(() => {
    const [view, method, due, reference, place, pending] = [this.view(), this.methodId(), this.due(), this.payReference(), this.pointOfSale()?.id, this.pending()];
    untracked(() => {
      this.bankQr.set(null);
      this.bankLines.set(null);
      // No QR for a bill not issued yet: the cashier issues it first (Issue the bill), then the QR asks for its code.
      if (view === 'pay' && !pending && method && place && due > 0 && reference) {
        // A QR asked for an earlier amount or bill is never shown for this one: the customer would pay the wrong amount.
        const current = this.qrLoads.start();
        void this.api.bankQr(place, method, due, reference).then(qr => current() && this.bankQr.set(qr))
          .catch(error => current() && this.message.set(errorsOf(error).message));
      }
    });
  });

  /** The bank's own "payment received" messages for the open QR code (confirmation 1): asked every few seconds, no read of the bank. */
  protected readonly bankNotices = signal<BankPaymentLine[]>([]);
  private readonly watchBankNotices = effect(onCleanup => {
    const [qr, method, place] = [this.bankQr(), this.methodId(), this.pointOfSale()?.id];
    untracked(() => this.bankNotices.set([]));
    if (!qr?.canCheck || !method || !place) {
      return;
    }
    let live = true;
    const ask = () => void this.api.bankNotices(place, method, qr.amount, qr.reference).then(lines => live && this.bankNotices.set(lines)).catch(() => undefined);
    ask();
    const timer = setInterval(ask, 3000);
    onCleanup(() => { live = false; clearInterval(timer); });
  });

  /**
   * A link method's payment request (plan 10, 2026-11-19): the bank's or card's confirmation pays the bill here by itself; the till sees it and shows
   * what it shows after Paid (the fiscal receipt, the Gamma bill). Asked every 3 s while its QR is open.
   */
  protected readonly linkNote = signal<string | null>(null);
  private readonly watchLink = effect(onCleanup => {
    const qr = this.bankQr();
    untracked(() => this.linkNote.set(null));
    const token = qr?.payToken;
    if (!token) {
      return;
    }
    const billIds = untracked(() => this.payBills().filter(b => this.chosen().has(b.id)).map(b => b.id));
    let done = false;
    const ask = () => void this.api.paymentLink(token).then(async link => {
      if (done) {
        return;
      }
      if (link.status === 'Paid' && link.paymentId) {
        done = true;
        this.toasts.good(t('Paid {0}: the bank confirmed it, the bill is paid.', this.n(qr!.amount)));
        this.fiscal.set(await this.api.fiscalReceipts(billIds).catch(() => []));
        this.wallet.set(await this.api.walletBills([link.paymentId]).catch(() => []));
        if (!await this.nextPart(billIds)) {
          this.show(this.home());
        }
      } else if (link.status === 'Paid' && link.settleError) {
        this.linkNote.set(t('Paid at the bank, but the bill could not be paid by itself: {0} Press Paid.', link.settleError));
      } else if (link.gammaErrors) {
        this.linkNote.set(link.gammaErrors);
      }
    }).catch(() => undefined);
    ask();
    const timer = setInterval(ask, 3000);
    onCleanup(() => { done = true; clearInterval(timer); });
  });

  private readonly loadAllowedMethods = effect(() => {
    const place = this.pointOfSale()?.id;
    untracked(() => {
      this.allowedMethods.set(null);
      if (place) {
        const current = this.methodLoads.start();
        void this.api.methodsAt(place).then(ids => current() && this.allowedMethods.set(ids)).catch(() => undefined);
      }
    });
  });
  private readonly qrLoads = new Latest();
  private readonly methodLoads = new Latest();

  // Contracts: the shop's running contracts (a monthly plan, say), billed here and paid as usual. The tab shows when the shop has any.
  protected readonly contracts = signal<PosContract[]>([]);
  protected readonly contractSearch = signal('');
  protected readonly hasContracts = signal(false);

  // Unpaid bills
  protected readonly unpaid = signal<UnpaidBill[]>([]);
  protected readonly unpaidMine = signal(true);
  protected readonly unpaidShown = computed(() => this.unpaid().filter(b => !this.unpaidMine() || b.createdBy === this.me()?.id));
  protected readonly waiterNames = computed(() => {
    const names = new Map<string, string>();
    for (const w of this.places().flatMap(p => p.waiters)) {
      names.set(w.id, w.name ?? '');
    }
    const me = this.me();
    if (me) {
      names.set(me.id, me.name ?? me.username ?? '');
    }
    return names;
  });

  // Money in / out
  protected readonly cashKind = signal<'in' | 'out'>('out');
  protected readonly parties = signal<LookupOption[]>([]);
  protected readonly partyId = signal<string | null>(null);
  protected readonly amount = signal('');
  protected readonly reason = signal('');

  private readonly skins = inject(SkinApi);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  constructor() {
    // The company's point-of-sale skin, on this screen's own element: it wins over the built-in point-of-sale values (app-pos in _tokens.scss).
    void this.skins.applyInUse('pos', this.host.nativeElement);
    void this.documents.trackedLots().then(ids => this.lotProducts.set(new Set(ids)))
      .catch(error => this.message.set(t('The products that track lots could not be read, so no lot is asked for: {0}', errorsOf(error).message)));
    void this.load();
  }

  protected async load(): Promise<void> {
    const signedIn = this.signedIn();
    if (!signedIn) {
      this.loaded.set(true);
      return;
    }
    this.message.set(null);
    try {
      // Signed in at a till: the settings come through it from its shop, and the screen works as the shop.
      const settings = await this.api.settings(signedIn.id);
      this.shopOf.set(settings.tillId && settings.pointOfSaleId ? { id: settings.pointOfSaleId, name: settings.pointOfSale ?? '' } : null);
      const place = this.pointOfSale()!;
      const [places, menus] = await Promise.all([this.api.places(place.id), this.api.menus(place.id)]);
      // A repair shop works on the repair board.
      if (settings.screen === 'repairs') {
        await this.router.navigate(['/repairs']);
        return;
      }
      this.settings.set(settings);
      this.shift.set(await this.api.currentShift(signedIn.id));
      this.places.set(places);
      this.menus.set(menus);
      const types = await this.documents.types();
      const writes = async (typeId: string | null): Promise<Writes | null> => {
        const type = types.find(t => t.id === typeId);
        return type && typeId ? { typeId, categoryId: type.categoryIds[0] ?? '', form: await this.documents.form(typeId) } : null;
      };
      const [bill, moneyIn, moneyOut, order] = await Promise.all([writes(settings.billTypeId), writes(settings.moneyInTypeId), writes(settings.moneyOutTypeId), writes(settings.orderTypeId)]);
      this.writes.set({ bill, in: moneyIn, out: moneyOut, order });
      this.hasContracts.set((await this.api.contracts(place.id, null).catch(() => [])).length > 0);
      if (settings.screen === 'shop') {
        this.barcodes.set(await this.api.barcodes());
      }
      if (this.home() !== 'floor') {
        this.show(this.home());
      }
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.loaded.set(true);
    }
  }

  private async refresh(): Promise<void> {
    const place = this.pointOfSale();
    if (place) {
      this.places.set(await this.api.places(place.id));
    }
  }

  protected show(view: View): void {
    this.message.set(null);
    this.view.set(view);
    if (view === 'unpaid') {
      void this.loadUnpaid();
    }
    if (view === 'contracts') {
      void this.loadContracts();
    }
    if (view === 'cash') {
      void this.loadParties();
    }
    if (view === 'shift') {
      void this.loadShift();
    }
    if (view === 'floor') {
      this.table.set(null);
      void this.refresh();
    }
    if (view === 'shop') {
      // A basket not issued yet stays: the cashier went back from Pay to change it.
      if (this.pending() !== 'basket') {
        this.order.set([]);
      }
      this.pending.set(null);
      this.focusScan();
    }
  }

  // ---------- Shift ----------

  private async loadShift(): Promise<void> {
    const shift = this.shift();
    this.shiftSummary.set(null);
    if (shift) {
      try {
        this.shiftSummary.set(await this.api.shiftSummary(shift.id));
      } catch (error) {
        this.message.set(errorsOf(error).message);
      }
    }
  }

  protected async openShift(): Promise<void> {
    const place = this.signedIn();
    if (!place || this.openingCash() === '') {
      return;
    }
    this.busy.set(true);
    this.message.set(null);
    try {
      this.shift.set(await this.api.openShift(place.id, Number(this.openingCash())));
      this.closedShift.set(null);
      this.openingCash.set('');
      this.show(this.home());
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  /** The count goes in first: only the closed shift says what was expected. */
  protected async closeShift(): Promise<void> {
    const shift = this.shift();
    if (!shift || this.countedCash() === '') {
      return;
    }
    this.busy.set(true);
    this.message.set(null);
    try {
      this.closedShift.set(await this.api.closeShift(shift.id, Number(this.countedCash()), this.shiftNote()));
      this.shift.set(null);
      this.shiftSummary.set(null);
      this.countedCash.set('');
      this.shiftNote.set('');
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  // ---------- Shop ----------

  /** The scanner types into this box, so it keeps the focus after every line. */
  private focusScan(): void {
    setTimeout(() => this.scanBox()?.nativeElement.focus());
  }

  /** A scanner sends the barcode and Enter: its product joins the basket, at its price. */
  protected scan(box: HTMLInputElement): void {
    const typed = box.value;
    box.value = '';
    if (!typed.trim()) {
      return;
    }
    const found = scanned(this.barcodes(), typed);
    if (!found) {
      this.message.set(t('No product has the barcode {0}.', typed.trim()));
    } else if (found.price === null) {
      this.message.set(t('{0} has no sale price.', found.name));
    } else {
      this.message.set(null);
      this.add(found);
    }
    this.focusScan();
  }

  /** The basket goes to Pay; its bill is posted (stock leaves the shop) when the cashier pays or issues it, with the chosen method. */
  protected charge(): void {
    if (!this.order().length) {
      return;
    }
    this.startPay([this.toIssue(this.orderTotal(), null)]);
    this.pending.set('basket');
  }

  /** The pay list's line for a bill not issued yet. */
  private toIssue(open: number, table: PosPlace | null): UnpaidBill {
    return { id: Pos.pendingId, code: t('New bill'), tableId: table?.id ?? null, table: table?.name ?? null, clientId: null, client: null, createdBy: null,
      createdOn: new Date().toISOString(), total: open, paid: 0, reversed: 0, open };
  }

  /**
   * Issues the bill still to issue with the chosen method: the basket's bill is posted, or the table's orders are billed. The pay list then holds the
   * real bills, the method stays, and what the tax authority answered shows. False when it could not be issued (the message says why).
   */
  protected async issue(): Promise<boolean> {
    const [what, settings, method] = [this.pending(), this.settings(), this.methodId()];
    if (!what) {
      return true;
    }
    let ids: string[];
    if (what === 'stay') {
      const [stay, type] = [this.pendingStay, settings?.billTypeId];
      if (!stay || !type) {
        return false;
      }
      this.busy.set(true);
      this.message.set(null);
      try {
        const bill = await this.api.checkOut(stay.id, method);
        await this.refresh();
        this.payBills.set((await this.api.unpaid(type, null, null, this.pointOfSale()?.id ?? null).catch(() => [])).filter(b => b.id === bill));
        ids = [bill];
      } catch (error) {
        this.message.set(errorsOf(error).message);
        return false;
      } finally {
        this.busy.set(false);
      }
      this.pendingStay = null;
    } else if (what === 'basket') {
      const posted = await this.postBill(null, false, method);
      const type = settings?.billTypeId;
      if (!posted || !type) {
        return false;
      }
      await this.refresh();
      const bills = (await this.api.unpaid(type, null, null, this.pointOfSale()?.id ?? null).catch(() => [])).filter(b => b.id === posted);
      this.payBills.set(bills);
      ids = [posted];
    } else {
      const table = this.table();
      if (!settings?.billTypeId || !settings.orderTypeId || !table) {
        return false;
      }
      this.busy.set(true);
      this.message.set(null);
      const items = this.itemsMode() ? [...this.picked()].filter(([, quantity]) => quantity > 0).map(([lineId, quantity]) => ({ lineId, quantity })) : null;
      if (items && !items.length) {
        this.busy.set(false);
        this.message.set(t('Choose the items to bill.'));
        return false;
      }
      let made: string | null = null;
      try {
        made = (await this.api.billOrders(settings.billTypeId, settings.orderTypeId, table.id, method, items, this.pointOfSale()?.id ?? null)).id ?? null;
        await this.loadTableBills();
      } catch (error) {
        this.message.set(errorsOf(error).message);
        return false;
      } finally {
        this.busy.set(false);
      }
      // A split by items pays only the bill just made; the rest of the table stays open.
      this.payBills.set(items ? this.tableBills().filter(b => b.id === made) : this.tableBills());
      ids = this.payBills().map(b => b.id);
      this.afterItems = !!items;
      this.itemsMode.set(false);
    }
    this.chosen.set(new Set(this.payBills().map(b => b.id)));
    this.pending.set(null);
    this.methodLocked.set(true);
    this.fiscal.set(await this.api.fiscalReceipts(ids).catch(() => []));
    return this.payBills().length > 0;
  }

  /** On to paying a bill just made (a booking): issued with the method chosen at booking, which then stays; what the tax authority answered shows. */
  protected async payBill(id: string, methodId: string | null = null): Promise<void> {
    const type = this.settings()?.billTypeId;
    if (type) {
      await this.refresh();
      this.startPay((await this.api.unpaid(type, null, null, this.pointOfSale()?.id ?? null).catch(() => [])).filter(b => b.id === id));
      if (methodId) {
        this.methodId.set(methodId);
        this.methodLocked.set(true);
      }
      this.fiscal.set(await this.api.fiscalReceipts([id]).catch(() => []));
    }
  }

  /** Check out: Pay opens with the stay's nights; its bill is posted when the cashier pays or issues it, with the chosen method. */
  protected async payStay(stay: PosStay): Promise<void> {
    try {
      const preview = await this.api.checkOutPreview(stay.id);
      const room = this.places().find(p => p.id === stay.roomId) ?? null;
      this.startPay([this.toIssue(preview.total, room)]);
      this.pending.set('stay');
      this.pendingStay = stay;
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  // ---------- Floor plan ----------

  protected openTable(place: PosPlace): void {
    if (this.arranging() || this.drag) {
      return;
    }
    this.table.set(place);
    this.order.set([]);
    this.tableBills.set([]);
    this.view.set('order');
    void this.loadTableBills();
  }

  private async loadTableBills(): Promise<void> {
    const table = this.table();
    const type = this.settings()?.billTypeId;
    const orderType = this.settings()?.orderTypeId;
    if (table && type) {
      this.tableBills.set(await this.api.unpaid(type, table.id).catch(() => []));
    }
    this.tableOrders.set(table && orderType ? await this.api.openOrders(orderType, table.id).catch(() => []) : []);
  }

  /** A cancelled order simply stops: what was already produced stays in stock. */
  protected async cancelOrder(order: UnpaidBill): Promise<void> {
    this.message.set(null);
    try {
      await this.api.cancelOrder(order.id);
      await this.loadTableBills();
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  protected grab(event: PointerEvent, id: string, x: number, y: number): void {
    if (!this.arranging()) {
      return;
    }
    (event.target as HTMLElement).setPointerCapture?.(event.pointerId);
    this.drag = { id, startX: event.clientX, startY: event.clientY, x, y };
  }

  protected move(event: PointerEvent): void {
    const d = this.drag;
    if (d) {
      const x = Math.max(0, Math.round(d.x + event.clientX - d.startX));
      const y = Math.max(0, Math.round(d.y + event.clientY - d.startY));
      this.moved.update(m => ({ ...m, [d.id]: { x, y } }));
    }
  }

  protected drop(): void {
    this.drag = null;
  }

  /** Saves where the moved tables now stand, as their Position X / Y properties (the cost-centre register). */
  protected async saveArrangement(): Promise<void> {
    const moved = this.moved();
    const register = REGISTERS['cost-centers'];
    this.busy.set(true);
    try {
      for (const [id, at] of Object.entries(moved)) {
        const place = this.places().find(p => p.id === id);
        const x = place?.properties.find(p => p.name === POSITION_X)?.id;
        const y = place?.properties.find(p => p.name === POSITION_Y)?.id;
        const element = await this.entities.element(register, id);
        const type = (await this.entities.types(register)).find(t => t.id === element.typeId);
        const xId = x ?? type?.properties.find(p => p.name['en'] === POSITION_X)?.id;
        const yId = y ?? type?.properties.find(p => p.name['en'] === POSITION_Y)?.id;
        if (!xId || !yId) {
          throw new Error(`${place?.name ?? 'This place'} has no Position X / Y properties.`);
        }
        await this.entities.saveElement(register, { ...element, values: { ...element.values, [xId]: at.x, [yId]: at.y } });
      }
      this.toasts.good(t('The floor plan is saved.'));
      this.arranging.set(false);
      await this.refresh();
      this.moved.set({});
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  protected cancelArrangement(): void {
    this.moved.set({});
    this.arranging.set(false);
  }

  // ---------- Order ----------

  protected gross(amount: number, productId: string | null = null): number {
    return withVat(amount, productId ? this.rateOf(productId) : this.vatRate());
  }

  private rateOf(productId: string): number {
    return this.rates().get(productId) ?? this.vatRate();
  }

  /** The product's own VAT rate, as a bill line of it would have it. */
  private async learnRate(productId: string): Promise<void> {
    const [settings, bill] = [this.settings(), this.writes().bill];
    if (!settings || !bill || this.rates().has(productId)) {
      return;
    }
    const proposal = await this.documents.lineProposal(bill.typeId, productId, settings.walkInClientId, null, null).catch(() => null);
    const rate = bill.form.vatGroups.find(v => v.id === proposal?.vatGroupId)?.rate;
    if (rate !== undefined) {
      this.rates.update(map => new Map(map).set(productId, rate));
    }
  }

  protected async add(product: { productId: string; name: string | null; price: number | null }): Promise<void> {
    void this.learnRate(product.productId);
    const place = this.pointOfSale();
    if (!this.lotProducts().has(product.productId) || !place) {
      this.order.update(lines => addToOrder(lines, product));
      return;
    }
    try {
      const lots = await this.documents.heldLots(product.productId, place.id, null);
      if (lots.length) {
        this.lotChoice.set({ product, lots });
      } else {
        this.message.set(t('No lot of {0} is held here.', product.name));
      }
    } catch (error) {
      this.message.set(errorsOf(error).message);
    }
  }

  /** The cashier picks the lot of a product that tracks lots; nothing is chosen for them. */
  protected pickLot(lot: HeldLot): void {
    const choice = this.lotChoice();
    if (choice) {
      this.order.update(lines => addToOrder(lines, { ...choice.product, lot: lot.lot, lotExpiry: lot.expiryDate }));
    }
    this.lotChoice.set(null);
  }

  protected step(productId: string, by: number, lot: string | null = null): void {
    this.order.update(lines => changeQuantity(lines, productId, by, lot));
  }

  /** Sends the order: one posted bill at the table (stock leaves the point of sale). */
  protected async send(): Promise<void> {
    const table = this.table();
    if (table && await this.postBill(table, !!this.settings()?.orderTypeId)) {
      this.show('floor');
    }
  }

  /** The order as one posted bill, at a table or none; or sent as an order, which moves nothing until it is billed at payment. Its id. */
  private async postBill(table: PosPlace | null, asOrder = false, methodId: string | null = null): Promise<string | null> {
    const [settings, place, bill] = [this.settings(), this.pointOfSale(), asOrder ? this.writes().order : this.writes().bill];
    const scopes = bill ? scopesOf(bill.form, 'tbl_product') : [];
    if (!settings || !place || !bill || scopes.length === 0 || this.order().length === 0) {
      return null;
    }
    this.busy.set(true);
    this.message.set(null);
    try {
      await Promise.all(this.order().filter(l => !this.terms.has(l.productId)).map(async l => {
        const proposal = await this.documents.lineProposal(bill.typeId, l.productId, settings.walkInClientId, null, null);
        // The line whose scope holds the product (B5): goods move stock, services do not.
        const fits = scopes.find(s => proposal.scopeIds.includes(s.scope.confId));
        if (!fits) {
          throw new Error(`${l.name} fits none of the lines of ${bill.form.name}: check its category in the products register.`);
        }
        // As a new line in the document editor: the proposal's VAT group, else the bill type's first.
        this.terms.set(l.productId, { lineTypeId: fits.kind.transactionTypeId, typeConfId: fits.scope.confId, unitId: proposal.unitId,
          vatGroupId: proposal.vatGroupId ?? bill.form.vatGroups.at(0)?.id ?? null });
      }));
      const document = billOf(this.order(), { typeId: bill.typeId, categoryId: bill.categoryId }, settings, { id: place.id, name: place.name }, table?.id ?? this.till()?.id ?? null,
        this.terms, methodId);
      if ('problem' in document) {
        this.message.set(document.problem);
        return null;
      }
      const saved = await this.documents.save(document);
      if (asOrder) {
        this.toasts.good(t('Order {0} sent for {1}.', saved.code ?? '', table?.name ?? 'the table'));
        return saved.id!;
      }
      let posted: Awaited<ReturnType<DocumentApi['post']>>;
      try {
        posted = await this.documents.post(saved.id!);
      } catch (refused) {
        // A refused bill (an expired lot, too little stock) leaves no draft behind: the basket keeps the lines to fix and pay again.
        await this.documents.switchOff(saved.id!).catch(() => undefined);
        throw refused;
      }
      if (table) {
        this.toasts.good(t('Bill {0} sent for {1}.', posted.code ?? '', table.name ?? 'the table'));
      }
      return posted.id!;
    } catch (error) {
      this.message.set(errorsOf(error).message);
      return null;
    } finally {
      this.busy.set(false);
    }
  }

  // ---------- Pay ----------

  /** The table's open orders become one bill when the cashier pays or issues it (with the chosen method); its bills already issued are paid with it. */
  protected payTable(): void {
    const [settings, table, orders] = [this.settings(), this.table(), this.tableOrders()];
    if (settings?.billTypeId && settings.orderTypeId && table && orders.length) {
      this.startPay([...this.tableBills(), this.toIssue(orders.reduce((sum, b) => sum + b.open, 0), table)]);
      this.pending.set('table');
      return;
    }
    this.startPay(this.tableBills());
  }

  protected startPay(bills: UnpaidBill[]): void {
    this.part.set(null);
    this.shareCount.set(0);
    this.sharesLeft.set(0);
    this.itemsMode.set(false);
    this.picked.set(new Map());
    this.afterItems = false;
    this.payBills.set(bills);
    this.chosen.set(new Set(bills.map(b => b.id)));
    this.pending.set(null);
    this.methodLocked.set(false);
    this.methodId.set(this.settings()?.paymentMethodId ?? null);
    this.received.set('');
    this.view.set('pay');
  }

  protected toggle(id: string): void {
    if (id === Pos.pendingId) {
      return;
    }
    this.chosen.update(set => {
      const next = new Set(set);
      if (next.has(id)) {
        next.delete(id);
      } else {
        next.add(id);
      }
      return next;
    });
  }

  protected press(key: string, target: 'received' | 'amount'): void {
    const value = target === 'received' ? this.received : this.amount;
    value.set(keypad(value(), key === 'back' ? 'back' : key));
  }

  protected exact(): void {
    this.received.set(this.due().toFixed(2));
  }

  /** Pays the chosen bills: one money document per client into the cash desk, linked to the bills (POST /pos/bills/pay). */
  protected async pay(): Promise<void> {
    if (!await this.issue()) {
      return;
    }
    const settings = this.settings();
    const ids = this.payBills().filter(b => this.chosen().has(b.id)).map(b => b.id);
    if (!settings?.billTypeId || !settings.moneyInTypeId || !settings.cashDeskId || ids.length === 0) {
      return;
    }
    this.busy.set(true);
    this.message.set(null);
    try {
      await this.api.pay({ billTypeId: settings.billTypeId, paymentTypeId: settings.moneyInTypeId, cashDeskId: settings.cashDeskId, billIds: ids,
        paymentMethodId: this.methodId(), pointOfSaleId: this.pointOfSale()?.id ?? null, amount: this.part() });
      const change = this.change();
      this.toasts.good(`Paid ${this.n(this.due())}${change ? `; change ${this.n(change)}` : ''}.`);
      // What the tax authority answered for the bills just paid: the fiscal QR, or Not fiscalised with Send again.
      this.fiscal.set(await this.api.fiscalReceipts(ids).catch(() => this.fiscal()));
      if (!await this.nextPart(ids)) {
        this.show(this.home());
      }
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  // ---------- Split bills ----------

  /** Equal shares: the bill's open amount over the shares; after each one the next share is what is left over the shares left (the last pays the rest). */
  protected share(count: number): void {
    const open = this.payBills()[0]?.open ?? 0;
    this.shareCount.set(count);
    this.sharesLeft.set(count);
    this.part.set(Math.round(open / count * 100) / 100);
    this.received.set('');
  }

  /** A typed part of the bill; empty pays it whole. */
  protected setPart(value: string): void {
    const amount = Number(value);
    this.shareCount.set(0);
    this.sharesLeft.set(0);
    this.part.set(value === '' || !(amount > 0) ? null : Math.round(amount * 100) / 100);
    this.received.set('');
  }

  protected whole(): void {
    this.setPart('');
  }

  /** Split by items: the table's order lines still to bill, each picked with + and −. */
  protected async toggleItems(): Promise<void> {
    const [settings, table] = [this.settings(), this.table()];
    if (this.itemsMode() || !settings?.orderTypeId || !table) {
      this.itemsMode.set(false);
      return;
    }
    this.items.set(await this.api.orderItems(settings.orderTypeId, table.id).catch(error => {
      this.message.set(errorsOf(error).message);
      return [];
    }));
    this.picked.set(new Map());
    this.part.set(null);
    this.itemsMode.set(this.items().length > 0);
  }

  protected pick(item: OrderItem, step: number): void {
    this.picked.update(map => {
      const next = new Map(map);
      next.set(item.lineId, Math.min(item.left, Math.max(0, (next.get(item.lineId) ?? 0) + step)));
      return next;
    });
  }

  /**
   * After a payment: a part leaves the bill open, so Pay stays on it with the next share (any method, the bill keeps the one it was issued with); a bill of
   * chosen items paid opens Pay again with what is left at the table. False when nothing is left: back to the home screen.
   */
  private async nextPart(ids: string[]): Promise<boolean> {
    const type = this.settings()?.billTypeId;
    if (this.part() !== null && type) {
      const left = (await this.api.unpaid(type, null, null, this.pointOfSale()?.id ?? null).catch(() => [])).filter(b => ids.includes(b.id));
      if (left.length) {
        const shares = this.sharesLeft() - 1;
        this.payBills.set(left);
        this.chosen.set(new Set(left.map(b => b.id)));
        this.sharesLeft.set(Math.max(shares, 0));
        this.part.set(shares > 1 ? Math.round(left[0].open / shares * 100) / 100 : null);
        this.methodLocked.set(false);
        this.received.set('');
        return true;
      }
    }
    this.part.set(null);
    this.sharesLeft.set(0);
    if (this.afterItems) {
      this.afterItems = false;
      await this.loadTableBills();
      if (this.tableOrders().length) {
        this.payTable();
        return true;
      }
    }
    return false;
  }

  /** Reads the bank once: the money-in lines of the amount due that may be this payment. */
  protected async checkBank(): Promise<void> {
    const [qr, method, place] = [this.bankQr(), this.methodId(), this.pointOfSale()?.id];
    if (!qr || !method || !place) {
      return;
    }
    this.busy.set(true);
    this.message.set(null);
    try {
      this.bankLines.set(await this.api.bankCheck(place, method, qr.amount, qr.reference));
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  /** The last payment's Gamma bill: its QR while Waiting, Claimed when the customer took the reward, Held / Failed with Send again. */
  protected readonly wallet = signal<WalletBill[]>([]);
  protected walletQr(b: WalletBill): SafeUrl | null {
    return b.qrSvg ? this.sanitizer.bypassSecurityTrustUrl(`data:image/svg+xml;charset=utf-8,${encodeURIComponent(b.qrSvg)}`) : null;
  }

  protected async walletPress(b: WalletBill, what: 'check' | 'again'): Promise<void> {
    this.busy.set(true);
    try {
      const fresh = what === 'check' ? await this.api.walletCheckClaim(b.id) : await this.api.walletSendAgain(b.id);
      this.wallet.set(this.wallet().map(x => x.id === fresh.id ? fresh : x));
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  /** The last paid bills' fiscal receipts: the fiscal QR when confirmed, Send again when refused or unanswered. */
  protected readonly fiscal = signal<FiscalReceipt[]>([]);
  protected fiscalQr(r: FiscalReceipt): SafeUrl | null {
    return r.qrSvg ? this.sanitizer.bypassSecurityTrustUrl(`data:image/svg+xml;charset=utf-8,${encodeURIComponent(r.qrSvg)}`) : null;
  }

  /**
   * Prints our own till receipt (80 mm, the browser's print): the bill's lines and total, then the fiscal number, the FIC (NIVF), the IIC (NSLF) and the
   * QR code of the verification link easyPos returned.
   */
  protected async printFiscal(r: FiscalReceipt): Promise<void> {
    if (!r.documentId) {
      return;
    }
    const bill = await this.documents.get(r.documentId).catch(() => null);
    const esc = (s: string | null | undefined) => (s ?? '').replace(/[&<>"]/g, c => ({ '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;' })[c]!);
    const lines = (bill?.transactions ?? []).map(l => `<tr><td>${esc(l.elementName)}<br><small>${this.n(l.quantity ?? 0)} × ${this.n((l.valueVat ?? 0) / (l.quantity || 1))}</small></td>`
      + `<td class="n">${this.n(l.valueVat ?? 0)}</td></tr>`).join('');
    const total = (bill?.transactions ?? []).reduce((sum, l) => sum + (l.valueVat ?? 0), 0);
    const codes = [[t('Fiscal number'), r.invoiceNumber], ['NIVF', r.authorityCode], ['NSLF', r.hash], ['NIVFSH', r.eic]]
      .filter(([, v]) => v).map(([k, v]) => `<p><b>${esc(k)}:</b> ${esc(v)}</p>`).join('');
    const html = `<!doctype html><html><head><meta charset="utf-8"><title>${esc(r.bill)}</title><style>
      @page { size: 80mm auto; margin: 3mm; } body { font: 11px/1.35 system-ui, sans-serif; width: 74mm; margin: 0; }
      h1 { font-size: 13px; text-align: center; margin: 0 0 4px; } table { width: 100%; border-collapse: collapse; } td { padding: 2px 0; vertical-align: top; }
      .n { text-align: right; white-space: nowrap; } .total td { border-top: 1px dashed #000; font-weight: 700; } p { margin: 2px 0; word-break: break-all; }
      .qr { display: block; margin: 6px auto; width: 40mm; height: 40mm; } small { color: #444; }</style></head><body>
      <h1>${esc(this.pointOfSale()?.name)}</h1><p>${esc(r.bill)} · ${esc(formatDate(bill?.documentDate ?? r.confirmedOn ?? new Date(), true))}</p>
      <table>${lines}<tr class="total"><td>${esc(t('Total'))}</td><td class="n">${this.n(total)}</td></tr></table>
      ${r.qrSvg ? `<img class="qr" alt="" src="data:image/svg+xml;charset=utf-8,${encodeURIComponent(r.qrSvg)}">` : ''}${codes}</body></html>`;
    const frame = document.createElement('iframe');
    frame.style.cssText = 'position:fixed;width:0;height:0;border:0;right:0;bottom:0';
    document.body.appendChild(frame);
    const page = frame.contentDocument!;
    page.open();
    page.write(html);
    page.close();
    setTimeout(() => {
      frame.contentWindow?.print();
      setTimeout(() => frame.remove(), 1000);
    }, 300);
  }

  protected async sendFiscalAgain(r: FiscalReceipt): Promise<void> {
    this.busy.set(true);
    try {
      const again = await this.api.sendFiscalAgain(r.id);
      this.fiscal.set(this.fiscal().map(x => x.id === again.id ? again : x));
      // A Gamma bill held for this confirmation was sent: show its state.
      const ids = this.wallet().map(w => w.documentId);
      if (ids.length) {
        this.wallet.set(await this.api.walletBills(ids).catch(() => this.wallet()));
      }
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  /** Check card: asks the card gateway about this payment (when its callback did not come); a paid card shows as Card paid. */
  protected async checkCard(): Promise<void> {
    const [qr, method, place] = [this.bankQr(), this.methodId(), this.pointOfSale()?.id];
    if (!qr || !method || !place) {
      return;
    }
    this.busy.set(true);
    this.message.set(null);
    try {
      const lines = await this.api.cardCheck(place, method, qr.amount, qr.reference);
      this.bankNotices.set(lines);
      if (!lines.length) {
        this.message.set(t('The card is not paid yet.'));
      }
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  /** Paid on the line the cashier chose: posts the receipt into the bank and matches that line to it. */
  protected async paidByBank(line: BankPaymentLine): Promise<void> {
    const settings = this.settings();
    const ids = this.payBills().filter(b => this.chosen().has(b.id)).map(b => b.id);
    if (!settings?.billTypeId || !settings.moneyInTypeId || !settings.cashDeskId || ids.length === 0) {
      return;
    }
    this.busy.set(true);
    this.message.set(null);
    try {
      const paid = await this.api.payByBank({ billTypeId: settings.billTypeId, paymentTypeId: settings.moneyInTypeId, cashDeskId: settings.cashDeskId, billIds: ids,
        paymentMethodId: this.methodId(), pointOfSaleId: this.pointOfSale()?.id ?? null, amount: this.part() }, line);
      this.toasts.good(t('Paid {0} by bank; the bank line is matched.', this.n(this.due())));
      // Confirmation 2: what the tax authority answered (when the bill's type is declared).
      this.fiscal.set(await this.api.fiscalReceipts(ids).catch(() => []));
      // Then Gamma Wallet: the payment's bill and its QR for the customer (or why it is held).
      this.wallet.set(await this.api.walletBills(paid.map(d => d.id!).filter(x => !!x)).catch(() => []));
      if (!await this.nextPart(ids)) {
        this.show(this.home());
      }
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  // ---------- Unpaid bills ----------

  protected async loadContracts(): Promise<void> {
    const place = this.pointOfSale();
    if (place) {
      this.contracts.set(await this.api.contracts(place.id, this.contractSearch().trim() || null).catch(() => []));
    }
  }

  /** Makes the contract's bill for this period (posted at once) and opens Pay with it, as for any bill. */
  protected async billContract(contract: PosContract): Promise<void> {
    const place = this.pointOfSale();
    if (!place || this.busy()) {
      return;
    }
    this.busy.set(true);
    this.message.set(null);
    try {
      const bill = await this.api.billContract(contract.id, place.id);
      this.startPay([bill]);
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  protected day(value: string | null): string {
    return value ? formatDate(value) : '—';
  }

  private async loadUnpaid(): Promise<void> {
    const type = this.settings()?.billTypeId;
    if (type) {
      this.unpaid.set(await this.api.unpaid(type, null, null, this.pointOfSale()?.id ?? null).catch(() => []));
    }
  }

  // ---------- Money in / out ----------

  protected readonly cashType = computed(() => this.writes()[this.cashKind()]);

  protected chooseCashKind(kind: 'in' | 'out'): void {
    this.cashKind.set(kind);
    void this.loadParties();
  }

  /** Who may bring or take the money: the choices of the side the money type names (e.g. staff for money out, clients for money in),
   * owned by the till's shop or below it, not only by the till. */
  protected async loadParties(search = ''): Promise<void> {
    const type = this.cashType();
    const side = type?.form.from ?? type?.form.to ?? null;
    this.partyId.set(null);
    this.parties.set([]);
    if (!side) {
      return;
    }
    const found = (await this.entities.lookup(side.scopeId, search, 30, this.settings()?.pointOfSaleId ?? null).catch(() => null))?.items ?? [];
    this.parties.set(found);
    const walkIn = this.settings()?.walkInClientId;
    this.partyId.set(found.find(p => p.id === walkIn)?.id ?? (found.length === 1 ? found[0].id : null));
  }

  protected async recordCash(): Promise<void> {
    const [type, settings] = [this.cashType(), this.settings()];
    const party = this.parties().find(p => p.id === this.partyId());
    const amount = Number(this.amount());
    if (!type || !settings?.cashDeskId || !party || !(amount > 0)) {
      return;
    }
    const document = cashMoveOf(type, { id: party.id, name: party.name || party.code || '' }, { id: settings.cashDeskId, name: settings.cashDesk }, amount, this.reason());
    if ('problem' in document) {
      this.message.set(document.problem);
      return;
    }
    this.busy.set(true);
    this.message.set(null);
    try {
      const saved = await this.documents.save(document);
      const posted = await this.documents.post(saved.id!);
      this.toasts.good(`${type.form.name} ${posted.code ?? ''}: ${this.n(amount)}.`);
      this.amount.set('');
      this.reason.set('');
    } catch (error) {
      this.message.set(errorsOf(error).message);
    } finally {
      this.busy.set(false);
    }
  }

  /** When a bill was written, in the local time (the API sends UTC). */
  protected time(at: string): string {
    return new Date(at).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
  }

  protected leave(): void {
    void this.router.navigateByUrl('/');
  }
}
