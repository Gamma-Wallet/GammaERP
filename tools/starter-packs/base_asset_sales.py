"""
Selling a fixed asset (the founder's word, 2026-12-19): the scenarios of a fixed-asset line on the sales invoices, by the asset's category,
and their credit notes mirrored. Written into base/Scenario.json and base/ScenarioConf.json; every row this script made before is replaced
(keys with ":asset_sale:"), nothing else is touched. Run it after the other base scripts, then build_country.py.

A sale of an asset, at its price, with the figures the line gets when it posts (cost, depreciation so far, book value):
- the client owes the price with VAT (debit), the output VAT (credit), the proceeds of the sale (credit, role asset_sale_income);
- the asset leaves the accounts: its accumulated depreciation is cleared (debit) and its cost taken out (credit), its book value is the
  carrying amount of the asset sold (debit, role asset_sale_cost).
The proceeds less the carrying amount is the gain or loss. For any amounts debit = credit: price + VAT + depreciation + book value =
VAT + price + cost, because book value = cost - depreciation. The accumulated depreciation is the category's account in the country's
depreciation table (role accumulated_<category>); a category that is not depreciated (land) clears it on its own account.
"""
import json
import os

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'base')
MARK = ':asset_sale:'
VALUE, VAT, WITH_VAT = 'elements:174', 'elements:176', 'elements:180'
COST, DEPRECIATED, BOOK = 'elements:asset_cost', 'elements:asset_depreciated', 'elements:asset_book_value'
NAMES = {VALUE: (1, 'Line value'), VAT: (3, 'Line VAT'), WITH_VAT: (7, 'Line value with VAT'), COST: (9, 'Transaction asset cost'),
         DEPRECIATED: (10, 'Transaction asset depreciation'), BOOK: (11, 'Transaction asset book value')}
FROM, TO = 1, 2
SALES = ('SALES_INVOICE_GOODS', 'SALES_INVOICE_SERVICES')
# The asset categories' scopes on the product table (as base_posting.ASSET_SCOPES).
SCOPES = {'elements:187': 'assets', 'elements:188': 'land', 'elements:189': 'buildings', 'elements:190': 'office', 'elements:191': 'vehicles',
          'elements:192': 'computers', 'elements:193': 'furniture', 'elements:194': 'intangible'}


def load(model):
    return json.load(open(os.path.join(BASE, f'{model}.json'), encoding='utf-8'))


def save(model, rows):
    with open(os.path.join(BASE, f'{model}.json'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps(rows, ensure_ascii=False, indent=1) + '\n')


def rule(category):
    """The lines of a sale (credit, value, place, cost-centre place, account)."""
    return [(False, WITH_VAT, TO, 1, 'role:clients'), (True, VAT, FROM, 1, 'role:output_vat'), (True, VALUE, FROM, 1, 'role:asset_sale_income'),
            (False, DEPRECIATED, None, 1, f'role:accumulated_{category}'), (True, COST, None, 1, f'role:asset_{category}'),
            (False, BOOK, None, 1, 'role:asset_sale_cost')]


def mirrored(lines):
    """A credit note's lines: the sale's, each on the other side, the sides of the document swapped."""
    swap = {FROM: TO, TO: FROM, None: None}
    return [(not credit, value, swap[place], swap[centre], chart) for credit, value, place, centre, chart in lines]


def conf(scenario, n, credit, value, place, centre, chart):
    number, name = NAMES[value]
    return {'Key': f'scenario_conf{MARK}{scenario.split(MARK, 1)[1]}:{n}', 'IdSup': None, 'Active': True, 'ScenarioId': scenario, 'ChartId': chart,
            'ChartName': None, 'Side': credit, 'SideValue': 'Credit' if credit else 'Debit', 'Value': number, 'ValueName': name, 'ValueElementsId': value,
            'Place': place, 'CostCenterPlace': centre}


def build():
    scenarios = [s for s in load('Scenario') if MARK not in s['Key']]
    lines = [c for c in load('ScenarioConf') if MARK not in c['Key']]
    types = {t['Key']: t for t in load('DocumentType')}
    links = load('InterDocumentTypeTransactionType')
    link_of = {(l['DocumentTypeId'], l['TransactionTypeId']): l['Key'] for l in links}
    has = {(s['DocumentTypeTransactionTypeId'], s['ElementsId']) for s in scenarios}
    # Named as the line type, as the other line scenarios are (its names are in every language); the scope shows the category.
    name = next(t['Name'] for t in load('TransactionType') if t['Key'] == 'transaction_type:FIXED_ASSET')
    reversal_of = {t['ReversedDocumentTypeId']: k for k, t in types.items() if t.get('IsReversal')}
    added = 0
    for sale in SALES:
        for document, reverse in ((f'document_type:{sale}', False), (reversal_of.get(f'document_type:{sale}'), True)):
            link = link_of.get((document, 'transaction_type:FIXED_ASSET'))
            if link is None:
                continue
            for where, category in SCOPES.items():
                if (link, where) in has:
                    continue
                key = f'scenario{MARK}{document.split(":", 1)[1]}:{category}'
                scenarios.append({'Key': key, 'IdSup': None, 'Active': True, 'Name': name, 'DocumentTypeTransactionTypeId': link, 'ElementsId': where})
                made = mirrored(rule(category)) if reverse else rule(category)
                lines.extend(conf(key, n, *line) for n, line in enumerate(made, 1))
                has.add((link, where))
                added += 1
    save('Scenario', scenarios)
    save('ScenarioConf', lines)
    print(f'{added} asset sale scenarios; {len(scenarios)} scenarios, {len(lines)} lines in the base')


if __name__ == '__main__':
    build()
