# Payment runs and SEPA files

Paying several supplier invoices at once, then giving the bank one file with all the transfers.

**Where:** Currencies and payments › Payment run (`/payment-run`). The SEPA file is also on a posted payment (Documents › the payment › **SEPA file**). **Who:** whoever has the Payment run screen. Nothing is posted or sent by itself.

## How it works

1. The screen lists the **open supplier invoices due by a day**: due date on or before it (the invoice date when it has none), the most overdue first. Each row shows what is open in the invoice's currency, and the supplier's IBAN.
2. You tick the invoices, choose the **bank account** that pays and the **payment day**, and press **Make the draft payments**.
3. The run makes **one draft payment per supplier**: from the bank account to the supplier, one line per invoice. Each line pays **all that is open** on its invoice and names it (the invoice number the payment covers, see [Payments and open invoices](../documents/payments-and-open-invoices.md)). An invoice in a foreign currency is paid in its own currency, so posting books the exchange difference.
4. You check and post the payments under Documents.
5. **SEPA file** gives the bank file of the posted (or approved) payments. You upload it to your bank's online banking.

A payment covers the invoices of one partner only. That is why a run makes one payment per supplier, not one payment for all.

## Which document type

The run uses the company's document type that **pays open items** (Document types › "A payment: its lines name the invoices they cover"). It must have a cost centre on its From side, a partner on its To side, and a line type whose scope takes the supplier. The first such type by code is used; the starter packs' **Payment** (`MP`) fits. Without one the run is refused: "no document type of the company pays open items from … to …".

## Bank details

| What | Where it is kept |
|------|------------------|
| The bank account's IBAN, BIC and holder | On the bank account: Bank statements › the account, or the MCP tool `set_bank_account_iban` (the same as for a payment QR code). See [Open banking](open-banking.md). |
| The supplier's IBAN and BIC | The supplier's properties with codes `IBAN` and `BIC` (partner types Person, SME, Ltd, Group company). Spaces are allowed; the file writes the IBAN without them. |

## The SEPA file

ISO 20022 **pain.001.001.09**, the SEPA credit transfer as the EPC's guidelines describe it:

- one payment block per payment: the bank account's IBAN and BIC (no BIC: "not provided"), the payment day as the execution day (a day already gone: today);
- one transfer per line to the supplier: the amount, the supplier's name, IBAN and BIC (if any), the invoice number as the remittance text;
- service level SEPA, charges shared (SLEV);
- texts in the SEPA Latin character set: accents are taken off ("Serviços" becomes "Servicos"), names cut at 70 characters, the remittance at 140.

The file name is `GE<date and time>.xml` (from the screen) or `SEPA-<payment>.xml` (from a payment).

**Refused**, naming each payment, when:
- the payment is a draft (approve or post it first) or is reversed;
- its bank account has no IBAN;
- its supplier has no IBAN, or an IBAN that fails the check;
- a line is not in euro (a SEPA transfer is in euro only; an ALL invoice is paid another way).

## Actions

### Make a payment run

Steps:
1. Open Currencies and payments › Payment run. Choose **Due by**.
2. Tick the invoices (the box in the header ticks all).
3. Choose the **Bank** and the **Payment day**. Press **Make the draft payments**.

Result: the drafts are listed with their totals (in the invoice currency, or the company's when one supplier's invoices are in several). Click one to open it. All are made or none.

Refused when: an invoice is no longer open on the payment day, or no document type pays open items from that bank to that supplier.

API: `GET /payment-run?dueBy=…[&partnerIds=…]`, `POST /payment-run/drafts` (`bankId`, `date`, `documentIds`).

### Download the SEPA file

Steps:
1. Post the payments (Documents).
2. Press **SEPA file** on the Payment run screen (for the payments just made) or on a posted payment.

Result: the XML file is downloaded. Nothing in the ERP changes.

API: `POST /payment-run/sepa` (a list of payment ids), answered with the file.

## MCP

| Tool | Does | Changes |
|---|---|---|
| `payment_run_preview` | The open supplier invoices due by a day, with the supplier's IBAN and BIC | no |
| `payment_run_make_draft` | The draft payments of the invoices given, one per supplier | yes (drafts) |
| `sepa_file` | The SEPA file of posted or approved payments, as text | no |

## Configuration updates

Existing companies get the IBAN and BIC properties and the menu item from the update **2026-12-21-payment-runs** (System settings › Configuration updates, see [configuration-updates.md](../system-settings/configuration-updates.md)).
