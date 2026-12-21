# Documents that post to one chart only

A document type can post to one chart only, such as a group adjustment journal on the group (IFRS) chart. Its documents take accounts of that chart only, write their entries there as they are (nothing on the statutory chart, no [account mapping](account-mapping.md)), and must balance in it. Every other type posts to the statutory chart, and its entries are mapped to the company's other charts.

**Where:** System settings › Document types, General tab, **Posts to this chart only** (`tbl_document_type.chart_category_id`). **Who:** an administrator.

## Actions

### Make a group adjustment journal

The country packs ship no group chart, so they ship no group adjustment type either. When the company adds its group chart, an administrator makes the journal in one step.

**Where:** System settings › Document types, choose a journal sheet type (for example FK), General tab, **Make a group adjustment journal**. **Who:** an administrator.

Steps:
1. Make the group chart: a chart category (Registers › Accounts › Set up) and its accounts.
2. In System settings › Document types, choose the journal sheet type to copy.
3. Under **Make a group adjustment journal**, choose the **Chart** (the group chart) and the **Journal to copy** (for example GJ, the general journal entry). Press **Make**.

Result:
- A copy of the sheet and of the chosen journal, each posting to the group chart only: codes with the chart's code added (FKGROUP, GJGROUP), names with the chart's name added.
- Their reversal types are copied too (KFKJGROUP, KGJJGROUP).
- A new line kind (for example ACCOUNTGROUP) whose scope takes the group chart's accounts, with the journal's fill and posting scenario on that scope.
- The users, roles, categories, from / to sides and VAT groups of the copied types are copied with them.
- Its documents post to the group chart only. A line on an account of another chart is refused: "Clients for goods, products and services is not one of the line's Accounts."
- Pressing it again for the same chart makes nothing and names the journal the chart has.

Refused:
- The statutory chart: "the statutory chart takes the ordinary journals; choose the group chart."
- A type that is not a journal sheet (it has no journals under it, posts to one chart only or is a reversal).
- A sheet with several journals that take accounts, with no journal chosen: "Choose which journal of the sheet to copy: MPJ, MAJ, PPJ, PKJ, PPPJ, GJ."

API: `POST /documents/types/group-journal` with `chartCategoryId`, `sheetTypeId`, `journalTypeId`. MCP: `make_group_journal`.

#### By hand

A type can also be set up by hand: set **Posts to this chart only** on the type (`PUT /config/document-types/{id}/settings` with `chartCategoryId`, MCP `document_type_settings`), give it a line kind whose scope takes the group chart's accounts, and a posting scenario for that kind. The entries carry the company's country, as mapped entries do.

### Close one chart

See [Closed periods](closed-periods.md): a lock with a chart closes only that chart.

## Related

- [Account mapping](account-mapping.md)
- [Re-map a period](remap-period.md)
- [Closed periods](closed-periods.md)
- [Document types](../system-settings/document-types.md)
