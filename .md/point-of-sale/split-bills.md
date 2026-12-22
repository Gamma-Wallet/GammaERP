# Split bills

One table's bill shared by the guests: each pays for what they had (split by items), or one bill is paid in equal shares or in parts typed by the cashier. The founder, 2026-12-21.

**Where:** the pay screen of the point of sale. **Who:** the screen `pos`. **When:** only where the point of sale's settings allow it: Point-of-sale settings › **Split bills** (`tbl_point_of_sale_setting.split_bills`): Yes, No, or empty to take its kind's or the company's; empty at every level means bills are not split. The packs turn it on for the restaurant / café kind (bars and restaurants); an administrator turns it on wherever else it is wanted.

## How it fits fiscal receipts

A bill is issued (posted, and fiscalised where it is set) when it is paid, with one payment method:
- **Split by items** makes a separate bill of the items chosen. Each guest gets their own bill and fiscal receipt with their own method.
- **Equal shares or a typed part** pay one bill in several payments. The bill is issued with the method of the **first part**; later parts are payments on it with any method. The bill stays open, and on the unpaid list, until its parts add up. A part can be paid in cash, by card or by bank QR (the QR asks for the part).

## Actions

### Split by items

For a table whose waiters send orders (the bill is made at payment).

**Steps**
1. Open Pay on the table. The table's orders show as one *New bill* line.
2. Press **Split by items**. The items still to bill are listed with their price.
3. Pick each guest's items with **+** and **−**. *To pay* shows their total.
4. Choose the method and press Pay (or Issue the bill).

**Result**
- One bill is posted with only those items and quantities, each of its lines pointing at the order line it bills. The orders stay open with what is left.
- Once it is paid, Pay opens again with what is left at the table, for the next guest.
- A later bill without items takes only what is left of each order. An order closes when every line is billed.

**Refused when**
- "Choose the items to bill." (none picked)
- `NotAllowedError`: "this point of sale does not split bills; an administrator allows it in Point-of-sale settings (Split bills)."
- "An item is not on an open order of this table."
- "{item}: choose more than 0 and at most {left}."
- The normal refusals of billing orders (not produced yet, no open order).

**API:** `GET /pos/orders/items?type=&table=` (the order lines still to bill: order, line, product, quantity, left, one unit with VAT), `POST /pos/orders/bill` with `items` (`lineId`, `quantity`) and `pointOfSaleId`. MCP: `pos_orders` with `items=true`, `bill_pos_orders` with `items`.

### Pay in equal shares or a part

When the pay list holds one bill.

**Steps**
1. Press **Split 2**, **Split 3** or **Split 4**, or type the part in *Part to pay*. *To pay* shows the part; *Share 1 of 3* shows where the shares are.
2. Choose the method and press Pay.
3. Pay stays on the bill with the next share (what is left over the shares left; the last share pays the rest). Any method can be chosen for it.

**Whole bill** goes back to paying what is open.

**Result:** a money document for the part, linked to the bill; the bill's open amount goes down by it.

**Refused when**
- `NotAllowedError`: "this point of sale does not split bills; an administrator allows it in Point-of-sale settings (Split bills)."
- "A part is paid on one bill: choose only that bill."
- "The part must be more than 0 and at most what is open: {open}."

**API:** `POST /pos/bills/pay` (and `/pos/bills/pay-by-bank`) with `amount`. A payment link (card, bank) made for a part pays that part when the bank confirms. MCP: `pay_pos_bills` with `amount`.

## Example (Split check (AL), 2026-12-21)

Bar Tirana, order PPOS0: 4 espressos (120 each with VAT) and 2 pizzas (960). Guest A's items, 2 espressos and 1 pizza, became bill FPOS0 (1,200), paid in two parts: 600 in cash (MAP0) and 600 by card (MAP1). The order was left with 2 espressos and 1 pizza (1,200); billing the rest made FPOS1 (1,200), the order closed, and FPOS1 was paid 400, then the open 800.

Existing companies get Split bills switched on for the restaurant / café kind from the update **2026-12-21-split-bills** (System settings › Configuration updates, see [configuration-updates.md](../system-settings/configuration-updates.md)).

## Related
- [Paying and unpaid bills](paying.md)
- [Restaurant / café](tables.md)
- [Point-of-sale settings](settings.md)
- [Fiskalizimi](../currencies-and-payments/fiskalizimi.md)
