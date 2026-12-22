# The document list

One list per document category: its documents, filtered and sorted, and the way to a new document.

**Where:** Documents › a category, for example Documents › Sales. A menu item may also open one type only. **Who:** read on the category. The New button shows only the types given to the user.

## Actions

### See the documents of a category

Steps:
1. Open Documents › the category.

Result: 50 documents a page, the newest first. Columns: Number, Posting date, From, To, Their number, Currency, Rate, Net, VAT, Total, State. Net, VAT and Total are in Lcu. Currency and Rate are those of the document's first total. State shows Draft, Posted or "Reversal of {number}".

Refused when: without read on the category the list is empty.

API: `GET documents?category={id}&page=1&pageSize=50`. The page size is 1 to 500.

### Filter

Steps:
1. Click a type chip to see one type. It shows when the category has more than one type.
2. Click **Drafts** or **Posted** to see one state.
3. Type or pick in Search (number or name), From, To, Posted from, Posted to.
4. Click **More filters** for Number, Their number, Dated from, Dated to, Total from, Total to, Written by. The closed button says how many of these still apply.

Result: the list reloads from page 1. Text filters match anywhere in the text, case aside. Totals compare with the document's total in Lcu. Written by is the user who last changed the document.

Every filter, the sort, the page, the grouping and the hidden columns are kept in the list's address (`type`, `search`, `code`, `from`, `to`, `ext`, `pf`, `pt`, `df`, `dt`, `tf`, `tt`, `by`, `posted`, `sort`, `desc`, `page`, `group`, `hide`). Back and Forward step through them, and the address can be shared or bookmarked.

### Group, choose columns, density

Steps:
1. **Group ▾**: group by Posting date, From, To, Currency or State. Each group shows a heading with its count and the sums of Net, VAT and Total. Grouping works on the page shown.
2. **Columns ▾**: tick the columns shown. The first column always shows.
3. **Comfortable / Compact**: the density of every screen, kept in the browser.

### Save a view

Steps:
1. Set the filters, grouping and columns.
2. **View ▾** › **Save the current view…**, give a name, and tick **Share it with the company's users** if they should see it too.

Result: the view shows in **View ▾** on this list, for you and, when shared, for every user of the company. Choosing it opens the list with its query. Saving under a name you already used replaces that view. Only its author removes a view (the × beside it).

API: `GET /api/v1/account/views?list=/documents/{category}`, `POST /api/v1/account/views` with `list`, `name`, `query`, `shared`, `DELETE /api/v1/account/views/{id}`. Stored in `users.tbl_user_view`, per user and company. A view is a screen preference: it has no MCP tool, and it opens only lists the user may already see.

### Work on several documents

Steps:
1. Tick documents (or all on the page from the heading).
2. In the bar that shows: **Print** downloads each PDF; **Post N drafts** posts the drafts among them; **Clear the selection**.

Result: each draft is posted on its own. One that is refused stays a draft, and the message lists it with the reason.

API: the same call with `type`, `search`, `code`, `from`, `to`, `externalNumber`, `posted`, `postedFrom`, `postedTo`, `datedFrom`, `datedTo`, `createdBy`, `createdFrom`, `createdTo`, `totalFrom`, `totalTo`.

### Sort

Steps:
1. Click a sortable column head: Number, Posting date, From, To, Their number, Total.

Result: the server sorts all pages. Sorting by Number follows the order the documents were made in.

Refused when: an API call sorts by another column. "A list is sorted by one of: …".

API: add `sort=code|postingDate|documentDate|from|to|externalNumber|total|createdOn` and `descending=true`.

### Open a document

Steps:
1. Click its row.

Result: the editor opens. A draft is held for you, unless someone else holds it. See [drafts.md](drafts.md#holding-a-draft).

API: `GET documents/{id}`. Not found when you can't see it.

### Start a new document

Steps:
1. Press **New {type}** when the category has one type, or **New** and pick the type.

Result: an empty document dated today, in this category. Nothing is stored until Save. Types under another type (the journals of a sheet) are not offered here: they are rows of their sheet.

Refused when: no type of the category was given to you, so the item is not in your menu. In the Reversals category the button shows, but saving is refused: see [reversing.md](reversing.md).

API: `GET documents/types/allowed?category={id}`, then `GET documents/types/{id}/form`.

## Note: a type in two categories

Payment, Receipt, Prepayment, Advance and Employee advance are in both Cash desk and Bank in the base pack. A document is filed under the category it was started from and lists only there. A document made by a flow or a reversal takes all the categories of its type. A repeat keeps those of the document it repeats.

**Excel** at the top of the list downloads the documents as the list shows them, with its filters and order (`GET /api/v1/documents/xlsx`, the same parameters as the list without the page).

## Related

- [The life of a document](life-cycle.md)
- [Drafts](drafts.md)
