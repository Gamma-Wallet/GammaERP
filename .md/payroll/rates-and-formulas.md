# Rates and formulas

How the insurance, tax and employer cost lines of a payslip are worked out. All of it is rows a company keeps on this screen: the ERP has no rate, tax band or formula of its own, and no country's rates come with it.

**Where:** Payroll › Rates and formulas. **Who:** everyone who has the screen in their menu.

**Take legal rates from the tax authority or your accountant, never from memory.** That holds for an AI assistant too.

| Tab | Holds |
|---|---|
| Rates | Named numbers, each from a day on: a percent, a ceiling, a minimum, or bands such as income tax |
| Formulas | How each pay item is worked out, from a day on, for everyone or for one type of employee |

The latest row on or before a payslip's document date is in force on it. A new rate is a new row from its day: older payslips keep theirs, and a posted payslip never changes.

## What a formula can use

Numbers, `+ - * /`, brackets, and a percent sign: `rate(SI)%` is the rate divided by 100. Amounts in a function are separated by a semicolon. Decimals use a point.

| Function | Gives |
|---|---|
| `total(CATEGORY)` | The sum of the pay items of a category and those under it, e.g. `total(EARNINGS)` |
| `item(CODE)` | The amount of one pay item on the payslip; 0 when it isn't there |
| `rate(CODE)` | The value of a rate |
| `bands(CODE; amount)` | Each part of the amount at its own band's percent, added up |
| `step(CODE; amount)` | The value of the one band the amount falls in, e.g. an allowance that depends on the pay |
| `detail(CODE)` | A number from the employee's details: a [property](../company/employees.md#choose-the-details-and-what-a-payslip-prints) of kind Number, e.g. children |
| `min(a; b)`, `max(a; b)` | The smaller, the larger |
| `round(a; decimals)` | The amount rounded, 2 decimals when left out |

Each result is rounded to the cent.

## Example

The numbers are invented.

| Rate | Value |
|---|---|
| `SI_EMPLOYEE` | 10 |
| `SI_EMPLOYER` | 15 |
| `SI_MAX` | 2,000 |
| `ALLOWANCE` | from 0: 200; from 1,000: 0 |
| `TAX` | from 0: 10; from 500: 20 |

| Pay item | Formula | For earnings of 920 | Amount |
|---|---|---|--:|
| Employee insurance | `min(total(EARNINGS); rate(SI_MAX)) * rate(SI_EMPLOYEE)%` | 920 × 10% | 92 |
| Tax on salary | `bands(TAX; max(0; total(EARNINGS) - step(ALLOWANCE; total(EARNINGS))))` | 920 − 200 = 720; 500 × 10% + 220 × 20% | 94 |
| Employer insurance | `min(total(EARNINGS); rate(SI_MAX)) * rate(SI_EMPLOYER)%` | 920 × 15% | 138 |

To pay: 920 − 92 − 94 = 734.

## Actions

### Add or change a rate

Steps:
1. Open the tab Rates. Type a code (letters, digits and `_`) and a name.
2. Choose **One value** or **Bands**. The first band starts at 0. Write 10 for 10%.
3. Choose the day it starts and press **Save**.

Result: it is in force from that day. For a new legal rate, press **Change** on the old row, type the new value and the **new day**: both rows stay. Saving with the same day corrects that row.

### Add or change a formula

Steps:
1. Open the tab Formulas. Choose the pay item, for whom, and the day.
2. Write the formula. **Put in** offers every rate, pay item, category and employee detail there is.
3. Try it, then press **Save**.

A formula for one type of employee goes before the one for everyone. Save an empty formula to stop working the item out from a day on.

Refused when the formula:
- can't be read, or names a rate, pay item, category or detail that doesn't exist;
- needs itself, straight or through others, on any day.

### Try it

Choose an employee and a date, type some earnings and press **Try it**. Every line shows its formula and steps. The formula being written is used even before it is saved. Nothing is saved.

### Take out a row entered by mistake

**Take out** switches the row off, and the one before it is in force again.

## Limits

- The formulas work in the company's own currency.
- Each payslip stands alone: totals since January are not available, so a tax worked out over the year can't be written yet.
- A result below 0 is refused: use `max(0; …)`.

## API and Claude

| Route | Does | Claude's tool |
|---|---|---|
| `GET /api/v1/calculations/{category}?day=` | Rates, formulas, and the codes a formula can name | `calculation_setup` |
| `POST /api/v1/calculations/rates` | Saves a rate from a day on | `save_calculation_rate` |
| `POST /api/v1/calculations/{category}/rules` | Saves a formula from a day on | `save_calculation_formula` |
| `DELETE /api/v1/calculations/rates/{id}`, `DELETE /api/v1/calculations/{category}/rules/{id}` | Takes a row out | `remove_calculation_row` |
| `POST /api/v1/calculations/{category}/try` | Works out typed amounts without saving | `try_calculation` |
| `POST /api/v1/documents/{id}/calculate` | Calculates a draft payslip | `calculate_document` |

`{category}` is the document category the menu item names: `PAYSLIPS`. The rows are in `tbl_calculation_rate`, `tbl_calculation_rate_band` and `tbl_calculation_rule`.

Companies made before 28 December 2026 get the menu item with the [configuration update](../system-settings/configuration-updates.md) `2026-12-28-payroll-calculation`, after the other payroll updates.

Related: [payslips](../documents/categories/payslips.md), [pay settings](pay-settings.md), [employees](../company/employees.md).
