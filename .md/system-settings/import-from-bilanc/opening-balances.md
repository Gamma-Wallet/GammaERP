# Opening balances from Bilanc

Five files bring Bilanc's balances at the end of the day before the opening day. Each file becomes one posted document against the opening account (`890` in the base pack). When all five are in, that account stands at zero.

Do them in the order of this page. One file per step: an opening can't be split. Every row carries the same **Date**, the opening day.

Read the balances with the query in [the Bilanc database](bilanc-database.md), per account and currency, and share the accounts out:

| Account | Step |
|---|---|
| Of a client or supplier | `OPENING_PARTNERS` |
| Of a bank or cash desk | `OPENING_CASH` |
| Of wages owed to, or an advance held by, a named employee | `OPENING_CASH` |
| Of assets and their depreciation, when the assets come one by one | `OPENING_ASSETS` |
| Of stock | `OPENING_STOCK`, and the difference in `OPENING_CHART` |
| Every other account | `OPENING_CHART` |

Every account belongs to exactly one row of this table.

## Clients and suppliers: `OPENING_PARTNERS`

Columns: Kind (`CLIENT` or `SUPPLIER`), Code, Debit, Credit, Currency, Rate, Date.

- One row per partner, kind and currency. A partner that is both has a row of each kind.
- Above zero goes in Debit, below zero in Credit. An advance from a client is a credit; leave it so.
- **Foreign currency:** Debit or Credit is in that currency. Rate = the balance in the company's currency ÷ the balance in the foreign one, so Bilanc's value is kept.
- **When that rate makes no sense** (below half or above double the rate of the day), old rate differences are in the balance. Use the rate of the day, and put the rest in a row in the company's currency.
- A balance of 0 in the foreign currency with a value left in the company's goes in a row in the company's currency.

## Banks and cash desks: `OPENING_CASH`

The same columns and rules. Kind is `BANK_ACCOUNT` or `CASH_DESK_ACCOUNT`, and Code is the place's code.

**Staff** go in the same file, with Kind `STAFF` and the employee's code. Wages not paid yet go in Credit, an advance the employee still holds in Debit. When Bilanc has only one total for all staff, ask for the amount of each person. Without it, leave the account to `OPENING_CHART`: never in both.

## Fixed assets: `OPENING_ASSETS`

Columns: Product, Unit, Book, Value, Depreciated, Start date, Months, Asset account, Depreciation account, Date.

Bilanc may hold an asset's cost only as an account balance. Then:

1. Take the items whose scheme names an asset account, and their purchase bills. Quantity × price, after discount, in the company's currency and less reversed bills, is the cost. The first bill's date is the start.
2. Months: 12 ÷ the yearly rate in `o2Item.DepreciationCoeficient` (0.25 gives 48). Without a rate, ask.
3. Depreciated: cost × months passed ÷ months, never more than the cost.
4. Compare the total with the account. What no bill explains needs the user's decision, for example one asset "Other assets" per account.
5. The depreciation of all assets of an account must equal the balance of its depreciation account.

Each asset must first be a product of the type `ASSET`. An asset doesn't go into `OPENING_STOCK` too.

## Stock: `OPENING_STOCK`

Columns: Place, Product, Unit, Quantity, Unit cost, Serial numbers, Lot, Lot expiry, Date.

Quantity per warehouse and item:

```sql
SELECT h.ServiceUnitID, b.ItemID, SUM(CASE WHEN h.EntryExit = 0 THEN b.Quantity ELSE -b.Quantity END) AS quantity
FROM o2InventoryDocHeader h JOIN o2InventoryDocBody b ON b.HeaderID = h.ID
WHERE h.Deleted = 0 AND b.Deleted = 0 AND h.DocDate < @opening_day
GROUP BY h.ServiceUnitID, b.ItemID;
```

Unit cost: the item's newest `AvgPrice` in `o2AvgPrices` before the opening day (`Deleted = 0`). Without one, the price of its last entry into stock.

- Only quantities above zero go in. Show the user the items below zero: they are mistakes in Bilanc.
- Show the user the items without any cost.
- Leave out assets and services.
- A product that tracks serial numbers or lots needs them on its row.

**The stock account:** quantity × cost seldom equals the ledger. Put `ledger balance − value of the file` on the stock account in `OPENING_CHART`. The account then stands at Bilanc's balance. Show the user the difference: the accountant decides whether to correct it.

## Every other account: `OPENING_CHART`

Columns: Code, Debit, Credit, Currency, Rate, Date.

One row per account that no other opening carries, in the company's currency, plus the stock difference. Include income and expense accounts when the opening day is within a year: they hold the year so far.

## The end

`GET /migration/opening`, or `migration` with the action `opening`, says where the opening account stands. A few cents come from rounded rates: ask the accountant which account takes them. More than that means an account is missing or counted twice.

## Related

- [Import from Bilanc](README.md)
- [Checks and problems](checks-and-problems.md)
- [Migration](../migration.md)
