# Scenario lines

One line of a posting scenario: which account, debit or credit, which amount of the document line, and where it is written.

**Where:** Accounting setup › Scenario lines (`/config/scenario-lines`, table `tbl_scenario_conf`). **Who:** an administrator changes; see [configuration-lists.md](configuration-lists.md).

## Columns

| Column | Meaning |
|--------|---------|
| Scenario | The scenario it belongs to. |
| Account | The account, for places 1 and 2 and lines with no place. Empty for the others, where the engine finds it. The group's accounts are offered too, marked ▲ with their chart's code. |
| Chart of accounts | The chart the line writes. Empty: the company's statutory chart, copied to the charts it [maps](account-mapping.md) to. Else one of the company's other charts, or a chart of its group (the corporate above it, marked ▲). See [Lines on other charts](#lines-on-other-charts). |
| Chart name | Text kept beside the account. |
| Side | Ticked: credit. Not ticked: debit. |
| Side value | The side as text. |
| Value elements | The amount the line takes: a "Transaction amount" row of `tbl_elements`, which names the column of `tbl_transaction` it reads. This is what posting uses. |
| Value, Value name | The number of the amount and its name, kept for reference. |
| Place | Where it is written, see below. |
| Cost center place | The cost centre the entry carries: 1 the from side, 2 the to side, empty for none. |

### Place

| Place | Written |
|-------|---------|
| 1 | On the account named, only when the document's from side has an element. |
| 2 | On the account named, only when the to side has an element. |
| 3 | On the line's element, which is then the account (journal account lines). Chart stays empty. |
| 4 | On the account the from side's element holds, such as a cash desk's or bank's account property. |
| 5 | On the account the to side's element holds. |
| 6 | On the account the line's element holds (a cash desk or bank line). |

The Place and Cost center place fields show numbers on the screen.

### Lines on other charts

A posting group decides which charts a document touches: the company's statutory chart, its other charts (such as IFRS) and its group's chart.

- A line with a fixed account writes that account's chart. Leave **Chart of accounts** empty and it is filled from the account; the company's statutory chart is kept as empty.
- A line that takes its account from the document (places 3 to 6) writes the statutory chart only: the account is the company's.
- A chart the company fills through [account mapping](account-mapping.md) is never written by a line: it would hold the entries twice.
- Each chart balances on its own: the lines of one chart must give debit = credit. [Unbalanced scenarios](unbalanced-scenarios.md) checks every chart.
- Entries on another chart carry the company's country. Entries on the group's chart stay the company's (they show under its name in the group's trial balance).
- The group's chart is kept in the group's currency. When it differs from the company's, the amounts are divided by the company's rate of the group's currency on the posting day, rounded to cents. The rate used is kept on the entries. No rate on or before that day refuses the posting. A cent that rounding leaves goes on the largest entry, so the chart still balances.
- The group's closed periods stop the posting too, as do the company's closed periods on that chart.

## Rules the engine keeps

- A line with no account, or no value that names an amount, refuses the posting (`NotConfiguredError`).
- An amount of 0 writes nothing.
- A side with no element skips lines of places 1, 2, 4 and 5.
- Refused when saving a line: "the chart is neither the company's nor its group's.", "the account is not of the chosen chart.", "a line taking its account from the document writes the company's statutory chart only; leave the chart empty.", "the company fills the chart … through its account mapping, so a posting group line cannot write it directly." (`MappingError`).
- Refused when posting: "in chart …, debit … ≠ credit …." (`UnbalancedError`), "the chart … is kept in …: the company has no rate of … in … on or before …." (`NotConfiguredError`), "the period is closed up to …." (`PeriodClosedError`).

## Actions

### Add or change a line

Steps:
1. Press **Add**, or click a line.
2. Choose the scenario, side, value and place. Choose the account for places 1 and 2, and the chart of accounts when the line writes another chart. Save.
3. Open Unbalanced scenarios to check the scenario still balances.

Result: documents posted from now on use it. Refused when: see [configuration-lists.md](configuration-lists.md).

API: `POST /config/scenario-lines`. What a link column offers: `GET /config/scenario-lines/choices/{column}`. Claude: `configuration_choices`, then `save_configuration_row`.

In the Excel import of the posting groups (Migration), the **Chart** column holds the chart's code; empty is the statutory chart.

### Switch a line off

Steps: open the line, press **Switch off…** and confirm.

Result: posting stops writing it, which can leave the scenario unbalanced.

API: `DELETE /config/scenario-lines/{id}`.

## Related

- [posting-scenarios.md](posting-scenarios.md)
- [unbalanced-scenarios.md](unbalanced-scenarios.md)
- [../fixed-assets/selling-an-asset.md](../fixed-assets/selling-an-asset.md)
