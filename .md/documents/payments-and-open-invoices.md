# Payments and open invoices

How a payment closes an invoice. The person types the invoice number by hand, and a payment covers all that is open or is refused. Nothing is matched by itself: no first-in, no oldest-first.

**Where:** Documents › Cash desk or Bank › a Payment or Receipt › the Invoice number column. **Who:** as for saving and posting the document.

## What is open

A document is **open** when all of these hold:
- Its type holds open items (sales and purchase invoices in the base pack). An administrator sets this in System settings › Document types › the type › General, box "An invoice: it stays open until a payment covers it". The box "A payment: its lines name the invoices they cover" marks the types whose lines name invoices. See [Document types](../system-settings/document-types.md).
- It is posted, and a side is a partner.
- Its total, less payments that cover it, less its reversals, is above 0.

Open amounts are shown twice:
- **In Lcu:** what the invoice still carries in the company's currency, exchange differences included. Ageing adds these up.
- **In the invoice's own currency:** for an invoice written in another currency, what is still owed in that currency. An invoice in the company's currency shows the same figure twice.

An invoice in another currency is open while something is owed **in its own currency**. A client's invoice is owed to the company; a supplier's is owed by it. See the reports Open invoices and Ageing under Reports › Financial.

**Direction.** The side the partner stands on decides what a payment may cover:
- Money from the partner (partner on the From side, such as a Receipt) covers only what that partner owes the company.
- Money to the partner (partner on the To side, such as a Payment) covers only what the company owes them.

So a Payment naming a client's own sales invoice is refused, as is a Receipt naming a supplier's invoice.

## Actions

### Pay one invoice

Steps:
1. Start a **Payment** (money out) or **Receipt** (money in). The Invoice number column shows on types that pay open items.
2. Pick the cost centre and the client or supplier.
3. Add a line, and type the invoice's **Number**, exactly as the document shows it, with capitals.
4. Enter the amount: the whole open amount, in the line's total with VAT. For an invoice in another currency, that's the open amount **in the invoice's currency**. A line in another currency counts at the posting day's rate.
5. Post.

Result: the line is checked at posting. The payment is linked to the invoice, shows on its Linked documents tab, and the invoice leaves the open list. The usual posting also happens: see [posting.md](posting.md).

Refused when (at posting, all `OpenItemError`):
- There is no open document {number} of this client or supplier. Wrong number, another partner, already covered, the wrong direction (see Direction above), or dated after the payment: an invoice counts as open only on the payment's posting date.
- A payment covers the whole document: {number} has x open, the payment gives y. Compared to the cent, in Lcu, for an invoice in the company's currency.
- A payment covers the whole document: {number} has x open in its currency, the payment gives y. Compared to the cent in the invoice's currency, for an invoice in another currency.
- {number} is in another currency, which has no exchange rate on {date}; enter the rate first. A line in a third currency needs the invoice currency's rate on the payment day.

Nothing closes in part. There is no partial cover.

### Exchange difference

When a payment covers an invoice in another currency, the rates rarely match: the invoice was booked at its own day's rate, and the payment brings the company's currency at the payment day's rate. Posting works out the difference and books it:
- **What the line keeps.** The line keeps what it paid in the invoice's currency (`coveredAmount`), so a later change of a rate never changes an old payment.
- **Receivable** (money from a client): more Lcu than the invoice carried is an **exchange gain**, less is an **exchange loss**.
- **Payable** (money to a supplier): paying more Lcu than the invoice carried is a loss, paying less is a gain.
- **Where it shows.** The difference is written on the last line naming that invoice (`exchangeGainLcu` or `exchangeLossLcu`). It shows under the Invoice number as "Exchange gain" or "Exchange loss".
- **How it posts.** The line's scenario posts it:
  - gain: debit the partner's account (clients, suppliers, or the account on the line), credit the exchange gain account
  - loss: debit the exchange loss account, credit the partner's account
- **The partner's balance.** It takes the difference in Lcu only, so after the payment the invoice carries nothing, in its currency or in Lcu.
- **Reversing.** Reversing the payment takes the difference back: the reversal carries the same amounts and posts them the other way.
- **After a revaluation.** An invoice revalued at a month end carries the revalued amount; the payment's difference counts from it (see [revalue foreign currency](../currencies-and-payments/currency-revaluation.md)).

**Configuration** (no rule in code). The value codes are "Transaction exchange gain" and "Transaction exchange loss". Every pack gives the scenarios of Payment, Receipt and their journal, recurring and reversal types four lines that use them. The gain and loss accounts per country are:
- generic chart: 5203 / 7503
- AL and XK: 76902 / 66902
- BE: 754 / 654
- CZ and SK: 663 / 563
- ES: 768 / 668
- FR: 756 / 656
- GR: 73.01.01 / 62.01.01
- IT: 60.028 / 61.011
- LU: 7562 / 6562
- MK: 775 / 475
- PT: 7861 / 6863
- RO: 7651 / 6651

Refused when (at posting, `NotConfiguredError`): the transaction {line} has an exchange difference its scenario does not post. A company that changes its payment scenarios keeps these lines, or posting refuses the payment rather than leave the difference on the partner's account.

API: `transactions[].referenceNumber` on `POST documents`, checked on `POST documents/{id}/post`.

### Pay several invoices with one payment

Steps:
1. Add one line per invoice, each naming its number and its whole open amount.
2. Post.

Result: each invoice is checked and linked. Several lines may name the same invoice: they are added up, and together must cover it.

Refused when: as above. One bad line refuses the whole payment.

To pay the invoices of several suppliers due by a day in one go, use a [payment run](../currencies-and-payments/payment-runs.md): it makes these payments as drafts, one per supplier, and gives the SEPA file for the bank.

### Take a payment with no invoice

Steps:
1. Leave the Invoice number empty.
2. Post.

Result: the money stays as credit from the payer on their balance. It covers no invoice, now or later. Prepayments and advances have no Invoice number column at all.

### Undo a payment

Steps:
1. Reverse the payment. See [reversing.md](reversing.md).

Result: its invoices are open again. Payments are reversed whole in the base pack.

### Set a due date

Steps:
1. On an invoice, type the **Due date**, or leave it empty.

Result: left empty, posting sets it to the document date (else the posting date) plus the partner's **Payment days**, set on the client or supplier. A due date never moves anything: it only shows how late an open invoice is, in Open invoices and Ageing: not due, 1–30, 31–60, 61–90, over 90 days.

API: `dueDate` on `POST documents`. Reports: `GET reports/open-items?to=&partner=`, `GET reports/ageing?to=` (with those report rights).

## Open points


## Related

- [Bank statements](bank-statements.md)
- [Cash desk](categories/cash-desk.md)
- [Bank](categories/bank.md)
