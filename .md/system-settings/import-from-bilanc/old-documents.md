# Old documents from Bilanc

Old bills and payments come in as history: posted, with their own number and date, and only to be read. They write no accounting entries, balances or stock, and are never sent to the tax authority. The openings carry the balances.

Take the documents dated before the opening day. Write one file per year, sales and purchases apart, and import the oldest first.

## Bills: `PAST_BILLS`

One row per line. The columns of the bill stand on its first row.

| Column | From |
|---|---|
| Bill | A key: `S<ID>` for sales, `P<ID>` for purchases |
| Type | The ERP's type, from the template: sales or purchase, goods or services, bill or reversal |
| Number | `DocNumber` |
| Date, Due date | `DocDate`, `DueDate` |
| Partner | The partner's code, through `ClientID` or `SupplierID` and its account |
| External number | On a purchase: `DocNumber` again, which is the supplier's number |
| Currency, Rate | `CurrencyID`, `ExchangeRate`; empty for the company's currency |
| Reverses | On a reversal: the key of the bill it reverses |
| Product, Unit | Of `ItemID` |
| Description | The item's name with the line's `Notes`, when there are notes |
| Quantity | `Quantity`. Bilanc keeps a reversal's quantity below zero: turn its sign |
| Price | `PriceBeforeDiscount`, or `Price` when that is 0 |
| Discount | `PriceBeforeDiscount − Price`, for one unit |
| VAT | `VATCoeficient` × 100 |
| Fiscal number | `FullFiscalDocNumber` |
| Fiscal hash, Fiscal code | `IICCode`, `FiscalCode` |
| E-invoice code, Fiscal QR | `EInvoiceCode`, `QRData` |

- The fiscal columns are in `o2FiscalClientSalesFiscalData`, joined by `DocTypeID` and `DocID`.
- **A bill with at least one service** takes the services type, which takes goods too. Its reversal takes the matching reversal type.
- **A reversal whose bill isn't in Bilanc** leaves Reverses empty.
- **The sign:** the ERP wants the quantities of a reversal above zero. A line against the direction of its document, on a bill or a reversal, keeps the opposite sign; show such lines to the user.
- **VAT:** the rate of that day, even when it is no longer used. The company needs a VAT group with that rate.

## Payments: `PAST_PAYMENTS`

After all bills. One row per line of a cash or bank document.

| Column | From |
|---|---|
| Payment | A key: `C<ID>` cash, `B<ID>` bank, `K<ID>` a settlement without money |
| Type | Money in or money out, from `isPayment`; codes in the template |
| Category | `CASH_DESK` or `BANK` |
| Number, Date, Note | `DocNumber`, `DocDate`, `Description` |
| Place | The cash desk or bank of `ServiceUnitID` |
| Kind, Code | What the line's `AccountID` is: a client, supplier, bank, cash desk, or else an account |
| Currency, Rate | Of the line |
| Amount | Money out: `Debt − Credit`. Money in: `Credit − Debt` |
| Covers | The key of the bill it paid |

**Covers** comes from `o2Payments`: `DocID` is the payment, `InvoiceType` and `InvoiceID` the bill. Give it to the line `DocBodyID` names. Without one, to the line of the same document with the same amount.

**Settlements without money** are the rows of `o2Payments` whose `PayMode` is neither 1 nor 3. Their document is in `o2Credits`. Place stays empty, and the currency is the bill's.

Check before the import: the lines of each document, in the company's currency, add up to its header.

## Stock movements

`o2InventoryDocHeader` and `o2InventoryDocBody` hold every entry, exit and transfer. **The ERP has no step for them yet.** Their result comes in with [the opening stock](opening-balances.md).

Don't enter them as new documents: they would change today's stock and accounts. Keep the Bilanc database, because it holds this history.

## Other entries of the ledger

Manual journals, wages, depreciation and year-end closings of the past have no step either. The openings hold their result. For wages, see [Payroll](payroll.md).

## Related

- [Import from Bilanc](README.md)
- [Bills of the system used before](../migration.md#bring-in-the-bills-of-the-system-used-before)
- [Payments of the system used before](../migration.md#bring-in-the-payments-of-the-system-used-before)
