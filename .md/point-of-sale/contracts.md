# Contracts at the till

A point-of-sale contract, say a household's monthly internet plan, is paid at the shop's till: the cashier finds the client's contract, takes this month's payment, and the till pays it like any bill.

**Where:** Point of sale › Open the point of sale › Contracts. The tab shows only when the shop has running contracts. **Who:** the screen `pos`, and the till's bill type given to you or your role.

Which contracts: the posted documents of the types whose [flow](../documents/flows.md) makes the point of sale's bill type (the starter pack's point-of-sale contract makes the point-of-sale receipt), written **from the till's shop**, and not past their end date. A cashier sees the contracts of the shop she works at whoever wrote them, also those written in the office (founder, 2026-12-20); a till of another shop does not see them.

## Actions

### Find a contract

**Steps**
1. Open Contracts.
2. Optionally type part of the client's name or the contract's number, and press Search or Enter.

**Result:** a row per contract: number, client, the date it was last paid, its end date and what one bill comes to.

### Take this month's payment

**Steps**
1. On the client's row press **Take payment**.
2. The Pay screen opens with the bill: choose the method, type the amount received and press Pay, as in [paying.md](paying.md).

**Result:**
- The bill is made from the contract with its lines, as the cashier: it is owned by the till and leaves from the shop on every line, as a bill written at the till does. It is posted at once and linked to the contract (the contract's Linked documents list it).
- Paying it makes the till's usual payment into the cash desk or, by the method's link, the bank.
- When it is paid, the contract's **Last payment date** is set to the payment's day. Which property that is comes from the flow row (`last_payment_info_id` on `documents.tbl_document_type_flow`), like the end date comes from `valid_until_info_id`; a later date is never moved back.

Leaving the Pay screen without paying leaves the bill open: it waits under [Unpaid](paying.md).

**Refused when**
- "This is not a running contract of this point of sale.": it ended, was switched off, or is another shop's.
- "it ended on {date}.": see [flows](../documents/flows.md).
- "Open a shift first: this point of sale has none open.": see [shifts.md](shifts.md).
- "this document type has not been given to you or to one of your roles."

**API:** `GET /pos/contracts?pointOfSale=&search=`, `POST /pos/contracts/{id}/bill?pointOfSale=`, then `POST /pos/bills/pay`.

**MCP:** `pos_contracts`, `bill_pos_contract`, then `pay_pos_bills`.

## Related

- [paying.md](paying.md)
- [../documents/categories/contracts.md](../documents/categories/contracts.md)
- [shifts.md](shifts.md)
