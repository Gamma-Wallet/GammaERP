# Other actions on a document

History, moving between documents, printing, e-mail, and opening a side's ledger.

**Where:** the editor of a saved document. **Who:** whoever can open the document.

## Actions

### See the history

Steps:
1. Open the **History** tab, or look at the **Activity** panel beside the document (wide screens; **Activity** / **Hide the activity** at the top shows or hides it, and the choice is kept in the browser).

Result: a timeline, newest first, of who did what and when: created the draft, changed the header (each field with its old and new value), added, changed or removed a line (item, quantity, unit, price, discount), posted it. The Activity panel shows the latest 12. "No changes recorded yet." on a new document.

API: `GET documents/{id}/changes` gives the header's versions and each line's versions with the user's name, built from the history copies (`IdChange`). History copies are always stored switched off, so only a line's current row says whether it was removed. MCP: `document_history`. The older `GET documents/{id}/history` (header values only) stays.

### Read the key facts

The top of a document shows its state as steps (Draft, Posted, Sent to the e-invoice network when it is used, Paid when the document holds an open item), and a row of facts: the partner, the total with its currency, the due date, what is still open, the partner's balance and the workplace.

API: `GET documents/{id}/open` gives the open item of a posted document: total, still open, due date and days overdue, or nothing.

### Keyboard

- Ctrl+S saves.
- Ctrl+Enter adds a line (on the Lines tab).
- Alt+← and Alt+→ open the previous and next document.
- In the lines: Enter goes to the next cell, then the next line, and adds a line after the last one; ↑ and ↓ go to the same cell on the line above or below; Ctrl+Delete removes the line.

Removing a line shows "Line N removed." with **Undo**, which puts it back. Undo is only for a draft's lines before saving: a posted document is final and is corrected by its reversal (More › Reverse…).

### Go to the previous or next document

Steps:
1. Press the left or right arrow at the top, or Alt+← / Alt+→.

Result: the document of the same type made just before or after, of those you can see. An arrow is off at the end of the list.

API: `GET documents/{id}/neighbours`.

### Print

Steps:
1. Press **Print**.

Result: a PDF opens in a new tab. It is in the company's language, whatever language the screens are in, and uses the type's print template. An unposted document carries a "not posted" mark, and a reversal says what it reverses. A bill reported through [Fiskalizimi](../currencies-and-payments/fiskalizimi.md) ends with its fiscal block: the QR code of the verification link, the fiscal number, NIVF, NSLF and, for an e-invoice, the NIVFSH; one sent but not confirmed prints "Not fiscalised".

API: `GET documents/{id}/pdf`. Not found when you can't see the document.

### Send by e-mail

Steps:
1. Press **E-mail**.
2. Type the recipients, separated by commas, semicolons or spaces. Add a subject and a message if wanted.
3. Press **Send**.

Result: the document goes as a PDF attachment.

Refused when (`MailError`):
- This installation has no mail server (Mail:Host and Mail:From).
- "x" is not an e-mail address.
- Send to 1 to 10 addresses.

API: `POST documents/{id}/email` with `{ to, subject, message }`.

### Open a side's ledger

Steps:
1. Beside a picked From or To side, click **Balance {amount}**.

Result: unsaved work is saved first, then the ledger report behind that balance opens, this year so far. The balance shows the side's debit less credit in Lcu. A side with no ledger shows none.

API: `GET cost-centers/{id}/balance` for a cost centre. The screen reads a side's balance by its table.

### Export the list to Excel

**Excel** at the top of a category's list downloads the documents as the list shows them, with its filters and order (see [the list](list.md)).

API: `GET documents/xlsx` with the list's filters, up to 50 000 rows.

## Related

- [The document list](list.md)
- [The life of a document](life-cycle.md)
