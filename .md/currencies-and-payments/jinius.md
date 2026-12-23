# Jinius (Cyprus)

Sending invoices to other businesses in Cyprus through the **Jinius** e-invoicing network. The company has its own Jinius account and its own API client. Gamma holds none.

**Where:** Currencies and payments › Jinius (`/jinius`). The connection is a row of `payments.tbl_einvoice_provider` with kind `Jinius`. **Who:** administrators only.

**Cyprus only.** The menu item exists only in the Cypriot pack. The service also refuses a company whose country (company property `COUNTRY`) is not one the configuration lists for the kind: `payments.tbl_fiscal_kind_country` holds `Jinius → CY`. The check is made when the settings are saved or tested, and when an invoice is sent, checked, approved, rejected or entered. See [Which country may use which connection](#which-country-may-use-which-connection).

**A company of Cyprus made before 23 December 2026** has neither that row nor the menu item. It is refused with "Jinius is not part of this company's configuration." until an administrator applies the configuration update **2026-12-23-jinius-cyprus** ([Configuration updates](../system-settings/configuration-updates.md)). The update also adds the property **Registration number** (`REG_NUMBER`) to the company and to business partners.

## The settings

| Field | Meaning |
|---|---|
| Server | `Integration` (Jinius's test server) or `Production`. |
| API address | Filled in for Integration. For Production, ask Jinius for the address. |
| Client id, Client secret | From Jinius, Settings › Developer. The secret is sealed by the server and **never shown again**. |
| Tax numbers | Which property holds the VAT number, the tax identification number and the registration number, for the company and for the client. Jinius needs **two of the three** on both sides. Only an existing property is accepted. |
| VAT groups | The Jinius code of each VAT group. A code is proposed by the rate when nothing is set yet. |
| Units | The Jinius code of each unit, and the code of any other unit. |
| Invoices that can be sent | The invoice types that show **Send**: tick the sales invoices. At least one is needed. Reversals are not offered: what is sent does not say it is a credit note, so Jinius would take it for another invoice. |
| Days to pay | Used when an invoice has no due date. |
| Paid on Jinius | The payment document and the bank used when **Check** finds the invoice paid there. |

**Test the connection** asks Jinius for a token and whether it knows the company. **Switch off…** stops sending and checking and keeps the invoices already exchanged.

How a received invoice is entered as a draft (`codes.received`) is not on the screen: set it with `save_einvoicing` ([MCP tools](../mcp/tools.md)). Saving the screen keeps it.

Nothing is sent or checked by itself: a person presses the button on the posted document.

API: `GET /einvoicing/setup`, `PUT` and `DELETE /einvoicing/provider`.

## Which country may use which connection

An outside connection made for one country's rules is available only where the configuration says so: one row of `payments.tbl_fiscal_kind_country` per kind and country. Open banking is not tied to a country.

| Connection | Country |
|---|---|
| easyPos ([Fiskalizimi](fiskalizimi.md)) | Albania |
| Jinius | Cyprus |

A new connection of this sort gets its row and its menu item in that country's pack, and a configuration update for the companies that exist. The rows are data: nothing in the code names a country.

**For whoever rebuilds the Cypriot pack:** `build_country.py CY` drops the Jinius rows. Run `python tools/starter-packs/country_jinius.py` after it.

## Related

- [Open banking](open-banking.md)
- [Configuration updates](../system-settings/configuration-updates.md)
