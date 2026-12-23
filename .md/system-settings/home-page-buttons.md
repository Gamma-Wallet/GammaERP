# Home page buttons

What the home page offers, per company: the panels of operations, their buttons, and the figures of "To do today".

**Where:** System settings › Home page buttons (`/config/home-tiles`, table `platform.tbl_home_tile`). **Who:** administrators only.

## Rows

| Row | How it is told |
|---|---|
| Panel | A name, and nothing to open. |
| Button | **Panel** says which panel it stands in. It opens a screen or a new document. |
| To-do figure | **What it counts** is filled in. |

## Columns

| Column | Meaning |
|---|---|
| Name | What it says. Empty on a button: the name of the screen or document type it opens. |
| Panel | The panel a button stands in. |
| Screen it opens | A menu item. A menu folder opens All menus. |
| New document it opens | With no screen: the type of the empty document it opens. With a screen: the button shows only where the company works with this type (the point of sale, repairs, production). |
| Document category | The category a new document is written in, when its type has several. On a report: the documents it opens on. |
| Partner category | The clients or suppliers the register opens on. |
| Opens filtered on | The screen's address after `?`, e.g. `posted=true`. |
| What it counts | See below. |
| Icon, Sort order | The icon (empty: the menu item's) and the order. |

The first eight buttons of a panel show; the rest are under **More**.

## What can be counted

| Value | Counts |
|---|---|
| ToApprove | Documents the user may approve |
| Drafts | Drafts of types that post, one figure per documents item of the user's menu |
| OverdueClients | Clients' open invoices past their due date, with the amount |
| DueSuppliers | Suppliers' open invoices due by today, with the amount |
| BankLines | Bank statement lines neither matched nor set aside |
| NotFiscalised | Receipts refused or without an answer, and posted documents never sent (Fiskalizimi; administrators only) |
| Renewals | Contracts that end within 60 days |

## Who sees what

Nothing is given here. A button that opens a screen follows the menu; one that opens a new document follows the document type's users. A list of documents shows to whoever was given one of its types. A panel with no button left is not shown.

## Actions

### Add, change or hide a button

Steps:
1. Press **Add**, or click a row.
2. Fill in the columns and press **Save**. To hide a button, open it and press **Switch off…**.

Result: the home page shows it from the next load.

Refused when:
- "A button stands in a panel: choose the panel it is under."
- "A button opens a screen or a new document: name the menu item or the document type."
- "A panel needs a name."
- "The home page can count ToApprove, Drafts, …"
- "A figure opens the screen that deals with it: name its menu item." Every figure but Drafts needs one.

API: `POST /config/home-tiles`, `DELETE /config/home-tiles/{id}`. Claude: `save_configuration_row` with the model `home-tiles`.

A company made before this gets the rows with the configuration update **2026-12-23-home-page-operations**; see [configuration-updates.md](configuration-updates.md). Buttons for document types the company does not have are left out.

## Related

- [Home and dashboard](../getting-started/home-and-dashboard.md)
- [menu.md](menu.md)
