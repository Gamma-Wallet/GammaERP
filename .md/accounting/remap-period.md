# Re-map a period

When the company changes its [account mapping](account-mapping.md), postings from then on use the new mapping, and entries already on its other charts stay as they were. **Re-map a period** brings one chart's past entries to today's mapping: it compares, account by account, what today's mapping of the period's statutory entries gives with what the chart holds, and makes one draft [group adjustment](chart-only-documents.md) with the differences. Entries are never changed: the draft adds the differences when it is posted.

**Where:** Accounting setup › **Re-map a period** (`chart-remap` screen). **Who:** a user given the screen (menu rights), who may also write the chart's group adjustment journal.

## What is compared

- **By the current mapping:** the period's entries on the company's own statutory chart (not its group's), each on the account today's mapping names in the chart (`tbl_inter_chart_chart`, the company's rows). Documents of a type that posts to one chart only are not mapped, so they are left out.
- **The chart holds:** the chart's entries of the period from mapping (documents that wrote statutory entries too) and from earlier re-maps of the chart and their reversals. Adjustments posted to the chart by hand are left out, so a re-map never undoes them.
- **Difference** = by the current mapping − the chart holds (debit − credit). The draft debits a positive difference and credits a negative one. Over the whole period the differences add up to zero.

A re-map document carries the chart it re-maps (`tbl_document.remaps_chart_category_id`), written when it is made and never changed; that is how a later re-map counts it.

## Actions

### Re-map a period

Before: the chart has a group adjustment journal (System settings › Document types › [Make a group adjustment journal](chart-only-documents.md#make-a-group-adjustment-journal)), and today's mapping names one account of the chart for every statutory account posted in the period.

Steps:
1. Open Accounting setup › Re-map a period.
2. Choose the **Chart** and the period (**From**, **To**). The table shows every account whose difference is not zero.
3. When the chart has several group adjustment journals, choose the **Group adjustment journal**.
4. Press **Make the draft**. The draft opens.
5. Check it and post it under Documents.

Result: one sheet of the chart's group adjustment journal, dated the period's last day, with one row per account that differs; the rows' place is the company. Posted, it writes the differences to that chart only. The preview of the same period then shows nothing to re-map.

Refused:
- A statutory account posted in the period has no account in the chart, or more than one: "in chart GROUP, 705 has no account." The screen lists them before: "Map these accounts first: …".
- An earlier re-map of the chart is not posted yet: "FKGROUP1 is a re-map of this chart not posted yet: post it or delete it first."
- Nothing differs: "There is nothing to re-map from 2026-01-01 to 2026-12-31: the chart GROUP holds what today's mapping gives."
- The chart has no group adjustment journal, or the journal has more than one kind of line.
- The statutory chart, or a period that starts after it ends.

A posted re-map is corrected by a [reversal](../documents/reversing.md); the next preview counts the reversal and shows the differences again.

API: `GET /chart-remap?chartCategoryId=&from=&to=` (preview), `POST /chart-remap/draft` with `chartCategoryId`, `from`, `to`, `journalTypeId`. MCP: `remap_preview`, `remap_make_draft`.

Existing companies get the Re-map a period menu item from the update **2026-12-21-chart-remap** (System settings › Configuration updates, see [configuration-updates.md](../system-settings/configuration-updates.md)).

## Related

- [Account mapping](account-mapping.md)
- [Documents that post to one chart only](chart-only-documents.md)
- [Closed periods](closed-periods.md): a closed group chart refuses the posting.
