# Checks and problems

What to compare after a Bilanc import, and problems met before.

## Before the import

- All accounts of the ledger together give 0.
- Every account belongs to exactly one opening file.
- Every partner, product, unit and place named in a file is in its own list.
- For old documents, count per year and kind: documents, lines, total without VAT, total with VAT. Keep these figures.

## During the import

1. Check a file: `POST /migration/{code}/import?confirm=false`, or the `migration` tool without `confirm`.
2. Correct the file, not the ERP. Check again.
3. Show the user the rows to add and update. Confirm after their yes.
4. Read the answer: every row saved, and for an opening, where the opening account stands.

A check of an opening does the whole work and undoes it, so it takes as long as the import. Do openings when nobody works in the ERP.

## After the import

| Compare | In the ERP | In Bilanc |
|---|---|---|
| Opening account | `migration`, action `opening`: 0 | |
| Accounts | Trial balance on the opening day | The ledger before that day |
| Clients and suppliers | Client and supplier ledger | The balance of each one's account |
| Banks and cash desks | Cost centre ledger | The balance of each one's account |
| Wages owed | Staff ledger, per employee | The ledger, or the accountant's list |
| Stock | Stock report, per warehouse | Quantity and cost |
| Old bills | Count and totals per year | The figures kept before |
| Old payments | Count and totals per year | The figures kept before |

Importing old bills and payments must change no balance. Read the trial balance before and after.

## Problems

| Problem | Cause and answer |
|---|---|
| `First fill in: <steps>.` | A step above is empty. Import it. For an opening that the company doesn't have, import its empty template. |
| The request stops after about 100 seconds | A proxy in front of the ERP has a time limit. Read whether the file was saved before you try again. Then import on the server itself, at the API's own address. |
| Opening partners post to the wrong account | The ERP chart has another account that takes them. Switch it off and check again. |
| `no line of <type> takes the product <code>` | A service on a goods bill. Use the services type. |
| Posting groups are refused | The export is older than the configuration. Export again. |
| `The bill <key> is already in` | The file was imported before. Don't change the key to get round it. |
| `The old bill <key> is not in` | The payment comes before its bill. Import the bills first. |
| Products don't show on a new bill | The user's role can't read their categories. Give the rights on the product categories. |
| Screens or steps are slow right after the first import | PostgreSQL has no figures on the new rows yet. The server's administrator runs `ANALYZE`. |
| A step isn't in the list | The company is older than the step. See [Configuration updates](../configuration-updates.md). |

## Take an import back

- A list: correct the file and import it again; rows are matched by code.
- An opening: reverse its document, then import the corrected file. Assets are different: an asset registered in a book is refused a second time, so check `OPENING_ASSETS` with extra care.
- An old bill or payment: switch it off, then import it again.

Ask the user first in each case.

## Related

- [Import from Bilanc](README.md)
- [Migration](../migration.md)
- [Reports](../../reports/README.md)
