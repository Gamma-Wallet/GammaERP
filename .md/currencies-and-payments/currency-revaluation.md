# Revalue foreign currency

Brings the open invoices in another currency to a chosen day's rate, usually at a month or year end. Each invoice's company-currency difference is booked as an exchange gain or loss, so the clients' and suppliers' accounts show what is owed at that day's rate. Later payments count their exchange difference from the revalued amount.

**Where:** Currencies and payments › Revalue foreign currency (`/currency-revaluation`). **Who:** the item in your menu. Nothing runs by itself: a person picks the day and presses the button.

## Actions

### See what a revaluation would book

Steps:
1. Pick the **Day**.
2. Read the table: one row per open invoice in another currency on that day.

| Column | Meaning |
|--------|---------|
| Document | The invoice |
| Client or supplier | Who owes it or is owed, and whether it is a receivable or a payable |
| Open in currency | What is still open in the invoice's currency |
| Rate | The latest rate on or before the day; "No rate" when there is none: set it under Currencies and exchange rates |
| Carried | What the invoice carries now in the company's currency (earlier revaluations and payments included) |
| At the rate | Open in currency × rate, rounded to 2 decimals |
| Difference | Positive = exchange gain, negative = exchange loss |

On a **receivable** more company currency is a gain; on a **payable** more company currency is a loss.

API: `GET /currency-revaluation?date=`.

### Make the revaluation

Steps:
1. Pick the day and press **Make the draft**.
2. The draft opens: a **Revaluation sheet** with one Revaluation journal row per invoice whose value changed (the row names the client or supplier and the invoice number).
3. Check it and **Post** it.

Result: posting works out each difference again at the posting day's rate and writes it on the row (`exchangeGainLcu` / `exchangeLossLcu`). The row's scenario posts it:
- gain: debit the partner's account (clients or suppliers), credit the exchange gain account
- loss: debit the exchange loss account, credit the partner's account

The partner's balance takes the difference in company currency only. The invoice stays open in its own currency; open invoices and ageing show the revalued amount in Lcu.

Refused when:
- `NotConfiguredError`: no document type of the company revalues foreign currency. Mark the client and supplier line types of one (see Configuration).
- There is nothing to revalue on {day}: no open invoice in another currency changed value at that day's rate.
- At posting, on a row: it is not a revaluation line of this document type; it does not name the client or supplier and the invoice; the invoice is revalued twice in one document; there is no such open invoice of that client or supplier; the invoice is in the company's currency; the invoice's currency has no rate on the day.
- At posting, `NotConfiguredError`: the row has an exchange difference its scenario does not post.

API: `POST /currency-revaluation/draft?date=` (makes the draft, returns its id), then `POST documents/{id}/post`.

### Pay a revalued invoice

Nothing changes for the payment. It covers the invoice in the invoice's currency, as usual (see [payments and open invoices](../documents/payments-and-open-invoices.md#exchange-difference)). Its exchange difference is counted from the revalued amount.

Example (EUR invoice of 100, rates 100 → 103 → 97): the invoice is booked at 10,000; the revaluation at 103 books a gain of 300 (it now carries 10,300); the payment at 97 brings 9,700 and books a loss of 600. Together: a loss of 300, the same as paying without a revaluation.

## Configuration

No rule in code. A document type revalues foreign currency when its line types say so: Document types › line types, column **Revalues receivables** (`tbl_inter_document_type_transaction_type.revalues_receivables`): yes = the line revalues what clients owe, no = what is owed to suppliers, empty = not a revaluation line. Each pack marks the Revaluation journal's Client and Supplier line types this way. It gives each of them a scenario of four lines on the value codes "Transaction exchange gain" and "Transaction exchange loss", using the same accounts as payments (listed in [payments and open invoices](../documents/payments-and-open-invoices.md#exchange-difference)).

The draft picks the line type whose scope takes the partner (by category, type or record) and whose Revalues receivables matches the invoice.

Existing companies get the exchange gain and loss accounts, the revaluation scenarios and menu items from the update **2026-12-21-exchange-and-revaluation** (System settings › Configuration updates, see [configuration-updates.md](../system-settings/configuration-updates.md)).

## Open points

- The Revaluation sheet has no reversal type in the packs yet.

## Related

- [Currencies and exchange rates](currencies-and-rates.md)
- [Payments and open invoices](../documents/payments-and-open-invoices.md)
- [Journal](../documents/categories/journal.md)
