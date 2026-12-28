# The Bilanc database

What each table of Bilanc holds and how to read it. Tables start with `o2`. The names below come from a real Bilanc database; versions can differ, so compare them with the copy first.

## Look before you read

List the tables that hold data, and the columns of one:

```sql
SELECT t.name, SUM(p.rows) AS row_count
FROM sys.tables t JOIN sys.partitions p ON p.object_id = t.object_id AND p.index_id IN (0, 1)
GROUP BY t.name HAVING SUM(p.rows) > 0 ORDER BY t.name;

SELECT COLUMN_NAME, DATA_TYPE FROM INFORMATION_SCHEMA.COLUMNS WHERE TABLE_NAME = 'o2Item' ORDER BY ORDINAL_POSITION;
```

Mark every table that holds data: **import**, **only in the opening balances**, or **not needed**. Show the user the tables that this page doesn't name, and ask about those that hold the company's work.

## Tables

| Table | Holds | Goes to |
|---|---|---|
| `o2Account` | Accounts: `Code`, `Description`, `ParentID`, `Depth` | `CHART` |
| `o2AccountTransactionHeader`, `o2AccountTransactionBody` | The general ledger: date on the header; account, currency, rate, debit and credit on the lines | All openings |
| `o2Client`, `o2Supplier` | Clients and suppliers, each with its own `AccountID` | `PARTNERS` |
| `o2City` | Cities, by `CityID` | `PARTNERS` |
| `o2ServiceUnit` | Warehouses and shops | `COST_CENTERS` |
| `o2Bank`, `o2CashUnit` | Banks and cash desks, each with its own `AccountID` | `COST_CENTERS` |
| `o2Currency` | Currencies | Codes in every file |
| `o2Unit` | Units | `UNITS` |
| `o2ItemGroup` | Item groups, a tree by `ParentID`, with a VAT rate | `PRODUCT_CATEGORIES` |
| `o2Item` | Goods, services and assets | `PRODUCTS` |
| `o2ItemAccountingScheme` | The accounts of a kind of item; `InventoryAccID` is its stock or asset account | `POSTING_GROUPS`, assets |
| `o2VatType` | VAT rates, `VatPercentage` | `PRODUCTS` |
| `o2SalesPriceDocHeader`, `o2SalesPriceDocBody` | Sale price lists | `PRICES` |
| `o2InventoryDocHeader`, `o2InventoryDocBody` | Stock movements | `OPENING_STOCK` |
| `o2AvgPrices` | Average cost of an item by date | `OPENING_STOCK` |
| `o2SalesDocHeader`, `o2SalesDocBody` | Sales bills and their reversals | `PAST_BILLS` |
| `o2PurchaseDocHeader`, `o2PurchaseDocBody` | Purchase bills and their reversals | `PAST_BILLS`, assets |
| `o2FiscalClientSalesFiscalData` | Fiscal codes of sales bills | `PAST_BILLS` |
| `o2CashTransactionHeader`, `o2CashTransactionBody` | Cash desk documents | `PAST_PAYMENTS` |
| `o2BankTransactionHeader`, `o2BankTransactionBody` | Bank documents | `PAST_PAYMENTS` |
| `o2Payments` | Which payment paid which bill | `PAST_PAYMENTS`, column Covers |
| `o2Credits` | Settlements that moved no money | `PAST_PAYMENTS` |

No table of wages or staff is named here. When the copy has one, see [Payroll](payroll.md).

## Rules for every query

- **Deleted rows stay in the table.** Filter `Deleted = 0` on the header, and on the body where it has that column.
- **Header and body** join by `HeaderID` = the header's `ID`.
- **An `ID` is unique only within its table.** Sales bill 100 and purchase bill 100 are two documents. Make keys with a letter: `S100`, `P100`.
- **Amounts are in the line's currency.** The amount in the company's currency is the amount × `ExchangeRate`.
- **One row of `o2Currency` is the company's own currency.** Its code can differ from the ERP's (`ALL` for the lek). Leave Currency and Rate empty for it in every file.

## Codes

Check these against the documents of the copy: open a few of each and compare.

| Column | Values |
|---|---|
| `o2Item.ItemType` | 1 goods, 3 service, 4 asset |
| `o2InventoryDocHeader.EntryExit` | 0 into the warehouse, otherwise out |
| `o2SalesDocHeader.DocTypeID` | 6 and 77 are reversals; `SalesRefIDForReturn` is the bill reversed |
| `o2PurchaseDocHeader.DocTypeID` | 5 is a reversal; `PurchaseRefIDForReturn` is the bill reversed |
| `o2Payments.InvoiceType` | 4, 6, 61, 77 a sales document; 3, 5, 58 a purchase document |
| `o2Payments.PayMode` | 1 cash (`DocID` is a cash document), 3 bank (a bank document), other a row of `o2Credits` |
| `isPayment` on cash and bank headers | true money out, false money in |

Find the values in use:

```sql
SELECT DocTypeID, COUNT(*) AS documents, MIN(DocDate) AS first_day, MAX(DocDate) AS last_day
FROM o2SalesDocHeader WHERE Deleted = 0 GROUP BY DocTypeID;
```

A value that this page doesn't name needs an answer from the user before the import.

## Balances

An account's balance is the sum of its ledger lines before the opening day, of all years:

```sql
SELECT a.Code, b.CurrencyID, SUM(b.Debt - b.Credit) AS amount,
       SUM((b.Debt - b.Credit) * b.ExchangeRate) AS amount_company_currency
FROM o2AccountTransactionBody b
JOIN o2AccountTransactionHeader h ON h.ID = b.HeaderID AND h.Deleted = 0
JOIN o2Account a ON a.ID = b.AccountID
WHERE h.DocDate < @opening_day
GROUP BY a.Code, b.CurrencyID;
```

Above zero is debit, below zero is credit. All accounts together, in the company's currency, must give 0.

Bilanc closes a year with an entry on 31 December that empties the income and expense accounts (classes 6 and 7). When the years are closed, this sum gives those accounts only the current year. When a year was not closed, they still hold it: ask the user or their accountant.

## Clients, suppliers, banks and cash desks are accounts

Each client, supplier, bank and cash desk has its own account, named by its `AccountID`. In the ERP they are not accounts: they are partners and places, and post to one shared account. So their balances go into `OPENING_PARTNERS` and `OPENING_CASH`, never into `OPENING_CHART`.

## Related

- [Import from Bilanc](README.md)
- [Lists](lists.md)
- [Opening balances](opening-balances.md)
