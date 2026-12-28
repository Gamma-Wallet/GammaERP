# Payslips

A payslip is a financial document, like a bill: lines, posting groups, rights, drafts and reversal work the same way. It posts to the chart of accounts, and what is owed goes on the employee's balance.

**Where:** Payroll › Payslips. **Who:** see [who may do what](../life-cycle.md#who-may-do-what). Payslips have their own category, so rights to them are given separately. Administrators see every document, payslips too.

## Types in the base pack

| Type | Code | From | To | Reversed by |
|------|------|------|----|-------------|
| Payslip | `PAYSLIP` | Staff | Cost centre | Reversal of payslip |
| Reversal of payslip | `REVERSAL_PAYSLIP` | Cost centre | Staff | Is a reversal |

A company sees the codes of its country, e.g. `FPG` in Albania. Countries whose accounts for wages are not chosen yet have no payslips: Belgium, Czechia, France, Greece, Italy, Luxembourg, North Macedonia, Portugal, Romania, Slovakia and Spain.

## Lines

Every line is a pay item: a product of type Pay item, in one of the pay item categories. All amounts are positive.

| Kind | Holds | Total to pay (`total_sign`) | Posts |
|------|-------|------------------------------|-------|
| Earning | Earnings: salary, shifts, hours | Adds (`1` or empty) | Debit wage expense, credit wages payable |
| Deduction | Employee insurance | Takes away (`-1`) | Debit wages payable, credit social insurance payable |
| Deduction | Employee income tax | Takes away (`-1`) | Debit wages payable, credit income tax payable |
| Employer cost | Employer costs | Not in the total (`0`) | Debit employer insurance expense, credit social insurance payable |

The signs are on the document type's kinds of line, and the accounts are in the posting groups. Both are configuration: a company can change them, or add a category of deductions with a posting group of its own.

## Actions

### Make a payslip

Steps:
1. Once: add the pay items in Products and services, with type Pay item, a category and a unit (month, day, shift, hour, piece).
2. Press **New** in Payroll › Payslips. Pick the employee and the company or place that pays.
3. Add a line per pay item, with the quantity. The rate comes from the [pay settings](../../payroll/pay-settings.md) in force on the document date, when the employee has one; otherwise type it.
4. Press **Calculate** for the insurance, tax and employer costs, or type them.
5. Save and post.

Result: the accounts move and the employee's balance shows what is owed.

Example, with invented amounts: salary 1,000, employee insurance 100, income tax 135, employer insurance 150. To pay: 765. Debit and credit are both 1,150.

Refused when:
- `NotConfiguredError`: the pay item is in another category than the kind of line holds, e.g. a salary on a deduction line.
- `NoScenarioError`: the pay item's category has no posting group.

### Calculate it

**Calculate** on a draft works out the lines that have a [formula](../../payroll/rates-and-formulas.md), with the rates in force on the document date. It appears once the company has a formula. Each calculated line shows **How it was worked out**.

- A line you typed or changed by hand stays, and its item is not calculated. To leave an item out, type it with the amount 0.
- Pressing it again works the calculated lines out anew.
- An item that comes to 0 gets no line.

Posting works them out once more. It is refused if the hours, a rate or a formula changed since: press **Calculate** again.

Refused when a rate, detail or pay item that a formula needs is missing: the message names it. It never counts as 0. Also refused on a payslip in a foreign currency.

API: `POST /documents/{id}/calculate`. Claude: `calculate_document`.

### Print it

Press **More › Print** on the payslip. It is in the company's language and shows:

- the company's name, logo and details;
- the month of the document date, and the employee with the details ticked [Show on the payslip](../../company/employees.md#choose-the-details-and-what-a-payslip-prints) that are filled in;
- the earnings, with quantity, rate and amount, and the gross pay;
- the deductions and their total;
- the **net to pay**, and the IBAN it goes to;
- the employer costs, apart, because they are not taken from the pay;
- the closing text of the [print template](../../system-settings/print-templates.md), if there is one.

A draft prints the employee's details as they are now. Posting keeps a copy with the payslip (`tbl_payslip_detail`), so a new IBAN or address never changes a payslip already posted. Its reversal prints the same details. A payslip posted before this was added prints none.

API: `GET /documents/{id}/pdf`

### Pay it

Make a [Wage payment](cash-desk.md) to the employee. The payslip and the payment meet on the employee's balance: see the staff ledger in Payroll. A payment does not name the payslip it pays.

### Correct it

Reverse the payslip whole and make a new one: see [reversing](../reversing.md).

## Not there yet

The work calendar, the monthly run for all employees and totals since January are not built yet.
