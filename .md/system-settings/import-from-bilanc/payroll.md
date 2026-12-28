# Payroll after Bilanc

How to start wages in the ERP for a company that used Bilanc. Past payslips are not brought in: their result is in the opening balances. The ERP makes payslips from the first month after the opening day.

## Before you start

Ask the user:

- Which is the first month of wages in the ERP?
- Were the wages of the month before booked in Bilanc, and were they paid?
- Who prepares the wages now, and which list do they use?

Wages booked in Bilanc are never entered again as payslips: they would count twice.

A company made before 28 December 2026 first applies the payroll [configuration updates](../configuration-updates.md), in the order of [Payroll](../../payroll/README.md#set-it-up).

## The order

| No. | What | How |
|---|---|---|
| 1 | Employees and their details | Migration step [`STAFF`](lists.md#staff) |
| 2 | Wages not paid yet, and advances | Step [`OPENING_CASH`](opening-balances.md#banks-and-cash-desks-opening_cash), Kind `STAFF` |
| 3 | Insurance and tax not paid yet | Step `OPENING_CHART`: they are ordinary accounts |
| 4 | Pay items | Step `PRODUCTS`, type Pay item, or the Products and services screen |
| 5 | What each employee earns | [Pay settings](../../payroll/pay-settings.md), or the MCP tool `set_pay_settings` |
| 6 | Accounts of the payslip | [Posting scenarios](../../accounting/posting-scenarios.md), checked by the accountant |
| 7 | Insurance rates, tax bands and formulas | [Rates and formulas](../../payroll/rates-and-formulas.md), from the accountant |
| 8 | The first payslips | [Payslips](../../documents/categories/payslips.md) |

- **Pay settings start on the first day of the first month** in the ERP. Older rates are not needed.
- **Never work a rate out from an old wage entry.** Bilanc may hold only the month's total. Take the rates from the contracts or the accountant's list, and show them to the user first.
- **The first payment of old wages** is a Wage payment without a payslip. It clears the opening balance in the staff ledger.

## Check

| Compare | In the ERP | Before |
|---|---|---|
| Wages owed | Staff ledger, on the opening day | Bilanc, or the accountant's list |
| Insurance and tax owed | Trial balance, on the opening day | The balance of their accounts |
| First month | One payslip per employee: gross, deductions, net | The accountant's own figures for that month |

Post the first month only after the accountant agrees with every payslip.

## Privacy

Pay, personal numbers and IBANs are private. Keep the files out of chats, tickets and the repository, and delete them after the import. Give the Payroll menu only to those who may see pay.

## Related

- [Import from Bilanc](README.md)
- [Employees](../../company/employees.md)
- [Payroll](../../payroll/README.md)
