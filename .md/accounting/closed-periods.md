# Closed periods

The company's lock on posting: nothing posts on a day up to the locked date, reversals included.

**Where:** Accounting setup › Closed periods (`/config/closed-periods`, table `tbl_posting_lock`). **Who:** an administrator changes; see [configuration-lists.md](configuration-lists.md).

## Columns

| Column | Meaning |
|--------|---------|
| Locked until | The last closed day. |
| Chart | Optional: the one chart it closes (e.g. the group chart). Empty closes every chart. |

If the company has more than one active row, the latest date that applies counts. A document is refused when a lock with no chart, or a lock on a chart it writes to, covers its posting date. An ordinary document writes the statutory chart and the charts the company maps it to; a type that [posts to one chart only](chart-only-documents.md) writes that chart only. So the group chart can stay open for adjustments while the company's own books are closed (a lock on the statutory chart), or the other way round. A journal sheet follows its journals: each is checked on its own type's charts.

## Actions

### Lock up to a day

Steps:
1. Press **Add**, or click the row.
2. Set **Locked until** and press **Save**.

Result: posting on that day or earlier is refused with `PeriodClosedError`: "the period is closed up to ...". There is no check of drafts or balances here; [year-closing.md](year-closing.md) does those.

API: `POST /config/closed-periods`.

### Move the lock back

Steps:
1. Click the row, set an earlier date and press **Save**. Or switch the row off to remove the lock.

Result: days after the new date can be posted again. A year whose last day is after the lock shows as not closed on Close the year.

API: `POST /config/closed-periods`, `DELETE /config/closed-periods/{id}`.

Close the year sets a lock with no chart.

## What the lock stops

- Posting any document, including a reversal, whose posting date is in the closed period.
- Undoing a depreciation run with a posted journal, if the run's date is closed: the undo posts a reversal on that date.
- Recording a depreciation run, or making its journal, on a day in the closed period.
- Posting a depreciation journal in a closed period.

## Related

- [year-closing.md](year-closing.md)
- [chart-only-documents.md](chart-only-documents.md)
- [../fixed-assets/depreciation-run.md](../fixed-assets/depreciation-run.md)
