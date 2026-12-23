# Configuration updates

New and changed configuration of a country pack (posting scenarios, accounts, line types, menu items…) for a company made before the change. A new company loads the whole pack when it is made; a company that already exists gets each later change as an **update**, which an administrator previews and applies by hand.

A company made from the pack already holds what the pack's updates bring, so all of them are recorded as applied when it is made (and not offered again). A company copied from another counts as applied exactly the updates that company applied.

**Where:** System settings › Configuration updates (`/pack-updates`; the address works before the menu item arrives). **Who:** administrators only; anyone else is refused with `NotAllowedError: only an administrator does this.`

## What an update holds

One update per change and per country pack (`src/backend/Gamma.Erp.Seed/Packs/<country>/_updates/<name>.json`), shipped inside the image. Each row of it is one of:
- **add**: a row the pack has now and did not have;
- **change**: columns of a row that the pack changed (with the old and the new value);
- **off**: a row the pack no longer has (it is switched off, never deleted).

The company keeps no pack keys, so the update says how to find every row it names or points at: by its code when the code is unique in the pack, otherwise by all its columns (by its English name too when the columns alone do not tell it apart); a type's number counter is never compared. Element rows the pack makes alike in every column stand for each other. A row it points at is found the same way, all the way down.

## Actions

### See the updates

Steps:
1. Open System settings › Configuration updates.
2. Read the list: each update's title and name, how many rows it holds, and when the company applied it ("Not yet" when it did not).

API: `GET /pack-updates`.

### See what an update would do

Steps:
1. Press **Show** on an update.
2. Read the counts and the table. Each row's outcome:

| Outcome | Meaning |
|---------|---------|
| Added | a new row will be added |
| There already | the company has this row (made by hand, or by an earlier load); nothing is added |
| Changed | the company's row will take the new values; the old ones stay in its history |
| Switched off | the company's row will be switched off |
| Left out | nothing happens to this row, for the reason shown: the company changed the row itself (its own value stays), or it lacks a row this one needs (then the rows that need this one are left out too) |
| Nothing to do | a row to switch off that the company does not have |

Nothing changes.

API: `GET /pack-updates/{name}`.

### Apply an update

Steps:
1. Show the update and read it.
2. Press **Apply the update** and confirm.

Result: every Added, Changed and Switched off row is done in one transaction, and the update is recorded for the company (`platform.tbl_pack_update`: name, country, counts, the row-by-row report, who and when). An update is applied once per company, so a row left out does not come with a second try. Apply the updates **oldest first**: a later one may need rows an earlier one brings.

**A company made before 20 December 2026** applies **2026-12-20-catch-up** first. It gives bank payments, receipts, prepayments and advances their own codes (the cash ones keep theirs; a new bank payment takes the new code and the next number, and documents already made keep their numbers), and adds the write-off document, the posting of asset sales, litres and, in Albania, the 10% VAT group and the code of the clients' address. Without it the exchange differences on payments and receipts are left out of the next update. It marks no document type for Fiskalizimi.

Refused when:
- `NotAllowedError`: the update was applied to this company already.
- `NotConfiguredError`: the company's country has no pack: set the company's Country.
- The company's pack has no update of that name.

API: `POST /pack-updates/{name}/apply`.

### From the server

Whoever runs the installation can do the same without the screens:

```sh
docker compose exec erp dotnet /app/Gamma.Erp.Api.dll pack-update --company CODE            # list, and what the ones not applied would do
docker compose exec erp dotnet /app/Gamma.Erp.Api.dll pack-update --company CODE --update NAME
docker compose exec erp dotnet /app/Gamma.Erp.Api.dll pack-update --company CODE --apply    # every update not applied yet, oldest first
```

Exit codes: 0 done, 1 refused, 2 wrong use.

## Making an update (for whoever changes the packs)

1. Change the pack the usual way: the `base_*.py` scripts or `base/*.json`, then `build_country.py`.
2. Write the update from the difference with the last release:
   `python tools/starter-packs/make_update.py --name <yyyy-mm-dd>-<what> --title "<what changed>" --since <last release tag or commit>`
   It writes one file per country that changed, and nothing for the others.
   For a change made earlier and never shipped, `--until <commit>` compares two commits, and `--leave-out <pack key or Model.Column>` keeps something out.
3. Build the image: the update files are part of it.

A change made by hand in one company's configuration (e.g. a posting account) is that company's own: an update that would change that row leaves it out and says so.

## Related

- [Configuration screens](configuration-screens.md)
- [Revalue foreign currency](../currencies-and-payments/currency-revaluation.md) (the first update carries it)
- [Deployment: updates](../../deploy/README.md#updates)
