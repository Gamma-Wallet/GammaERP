# Architecture

How Gamma ERP is built: its projects, its data pattern, and how a request and a posting pass through it. Facts come from the code in `src/` and `deploy/`.

```text
 Browser (Angular 21, src/web)
    |  HTTPS. Header X-Gamma-Node = the cost centre the user works at
    v
 Caddy (web container)  ---- static screens from /srv
    |  /api /account /connect /.well-known /health
    v
 Gamma.Erp.Api
    ErrorMiddleware > Authentication (OpenIddict) > RateLimiter > RequestContextMiddleware
    Endpoints.cs + Endpoints.<Area>.cs (routes by area), LookupEndpoints.cs, Auth/, Setup/
    |
    v
 Gamma.Erp.Services   rules: Entities, Documents, Posting, Configuration, Migration, Pos, Stock, Reports...
    |
    v
 Gamma.Erp.Persistence   ErpDbContext, ModelMapping, HistoryInterceptor, TenantConnectionInterceptor
    |                    (uses Gamma.Erp.Models)
    v
 PostgreSQL 16   15 business schemas with row-level security, plus the auth schema

 Gamma.Erp.Seed (starter packs)      used by Setup/ and create-company
 Gamma.Erp.Migrations (Initial + later) run as the /app/migrate bundle when the container starts, then schema-check
```

## Projects and layers

| Project | Role | Uses |
|---|---|---|
| `src/backend/Gamma.Erp.Models` | Classes of every table and their DTOs. One folder per area. | nothing |
| `src/backend/Gamma.Erp.Persistence` | `ErpDbContext`, `ModelMapping` (maps every model the same way), `HistoryInterceptor`, tenancy. | Models |
| `src/backend/Gamma.Erp.Migrations` | The EF migrations (`Initial`, frozen, and one per later change) and the design-time factory. | Persistence |
| `src/backend/Gamma.Erp.Seed` | Starter packs (`Packs/<country>/`, embedded), `Organisation`, `CompanyCopy`, `ActivityCatalogue`. | Persistence |
| `src/backend/Gamma.Erp.Services` | All business rules. Refusals are `ValidationException` with a code from `ErrorCodes`. The message starts with the code (`StockError: …`) for programs and Claude; the web shows only the sentence after it (`withoutCode` in `core/entities.ts`). | Persistence |
| `src/backend/Gamma.Erp.Api` | REST under `/api/v1`, sign-in, set-up, the `create-company` command, translated messages. | Services, Seed, Migrations |
| `src/web` | The screens (Angular 21 with its own kit in `src/app/ui`). | the API |
| `tools/starter-packs` | Pack sources (`base/*.json`) and Python scripts. | |
| `tests/` | Persistence, Services and Api test projects. | |

## The entity pattern

Partners, products, cost centres, documents, transactions, charts, units, employees, users and opportunities all have the same tables. The base classes are in `Gamma.Erp.Models/Base`.

| Table (example for products) | Base class | Holds |
|---|---|---|
| `tbl_product_category` | `Category` | A tree of categories. A category is a folder or holds rows (`IsElement`). |
| `tbl_product_type` | `ElementType` | A tree of types, with the code range (`CodeStart`, `CodeEnd`, `CodeCurrent`). |
| `tbl_inter_product_type_category` | `InterTypeCategory` | Which categories a type belongs to. |
| `tbl_product_type_info` | `TypeInfo` | A dynamic property of a type, with its kind (`PropertyKind`). |
| `tbl_product_type_info_choice` | `TypeInfoChoice` | The choices of a list property. |
| `tbl_product` | `Element` | The row itself: code, name, description, parent, type. |
| `tbl_product_info` | `ElementInfo` | One property value of one row, as JSON. |
| `tbl_inter_product_category` | `InterElementCategory` | Which categories a row is in. |
| `tbl_product_access` | `ElementAccess` | Which users or roles a row is given to. |

One generic class, `EntityService<...>`, applies the rules to all of them. `Endpoints.MapEntity` gives each one the same routes. The rows that say "this table, this category, this type" are in `tbl_elements`: lookups, scenarios and rights all point at them.

Rules on any row of an entity:

- A row without a parent needs a top-level type. A row under a parent needs a type under the parent's type, or the same type.
- Two active rows at one level with the same name are refused (`NameError`).
- A row with active rows under it is not switched off (`ChildrenExistError`).
- Codes stay inside the type's range (`CodeLimitError`).

## Schemas

A model's schema is its folder in snake_case: `charts`, `cost_centers`, `currencies`, `depreciation`, `documents`, `employees`, `opportunities`, `partners`, `payments`, `platform`, `posting`, `products`, `transactions`, `units`, `users`. OpenIddict's tables are in `auth`.

## Row-level security and tenants

A tenant is one corporate: a group or a single company with everything under it.

1. The token carries the claim `tenant`. `RequestContextMiddleware` sets it on `TenantContext` before anything is read.
2. `TenantConnectionInterceptor` runs on every connection: `set_config('app.tenant_id', ...)`, then `SET ROLE gamma_erp_tenant`.
3. `Initial` turns on row-level security on 186 tables, with the policy `tenant_isolation` on `tenant_id`. The tenant role gets SELECT, INSERT and UPDATE, never DELETE.
4. Without a tenant (start-up, set-up, the sign-in lookup) the connection keeps its login's own role, which the policy does not restrict. In Docker with `ERP_APP_USER` set, that login is not the owner of the tables (`Setup/RuntimeLoginCommand.cs`, run by `deploy/entrypoint.sh` at every start): it reads and writes rows but cannot change, drop or unprotect a table. It does not bypass row-level security: it is a member of `gamma_erp_free`, whose policy `tenant_free` (on every table that has `tenant_isolation`) lets rows through only while no company is set on the connection. A connection that has a company keeps it even after `RESET ROLE`, so it still sees that company's rows only (audit item 11, 2026-12-22). Migrations, schema checks, repairs and ANALYZE run as the owner before the API starts; MCP `apply_migrations` gets the owner's connection only when `MCP_MIGRATIONS=true` (`ConnectionStrings__ErpOwner`).
5. A request without sign-in (the bank's signed message, the card company's callback, a payer's payment-link pages and returns) finds its provider or link by the secret it carries, and from then on works inside that company: `TenantSwitch.Enter` sets the tenant and closes the open connection, so the next one takes the tenant role (`BankNotices`, `PaymentLinks`).
6. A row is never written without a company: `HistoryInterceptor` refuses a new row with no `tenant_id` when the request has no tenant, instead of writing an empty one.

Inside a tenant, the **node** decides what is seen. The node is the cost centre in the `X-Gamma-Node` header. `Visibility` applies it:

- A request sees rows owned by its node and the nodes below it, stopping at a company below it. It never sees what is above it. A group does not see its companies' rows.
- Configuration (`ConfigurationNodesAsync`) also reaches up to the company, because a company's configuration applies to all its cost centres.
- `Row.OwnerId` empty means the organisation's own definitions, which every node reads.
- A company is a node whose type has `KeepsBooks`, or a root. A company is the root or directly under it, never under another company (`CompanyLevelError`).

## Soft delete and row history

`HistoryInterceptor` runs on every save, for every table:

- A delete becomes `Active = false`. Nothing is removed.
- A change first copies the stored row into a new row with `Active = false`. The live row keeps its id and points at the copy through `IdChange`. Each copy points at the one before it.
- `CreatedOn` and `CreatedBy` say when and by whom this version was written.
- A disabled row never changes, except by being switched back on.
- A global filter makes reads see active rows only.
- `IdChange` is a concurrency token on every table (`ModelMapping`): a save whose row changed since it was read updates nothing and is refused. That refusal, a unique index refusing a second row, and two transactions waiting on each other all answer **409** `ChangedError` (`ErrorCodes.Conflict`, in `ErrorMiddleware` and in the MCP tools), never 500.

The history copies stay in the same table, so the tables that change with every posting grow with switched-off rows. Their hot reads have partial indexes `WHERE active` that hold only live rows (migration `ActiveRowIndexes`): the open cost layers of a product unit (`ix_product_cost_layer_open`, also `quantity_left <> 0`) and a document's postings (`ix_transaction_document_active`). The unique find-or-add rows have theirs from `PostingConcurrency`.

Written by plain SQL without a history copy: password hashes, sign-in counters, and a type's next code.

User activity needs no log of its own: it reads these versions. See [User activity](users-and-rights/user-activity.md).

## The posting engine

Posting is `DocumentService.PostAsync`. It is one transaction: all or nothing. Policy is not in C#. The engine reads database rows and guarantees only integrity.

| What | Configuration read |
|---|---|
| What each side may be, and what goes into its balance, product value and cost layers | `tbl_document_type_conf_from`, `tbl_document_type_conf_to` |
| Which transaction types a document type holds | `tbl_inter_document_type_transaction_type` |
| How a line is filled | `tbl_transaction_fill` |
| What a line picks from, and whether it moves stock | `tbl_transaction_type_conf` |
| Which accounts, sides and amounts | `tbl_scenario`, `tbl_scenario_conf` |
| What an amount reads | "Transaction amount" rows of `tbl_elements` |
| Further charts | `tbl_inter_chart_chart` |
| Closed periods | `PostingLock` |

Order of work in `PostOneAsync`:

0. The transaction opens first and holds the document (`PostingLocks.HoldDocumentAsync`, a PostgreSQL advisory lock until the transaction ends). Before anything stock or open items is read it holds each product the lines move, with their recipes' ingredients at any depth, at each place the lines move it from or to (`stock:{company}:{place}:{product}`, its own), the company's stock of each product shared (`stock~{company}:{product}`, taken last), and the partner's open items when the type pays them (`PostingLocks.HoldForPostingAsync`), always in the same order, so two postings never wait for each other for ever and different cost centres never wait at all. A place that goes short makes the company's hold its own (`HoldCompanyStockAsync`, from `CostLayerBook.TakeAsync`) and reads the other places' layers again. Each wait is limited by `Posting:WaitSeconds` (`BusyError`). The unique indexes `ux_product_specific_unit` and `ux_*_product_stock` (migration `PostingConcurrency`) keep posting's find-or-add rows single.
1. Checks: never-posted type, posting date, closed period, lines filled, exchange rates, shift.
2. `MovementService` plans stock and balances. It gives each line its stock cost, first in, first out.
3. `PostingService` finds the most specific scenario for each line and works out every entry.
4. It refuses when no scenario fits (`NoScenarioError`), a line names no amount (`NotConfiguredError`), debit differs from credit (`UnbalancedError`), or an entry goes to a group account (`GroupAccountError`).

A posted document is final. It is corrected by a reversal, a document of the reversal type named on its type.

## Starter packs and how a company is created

A pack is a set of JSON files, one per model, in `Gamma.Erp.Seed/Packs/<country>/`, for 30 countries. In a pack each row has a key and refers to other rows by key, so the same pack can load onto many companies with new ids. Every row loaded is owned by the company.

- **Groups** (`Packs/_catalogue/groups.json`): `chart`, `documents`, `posting` (needs chart and documents), `depreciation` (needs chart). Everything else always loads.
- **Profiles** (`Packs/<country>/profiles/`): `ACCOMMODATION`, `BEAUTY`, `HOSPITALITY`, `RETAIL`, `SERVICE`, `WHOLESALE`. A profile keeps only the codes it lists.
- A row pointing at a row not loaded is left out too, and so on down.
- **Activities** (`Packs/_catalogue/activities.json`): a tree from `GENERAL`. A company takes the profile of its nearest level that has one.

There is no public sign-up. The first company is made on the server by the `create-company` command. See [Create a company](getting-started/create-a-company.md). Further companies of a group start from the entry page. See [Add a company to a group](getting-started/add-a-company-to-a-group.md).

## The EF migrations

The business schema starts with `20261104122314_Initial`, in `Gamma.Erp.Migrations`. It makes the schemas and tables, then sets up the tenant role and row-level security through the `RowLevelSecurity` helpers.

`Initial` is **frozen** at commit cf7460b6 (2026-12-21), the schema customer databases were built from. It is never edited again: every later change to the schema is a migration of its own after it (`dotnet ef migrations add <Name>` in `Gamma.Erp.Migrations`), for example `20261221123835_ExchangeDifference`. A new table with a `tenant_id` column gets its row-level security in its migration through the same helpers.

### The schema check at every start

After `/app/migrate`, the container runs `schema-check` (`Gamma.Erp.Persistence/Schema/SchemaCheck.cs`, command in `Gamma.Erp.Api/Setup/SchemaCheckCommand.cs`). It reads the PostgreSQL catalogue and compares it with the EF model: tables, columns, types, nullability, primary and unique keys, indexes, foreign keys, sequences, and for every table with `tenant_id` row-level security, the `tenant_isolation` policy and the tenant role's SELECT, INSERT and UPDATE. Missing or different things stop the start; things only in the database are warnings. Then ANALYZE. `SCHEMA_REPAIR=true` adds what is missing after a pg_dump backup, in one transaction, building the statements from the EF model (as a migration would) and the `RowLevelSecurity` SQL, and relaxes a required column the code may leave empty (`DROP NOT NULL`); it never changes a type and never drops anything. `/health` (and the MCP tool `schema_status`) report the same result. See [deploy/README.md](../deploy/README.md#updates).

Every pull request runs `.github/workflows/ci.yml` (Checks): the backend build with warnings as errors and the .NET tests (the database tests start their own PostgreSQL; the country-pack checks are left out for now), the screens' production build and unit tests, the check that every screen text is in all 23 languages, and the two API-description checks below. The browser tests (e2e) run there only when started by hand with e2e ticked. The release workflow upgrades a database made by the previous release with the new image and runs the check before anything is published. If the plain upgrade does not match (a release built before `Initial` was frozen, such as 0.1.5-gamma), it warns that owners must start once with `SCHEMA_REPAIR=true`, and the repair must succeed.

The sign-in tables have their own migration, `20261029182131_Auth`, in `Gamma.Erp.Api/Auth/Migrations`. The API applies it itself at start-up.

## Authentication

- **Server:** OpenIddict in the API. Authorization code flow with PKCE, plus refresh tokens. The client is `gamma-erp-web`, public, with redirect addresses from `Auth:RedirectUris`.
- **Endpoints:** `/connect/authorize`, `/connect/token`, `/connect/logout`.
- **Lifetimes:** the access token lasts 30 minutes. The sign-in cookie `gamma-erp-login` lasts 8 hours.
- **Screens:** the tokens live in the page's memory only (`core/auth.ts`), never in browser storage. A reload signs in again, which the sign-in cookie answers at once without the password; only the PKCE verifier and state wait in session storage for the redirect.
- **Sign-in pages:** plain HTML from the API: `/account/login`, `/account/forgot`, `/account/reset`.
- **Passwords:** PBKDF2 hashes, at least 12 characters. 5 wrong passwords lock a user for 15 minutes. One network address gets `Auth:SignInLimitPerMinute` tries a minute, 10 by default.
- **Keys:** PFX files from the host (`Auth:SigningCertificate`, `Auth:EncryptionCertificate`). Without them the server makes its own once, self-signed, and keeps them in the keys folder (`DataProtection:KeysFolder`, `/data/keys` in the container: `auth-signing.pfx`, `auth-encryption.pfx`), so restarts and replicas sharing the folder keep everyone signed in (`Auth/HostCertificates.cs`). Only with no keys folder at all (a local run) do the keys last just while the process runs.
- **Proxy headers:** with `ForwardedHeaders:Enabled`, `X-Forwarded-For` and `-Proto` are taken only from the private networks and this machine, one hop (`ForwardedHeaders:KnownNetworks` names others), so the sign-in limit per address can't be dodged by naming another address.
- **Key ring:** the DataProtection keys in the keys folder seal the sign-in cookies and the stored provider secrets (`ISecretBox`). With `DataProtection:Certificate` (a PFX from the host, with its password) they are encrypted on disk, and keys written before are encrypted in place at the start (`Auth/KeyRingProtection.cs`); `DataProtection:PreviousCertificate` keeps a replaced certificate's keys readable.
- **Personal tokens** (`GE_…`) end on their `expires_on` (90 days by default on the screen and in MCP); sign-in compares a wrong name's password against a hash made once, the same work as a real check.

Access has four layers:

| Layer | Where | Enforced by |
|---|---|---|
| Menu screen | Rights › Menu | `RequireScreen`, `RequireReport`, `Visibility.OpensScreenAsync` |
| Entity and category | Rights › Registers | `Visibility.RightsAsync` |
| Document type | Document types › Users | `DocumentService` |
| Administrator | A role with `IsAdministrator` | `RequireAdministrator`, `[Administrator]`, `Administrator()` checks in services |

Changing a row or a document needs the write right where it is now as well as where it goes (`EntityService.SaveElementAsync`, `DocumentService.SaveAsync`), as posting does.

The menu is the rule on the server too: a route that needs a screen answers 403 when that screen is not in the user's menu. An administrator passes every screen check, but still sees only at their node and below.

**One rule per action, declared once (`Rights.cs`).** Every web route and every MCP tool names its rule, and the server refuses to start if one has none (`Rights.CheckEveryRoute`, `Rights.CheckEveryTool`, listing what is missing):

| Rule | Route | MCP tool | Meaning |
|---|---|---|---|
| Screen | `RequireScreen(...)`, `RequireScreenWith(screens, parameters)` | `[Screen(...)]` | the screen is in the user's menu |
| Report | `RequireReport(...)` | `[Report(...)]` | the report is in the user's menu |
| Administrator | `RequireAdministrator()` | `[Administrator]` | only administrators |
| Service checks | `ServiceChecks("where")` | `[ServiceChecks("where")]` | the named service checks (document type, register rights, administrator), named so a reader can find it |
| Checks inside | `ChecksInside("how")` | `[ChecksInside("how")]` | the rule depends on the arguments (which register, which report), so the handler checks it |
| Any user | `AnyUser("why")` | `[AnyUser("why")]` | signed in is enough: the user's own data, or the same for everyone |

The web routes and the tools apply the same rule object: a route filter for the web, a call filter for MCP (`Mcp/McpRights.cs`, which also asks Claude to choose a workplace first). A screen or report tool answers `rights: …` with `IsError` when refused. The nearest rule wins, so a route's own rule overrides its group's.

## Screens: tables, keyboard and leaving

- **Tables** (`ui/table.ts`): every row can be focused; Enter opens it and the arrow keys move between rows (in a tree, right and left open and close a branch). A list whose rows have a page of their own passes `rowLink`, so the first cell is a real link (Ctrl+click or the middle button opens a new tab). An empty table says why and offers the next step (`emptyAction`): "Clear filters" when filters are on, else "New …".
- **Leaving with unsaved changes**: the document editor's routes carry `unsavedGuard` (`core/unsaved.ts`), which asks before leaving; closing or reloading the tab asks through `beforeunload`.
- **Skip link**: the first thing a keyboard reaches is "Skip to content", which moves the focus to the page.
- **Texts check** (by hand): `python tools/i18n/check_web_keys.py` lists every `t('…')` / `'…' | t` text that a web language file lacks.

## Screens: navigation

The frame of every screen (`shell/`, 2026-12-22 redesign) has three parts.

**Top bar.** From left to right:
- the module launcher (`shell/launcher.ts`): the menu's top folders as tiles;
- the product logo;
- the module shown, which also opens the launcher;
- the search (`shell/palette.ts`);
- **New ▾**: the document types of the module shown, or of every category when the module has none;
- the bell, a link to Approvals with the number waiting. It is read when a page opens, at most once a minute, and only for users who have the Approvals screen. It never polls;
- the company, which links to choosing a place;
- language, files and help;
- the account menu, behind the user's initials.

**Side menu.** It shows one module, never the whole tree:
- the favourites at the top;
- then the module's items, with folders as headings and two-line labels;
- a document category's types listed under it: the first 7, then **More types**;
- at the foot, the workplace, which links to choosing a place, and **All menus** (`/menus`).

All menus is the whole tree, filtered by a word, with a star on every item.

**Small screens.** Below 1024 px the side menu becomes a rail of icons. Below 720 px it becomes a drawer, opened from the top bar.

**Search.** Ctrl+K opens it, and so does `/` outside a field. It searches every screen and document type of the user's menu, offers a **New …** action per type, and finds documents by number, partner or external number. With an empty query it shows the pages opened last and the user's last documents. A query starting with `/` searches only the menu; one starting with `#` searches only documents.

Documents are found by `GET /api/v1/documents/find?categories=…&search=…&mine=…&limit=…`, which is also the MCP tool `find_documents`. It reads each category as its own list, with the same visibility and rights as that list, and returns the newest results first.

**Favourites** are kept on the server, so they follow the user to every device: `users.tbl_user_favourite`, per user and per company (the row's owner, because a screen's address holds the company's ids). The endpoints are `GET/POST /api/v1/account/favourites`, `PUT /api/v1/account/favourites/order` and `DELETE /api/v1/account/favourites/{id}`. A user keeps up to 50, and removing one switches it off.

**Recent pages** are kept only in the browser (`localStorage`), per user and company, so opening a page never writes data. Recent documents need no store: they are the user's own documents, newest `created_on` first.

Favourites have no MCP tool, because they are a screen preference only.

## Screens: lists and registers

Lists keep their state in the address, so Back returns to the same list and a list can be shared or saved as a view (`ui/saved-views.ts`, `users.tbl_user_view`). The shared table (`ui/table.ts`) groups the rows shown by a column with sums per group, hides columns, and fades the side that has more to scroll to. `ui/list-tools.ts` gives Group, Columns and the density (`core/density.ts`: `data-density` on `<html>`, kept in the browser).

Registers keep their three panes. The categories fold away and can be dragged wider or narrower, and the open row can take the list's place (**Open wide**). The last category, the width and the folded state are kept per register in the browser. A register also opens with `?search=`, `?element=` and `?new=1` (with `?stage=` for an opportunity).

In the search box, `@` finds clients and suppliers by code or name and opens them in their register.

## Screens: home, board and charts

Home (`pages/home.ts`) puts work first: the "To do today" figures (`GET home/to-do`) and the operations by panel (`GET home`; `pages/home-operations.ts`, `HomeService`), both from `platform.tbl_home_tile` and cut to the user's menu and document types, then the dashboard's first five cards for this month and its first Monthly chart (`GET dashboard`), the user's last documents (`GET documents/find?mine=true`) and their favourites. Every card comes from `tbl_dashboard_item` rows; none is fixed in the page. The pipeline board (`pages/operations/opportunity-board.ts`) adds per-stage count, value and weighted value (per currency, never added together) and a **+** that opens the register with `?new=1&stage=`. A chart (`ui/chart.ts`) with only zeros shows "Nothing in this period." in place of the grid; type tokens are read from rem into pixels for ECharts. A report without filters (`pages/reports/report-page.ts`) reads when it opens.

## Screens: the record page

A document (`pages/documents/document-editor.*`, 2026-12-22 redesign) keeps a sticky header: back to the list, the number and type, the state as steps, previous and next, **Save** (Ctrl+S) and **Post** with an arrow for **Post and print** and **Preview posting**, and **More** grouped as Send (print, e-mail, SEPA, the e-invoice network), Create (repeat, reverse, the configured flows) and Admin (switch off). Under it, a row of key facts.

The body holds the header card (the partner first, then payment, currency, dates, their number, the other side), the properties, and tabs: Lines, Posting (always: the per-chart preview of a draft or the entries of a posted document), History and Linked documents. Beside it, on wide screens, the Activity panel. The timeline is built in the browser (`document-timeline.ts`) from `GET documents/{id}/changes`.

## Screens: the API's types

The API describes itself in OpenAPI (`/openapi/v1.json`, and the Scalar reference in development). Every build of `Gamma.Erp.Api` also writes that description to `src/web/src/app/core/api/openapi.json`: the build starts the app without serving and without a database (it skips the start-up steps that open one). `npm run api:types` in `src/web` turns it into `core/api/schema.d.ts` (openapi-typescript). Screens take a body type from there with `Dto<'RecordName'>` (`core/api/index.ts`), named after the C# record; the hand-written types that matched the API exactly (the document list row, document flows, e-invoices, the Fiskalizimi supplier invoices and the posted-never-sent list) are now these aliases. The others stay hand-written until they are touched. Numbers are described as numbers only: the API also reads numbers sent as text, but always writes numbers.

After changing an API record or route: build the API, run `npm run api:types`, and commit both files. CI fails when either file differs from what the code describes. The Docker image build skips writing the description (`-p:OpenApiGenerateDocuments=false`).

Templates read DOM events through the typed helpers in `ui/events.ts` (`textOf($event)`, `checkedOf($event)`, `inputOf($event)`, `selectOf($event)`), never `$any($event.target)`; a component exposes the ones it uses as `protected readonly textOf = textOf;`. Table row clicks are typed by the table's rows, so they need no cast.

## Screens: errors

One policy (`core/async.ts`):

- **What the person asked for** (a page's load, a button's action): the API's refusal shows inline, in the page's message line. `attempt(busy, message, work)` sets busy, clears the line, runs the work and puts the refusal there; it replaces the repeated try / catch / finally blocks. Toasts say what was done ("Invoice 42 posted."), not why something was refused.
- **A part of a screen that can do without its data** (choices, a side panel, a badge): `.catch(orElse(fallback))`, or `.catch(reportPartFailed)` for a call started without waiting. The part stays empty quietly only when the API says the data is not open to this user (403) or does not exist (404); any other failure still gives the fallback but shows a warning toast ("Part of this screen could not be loaded: …"), so a broken call never looks like an empty list. The same warning is not shown twice at once.
- Silent on purpose: renewing or releasing a document's hold (it lapses by itself), full screen, and switching off a refused POS draft (the refusal itself is shown).

## Screens: big screens are split

A screen too big for one file keeps its state and actions in a store and shows them through view components. The point of sale: `pos-store.ts` (`PosStore`, provided by the `Pos` component, so each opening has its own) holds everything; `pos.ts` is the bar, the receipts and the gates, and each view is its own component reading the store (`pos-open-shift`, `pos-shift`, `pos-floor`, `pos-sale` for a shop's sale and a table's order, `pos-pay`, `pos-lists` for unpaid bills and contracts, `pos-cash`), each with only the styles it uses; a view's host is `display: contents`, so its boxes sit in the screen's grid. The document editor hands its Posting tab (`document-posting`), Linked documents tab (`document-links`) and the change timeline of History and the Activity panel (`document-timeline-list`) to their own components. Fiskalizimi: `fiskalizimi.ts` keeps the tabs and the load; Settings, Fiscal register and Supplier invoices are their own components sharing `fiskalizimi-shared.css`.

## Screens: the newest load wins

A screen that loads again when a filter, row or date changes keeps only the answer of its newest call (`core/latest.ts`): `const current = this.loads.start()` before the call, and nothing is set once `current()` is false. A slow earlier answer never overwrites a newer one, so a list, a form or a payment QR always shows what was asked last. The document editor also gives back a hold taken by a call that was overtaken, and the record panel fills its form only from the row clicked last.

## Languages

Each company has its own language plus English (`CostCenter.Language`, taken from the country's pack).

- **Stored names:** `TranslatedText`, jsonb such as `{"en": "...", "sq": "..."}`. On save, a text missing in one of the two languages is copied from the other.
- **Web:** `core/i18n.ts`. The English text is the key. The words are in `public/i18n/<language>.json` (the 23 pack languages: bg, cs, da, de, el, es, et, fi, fr, hr, hu, it, lt, lv, mk, nl, pl, pt, ro, sk, sl, sq, sv) and load before the app starts. A word without a translation stays in English.
- **Server:** `Messages.Translate` uses `Gamma.Erp.Api/i18n/<language>.json` (the same 23 languages), English sentences as keys, `{0}` for values. A leading code such as `StockError:` stays as it is. Every call carries `?language=` when the screens are not in English.
- **Dates and numbers** are written the way the company's country writes them, whatever the screen language or the browser: the locale is the company's language in its country (`sq-AL`: 22.12.2026, 1 234,56; `en-IE`: 22/12/2026, 1,234.56), built from `CostCenter.Language` and the Company type's `COUNTRY` property and sent for each workplace by `/account/me` (`locale`). `ui/format.ts` holds it as a signal, so screens follow when the workplace changes. A company without a country keeps the British way. Every date field is `ui-date` (`ui/date-input.ts`): it shows and reads that format (typed text counts on leaving the field or Enter), opens the browser's calendar from its button, and always sends `2026-12-22`. Date-and-time properties still use the browser's own field.
- **Chart names** stay in the country's language.
- **Printed documents** use the company's language, whatever the screens are in.

## File storage

`IFileStore` is chosen at start-up by `Files:Store`. `Disk` is the only store today. `tbl_stored_file` holds the name, content type, size, SHA-256 and storage key `<tenant>/<file id>`, and the bytes are in `Files:Root`. The limit is `Files:MaxBytes`, 10 MB by default, and accepted content types are in `FileOptions`. Every read is checked against the hash. See [Files](company/files.md).

## Deployment

The `deploy/` folder holds everything, and `deploy/README.md` is the guide.

| File | Role |
|---|---|
| `Dockerfile` | Image `gamma-erp`: the API plus the migrations bundle `/app/migrate`, port 8080. |
| `web.Dockerfile` | Image `gamma-erp-web`: the Angular build served by Caddy. |
| `Caddyfile` | Passes `/api`, `/account`, `/connect`, `/.well-known`, `/health`, `/pay`, `/mcp` to `erp`. Everything else is the screens. Sends a Content-Security-Policy (scripts only from the address, no inline script or eval; inline styles allowed; forms not limited, because the sign-in and payment pages end on other addresses), HSTS for a year, a Permissions-Policy and `X-Frame-Options DENY`. The production build does not inline critical CSS (`angular.json`), whose `onload` handler the policy would block. |
| `entrypoint.sh` | Runs `/app/migrate` unless `MIGRATE_ON_START=false`, then starts the API. |
| `docker-compose.yml` | `db` (PostgreSQL 16), `erp`, `web`. Only `web` and `db` publish a port, both on `127.0.0.1`. |
| `.env.example` | The settings to copy to `.env`. `FORWARDED_HEADERS=true`: `erp` publishes no port, so `web` is the API's only way in and its `X-Forwarded-*` headers are trusted. |
| `certs/` | The token keys, mounted read-only at `/certs`. |

Volumes: `db-data` holds the database. `erp-data` (`/data`) holds uploaded files and sign-in cookie keys. Back up both.

Nothing runs by itself. There are no background jobs, except that a forgotten password's e-mail is sent outside its request.
