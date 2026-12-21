"""
Foreign-currency revaluation (the founder's approval of the open-gaps plan, 2026-12-21): Operations › Revalue foreign currency makes a draft of the
Revaluation journal with one line per open invoice in another currency; posting writes each invoice's company-currency difference at the posting day's
rate as an exchange gain or loss (exchange_gain_lcu / exchange_loss_lcu), as a payment does (base_exchange.py).

This script gives the Revaluation journal:
- two line types, Client (revalues receivables: RevaluesReceivables true) and Supplier (revalues payables: false), with the fill of the journal's own
  client and supplier lines;
- their scenarios, each with four lines on the partner's control account (role clients / suppliers): a gain debits it and credits the exchange gain,
  a loss debits the exchange loss and credits it (the same accounts as a payment's difference, roles exchange_gain / exchange_loss);
- the menu item under Currencies and payments.
Every row it made before is replaced (keys with ":revaluation:"); nothing else is touched. Run it after base_exchange.py, then build_country.py.
"""
import json
import os

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'base')
MARK = ':revaluation:'
DOCUMENT = 'document_type:REVALUATION_JOURNAL'
JOURNAL = 'document_type:GENERAL_JOURNAL_ENTRY'
GAIN, LOSS = 'elements:exchange_gain', 'elements:exchange_loss'
NAMES = {GAIN: (12, 'Transaction exchange gain'), LOSS: (13, 'Transaction exchange loss')}
# Line type, whether it revalues receivables, its scope (the partners it may name), the control account, the scenario's name.
LINES = [('CLIENT', True, 'elements:8', 'role:clients', 'Client'), ('SUPPLIER', False, 'elements:6', 'role:suppliers', 'Supplier')]
MENU = {'Key': f'menu{MARK}CURRENCY_REVALUATION', 'IdSup': 'menu:CURRENCIES_AREA', 'Active': True, 'IsElement': True, 'Code': 'CURRENCY_REVALUATION',
        'Name': {'en': 'Revalue foreign currency'}, 'SortOrder': 15, 'Screen': 'currency-revaluation', 'Parameter': None, 'DocumentCategoryId': None,
        'Icon': 'coins', 'AdminOnly': False}


def load(model):
    return json.load(open(os.path.join(BASE, f'{model}.json'), encoding='utf-8'))


def save(model, rows):
    with open(os.path.join(BASE, f'{model}.json'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps(rows, ensure_ascii=False, indent=1) + '\n')


def keep(rows):
    return [r for r in rows if MARK not in r['Key']]


def conf(scenario, n, credit, value, chart):
    number, name = NAMES[value]
    return {'Key': f'scenario_conf{MARK}{scenario.split(":")[-1]}:{n}', 'IdSup': None, 'Active': True, 'ScenarioId': scenario, 'ChartId': chart, 'ChartName': None,
            'Side': credit, 'SideValue': 'Credit' if credit else 'Debit', 'Value': number, 'ValueName': name, 'ValueElementsId': value,
            'Place': None, 'CostCenterPlace': None}


def build():
    links, fills, scenarios, confs, menu = (keep(load(m)) for m in ('InterDocumentTypeTransactionType', 'TransactionFill', 'Scenario', 'ScenarioConf', 'Menu'))
    journal_links = {l['TransactionTypeId']: l['Key'] for l in links if l['DocumentTypeId'] == JOURNAL}
    fill_of = {f['DocumentTypeTransactionTypeId']: f for f in fills}
    for code, receivable, scope, control, name in LINES:
        link = f'inter_document_type_transaction_type{MARK}{code}'
        links.append({'Key': link, 'IdSup': None, 'Active': True, 'DocumentTypeId': DOCUMENT, 'TransactionTypeId': f'transaction_type:{code}',
                      'ElementDebitValueElementsId': None, 'ElementCreditValueElementsId': None, 'RevaluesReceivables': receivable})
        fills.append({**fill_of[journal_links[f'transaction_type:{code}']], 'Key': f'transaction_fill{MARK}{code}', 'DocumentTypeTransactionTypeId': link})
        scenario = f'scenario{MARK}{code}'
        scenarios.append({'Key': scenario, 'IdSup': None, 'Active': True, 'Name': {'en': name}, 'DocumentTypeTransactionTypeId': link, 'ElementsId': scope})
        confs.extend(conf(scenario, n, *line) for n, line in enumerate(
            [(False, GAIN, control), (True, GAIN, 'role:exchange_gain'), (False, LOSS, 'role:exchange_loss'), (True, LOSS, control)], 1))
    menu.append(MENU)
    for model, rows in (('InterDocumentTypeTransactionType', links), ('TransactionFill', fills), ('Scenario', scenarios), ('ScenarioConf', confs), ('Menu', menu)):
        save(model, rows)
    print(f'Revaluation journal: {len(LINES)} line types, {len(LINES)} scenarios, {4 * len(LINES)} scenario lines, 1 menu item')


if __name__ == '__main__':
    build()
