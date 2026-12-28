# Fiskalizimi (Albania)

Reporting bills and invoices to the Albanian tax authority through the **easyPos Cloud API** (https://easypos.al/api/). easyPos is the fiscal service: it signs every bill and sends it to the tax system. It returns the codes and the QR code the bill must carry. The company has its own contract with easyPos and one device token (the founder, 2026-12-19). Gamma holds none.

**Where:** Currencies and payments › Fiskalizimi (`/fiskalizimi`). The connection is a row of `payments.tbl_fiscal_provider` with kind `EasyPos`. **Who:** administrators only.

**Albania only.** The menu item exists only in the Albanian pack. The service also refuses a company whose country (company property `COUNTRY`) is not one the configuration lists for the kind: `payments.tbl_fiscal_kind_country` holds `EasyPos → AL`. The company's NIPT (company property `TAX_NUMBER`) must be set first.

**A company made before 19 December 2026** has neither that row nor the menu item, and is refused with "Fiskalizimi is not part of this company's configuration." It gets both with the configuration update **2026-12-23-fiskalizimi-albania** ([Configuration updates](../system-settings/configuration-updates.md)). The update marks no document type: tick them on the Settings tab.

## What is fiscalised

- **Every posted document of a type marked "fiscalised"**, whatever the payment method, including bills paid by bank. A document is reported once, after its posting is committed. The Albanian pack marks the till bill, the till reversal, the sales invoices and the sales credit notes. The tick list on the screen sets `DocumentType.Fiscalise`.
- **The till bill is issued at payment.** The basket, or a table's open orders, become a posted bill only when the cashier presses **Pay** or **Issue the bill**. So the bill carries the payment method chosen, and easyPos gets the right payment type. Once the bill is issued, its method stays.
- **Hotel check-out** works the same way. **Check out** opens Pay with the nights and their total, and the stay's bill is posted only when the cashier pays or issues it, with the chosen method.
- **Event seats** are billed at booking, because the bill is what holds the seats (the founder, 2026-12-19). The cashier chooses the payment method next to the guest's name, the bill is issued and fiscalised with it, and Pay opens with that method fixed.
- **B2C and B2B.** A buyer whose `TAX_NUMBER` is a NUIS is sent as the buyer. If that buyer pays by a non-cash method and **E-invoicing** is on, the bill goes as an e-invoice (it gets an EIC).
- **Reversals** happen only from the documents screen. The reversal of a fiscalised bill goes to easyPos as a **cancellation**. A bill sent to easyPos is reversed **in full only**: for what the customer keeps, make a new bill. Only a bill that was reversed in part before this rule goes as a **correction**, for all that is left of it. The original then shows *Cancelled* or *Corrected* in the register. If the original was never confirmed, the reversal is not sent.
- **Till cash.** The opening cash of the day is reported when a shift opens (once per Albanian day), unless *easyPos reports the opening cash by itself* is ticked. Cash put into the till or taken from it is reported for the document types ticked under *deposit* and *withdraw*.

Nothing is blocked when easyPos does not answer. The bill stays posted and shows **Not fiscalised** with **Send again**, at the till and in the register. Send again resends the same `docId`, so it never makes a second fiscal bill. Nothing is sent again by itself: a person presses the button.

## The screen

### Settings

| Field | Meaning |
|---|---|
| Server | `Development` (`api.dev.easypos.al`, with a test token from easyPos) or `Production` (`api.easypos.al`). |
| Token | The device token easyPos gives. It is tested against easyPos (the operators list) before it is saved, sealed by the server and **never shown again**. The screen shows only its fingerprint. |
| Integration name | Sent with every call as `integration-app` (default "Gamma ERP"). |
| Operator | The operator code every bill goes out with: one for the whole company, chosen from the list easyPos gives (**Load from easyPos**). |
| E-invoicing | Whether a NUIS buyer paying by a non-cash method gets an e-invoice. |
| VAT groups | The easyPos VAT code of each VAT group: A 0% (outside VAT), B 20%, C exempt, D 10%, E 6%, J export. |
| Payment methods | The easyPos payment type of each method (CASH, CARD, ACCOUNT, …), and the type of a bill not paid yet. CASH, BANKNOTE, CARD, CHECK, SVOUCHER, COMPANY and ORDER make a cash bill; any other type makes a non-cash bill. |
| Units | The easyPos unit code of each unit, and the code of any other unit. |
| Bank account on the bill | Printed on a bill paid by bank transfer (ACCOUNT). |
| Documents that are fiscalised | The document types reported when posted. |
| Cash deposit / withdraw | The document types that report cash put into or taken from the till. |
| Supplier invoices | What a supplier invoice becomes: the purchase and credit-note document types, the warehouse or cost centre, and the type and category of a new supplier. |

The codes are stored as JSON in the row (`Codes`). They are configuration rows, not code. **Test and save** saves nothing unless easyPos accepts the token. **Switch off…** stops the reporting and keeps the register.

The company currency must be ALL.

### Fiscal register

Every call made to easyPos: bills, cancellations, corrections, opening cash, deposits, withdrawals and imported supplier invoices (`payments.tbl_fiscal_receipt`). Filters: period, status (Fiscalised, Not fiscalised, Refused, Cancelled, Corrected) and kind. A row not confirmed has **Send again**. A confirmed row opens easyPos's own A4 PDF (the e-invoice PDF for an e-invoice) or its 80 mm receipt image.

### Posted, never sent

A bill is reported right after its posting is saved. If the server stops in between (a crash, a restart, a deploy), the bill stays posted with no receipt at all, so it never shows as Not fiscalised. The register then shows a card **Posted, never sent** above its filters, read from the database each time the tab opens. It lists the posted documents that should have gone to easyPos and have no receipt:

- a document of a type marked Fiscalise;
- a cash deposit or withdrawal named in the codes (not a payment made from a bill);
- a reversal of a bill that has its receipt;

posted since the connection was first set (by its time and its posting date), and more than two minutes ago, so a bill still on its way is not shown. Each row shows the number (it opens the document), posting date, client or supplier and total, with **Send**.

**Send** reports the document as its posting would have, with the document's id as easyPos's `docId`, so it can never make a second fiscal bill. The answer lands in the register: Fiscalised, or Not fiscalised / Refused with **Send again**. If the document was sent meanwhile, its receipt is shown. Nothing is sent by itself.

Refused when:

- "There is no such posted document."
- "This document has nothing to report: check the company's Fiskalizimi connection and the document's type."

API: `GET /fiskalizimi/not-sent?page=`, `POST /fiskalizimi/documents/{id}/send`

### Supplier invoices

The invoices other businesses issued to the company, as the tax system holds them:

1. Choose the period and press **Fetch from the tax system**. An invoice already brought in shows its ERP document.
2. **Open** an invoice to see its lines. The supplier is found by NIPT. An unknown supplier is created from the invoice (NIPT, address, city) with the type and category set on the Settings tab.
3. Pair every line with a product. A pairing is remembered for that supplier's item (`products.tbl_supplier_item`), so the next invoice comes paired.
4. Press **Make a draft**. The result is a **draft** purchase document (or supplier credit note), never posted. A person checks it in the documents and posts it.

## Printing

- **At the till**, after every bill: the fiscal QR code and the NIVF. **Print receipt** prints the till's own 80 mm receipt: lines, total, fiscal number, NIVF (FIC), NSLF (IIC), NIVFSH (EIC) when there is one, and the QR code of the verification link.
- **The A4 document print** (Print in the document editor) ends with the same fiscal block. A document sent but not confirmed prints *Not fiscalised*.

## Through Claude

Every action of this screen is also an MCP tool for administrators: `fiskalizimi`, `save_fiskalizimi`, `switch_off_fiskalizimi`, `fiskalizimi_operators`, `fiskalizimi_taxpayers`, `fiscal_register`, `fiscal_send_again`, `fiscal_not_sent`, `fiscal_send_not_sent`, `supplier_invoices`, `make_supplier_invoice_draft`. See [MCP tools](../mcp/tools.md). The token is accepted only with an explicit yes and never given back.

## Trying it

easyPos publishes no test credentials. A development token is asked for at ESDP (support@easypos.al). With it, choose **Development**, paste the token, and press **Test and save**.
