# Import from Bilanc

How to bring a company's data from **Bilanc** (an Albanian accounting system on SQL Server) into Gamma ERP. Written for an AI or a person who prepares the import files. It holds for any company that used Bilanc: every account number, rate, code and date is read from that company's own database.

**Where:** System settings › Migration, or the MCP tool `migration`. **Who:** an administrator with Migration in their menu.

| Page | What it covers |
|---|---|
| [bilanc-database.md](bilanc-database.md) | The tables of Bilanc, how they join, its codes, and how a balance is made |
| [lists.md](lists.md) | Accounts, posting groups, places, units, categories, clients, suppliers, products, prices, rates |
| [opening-balances.md](opening-balances.md) | Clients and suppliers, cash and bank, stock, fixed assets, the other accounts |
| [payroll.md](payroll.md) | Staff, wages owed, and the first payslip in the ERP |
| [old-documents.md](old-documents.md) | Old bills, reversals, fiscal codes, payments, and stock movements |
| [checks-and-problems.md](checks-and-problems.md) | What must agree at the end, and known problems |

## How it works

1. Restore a copy of the Bilanc backup (`.bak`) on a SQL Server. Read only the copy.
2. Choose the **opening day**. The openings carry Bilanc's balances at the end of the day before.
3. Read Bilanc with SQL and write one Excel file per Migration step. The sheet is called `Data`; its first row holds the step's columns.
4. Check each file (nothing is saved), correct it, then confirm it after the user's yes.
5. Compare the ERP with Bilanc.

The ERP doesn't connect to Bilanc. [Migration](../migration.md) explains the files, their limits and the import; [Migration steps](../migration-steps.md) lists every step.

## Ask the company first

- Which backup, and is it the last one? Did anyone work in Bilanc after it?
- Which opening day? The first day of a month or a year is easiest.
- Which old documents are wanted, and from which year?
- Which warehouses, banks and cash desks are still used?
- How are the fixed assets known: one by one, or only as account balances?
- Do any accounts get a new number in the ERP?
- Will wages be made in the ERP, and from which month?

## The order

| No. | Step | From Bilanc |
|---|---|---|
| 1 | `CHART` | Accounts, without those of single clients and suppliers |
| 2 | `POSTING_GROUPS` | The ERP's own export, with accounts changed to the company's |
| 3 | `COST_CENTERS` | Warehouses, banks, cash desks |
| 4 | `UNITS`, `PRODUCT_CATEGORIES` | Units, item groups |
| 5 | `PARTNERS` | Clients and suppliers |
| 6 | `PRODUCTS`, `PRICES` | Items, the active sale price list |
| 7 | `RATES` | The last rates used before the opening day |
| 8 | `STAFF` | The employees, with their details |
| 9 | `OPENING_PARTNERS`, `OPENING_CASH` | Balances of the ledger |
| 10 | `OPENING_ASSETS`, `OPENING_STOCK` | Assets, stock per warehouse |
| 11 | `OPENING_CHART` | Every other account; always the last opening |
| 12 | `PAST_BILLS` | Old bills and reversals, the oldest year first |
| 13 | `PAST_PAYMENTS` | Old cash and bank payments, the oldest year first |

VAT groups come with the country's pack. Use `VAT_GROUPS` only when Bilanc has a rate the company lacks.

## What has no import step

| In Bilanc | In the ERP |
|---|---|
| Old stock movements | Only their result: the opening stock |
| Past wages, manual journals, depreciation, year-end closings | Only their result: the opening balances |
| What each employee earns | Entered in Pay settings: see [Payroll](payroll.md) |

Tell the user this before the import starts.

## Rules

- **Take the columns and allowed codes from the step's template** (`migration` with the template action), not from memory. They depend on the company's configuration.
- **Never assume an account number, VAT rate, currency, unit or warehouse.** Read it.
- **Import through Migration only.** Never write rows into the ERP's database.
- **Nothing counts twice.** The openings carry the balances. Old bills and payments are history to read and post nothing.
- **Old bills are never sent to the tax authority again.**
- **Ask before a decision of the company's:** joined partners, items without a cost, assets without an invoice, differences.
- **Back up the ERP** before the first opening.
- **The backup is real company data.** Keep it, the files and the passwords out of the repository, chats and tickets.

## Related

- [Migration](../migration.md)
- [Create a company](../../getting-started/create-a-company.md)
- [Claude's tools](../../mcp/tools.md)
