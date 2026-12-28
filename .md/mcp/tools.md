# MCP tools

Every tool of the Gamma ERP MCP server. Each one does what its screen does, through the same service, and checks the same right:
- the menu screen or report, refused with "this screen is not in your menu.";
- administrator only, where the screen is.

The services check the rest: categories, document types, approval limits, places. A refusal reaches Claude in the ERP's own words.

Each tool carries its rule as an attribute (`[Screen]`, `[Report]`, `[Administrator]`, `[ServiceChecks]`, `[ChecksInside]`, `[AnyUser]`), the same rule its web route has. The call filter (`McpRights.cs`) applies it before the tool runs and answers `rights: …`; a screen or report tool called before a workplace is chosen answers "Choose where to work first: list_workplaces, then choose_workplace." The server does not start if a tool has no rule. See [Architecture](../architecture.md) › Access.

**Where:** the server at `/mcp`. Code: `src/backend/Gamma.Erp.Api/Mcp/Tools/`, `GuideTools.cs`. **Who:** the signed-in user, with their rights.

Every **changing** tool takes `confirm`, always as a required argument: a tool that also reads (an `action` such as `read`, `list`, `check`) is called with `confirm=false` for the read. Without `confirm=true` it changes nothing and answers "Not done: show the user … and call again with confirm=true after their explicit yes." Posting and reversing are marked as final (destructive) to Claude.

**Every call is checked against the tool's own arguments before it runs**, at the top and inside nested objects (`McpArgumentCheck.cs`). An argument the tool does not take is refused with the list of the ones it does ("Unknown argument 'query': this tool takes …"); a required one that is missing is named; a changing tool called without `confirm` gives the same answer as `confirm=false`. Nothing is dropped without a word: a wrong key used to be ignored (`query` for `search` listed everything, `day` for `date` saved a rate on 0001-01-01). An exchange rate without its date is refused by the service as well.

Lists come in pages of 25 by default, 100 at most.

## Where you work and the guide

| Tool | Does | Changes |
|---|---|---|
| `list_workplaces` | Who is signed in, whether an administrator, and the places they may work at, marking the chosen one | no |
| `choose_workplace` | Chooses the place to work at, for this sign-in only (each Claude sign-in and each personal token keeps its own); refused for a place that isn't the user's | no (the choice only) |
| `search_guide` | Searches this user guide; the best pages with an excerpt | no |
| `read_guide` | One guide page by its path; `README.md` is the index | no |

## Finding things

| Tool | Does | Right |
|---|---|---|
| `find_partners`, `find_products`, `find_accounts`, `find_cost_centers`, `find_opportunities` | Search by code or name through the register's own lookup; id, code, name, type, categories (opportunities also client, stage, amount, currency, expected close) | the register's rights |
| `document_types` | The categories and the document types the user may write; with a category or type, each type's form: sides, line kinds and their fields, payment methods, VAT groups, currencies, properties | document type rights |

## Documents

| Tool | Does | Changes |
|---|---|---|
| `list_documents` | One category's documents, newest first: type, posting period, posted or draft, search; totals in LCU | no |
| `document_history` | Who changed what on a document, version by version: the header's dates, number, sides and payment method, and each line's item, quantity, unit, price, discount and whether it is still on | no |
| `find_documents` | Documents by number, partner or external number across every category the user may see, newest first (at most 20); `mine` gives the user's last documents | no |
| `get_document` | Header (with the type's property values by code, `values`), lines, totals, the documents it came from and those made from it; on a posted one, what is left to reverse per line; on a sheet, its rows (account, place, debit, credit, description) with the sheet's debit and credit totals | no |
| `next_documents` | What the document can make (its flows), with the refusal reasons, and what was already made | no |
| `save_draft_document` | Makes a draft or changes one: type, dates, sides, lines. A line's unit, price, VAT group and kind are proposed as in the editor when left out. On a payment or receipt, `invoiceNumber` names the invoice a line pays (the Invoice number column) | yes |
| `make_next_document` | Makes the next document from a flow, as **Generate** | yes |
| `calculate_document` | Works out the insurance, tax and other calculated lines of a draft payslip and saves the draft | yes |
| `post_document` | Posts a draft: final; books what its type books | yes, final |
| `reverse_document` | Reverses a posted document, whole or by line quantities, on a date | yes, final |
| `save_journal_sheet` | Makes or changes a draft journal sheet (general, recurring, any type whose rows are journals), as the sheet's grid does: each row one journal under the sheet, with its row type, kind of line, account (or partner, product), debit or credit, place and description. On a change, row n changes the sheet's row n, as in the grid; rows past the given ones are switched off. Debit = credit is checked over the whole sheet when it is posted with `post_document` | yes |
| `repeat_document` | Does a document or sheet again on another day, as **Repeat**: a copy dated that day, linked to the original; posted at once only with `post=true`. Started by a person each time | yes, final when posted |

Not covered: serial numbers on a reversal (whole or by quantity only); on a sheet, Payment and Receipt rows that name the invoices they cover (use the Payment and Receipt documents, or the sheet screen).

## Reports

`trial_balance`, `balance_sheet`, `profit_and_loss`, `account_ledger`, `open_items`, `stock`, `sales_lines`, `vat_return`, `forecast`, `dashboard`, `home`. Each needs its report in the user's menu, as on the screens.
- `home` gives what waits today and the operations the user can do, by panel, cut to their own menu and document types.
- `trial_balance` leaves out rows that are all zero. `company` (code, name or id) shows one company's entries only, e.g. one member's on the group's chart.
- `open_items` gives each invoice's open amount in the company's currency (`open`) and in its own currency (`currency`, `openInCurrency`). A payment line's `invoiceNumber` must cover `openInCurrency`; posting books the exchange gain or loss, which `get_document` shows on the line (`paidInInvoiceCurrency`, `exchangeGain`, `exchangeLoss`).
- `vat_return` without categories gives the configured return form; with output and input categories, the return by category.

## CRM, currencies, configuration, skins

| Tool | Does | Changes |
|---|---|---|
| `pipeline` | The board: stages and cards | no |
| `move_opportunity` | Moves an opportunity to a stage (by name or id); a lost stage needs the reason | yes |
| `list_currencies`, `exchange_rates` | The company's currencies; a currency's rates in a period | no |
| `exchange_rate_on` | The rate a document of a day takes (the latest on or before it) | no |
| `set_exchange_rates` | Saves one or many rates (currency, day, rate: one unit in the company's own currency) in one transaction: all or none | yes |
| `pay_settings` | What each employee is paid per pay item on a day, or one employee's contract with its whole history. Needs the Pay settings screen | no |
| `set_pay_settings` | Saves settings that start on one day, all or none; a setting without a rate stops the item from that day | yes |
| `remove_pay_setting` | Takes out one setting entered by mistake; the one before it is in force again | yes |
| `calculation_setup` | The rates, tax bands and formulas that work out a payslip, with their history, and the codes a formula can name. Needs the Rates and formulas screen | no |
| `save_calculation_rate` | Saves a rate from a day on: one value or bands | yes |
| `save_calculation_formula` | Saves how a pay item is worked out from a day on, for everyone or one type of employee; without a formula it stops | yes |
| `remove_calculation_row` | Takes out a rate or formula entered by mistake | yes |
| `try_calculation` | Works out typed earnings and shows every step; can try a formula before it is saved | no |
| `revalue_currency_preview` | The open invoices in another currency on a day: open in currency, rate, carried, value at the rate, difference; and the document type that posts it | no |
| `revalue_currency_make_draft` | Makes the draft Revaluation sheet of a day (one row per invoice whose value changed); post it with `post_document` | yes |
| `remap_preview` | Re-map a period: per account of a chart, what today's mapping of the period's statutory entries gives, what the chart holds from mapping and earlier re-maps, and the difference; accounts not mapped or mapped twice; the chart's group adjustment journals | no |
| `remap_make_draft` | Makes the draft re-map: one sheet of the chart's group adjustment journal with one row per account that differs; post it with `post_document` | yes |
| `payment_run_preview` | The open supplier invoices due by a day (all or some suppliers), with the supplier's IBAN and BIC | no |
| `payment_run_make_draft` | Draft payments of the invoices given, one per supplier, from a bank account on a day; post them with `post_document` | yes |
| `sepa_file` | The SEPA credit transfer file (pain.001.001.09) of posted or approved payments, as text; euro only, every supplier with an IBAN | no |
| `read_configuration` | The configuration models, or a model's rows with filters and its columns; needs that configuration screen | no |
| `configuration_choices` | What a link column of a model can point at (id, code, name), as the screen offers it; e.g. `scenario-lines` › `chartCategoryId` lists the company's charts and its group's (▲); needs that configuration screen | no |
| `open_banking_status` | The company's open banking provider: provider, environment, application id, return address, days, whether a key is set (fingerprint) and readable. Never the key (set only on the screen) | no |
| `bank_accounts` | The company's bank accounts with IBAN, holder and connection; with a country, the banks the provider reaches there | no |
| `set_bank_account_iban` | A bank account's IBAN, BIC and holder by hand | yes |
| `connect_bank_account` | Starts connecting an account: returns the link the user opens to sign in at the bank (Claude never signs in) | yes |
| `fetch_bank_statement` | A connected account's booked lines into a new statement, with the bank's and the ledger's balance | yes |
| `pick_bank_account` | Which of the accounts a bank gave this connection reads | yes |
| `disconnect_bank_account` | Ends the connection; fetched statements stay | yes |
| `bank_ledger_balance` | The account's balance in the books up to a day | no |
| `save_configuration_row` | Saves a configuration row, e.g. payment methods by cost centre, the places a document type takes (`document-type-places`), point-of-sale settings, closed periods; administrators | yes |
| `switch_off_configuration_row` | Switches a configuration row off (kept as history); administrators | yes |
| `list_skins`, `use_skin` | The company's skins; puts one in use; administrators | `use_skin` yes |

## Setting up a company (administrators)

| Tool | Does |
|---|---|
| `add_company_to_group` | A new company in the group, from its country's pack (as **New company**); refused for a single company with no group |
| `set_company_details` | The company's properties by their codes (TRADE_NAME, TAX_NUMBER, ADDRESS, PHONE, EMAIL…); an unknown code is refused with the list of the company type's properties |
| `add_cost_center` | A warehouse, cash desk, bank, point of sale, or a place under one (a till, a table): type, parent, name, category, property values |
| `add_user` | A user with user name, e-mail, places, roles and a first password, which they must change at their first sign-in; all in one transaction. The answer reminds Claude that the administrator passes the sign-in name and first password on themselves |
| `set_user_access` | Replaces a user's places and/or roles |

All five are changing tools. Opening balances and stock still come in on the Migration screen, which needs a file. A new organisation is made only on the server (`create-company`).

## Registers: clients, suppliers, products, accounts, units, places

| Tool | Does | Changes |
|---|---|---|
| `register_setup` | A register's categories, its types with their categories and properties (code, kind, required, choices); for products also the VAT groups and units there are, and a type's units | no |
| `save_register_row` | Adds or changes a row of a register as its screen does: a partner (client or supplier), product or service, account, unit or cost centre. Type, categories, name (in a language), code, parent, description, property values by code; partners also payment days; products the default VAT group, composite, and their units in order (the first the default). On a change only what is given changes | yes |
| `switch_off_register_row` | Switches a row off, as the screen's delete; refused while active rows sit under it, and for the general client | yes |
| `save_register_category` | Adds or changes a register's category (holds rows or only groups); needs the register's **Set up** screen | yes |
| `get_register_row` | One row in full: type, categories, values by code, who may see it, payment days, VAT group, units, an opportunity's fields; with `history`, its earlier versions | no |
| `copy_type_properties` | Copies properties (with their choices) from another type of the register | yes |
| `save_register_type` | Adds or changes a register's type: name, code, parent type, categories, folder, properties (given ones added or changed by code or name, the others kept), code range; product types also VAT group, lots, serials, fixed asset, units; cost-centre types bank statements, production point. Needs **Set up** (a product type's units: an administrator) | yes |

The registers are `partners`, `products`, `accounts`, `units`, `cost-centres`, `employees` and `opportunities` (with their client, stage, amount, currency and close date). For categories and types only: `documents` (document types), `transactions` (line types) and `users` (roles are its categories). Rows go through the register's own service, so the user's write right on the category is checked. A Lookup property is added on the Set up screen. A Lookup value may be given by the code (or the exact English name) of the row it picks; an id must be an active row of the property's scope (its table, type and category), for the screens too. A property code that several properties share is refused with their ids and names: give the id. The packs give every company property its own code since 2026-12-22; a company made earlier shares NEGATIVE_STOCK across three properties until it applies the update.

## Production, stock and the till

| Tool | Does | Changes |
|---|---|---|
| `calculate_production` | What making (or taking apart) a quantity of a product takes by its recipe, with what the place holds; needs **Production** | no |
| `produce` | A Production document by the recipe (or the ingredients given), or from what is left of a customer order; with `disassemble=true` a Disassembly. Posted at once: final, and not reversed. Needs **Production** | yes, final |
| `convert_stock` | A Unit split: stock of a product from one unit into another, at the same value. Posted at once. Needs **Stock convert** | yes, final |
| `pos_shift` | A point of sale's shift: `current`, `open` (cash in the drawer), `close` (cash counted; expected cash and difference shown then; final), `list` (needs **POS shifts**). Needs **POS** | open and close |
| `pos_shift_detail` | One shift's summary by id. Needs **POS** | no |
| `point_of_sale_of` | The point of sale a place works as (a till: its shop) | no |
| `lots_held` | The lots a place holds of a product (or the products tracked by lots) | no |
| `unpaid_pos_bills` | A point of sale's open bills and its settings (bill and payment types, cash desk, walk-in client, method, what is missing); needs **POS** | no |
| `pay_pos_bills` | Pays named bills, a table's or all, one money document per client, posted at once; `amount` pays a part of one bill (split bills); needs **POS** | yes, final |

A counter sale is a bill of the point of sale's bill type: write it with `save_draft_document` and post it, then pay it with `pay_pos_bills`.

## Who sees what (administrators)

| Tool | Does | Changes |
|---|---|---|
| `role_access` | A role's or a user's menu (every node the company offers, with given) and rights per entity and category | no |
| `set_role_access` | Sets the menu nodes held and/or the rights (read all, read own, write, forward) of a role or a user; each list is the whole list | yes |

## Around documents

| Tool | Does | Changes |
|---|---|---|
| `switch_off_document` | Switches off a draft, or a posted offer, contract or order (it booked nothing), with the documents under it; refused for a posted document that booked something, when documents were made from it, or while another user edits it | yes |
| `hold_document` | `holder`, `hold` or `release`: the editor's hold, so no one else changes it meanwhile | the hold only |
| `email_document` | Sends the document's PDF by e-mail through the company's mail server | yes |
| `set_document_type_users` | Gives a document type to users and roles (the whole lists); administrators | yes |
| `approvals`, `approve_document` | The documents waiting for approval; approves one within the user's limit. Needs **Approvals** | `approve_document` yes |
| `contract_billing` | `due` (needs **Invoice run**), `renewals` (needs **Renewals**), a contract's `plan` | no |
| `run_contract_billing` | `run` the invoice run up to a day (draft invoices, posted afterwards with `post_document`), `renew` a contract to a new end date, set a contract's billing `plan` | yes |
| `year_closing` | `check` a fiscal year, or `close` it (final). Needs **Year closing** | close |
| `save_currency` | Adds, changes or switches off a currency; administrators with **Currencies** | yes |

## Assets, lots, bank statements, repairs

| Tool | Does | Changes |
|---|---|---|
| `depreciation` | Books, fixed-asset products, a book's assets, a run calculated (nothing saved), runs, a run's lines, an asset's history. Needs **Depreciation** | no |
| `run_depreciation` | `register` an asset, `run` a book on a date, make its `journal` (posted when the book posts), `undo` the latest run, `dispose` an asset value | yes |
| `lots_and_serials` | Lots (list, stock) and serial numbers (list, stock, moves). Needs **Lots** / **Serials** | no |
| `assign_lots_serials` | Gives stock held at a place a lot (number, expiry, quantity) or serial numbers | yes |
| `bank_statements` | The imported statements, a statement's lines, a line's matches and new-document types. Needs **Bank statements** | no |
| `decide_statement_line` | `match` a line to a document, `ignore` it, `clear` the decision, or `remove` a statement | yes |
| `repairs`, `repair` | The repairs board; `new`, `move`, `technician`, `offer`, `bill`, `decide`. Needs **Repairs** | `repair` yes |
| `repair_bill_diagnosis` | A draft invoice for the diagnosis service of a refused repair (Point-of-sale settings › Diagnosis service) | yes |

## Front of house: hotel, cinema, restaurant, kitchen

| Tool | Does | Changes |
|---|---|---|
| `stays` | A hotel's stays between two days: room, guest, days, price, checked in, checked out | no |
| `stay` | `book` a room, `check-in`, `extend`, `check-out` (posts the bill for the nights: final), `cancel`. Works on real dates: a check-out bills today | yes |
| `shows` | A cinema's or theatre's shows from a day on, or a show's taken seats | no |
| `book_seats` | `book` seats at a show (one posted bill, final) or `cancel` a booking by its bill (reversed whole) | yes, final |
| `pos_orders`, `bill_pos_orders` | Waiters' open orders (`items=true`: the order lines still to bill); `bill` them (one posted bill; `items` bills only those lines and quantities: a split by items) or `cancel` one | `bill_pos_orders` yes |
| `production_display`, `mark_produced` | Production points and their boards; mark order lines made (posts the production) or undo | `mark_produced` yes |
| `pos_info` | A point of sale's settings, places, current menus, barcodes, payment methods | no |

Shows are configuration rows (`save_configuration_row`, model `pos-shows`). Each needs the POS screen (the display: Production display).

## More reports

`report` with a name: `ageing`, `vat-register`, `document-totals`, `contracts`, `item-tracking`, `purchase-prices`, `partner-ledger`, `partner-statistics`, `partner-ranking`, `cost-center-ledger`, `cost-center-balance`, `staff-ledger`, `opportunity-documents`, `unbalanced-scenarios`, `vat-return-form`. Each needs its report in the menu.

## Users, access and the account

| Tool | Does | Changes |
|---|---|---|
| `user_sign_in` | A user's sign-in name, e-mail, a new first password, places (administrators) | yes |
| `my_account` | The signed-in user's rights, menu, screen language, own password | language, password |
| `tokens` | Personal tokens: list, make (value shown once; `days`, default 90, 0 for no end date), revoke; an administrator lists or revokes another user's | make, revoke |
| `audit` | User activity: users, sign-ins, activity per table, a table's rows, one row's change | no |
| `schema_status` | Whether the database matches this version of the code: what is missing, different, or only in the database (administrators) | no |
| `database_migrations` | The database migrations applied and missing, whether the ERP is limited until they run, and whether this server allows `apply_migrations` (administrators) | no |
| `apply_migrations` | Backs the database up, runs the missing migrations, checks the schema; only where the server sets `MCP_MIGRATIONS=true` (administrators) | yes |
| `pack_updates` | The updates of the company's pack and when each was applied; with a name, what applying it would do row by row (administrators) | no |
| `apply_pack_update` | Applies one update: adds, changes and switches off configuration rows, all or nothing, once per company (administrators) | yes |

## Set-up, documents, files

| Tool | Does | Changes |
|---|---|---|
| `save_skin` | The skin in use, a skin's file, upload, back to built-in, switch off (administrators) | yes |
| `group_setup` | Starter-pack lists, a group's own books, linking the group's companies as partners, the statutory chart | yes |
| `document_type_settings` | A document type's General settings (including `ChartCategoryId`, the one chart it posts to) and users; set only the ones given (administrators) | yes |
| `make_group_journal` | Makes a group adjustment journal: a copy of a journal sheet type and one of its journals posting to the group chart only, with a line kind for that chart's accounts; the journal is needed when the sheet has several (administrators) | yes |
| `document_details` | Posting preview, history, neighbours, what is left to reverse, a sheet's journals, flows, documents made, the PDF (base64), a line's proposal | no |
| `release_all_documents` | Lets go of every document the user holds | the holds |
| `files` | The file store: list, info, read (base64), upload (base64), remove | upload, remove |
| `bank_statement_options`, `import_bank_statement` | Banks and formats; import a statement file (base64) | import |
| `migration` | Steps, opening balance, a step's template or export (Excel, base64), import (checks only, or saves with `confirm`) | import with confirm |

Not covered: Lookup properties of a type (the register's Set up screen); exports of reports to Excel or PDF other than a document's PDF and the migration's Excel (Claude reads the reports' data instead).

## Fiskalizimi (Albania, administrators)

The same services as [Fiskalizimi](../currencies-and-payments/fiskalizimi.md). Only a company of a country the configuration names (`EasyPos → AL`); administrators only.

| Tool | Does | Changes |
|---|---|---|
| `fiskalizimi` | Whether the company may use it, the connection (never the token), the codes and every choice: VAT groups, payment methods, units, document types, cost centres, partner types and categories, with the easyPos code lists | no |
| `save_fiskalizimi` | Sets the connection; what is left out is kept. The token is tested with easyPos before saving, sealed and never given back. `codes` is merged key by key; `fiscaliseTypeIds` is the full list | yes |
| `switch_off_fiskalizimi` | Stops reporting; nothing is deleted | yes |
| `fiskalizimi_operators` | The operators easyPos knows, for the operator code | no |
| `fiskalizimi_taxpayers` | A business in the tax system by NIPT or name | no |
| `fiscal_register` | Every operation sent to easyPos, by period, status and kind, 50 a page | no |
| `fiscal_send_again` | Sends a receipt not confirmed again, with the same docId | yes |
| `fiscal_not_sent` | Posted documents that should have gone to easyPos and have no receipt (the server stopped between posting and sending), 50 a page | no |
| `fiscal_send_not_sent` | Sends one of them now, as its posting would have (the document id is the docId) | yes |
| `supplier_invoices` | `list` the invoices issued to the company, `open` one with its lines and pairings, `products` to pair a line | no |
| `make_supplier_invoice_draft` | A supplier invoice as a **draft** purchase document (never posted); an unknown supplier is created; pairings are remembered | yes |

The opening cash of the day is reported whichever way a shift is opened (`pos_shift` too).

## Till payments: bank, card, Gamma, fiscal receipts

The till's pay screen for methods other than cash. Needs the POS screen.

| Tool | Does | Changes |
|---|---|---|
| `pos_payment_request` | For a QR or link method, makes the payment request for open bills of one client: the amount due, the bills' codes as the reference, the EPC QR text and, for a link, its payToken | yes (a link request goes out) |
| `check_pos_payment` | One check: the card gateway, a bank payment link (a paid link is settled and pays the bills), the bank's money-in lines and its notices; with payToken the link's own state | yes (settles a paid link) |
| `pay_pos_bills_by_bank` | Pays the bills by the line found (its externalId): the receipt is posted into the method's bank, the line kept matched on the statement, fiscal receipt and Gamma Wallet bill follow | yes (final) |
| `refund_card_payment` | Gives all or part of a card link payment back through the card gateway | yes |
| `pos_fiscal_receipts` | What the tax authority answered for bills | no |
| `pos_fiscal_send_again` | Sends a receipt not confirmed again (easyPos with the same docId); a Gamma Wallet bill held for it then goes out | yes |
| `gamma_wallet_bills` | `list` the payments' Gamma bills, `check-claim` one, `send-again` a held or failed one | `send-again` only |

## E-invoicing (B2B network)

The documents screen's e-invoice panel and the received invoices. Needs the documents screen.

| Tool | Does | Changes |
|---|---|---|
| `einvoice_of_document` | Whether a posted sales document may go to the network, and what was sent and heard of it | no |
| `send_einvoice` | Sends a posted sales invoice with its PDF (never twice) | yes |
| `check_einvoice` | Asks the network; a paid invoice gets its payment booked against it in full | yes |
| `received_einvoices` | The invoices suppliers sent | no |
| `act_on_received_einvoice` | `approve`, `reject` (with the reason the supplier reads) or `enter` (a **draft** purchase invoice) | yes |
| `einvoice_partner` | Whether the network knows a client or supplier by its tax numbers | no |

## Outside connections (administrators)

Open banking, the card gateway, Gamma Wallet, e-invoicing and the tax authority of other countries (Albania: Fiskalizimi above). What is left out keeps its saved value. Keys, passwords, secrets, tokens and certificates are taken only after an explicit yes, sealed by the server and never given back: answers say only whether one is set.

| Tool | Does | Changes |
|---|---|---|
| `connections` | Every connection as set, and the kinds the ERP has adapters for | no |
| `save_open_banking` | The open banking provider's settings and bank payment links (not its key: screen only) | yes |
| `save_card_payments` | The card gateway (JCC): API user, password, callback key, return page | yes |
| `switch_off_connection` | Switches open banking, the card gateway or e-invoicing (`which`: `e-invoicing`) off | yes |
| `save_gamma_wallet_connection` | The Gamma Wallet integration token (checked with Gamma) | yes |
| `einvoicing_setup` | The e-invoicing network (Jinius, **Cyprus only**): the settings, and the VAT, unit, document and property choices | no |
| `save_einvoicing` | Sets it: address, client id and secret; `codes` merged key by key, `documentTypes` needs at least one. A company of another country is refused | yes |
| `test_einvoicing` | Whether the network gives a token and knows the company | no |
| `save_fiscal_connection` | The tax authority connection; `codes` merged key by key | yes |

## Related

- [Gamma ERP with Claude](README.md)
- [Prompts and the guide](prompts-and-guide.md)
- [Connect Claude](connecting.md)
