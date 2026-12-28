# Changing the configuration (for AI assistants)

**Do not touch the code.** When someone wants Gamma ERP to work differently for a company, read this guide and change the company's configuration by its instructions. This holds for every AI assistant, in the repository or connected to a running ERP.

Accounts, VAT rates, posting groups, document types, numbering, pay items, menus, rights and print templates are rows in the database. A company changes them on its screens or through Claude's tools, without a new version of the program.

## Steps

1. **Find the page.** Use the table below, the [index](README.md), or `search_guide` and `read_guide` in a running ERP.
2. **Read what is there now.** Look at the current rows, on the screen or with `read_configuration`, `register_setup` or `document_types`. Do not guess names, codes or accounts.
3. **Check for an update.** The country's pack may already have the change: see [configuration updates](system-settings/configuration-updates.md).
4. **Show the change** to the user, old value and new, and wait for a clear yes.
5. **Make it** the way the page says: on its screen, or with the tool, passing `confirm=true` only after the yes.
6. **Read it back,** and try it on a draft document before anything is posted.

## Where to look

| The user wants to change | Read | Claude's tools |
|---|---|---|
| Which account something posts to | [posting scenarios](accounting/posting-scenarios.md), [scenario lines](accounting/scenario-lines.md) | `read_configuration`, `save_configuration_row` |
| VAT groups or the VAT return | [VAT groups](accounting/vat-groups.md), [VAT return boxes](accounting/vat-return-boxes.md) | the same |
| Lines of the balance sheet or profit and loss | [statement lines](accounting/statement-lines.md) | the same |
| What a document type does, or who uses it | [document types](system-settings/document-types.md), [document flows](system-settings/document-flows.md) | the same, and `document_types` |
| Pay items and payslips | [payroll](payroll/README.md) | `save_register_row`, `register_setup` |
| Staff details, and what a payslip prints | [employees](company/employees.md) | `save_register_type`, `save_register_row` |
| Insurance rates, tax bands and payslip formulas | [rates and formulas](payroll/rates-and-formulas.md) | `calculation_setup`, `save_calculation_rate`, `save_calculation_formula`, `try_calculation` |
| What an employee is paid | [pay settings](payroll/pay-settings.md) | `pay_settings`, `set_pay_settings` |
| Types, categories and properties of a register | [types and categories](system-settings/types-and-categories.md) | `register_setup`, `save_register_type`, `save_register_category` |
| The menu | [menu](system-settings/menu.md) | `save_configuration_row` |
| Who sees and does what | [rights](users-and-rights/rights.md), [menu access](users-and-rights/menu-access.md) | `role_access`, `set_role_access` |
| Something the country's pack changed later | [configuration updates](system-settings/configuration-updates.md) | `pack_updates`, `apply_pack_update` |
| Any other configuration list | [configuration screens](system-settings/configuration-screens.md) | `read_configuration`, `save_configuration_row` |

## Never

- Change C#, TypeScript, Python, a migration or a starter pack file to give one company what it asked for.
- Write to the database with SQL. The screens and tools check the rights and keep the history.
- Change a posted document. Correct it with a [reversal](documents/reversing.md).
- Work around a refusal. Tell the user the reason.

## If the configuration cannot do it

Say so, and name what is missing. Do not start on the code. The code changes only when the user asks for development of Gamma ERP itself: then follow [CONTRIBUTING.md](../CONTRIBUTING.md).

## Related

- [Gamma ERP with Claude](mcp/README.md)
- [Configuration screens](system-settings/configuration-screens.md)
