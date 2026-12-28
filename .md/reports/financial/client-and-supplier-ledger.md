# Client and supplier ledger

One client's or supplier's account in a period: their bills, the payments that cover them, and what the closing balance is made of. A partner who both buys and sells is in one report. Also called the partner ledger.

**Where:** Reports › Financial › Client and supplier ledger. **Who:** the `partner-ledger` report in your menu.

## Actions

### Show a partner's ledger

Filters: **Partner** (required), **From**, **Up to**.

Steps:
1. Choose the partner, set the period and press **Show**.

Shows:
- Figures: Opening balance, Bills open to receive, Bills open to pay, Closing balance.
- A line chart of the balance over the period.
- The documents in parts, each with its subtotal:

| Part | Holds |
|---|---|
| As client | Sales bills, their reversals and money received |
| As supplier | Purchase bills, their reversals and payments made |
| Opening, journals and other | Opening balances, journals and what is neither a bill nor a payment |

- Under a bill, the payments that cover it. Under a payment, the bills it covers.
- **What the closing balance is made of**: bills open to receive, less bills open to pay, less money received without an invoice, plus money paid without one, plus openings, journals and other. A **Difference** line shows only when these leave something unexplained.
- **From the system used before**: old bills and payments brought in to read only. They are in no total, because their amounts are already in the opening balance. Each bill shows whether it was paid when the company changed system, and by which payments. When only the bills were brought in, they carry no status.

Result: nothing changes. Clicking a document's number opens it.

Status, on the last day of the period:

| Document | Status | Meaning |
|---|---|---|
| Bill | Paid | Nothing is open on it |
| Bill | Not paid | Open, not due yet |
| Bill | Overdue | Open, with the days since its due date |
| Bill | Reversed | Taken back by its reversal |
| Payment | Matched | All of it covers bills |
| Payment | Partly matched | Some of it covers bills |
| Payment | Without an invoice | It names no bill |
| Payment | Reversed | Taken back by its reversal |

A bill or payment from before the period shows too, marked "before the period", while it is still open or without an invoice. It is in no subtotal of the period: its amount is in the opening balance.

A payment covers a bill only when its line names the bill's number, see [Payments and open invoices](../../documents/payments-and-open-invoices.md). A payment of a bill from the system used before stays without an invoice.

What a document is comes from its type's boxes "An invoice: it stays open until a payment covers it" and "A payment: its lines name the invoices they cover". A type with neither is what the other types of its category are: an advance is among the payments. Money paid back to a client is under As supplier, with the payments made.

Amounts come from `tbl_partner_balance`, in the company's currency.

API: `GET /partners/{id}/account?from=&to=`. Excel: `/partners/{id}/ledger/xlsx`. PDF: `/partners/{id}/ledger/pdf`. MCP: `report` with the name `partner-ledger`. The plain list of documents with a running balance: `GET /partners/{id}/ledger?from=&to=`.

## Related

- [open-invoices.md](open-invoices.md)
- [../stock-and-sales/client-statistics.md](../stock-and-sales/client-statistics.md)
