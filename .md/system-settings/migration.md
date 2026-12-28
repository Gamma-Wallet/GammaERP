# Migration

Bringing a company's lists in from Excel files, in the order they depend on each other. Each step exports what is here, gives an empty template, and imports a file. An import is checked first and saved only on Confirm: every row, or none.

**Where:** System settings › Migration. **Who:** the `migration` screen in your menu, on the server too.

The steps, their order and what each needs are configuration. See [Migration steps](migration-steps.md).

## How to read the screen

Each step sits under what it needs and opens once everything above it holds data.

| Column | Meaning |
|---|---|
| Step | Its number and name. |
| Needs | The steps it names. |
| Rows | What it holds now. |
| State | Waiting, Ready or Imported. |
| Last import | When, who, how many added and updated. |

When a step balances on an opening account, a line on top says where that account stands. It must end at zero.

## Actions

### Export what is here

Steps:

1. Press **Export** on the step.

Result: `<code>.xlsx`, in the template's columns, so a corrected export can be imported back. Nothing changes.

Refused when: `NotAllowedError: Migration is not in your menu.` (403), or "There is no such step."

API: `GET /migration/{code}/export`

### Get the template

Steps:

1. Press **Template** on the step.

Result: `<code>-template.xlsx`. The sheet **Data** has the columns. The sheet **Allowed values** says for each column whether it is required and what it takes, with the codes this company has.

API: `GET /migration/{code}/template`

### Import a file

Steps:

1. Fill in the sheet Data.
2. Press **Import** on the step. It stays off while the step is Waiting.
3. Choose the `.xlsx` file. It is checked at once and nothing is saved.
4. Read the answer: how many rows to add and to update, or the problems by Row, Column and Problem.
5. With problems, fix the file and start again. Without problems, press **Confirm**, or **Cancel**.

Result:

- A check and an import are one path: the rows go through the same saves as the screens, inside a transaction, and a check rolls it back. So a check finds what an import would.
- Confirm saves every row. With any error it saves none.
- Rows are matched by code: an existing row is updated, a new one is added. Each step's template says how.
- The run is kept in `tbl_migration_run`, and the step shows as Imported.
- An opening step posts a journal sheet, kept with the run. The answer says where the opening account stands after this file.

Refused when:

- `First fill in: <steps>.`
- "The file is too large." The limit is 10 MB.
- "The file is not an Excel workbook (.xlsx)."
- "The sheet is empty."
- "This column is not in the template."
- "This column appears twice."
- "This required column is missing."
- `A file holds at most 20000 rows.`
- "A formula is not read: paste the value."
- A row breaks a rule of its list: the row's message.

API: `POST /migration/{code}/import?confirm=false` to check, `confirm=true` to save, multipart, field `file`. `GET /migration` gives the steps, `GET /migration/opening` the opening account.

### Bring in the bills of the system used before

The step **Bills of the system used before** (`PAST_BILLS`) brings old sales and purchase invoices and their reversals in as history. A company made before 23 December 2026 gets the step from the configuration update **2026-12-23-past-bills**.

Steps:

1. Press **Template** on the step.
2. Write one row per line of a bill. The rows of one bill carry the same **Bill**, its key in the old system. Its number, date, partner, currency, reversed bill and fiscal codes go on its first row.
3. Import the file as any other. Keep to one file per year when there are many bills, the oldest year first: a reversal can name a bill that is already in.

Result:

- Each bill is a posted document of its type, with its own old number and date, its lines, VAT and totals. Lists and printing show it as any bill, with the fiscal codes and QR code it was given.
- It writes no accounting entries, no balances and no stock: the opening balances carry those, so nothing counts twice.
- It is never sent to the tax authority or as an e-invoice, and never counts as unpaid. What a client still owes comes from the opening balances.
- It is only read: it can't be changed, reversed or made into another document. Switching it off takes a wrong one out, and it can then be imported again.
- Reports made from documents include it: sales and purchase lines, document totals, the VAT registers and the VAT return of its period. The lines carry no cost, so a margin over that period is not known. Reports made from the books and the stock movements of a product do not include it.

The types offered are those that hold an open item, and the types that reverse them. Quantities of a reversal are above zero. A reversal whose original is not brought in leaves **Reverses** empty.

Refused when:

- `The bill <key> is already in, as <number>.`
- `The bill <key> reverses <key>, which is neither in the file nor already in.`
- "The rows of one bill say the same here, or leave it empty after the first."
- `NotConfiguredError: no line of <type> takes the product <code>.` Use the type whose lines take it, for example the services invoice.

### Bring in the payments of the system used before

The step **Payments of the system used before** (`PAST_PAYMENTS`) brings old cash desk and bank payments in as history, after the old bills. A company made before 28 December 2026 gets the step from the configuration update **2026-12-28-past-payments**.

One row per line of a payment. The rows of one payment carry the same **Payment**, its key in the old system. Its category (cash desk or bank), number, date, place and note go on its first row. Each row says what the line is on (**Kind** and **Code**: a client, supplier, account, staff member, bank or cash desk), its amount, and in **Covers** the key of the old bill it paid.

Result:

- Each payment is a posted document in the Cash desk or Bank list, with its old number and date.
- It writes no accounting entries and no balances: the opening balances carry those, so nothing counts twice.
- It is only read, and it is not offered when a bank statement is matched.
- The client and supplier ledger shows the old bills as paid or not, with the payments that covered them.

An amount below zero takes from the payment, as a reversed bill does. A settlement that moved no money leaves **Place** empty.

Refused when:

- `The payment <key> is already in, as <number>.`
- `The old bill <key> is not in. Bring the bills in first.`
- "The rows of one payment say the same here, or leave it empty after the first."

## Importing from a list's own screen

The same Export, Template and Import show on these screens, for those with Migration in their menu:

| Screen | Step |
|---|---|
| Accounting setup › Chart of accounts | `CHART` |
| Accounting setup › Posting scenarios | `POSTING_GROUPS` |
| Accounting setup › VAT groups | `VAT_GROUPS` |
| Accounting setup › VAT return boxes | `VAT_RETURN_BOXES` |
| Accounting setup › VAT return box rules | `VAT_RETURN_BOX_RULES` |
| System settings › Document types | `DOCUMENT_CATEGORIES`, `DOCUMENT_TYPES` |

## Related

- [Import from Bilanc](import-from-bilanc/README.md)
- [Migration steps](migration-steps.md)
- [Document types](document-types.md)
- [Create a company](../getting-started/create-a-company.md)
