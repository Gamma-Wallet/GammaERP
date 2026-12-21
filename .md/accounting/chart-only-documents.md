# Documents that post to one chart only

A document type can post to one chart only, such as a group adjustment journal on the group (IFRS) chart. Its documents take accounts of that chart only, write their entries there as they are (nothing on the statutory chart, no [account mapping](account-mapping.md)), and must balance in it. Every other type posts to the statutory chart, and its entries are mapped to the company's other charts.

**Where:** System settings › Document types, General tab, **Posts to this chart only** (`tbl_document_type.chart_category_id`). **Who:** an administrator.

## Actions

### Make a group adjustment journal

The country packs ship no group chart, so they ship no group adjustment type either. When the company adds its group chart:

Steps:
1. Make the group chart: a chart category (Registers › Accounts › Set up) and its accounts.
2. In System settings › Document types, take the journal type to use (or make one under a journal sheet) and set **Posts to this chart only** to the group chart. Press **Save**.
3. Give the type a line kind whose scope takes the group chart's accounts (Transaction types tab), and a posting scenario for it whose scope fits those accounts (the journal's Account scenario writes on the line's account).

Result: its documents post to the group chart only. A line on an account of another chart is refused: "411 is not an account of the chart GROUP; this type posts to that chart only." The entries carry the company's country, as mapped entries do.

API: `PUT /config/document-types/{id}/settings` with `chartCategoryId`. MCP: `document_type_settings` (`ChartCategoryId`).

### Close one chart

See [Closed periods](closed-periods.md): a lock with a chart closes only that chart.

## Related

- [Account mapping](account-mapping.md)
- [Closed periods](closed-periods.md)
- [Document types](../system-settings/document-types.md)
