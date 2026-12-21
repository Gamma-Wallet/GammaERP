# Back-dated stock documents

Posting refuses a stock line dated before the last posted movement of the same product at the same place. Costs are worked out in date order (first in, first out), so a document slipped in before later movements would leave their costs wrong. A company that accepts that can switch the check off.

**Where:** Company › Cost centres, open the company, Properties, **Back-dated stock documents allowed**. **Who:** the write right on the company's cost centre category.

## Actions

### Post a stock document

Steps: post the document as usual.

Result: for each product and place on its lines (warehouses, partners and staff holding stock, ingredients of a composite product too), the ERP looks for a posted document dated after this one that moved that product there. When it finds one, posting is refused and names it:

"Widget at WH1 already moved on 2026-12-20 with FBM0; this document is dated 2026-12-10. Date it 2026-12-20 or later."

A document dated the same day as the last movement posts. Saving a draft is not checked; only posting is.

API: `POST /documents/{id}/post`. MCP: `post_document`.

### Allow back-dated documents

Steps:
1. Open Company › Cost centres and click the company.
2. In Properties, set **Back-dated stock documents allowed** to 1.
3. Click Save.

Result: the next posting is not checked. Costs of movements after the back-dated one are not worked out again. Clear the value (or set 0) to switch the check back on.

API: `POST /cost-centers` with the property's value in `values`. MCP: `save_register_row` (register `cost-centres`, property `ALLOW_BACKDATED_STOCK`).

## Empty means refused

A company starts with the value empty, so back-dated stock documents are refused. A company made before this setting existed gets the property through System settings › Configuration updates (update `2026-12-21-backdated-stock`); until then the check runs as if it were empty.

## How the last movement is found

Every change of a stock row (`tbl_inter_<holder>_product_stock`) records the document that made it, and the history keeps each earlier change. The documents named in the row and its history are every document that moved the product at that place; the latest posted one dated after this document is the one named.

The setting is found by its Code `ALLOW_BACKDATED_STOCK` (a Number property of the Company cost-centre type); the name can be renamed and translated freely. See [Property codes the system reads](../system-settings/types-and-categories.md#property-codes-the-system-reads).

## Related

- [Negative stock](negative-stock.md)
- [Cost layers](cost-layers.md)
- [Configuration updates](../system-settings/configuration-updates.md)
