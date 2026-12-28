# Lists from Bilanc

How each list of Bilanc becomes a Migration file. Read [the Bilanc database](bilanc-database.md) first. The step's template has the last word on columns and allowed values.

Every list needs a **Name** in the company's language, for example `Name (sq)`, and takes an English **Name**. Bilanc has one name: use it for both.

Codes: keep Bilanc's code wherever it is unique, so users find what they know. Where a list has no usable code, make one from the name or `ID`, and keep the same code in every file.

## Chart of accounts: `CHART`

| Column | From |
|---|---|
| Code | `o2Account.Code` |
| Name | `Description` |
| Type | The account's class, usually its first digit; see the template |
| Category | The chart category in the template |
| Parent | The code of the account `ParentID` names |

1. Leave out the accounts that `o2Client.AccountID` and `o2Supplier.AccountID` name, and everything under them.
2. Write parents before their children (sort by `Depth`, then `Code`).
3. Look in the ERP's chart for an account with the same number and another meaning, and ask.
4. An account that nobody uses and that catches postings by mistake is switched off in the ERP before the openings.

## Posting groups: `POSTING_GROUPS`

Bilanc's schemes (`o2ItemAccountingScheme`) name the stock, income and cost accounts of each kind of item. The ERP's posting groups do that work. They come with the country's pack.

1. Export `POSTING_GROUPS` from the ERP on the day of the import. An older export may no longer fit the configuration.
2. Compare its accounts with Bilanc's schemes. Bilanc often posts to a sub-account where the pack uses its parent, for example `351` under `35`.
3. Show the user the accounts that differ. Change only those the user agrees to.
4. Import the whole file. A group is replaced by the rows the file gives for it, so rows left out are lost.

## Places: `COST_CENTERS`

| Bilanc | Type | Code | Account |
|---|---|---|---|
| `o2ServiceUnit` | `WAREHOUSE` | From `Code` | Of its `AccountID` |
| `o2Bank` | `BANK` | Made, for example `BANK<ID>` | Of its `AccountID` |
| `o2CashUnit` | `CASH_DESK` | Made, for example `ARKA<ID>` | Of its `AccountID` |

**Parent** is the company's code in the ERP. Give banks and cash desks their **Currency**. A bank's IBAN, account number and SWIFT code are in `IBAN`, `BankAccountNo` and `SWIFTCode`.

## Units: `UNITS`

Match `o2Unit.Code` with the units the ERP has (`METRA` is `M`, `COPE` is `PIECE`). Import only those that are missing.

## Product categories: `PRODUCT_CATEGORIES`

Take `o2ItemGroup`, parents first. Put the top groups under the category `PRODUCT`, so that the products inherit its stock and posting rules. A group whose code is already a category of the ERP (`ASSET`, `SERVICE`, …) gets another code.

## Clients and suppliers: `PARTNERS`

| Column | From |
|---|---|
| Code | The code of its account (`AccountID`), which is unique and known to the accountant |
| Name | `Name` |
| Type | `LTD` with a tax number, `UNKNOWN` without; see the template |
| Category | `CLIENTS`, `SUPPLIERS`, or both: `CLIENTS;SUPPLIERS` |
| Tax number | `NIPT` |
| City | `o2City.Description` |
| Address, Phone, E-mail | `Address`; `Phone` or `Mobile`; `Email` |

- A client and a supplier with the same tax number are one partner with both categories. Its two balances stay apart in the openings.
- Two rows on one account are one partner.
- Keep a list from each Bilanc account to its partner code. The openings, bills and payments need it.

## Products: `PRODUCTS`

| Column | From |
|---|---|
| Code | `o2Item.Code` |
| Name | `Description` |
| Description | `LongDescription` |
| Type | By `ItemType`: `GOODS`, `SERVICE`, `ASSET` |
| Category | The code of `SubGroupID`, else of `GroupID`, else `PRODUCT` or `SERVICE` |
| Units | The unit of `UnitID` |
| VAT group | The group with the rate of `VatTypeID`, else of its item group |
| Barcode | `Code2` |

- **Include deleted items that a stock movement, bill or price names.** Otherwise the old documents don't go in.
- **A service in a group of goods** takes both categories, `<group>;SERVICE`, so it posts as a service.
- **An asset** goes in an asset category (computers, vehicles, furniture…), chosen by its account.
- **VAT:** `o2VatType` holds the rates of its time. If the standard rate changed since, today's products take the new group. Old bills keep the rate they had.
- A file holds 20,000 rows at most. Split a longer list.

## Prices: `PRICES`

Take the active lists (`isActive = 1` on `o2SalesPriceDocHeader`) and, for each item, its newest row. Leave prices of 0 out. The ERP's price is without VAT: check with one product whether Bilanc's price includes it. With several active lists, ask which client category each one is for.

## Exchange rates: `RATES`

Take each foreign currency's last `ExchangeRate` in the ledger before the opening day. Write it for the day before and for the opening day. **Rate** is one unit of the currency in the company's currency.

## Staff

Use the step `STAFF`. This guide names no staff table of Bilanc: look in the copy for tables and accounts with people's names, and ask the user for the list their accountant uses for wages. Staff are not users of the ERP.

The template has one column for each detail the company keeps: job title, personal number, social insurance number, personal tax number, address, employed since, bank, IBAN, BIC. A company made before these existed first applies the [configuration update](../configuration-updates.md) `2026-12-28-staff-details`, then downloads the template again.

- Give every person a code. The opening balances and the pay settings use it.
- Copy personal numbers and IBANs exactly, as text, so no leading zero is lost.
- Leave empty what the company doesn't know. Never guess it.
- Bring in only people who still work there, and those with a balance.

What each person earns has no import step: see [Payroll](payroll.md).

## Related

- [Import from Bilanc](README.md)
- [Opening balances](opening-balances.md)
- [Payroll](payroll.md)
- [Posting scenarios](../../accounting/README.md)
