# Unbalanced scenarios

A check of the company's active posting scenarios and depreciation scenarios: it lists those that can never balance, or post nothing, and why. It changes nothing.

**Where:** Accounting setup › Unbalanced scenarios. **Who:** the `unbalanced-scenarios` report in your menu. Administrators pass.

## Actions

### Run the check

Steps:
1. Open the screen and press **Show**.

Result: one row per scenario that cannot balance: document type, scenario, and why. A depreciation scenario shows "Depreciation: {book}" as its document type. An empty list means every active scenario has lines and balances.

How it works:
- A posting scenario's lines are posted for two unrelated sample lines made by the documents' own line formula, each with a sold asset's figures too (cost, depreciation so far, book value = cost - depreciation). Debit must equal credit on both.
- A posting scenario with no lines is listed too: a document that needs it is refused when posted.
- A depreciation scenario posts the run's amount on each line, so it balances only with as many debit lines as credit lines, each on an account.
- A depreciation scenario of a book that does not post (the Tax book in the starter pack: *Posts* not ticked) only keeps values, so having no lines is not listed. Lines it does have must still balance.
- A depreciation scenario that proposes no depreciation (no months, 0 % linear and 0 % declining: Land in the starter pack) posts nothing, so having no lines is not listed either. An asset given its own rate under it needs lines before its run is journalled.

Reasons you can see:
- `NotConfiguredError`: the line's value names no amount of the transaction.
- `UnbalancedError`: the lines do not balance, with the sample's debit and credit.
- `NotConfiguredError`: the scenario has no lines; a document that needs it is refused when posted.
- `NotConfiguredError`: the depreciation scenario has no lines (only for a book that posts, and a scenario that depreciates).
- `NotConfiguredError`: a line of the depreciation scenario names no account.
- `UnbalancedError`: each line posts the run's amount, so it needs as many debit lines as credit lines.

Refused when: "this screen is not in your menu".

API: `GET /posting/unbalanced-scenarios`.

## Related

- [posting-scenarios.md](posting-scenarios.md)
- [scenario-lines.md](scenario-lines.md)
- [../fixed-assets/depreciation-scenarios.md](../fixed-assets/depreciation-scenarios.md)
