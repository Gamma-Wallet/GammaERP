# Pay settings

What each employee is paid for one unit of a pay item, from a day on: 40 for a day shift, 1,000 for a month. Set them before making payslips.

**Where:** Payroll › Pay settings. **Who:** everyone who has the screen in their menu, for the employees they may see. Pay is private: give the screen only to those who need it.

The screen has two views of the same rows, so they can't differ:

| View | Shows |
|---|---|
| Grid | Every employee against every pay item, as in force on one day |
| Contract | One employee: every setting past, in force and to come. Click an employee's name in the grid |

The columns are the products of the category `PAY_ITEMS`, which the menu item names. A pay item has a column in its first unit, and one more for each other unit somebody is paid in. Rates are in the company's own currency.

## Actions

### Set or raise pay

Steps:
1. Choose the day in **In force on**. The grid shows what is in force on it, and changes start on it.
2. Type the rates.
3. Press **Save**. All are saved, or none.

Result: a new setting from that day. The one before it stays in the history. A change already entered for a later day is shown under the cell.

To stop paying an item, empty its cell: it stops on the chosen day.

### Fill in many at once

Steps:
1. Tick the employees. Search, or tick **Only employees with nothing set**, to shorten the list.
2. Choose the pay item, type a rate or a raise such as `+5%`, and press **Fill in**.
3. Check the cells and press **Save**.

A raise is rounded to two decimals. Ticked employees without a rate are passed over.

### Take out a mistake

In the contract, press **Take out** on the setting. It is switched off, and the one before it is in force again.

## On a payslip

When a pay item is picked on a payslip's line, the line takes the employee's rate and unit in force on the document date. The person may change it. Payslips already made never change when a setting does.

Only documents that keep a balance on the employee's from side propose pay, so other documents with an employee on them never show it.

## Refused when

- The rate is below 0, or is not a number.
- The pay item is not offered in the unit.
- `NotConfiguredError`: the company has no product category with the code the menu item names.

## API and Claude

| Route | Does | Claude's tool |
|---|---|---|
| `GET /api/v1/pay-rates/{category}?day=` | The grid on a day | `pay_settings` |
| `GET /api/v1/pay-rates/{category}/employees/{id}` | One employee's contract | `pay_settings` with an employee |
| `POST /api/v1/pay-rates/{category}` | Saves settings that start on one day | `set_pay_settings` |
| `DELETE /api/v1/pay-rates/rows/{id}` | Takes a setting out | `remove_pay_setting` |

Companies made before 28 December 2026 get the menu item with the [configuration update](../system-settings/configuration-updates.md) `2026-12-28-pay-settings`, after `2026-12-28-payslips`.

Related: [payslips](../documents/categories/payslips.md), [employees](../company/employees.md).
