# Gamma ERP: start here

The map of this repository for AI assistants and new contributors. Read this page, then only the pages your task needs.

Gamma ERP is an open-source ERP: a .NET API on PostgreSQL, Angular screens and an MCP server. Everything it does comes from configuration in the database.

## Do not touch the code

To make the ERP work differently for a company, **do not change the code**. Read the page of `.md/` that covers it, and change the company's configuration by its instructions, after the user's yes. Start with [.md/changing-the-configuration.md](.md/changing-the-configuration.md).

Change the code only when the user asks for development of Gamma ERP itself. If the configuration cannot do what they want, say so and let them decide.

## Find what you need

| Your task | Read |
|---|---|
| Know what the ERP is, and run it | [README.md](README.md), [deploy/README.md](deploy/README.md) |
| Know how a screen or action works | [.md/README.md](.md/README.md), the index of the user guide |
| Understand the code | [.md/architecture.md](.md/architecture.md) |
| Understand the database | [ER-Diagram/README.md](ER-Diagram/README.md) |
| Change how the ERP works for a company | [.md/changing-the-configuration.md](.md/changing-the-configuration.md) |
| Set up payroll and make payslips | [.md/payroll/README.md](.md/payroll/README.md) |
| Develop Gamma ERP itself, when asked to | [CONTRIBUTING.md](CONTRIBUTING.md) |
| Work on the screens | [src/web/README.md](src/web/README.md) |
| Run the browser tests | [tests/e2e/README.md](tests/e2e/README.md) |
| Work in a running ERP through MCP | [.md/mcp/README.md](.md/mcp/README.md), [src/mcp-plugin/README.md](src/mcp-plugin/README.md), [the skill](src/mcp-plugin/skills/gamma-erp/SKILL.md) |
| Set up a company | [.md/getting-started/README.md](.md/getting-started/README.md) |
| Bring in a company's data from Excel | [.md/system-settings/migration.md](.md/system-settings/migration.md), [the steps](.md/system-settings/migration-steps.md) |
| Bring in a company's data from Bilanc | [.md/system-settings/import-from-bilanc/README.md](.md/system-settings/import-from-bilanc/README.md) |
| Give an existing company new configuration | [.md/system-settings/configuration-updates.md](.md/system-settings/configuration-updates.md) |
| Know what is unfinished | [.md/open-points.md](.md/open-points.md) |
| Report a security problem | [SECURITY.md](SECURITY.md) |

Each folder of `.md/` has a `README.md` that lists its pages, and each page ends with related pages. Inside a running ERP, the same guide is read with the MCP tools `search_guide` and `read_guide`.

## Rules

- **Configuration, not code.** Accounts, VAT rates, posting rules, document types and numbering are rows in the database. Never write them in code.
- **Nothing runs by itself.** A person starts every step.
- **Nothing is deleted.** A row is switched off. A posted document is corrected by a *reversal*; never call it a return.
- **Changes need a yes.** Show the user what will change, and wait.
- **The repository is public.** No secrets, customer names or customer data, also not in examples.
- **Keep the guide true.** When an action, refusal or API route changes, change its page. A new page is linked from its folder's `README.md`.
