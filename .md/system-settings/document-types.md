# Document types

The configuration of each kind of document: whether it posts, its reversal, who may use it, its sides, its lines, its VAT groups, its payment methods and its properties. Everything on this screen is the company's configuration rows.

**Where:** System settings › Document types. **Who:** anyone with it in their menu reads. Only an administrator changes anything: the fields stay off for others.

On the left are the types by document category. A type sits in the first category it is in. Those in none show under Other. Types under another type (journal types of a sheet) do not show.

Choose a type, then a tab:

| Tab | Page |
|---|---|
| General, Users, Properties | This page |
| From / To | [Document type sides](document-type-sides.md) |
| Transaction types, VAT groups, Payment methods | [Document type transactions](document-type-transactions.md) |

## Actions

### Add a document type or category

The screen has no New button. A new type starts in a file and is finished here.

Steps:

1. On top, under Document categories or Document types, press **Export** or **Template**.
2. Fill in Code, Name, Parent, Category, First number, Last number, Posting books nothing, Partial reversal, Reversal, Reverses, Reverses parent.
3. Press **Import**, then **Confirm**. See [Migration](migration.md).
4. Choose the new type and fill in its tabs.

Result: the type exists. The buttons show for those with Migration in their menu.

API: `POST /migration/DOCUMENT_TYPES/import`, `POST /migration/DOCUMENT_CATEGORIES/import`. Also `GET /documents/types`, `POST /documents/types`, `GET /documents/categories`, `POST /documents/categories`. The two saves need the Document types screen in your menu, checked on the server (`NotAllowedError: this screen is not in your menu.`); administrators pass. Reading stays open.

### Set the General tab

Steps:

1. Choose the type. Stay on **General**.
2. Tick what applies:

| Tick | Column | Meaning |
|---|---|---|
| Posting books nothing (offers, contracts, orders) | `NeverPosted` | Posting writes no entry, moves no stock and opens no invoice; it only makes the document final. An invoice (a type that holds an open item) is made from it only once posted. A point of sale's order type is not posted at all. |
| A reversal may take part of the lines | `AllowsPartialReversal` | A reversal may take some lines, or less than their quantity. |
| Its lines go to the production point display | `SendsToProduction` | With **Production document made** (`ProductionDocumentTypeId`): the document made when a production point says a line was produced. |
| A line from a produced order takes the product itself | `SellsProducedProduct` | The line takes the product, not its recipe's ingredients. |
| Its orders are listed on the Production screen, to be produced | `ProducedOnProductionScreen` | The type is offered under **Order type** on Production → Orders to produce. The starter packs tick it for Sales order. |
| A new repair job opens this type | `StartsRepair` | Used by the repair board. |
| Can be marked accepted or refused by the client | `CanBeAccepted` | A person can mark its documents. |
| This type is a reversal | `IsReversal` | With **It reverses** (`ReversedDocumentTypeId`): the one type it reverses. |
| An invoice: it stays open until a payment covers it | `HoldsOpenItem` | Its posted documents are open items until a payment covers them. See [Payments and open invoices](../documents/payments-and-open-invoices.md). |
| A payment: its lines name the invoices they cover | `PaysOpenItems` | Its lines name the open documents they cover, by hand. |
| A contract billed by a plan | `BillsByPlan` | Its documents carry a billing plan. See [Billing plan](../contracts/billing-plan.md). |
| Over the limit of its writer it waits for approval | `NeedsApproval` | A document over its writer's approval limit waits. See [Approvals](../documents/approvals.md). |
| Its posted documents sell the fixed assets on their lines | `SellsAssets` | Posting marks the fixed assets on its lines sold. See [Selling an asset](../fixed-assets/selling-an-asset.md). |
| Posts to this chart only | `ChartCategoryId` | Its documents post to that chart only, unmapped (a group adjustment journal). Empty: the statutory chart, mapped to the others. See [Documents that post to one chart only](../accounting/chart-only-documents.md). |

3. Press **Save**. All the boxes are saved together.

Result: `tbl_document_type` changes, and the old row stays as a history copy.

The lists of types on this tab (**It reverses**, **Production document made**) offer every type but the one open, types under another type (journal types of a sheet) too.

A reversal type's documents are made only by reversing a posted document of the type it reverses. A type no reversal type reverses can't be reversed until one is set.

Refused when:

- `NotAllowedError: only an administrator changes the configuration.`
- "There is no such document type."
- "The type it reverses is not a type of the same company."
- `NotConfiguredError: the database refuses it (ux_document_type_reversed).` Two active reversal types can't reverse the same type.
- `NotConfiguredError: the database refuses it (ck_document_type_reversal).` A reversal type must name its type, and any other type must name none.

API: `GET /documents/types/{id}/settings`, `PUT /documents/types/{id}/settings`

### Set the Users tab

Only the users and roles chosen here see the type in their menu and lists, and may write its documents.

Steps:

1. Open **Users**.
2. Choose Users and Roles.
3. Press **Save**.

Result: the type is given to exactly these. A new type shows in their menu with no menu change, under its category's item. An administrator always has every type.

Refused when: "Only an administrator gives document types to users." (403), or "The document type does not exist."

API: `GET /documents/types/{id}/users`, `PUT /documents/types/{id}/users` with `userIds` and `roleIds`. `GET /documents/types/allowed?category=` gives the signed-in user's types.

### Set the Properties tab

The type's own fields, filled on each document of the type in the document editor: a delivery address, a delivery date, a contract number. They work like the properties of a register's type ([Add a property to a type](types-and-categories.md#add-a-property-to-a-type)): the same eleven kinds, each with its own control (a text box for text, a number box for a number, a date picker for a date, a drop-down for a list…), required or not, with choices and fields that show for a choice.

They are **not printed** on the document's PDF and **not asked at the point of sale**: they show in the document editor only, on the **Properties** tab of the header card (next to **Header**; the tab shows only when the type has properties). Saving with a required one empty opens that tab and marks the field.

1. Choose the type and open **Properties**. The table lists its properties: name, kind, code and whether required. "This type has no properties." when there are none.
2. Click **Edit the properties** (administrators only). The type's properties open in the type editor, without the type's other settings, which are this screen's other tabs.
3. Add, change or remove properties, or copy them from another document type (**Copy from a type…**), then **Save**.

Result: the editor's property card shows the fields on every document of the type, new and draft. A required property must be filled before the document saves. Values are saved per document (`tbl_document_info`).

Refused when: the errors of [Add a property to a type](types-and-categories.md#add-a-property-to-a-type); without the Document types screen: `NotAllowedError: this screen is not in your menu.`

API: `POST /documents/types` with `properties`; `POST /documents/types/{id}/properties/copy` with `fromTypeId` and optional `propertyIds`.

Through Claude: `save_register_type` and `copy_type_properties` with `register: documents`; `document_types` lists a type's properties; `save_draft_document` fills them with `properties` (property code → value) and `get_document` returns them under `values`.

### Codes

A type's code is the start of its documents' numbers (FSHM1, FSHM2…) and shows in the document numbers; the menus, the type filter on the list and the search (Ctrl K) show the type's name only, though typing a code in the search still finds its type. Every country's starter pack gives the codes in the country's language, built one way: a code of its own for each plain type (Italy: PAG for a payment), the journal mark after it for its journal (PAGJ; Η in Greek, Н in Macedonian, Ж in Bulgarian), the language's reversal letter before it (SPAG) and its recurring letter after it (PAGR), so a code says what it is. The letters come from the words each language uses (Italian storno and ricorrente, German Storno and wiederkehrend…). Albania: the point-of-sale receipt is FPOS, its reversal FSPOS and the point-of-sale order PPOS.

Until 2026-12-22 many countries had English codes (INV, PINV, PAY…), and North Macedonia Albanian ones for opening stock. The configuration update `2026-12-22-local-document-codes` (System settings › Configuration updates) changes them in an existing company; a code the company changed by hand is left as it is. A renamed code numbers the documents made after it; those already made keep their numbers. The pack scripts: `tools/starter-packs/base_local_codes.py`.

### Numbering

A type's codes come from its First number and Last number, in the file above. The next number is changed in the Migration step Next document numbers (`NUMBERS`).

## Related

- [Document type sides](document-type-sides.md)
- [Document type transactions](document-type-transactions.md)
- [Document flows](document-flows.md)
- [Migration](migration.md)
- [Reversing](../documents/reversing.md)
