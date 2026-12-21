"""
Exchange differences on payments (the founder's approval of the open-gaps plan, 2026-12-21): when a payment covers an invoice in another
currency, posting writes the company-currency gain or loss on the payment line (exchange_gain_lcu / exchange_loss_lcu). This script gives
every line scenario of the document types that pay open items, and of their reversals, the lines that post it. Written into base/ScenarioConf.json;
every row this script made before is replaced (keys with ":exchange:"), nothing else is touched. Run it after the other base scripts, then build_country.py.

Each scenario already has a control line: the account the partner's debt sits on (clients, suppliers, or the account picked on the line), on the
partner's side of the payment (credit on a receipt, where the partner is on the from side; debit on a payment, where the partner is on the to side).
The exchange lines take that line's account:
- a gain debits the control account and credits the exchange gain (role exchange_gain);
- a loss debits the exchange loss (role exchange_loss) and credits the control account;
- a reversal's lines are the same, each on the other side.
A scenario whose control line can't be told (none, or more than one on the partner's side) is listed and left without them.
"""
import json
import os

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'base')
MARK = ':exchange:'
GAIN, LOSS = 'elements:exchange_gain', 'elements:exchange_loss'
NAMES = {GAIN: (12, 'Transaction exchange gain'), LOSS: (13, 'Transaction exchange loss')}
PARTNER_TABLE = 'tbl_partner'


def load(model):
    return json.load(open(os.path.join(BASE, f'{model}.json'), encoding='utf-8'))


def save(model, rows):
    with open(os.path.join(BASE, f'{model}.json'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps(rows, ensure_ascii=False, indent=1) + '\n')


def rows_for(control, reverse):
    """The four lines (credit, value, place, cost-centre place, account): the gain's two, then the loss's two."""
    made = [(False, GAIN, control['Place'], control.get('CostCenterPlace'), control['ChartId']),
            (True, GAIN, None, control.get('CostCenterPlace'), 'role:exchange_gain'),
            (False, LOSS, None, control.get('CostCenterPlace'), 'role:exchange_loss'),
            (True, LOSS, control['Place'], control.get('CostCenterPlace'), control['ChartId'])]
    return [(not credit, value, place, centre, chart) for credit, value, place, centre, chart in made] if reverse else made


def conf(scenario, n, credit, value, place, centre, chart):
    number, name = NAMES[value]
    tail = scenario.split(':', 1)[1].replace(':', '_')
    return {'Key': f'scenario_conf{MARK}{tail}:{n}', 'IdSup': None, 'Active': True, 'ScenarioId': scenario, 'ChartId': chart, 'ChartName': None,
            'Side': credit, 'SideValue': 'Credit' if credit else 'Debit', 'Value': number, 'ValueName': name, 'ValueElementsId': value,
            'Place': place, 'CostCenterPlace': centre}


def build():
    lines = [c for c in load('ScenarioConf') if MARK not in c['Key']]
    scenarios = load('Scenario')
    types = {t['Key']: t for t in load('DocumentType')}
    tables = {e['Key']: e.get('Table') for e in load('Elements')}
    side_from = {r['DocumentTypeId']: tables.get(r.get('ElementsId')) for r in load('DocumentTypeConfFrom')}
    side_to = {r['DocumentTypeId']: tables.get(r.get('ElementsId')) for r in load('DocumentTypeConfTo')}
    paying = {k for k, t in types.items() if t.get('PaysOpenItems')}
    reversals = {k for k, t in types.items() if t.get('IsReversal') and t.get('ReversedDocumentTypeId') in paying}
    link_type = {l['Key']: l['DocumentTypeId'] for l in load('InterDocumentTypeTransactionType') if l['DocumentTypeId'] in paying | reversals}
    by_scenario = {}
    for c in lines:
        by_scenario.setdefault(c['ScenarioId'], []).append(c)
    added, skipped = 0, []
    for s in scenarios:
        document = link_type.get(s['DocumentTypeTransactionTypeId'])
        if document is None:
            continue
        partner_from, partner_to = side_from.get(document) == PARTNER_TABLE, side_to.get(document) == PARTNER_TABLE
        if partner_from == partner_to:
            skipped.append((s['Key'], document, 'no single partner side'))
            continue
        # The partner's debt goes down on its own side: credit when it stands on the from side, debit when on the to side.
        controls = [c for c in by_scenario.get(s['Key'], []) if c['Side'] == partner_from and c['ValueElementsId'] in ('elements:174', 'elements:180')]
        if len(controls) != 1:
            skipped.append((s['Key'], document, f'{len(controls)} control lines'))
            continue
        made = rows_for(controls[0], document in reversals)
        lines.extend(conf(s['Key'], n, *line) for n, line in enumerate(made, 1))
        added += 1
    save('ScenarioConf', lines)
    print(f'{added} scenarios got exchange lines; {len(lines)} lines in the base')
    for key, document, why in skipped:
        print(f'  left out {key} ({document}): {why}')


if __name__ == '__main__':
    build()
