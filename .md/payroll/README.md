# Payroll

The Payroll menu: what employees are paid, their payslips, and what is owed to them.

| File | What it covers |
|---|---|
| [pay-settings.md](pay-settings.md) | What each employee is paid per pay item, from a day on: the grid of everyone and the contract of one |
| [rates-and-formulas.md](rates-and-formulas.md) | Insurance rates, tax bands and the formulas that work out a payslip's lines |
| [payslips.md](../documents/categories/payslips.md) | Payslips: lines, posting, payment, reversal |
| [employees.md](../company/employees.md) | The register of employees |

## Set it up

All of it is configuration. Nothing here needs a change in the code.

1. **Existing companies only:** apply the [configuration updates](../system-settings/configuration-updates.md) `2026-12-28-payslips`, then `2026-12-28-pay-settings`, `2026-12-28-staff-details`, then `2026-12-28-payroll-calculation`. A company made later has them.
2. **Employees:** add them under [Employees](../company/employees.md), with their personal number, social insurance number, IBAN and the other details. [Choose which ones the payslip prints](../company/employees.md#choose-the-details-and-what-a-payslip-prints).
3. **Pay items:** in Products and services, add a product of type Pay item for each thing on a payslip, with its category and unit.

   | Category | For example | Unit |
   |---|---|---|
   | Earnings | Monthly salary, day shift, night shift, overtime | Month, shift, hour |
   | Employee insurance | The employee's share of insurance | Piece |
   | Employee income tax | Tax on salary | Piece |
   | Employer costs | The employer's share of insurance | Piece |

4. **Accounts:** check in [posting scenarios](../accounting/posting-scenarios.md) that each category posts to the accounts your accountant wants.
5. **Rights:** give the Payroll menu and the payslip category only to those who may see pay.
6. **Pay:** set what each employee earns in [Pay settings](pay-settings.md).
7. **Rates and formulas:** enter your country's insurance and tax rates, and how each line is worked out, in [Rates and formulas](rates-and-formulas.md). Get them from your accountant. Without them, the amounts are typed.

## Every month

1. Make a [payslip](../documents/categories/payslips.md) for each employee: one payslip, one line per pay item. The rate comes from the pay settings.
2. Press **Calculate**: the insurance, tax and employer cost lines are worked out. Or type them.
3. Check, and post.
4. [Print](../documents/categories/payslips.md#print-it) the payslip for the employee.
5. Pay with a Wage payment. The staff ledger shows what is still owed.

## With Claude

`pay_settings` and `set_pay_settings` for what people earn, `calculation_setup`, `save_calculation_rate`, `save_calculation_formula` and `try_calculation` for rates and formulas, `save_draft_document`, `calculate_document` and `post_document` for payslips. Never make up a legal rate: ask the user. Give each payslip line its `kind` (`EARNING`, `DEDUCTION` or `EMPLOYER_COST`), and leave the price of an earning out: the ERP takes it from the pay settings. Every change needs the user's yes.
