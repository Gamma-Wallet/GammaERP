# Employees

The company's staff as a register. An employee is not a user: a user signs in, an employee is a person the books and jobs name. What they are paid is under [Payroll](../payroll/README.md).

**Where:** Company › Employees. **Who:** read and Write on the category of `tbl_employee`. See [Rights](../users-and-rights/rights.md). The screen and its generic actions are in [Register rows](register-rows.md).

From the starter pack:

| | Rows |
|---|---|
| Categories | Finance, Staff |
| Types | Administrator, Financier, Warehouse keeper, Driver, Worker |

Every type has these properties, none of them required:

| Property | Code | On the payslip |
|---|---|---|
| Job title | `JOB_TITLE` | Yes |
| Personal number | `PERSONAL_NUMBER` | Yes |
| Social insurance number | `SOCIAL_INSURANCE_NUMBER` | Yes |
| Personal tax number | `PERSONAL_TAX_NUMBER` | Yes |
| Address | `HOME_ADDRESS` | Yes |
| Employed since | `EMPLOYED_SINCE` | Yes |
| Bank | `BANK_NAME` | Yes |
| IBAN | `IBAN` | Yes, beside the net to pay |
| BIC | `BIC` | No |

Companies made before 28 December 2026 get them with the [configuration update](../system-settings/configuration-updates.md) `2026-12-28-staff-details`.

**Who sees them:** administrators, whoever may write the employee's category, and whoever has the Employees screen in their menu. Others who only pick staff, such as a cashier, get the name and code without the details.

## Actions

### Add an employee

Steps:

1. Choose a category and press **New**.
2. Choose the Type and fill in the Name.
3. Press **Save**.

Result: the employee can now be picked:

- as a technician on a repair job;
- on a staff line (the transaction type Staff) of a document;
- as a Warehouse's Authorised person;
- in the Staff ledger report.

Refused when: as in [Register rows](register-rows.md).

API: `POST /employees`

### Change or switch off an employee

See [Register rows](register-rows.md).

API: `POST /employees`, `DELETE /employees/{id}`

### Choose the details, and what a payslip prints

Who: whoever has System settings › Types and categories › Employees in their menu.

Steps:

1. Open System settings › Types and categories › Employees and open the type, e.g. Worker.
2. Press **Property** to add a detail, or change one. See [Add a property to a type](../system-settings/types-and-categories.md#add-a-property-to-a-type).
3. Tick **Show on the payslip** for each one the payslip must print.
4. Press **Save**. Do the same for the other types: each type has its own properties.

A photo, a location and a lookup can't be printed, so they have no tick. IBAN and BIC are used by the ERP: they can be renamed and unticked, but not removed.

Claude: `register_setup` shows `shownOnPayslip`; `save_register_type` sets it; `save_register_row` fills in an employee's details by code.

### Read an employee's ledger

The report Staff ledger, under Reports › Financial.

Who: the report `staff-ledger` in your menu.

API: `GET /employees/{id}/ledger?from=&to=`

### Bring in staff from a file

The Migration step Staff, kind Elements. See [Migration](../system-settings/migration.md).

## Employees and users

Employees (the staff register) and users (who sign in) are separate and stay separate: the founder decided on 2026-11-03 not to link them. Where a person works when they sign in comes from the user's cost centres (Users and rights). The table `tbl_inter_employee_cost_center` exists but has no screen and nothing reads it.

## Related

- [Register rows](register-rows.md)
- [Types and categories](../system-settings/types-and-categories.md)
- [Roles](../users-and-rights/roles.md): the role Technician.

