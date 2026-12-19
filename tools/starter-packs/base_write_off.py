"""
Stock write-off (the founder, 2026-12-19): goods that can no longer be sold (expired, damaged, lost, used by the company) leave a place
without going to anyone. A document type "Stock write-off" in the Transfers category, from one place (a cost centre) and with no other side,
and a line type on products, "Written-off goods", that moves stock out of the from side only (stock direction 4: not part of anything made).
The line takes the place's oldest cost layers, as a sale does (cost layers 1 on the from side), and posts what they cost: the waste account
debited, the goods' stock account (the role goods_purchases) credited, both on the place. Nothing is set in code: the rows below are what a
company could also make on its configuration screens.

Every row this script made before is replaced. Run it after base_posting.py, then base_reversals.py (it adds "Reversal of stock write-off"),
then build_country.py. Do not run base_cost_layers.py after it without adding WRITE_OFF there: that script resets every type it does not list.
"""
import glob
import json
import os

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'base')
MARK = ':write_off:'
CODE, LINE = 'WRITE_OFF', 'WRITTEN_OFF'
TEMPLATE = 'document_type:GOODS_OUT_TO_STAFF'
TEMPLATE_LINK = 'inter_document_type_transaction_type:145'  # its goods line
PLACE, TAKE, STOCK_COST = 'elements:10', 1, 'elements:195'
COST = 'elements:195'


def load(model):
    return json.load(open(os.path.join(BASE, f'{model}.json'), encoding='utf-8'))


def save(model, rows):
    path = os.path.join(BASE, f'{model}.json')
    raw = open(path, 'rb').read()
    nl = '\r\n' if b'\r\n' in raw else '\n'
    open(path, 'w', encoding='utf-8', newline='').write(json.dumps(rows, ensure_ascii=False, indent=1).replace('\n', nl) + nl)


def fresh(model):
    return [r for r in load(model) if MARK not in r['Key']]


def key(model, name):
    return f'{model}{MARK}{name}'


doc, line = f'document_type:{CODE}', f'transaction_type:{LINE}'

template = next(t for t in load('DocumentType') if t['Key'] == TEMPLATE)
types = [t for t in fresh('DocumentType') if t['Key'] != doc]
types.append({**template, 'Key': doc, 'Code': CODE, 'Name': {'en': 'Stock write-off'}, 'Description': {'en': 'Stock write-off'},
              'SortOrder': 66.0, 'IsReversal': False, 'ReversedDocumentTypeId': None, 'NeverPosted': False})
save('DocumentType', types)

rows = [r for r in fresh('InterDocumentTypeCategory') if r.get('TypeId') != doc]
rows.append({'Key': key('inter_document_type_category', CODE), 'IdSup': None, 'Active': True, 'TypeId': doc, 'CategoryId': 'document_category:TRANSFERS'})
save('InterDocumentTypeCategory', rows)

# One side only: the place the goods leave, taking its oldest layers; the product's value is credited with what they cost.
rows = [r for r in fresh('DocumentTypeConfFrom') if r.get('DocumentTypeId') != doc]
rows.append({'Key': key('document_type_conf_from', CODE), 'IdSup': None, 'Active': True, 'DocumentTypeId': doc, 'ElementsId': PLACE,
             'CostLayers': TAKE, 'ProductValueElementsId': STOCK_COST})
save('DocumentTypeConfFrom', rows)
save('DocumentTypeConfTo', [r for r in fresh('DocumentTypeConfTo') if r.get('DocumentTypeId') != doc])

# The template's line category and VAT group (0 %: nothing is sold).
for model in ('InterDocumentTypeTransactionCategory', 'InterDocumentTypeVatGroup'):
    rows = [r for r in fresh(model) if r.get('DocumentTypeId') != doc]
    rows += [{**r, 'Key': key(model.lower(), f'{CODE}:{n}'), 'DocumentTypeId': doc} for n, r in enumerate(x for x in load(model) if x.get('DocumentTypeId') == TEMPLATE)]
    save(model, rows)

# The line type: an item, out of the from side only.
item = next(t for t in load('TransactionType') if t['Key'] == 'transaction_type:ITEM')
kinds = [t for t in fresh('TransactionType') if t['Key'] != line]
kinds.append({**item, 'Key': line, 'Code': LINE, 'Name': {'en': 'Written-off goods'}, 'Description': {'en': 'Written-off goods'}, 'SortOrder': 43.0})
save('TransactionType', kinds)
item_conf = next(c for c in load('TransactionTypeConf') if c['TransactionTypeId'] == 'transaction_type:ITEM')
rows = [r for r in fresh('TransactionTypeConf') if r.get('TransactionTypeId') != line]
rows.append({**item_conf, 'Key': key('transaction_type_conf', LINE), 'TransactionTypeId': line, 'StockDirection': 4})
save('TransactionTypeConf', rows)
rows = [r for r in fresh('InterTransactionTypeCategory') if r.get('TypeId') != line]
rows.append({'Key': key('inter_transaction_type_category', LINE), 'IdSup': None, 'Active': True, 'TypeId': line, 'CategoryId': 'transaction_category:LINES'})
save('InterTransactionTypeCategory', rows)

link = key('inter_document_type_transaction_type', f'{CODE}:{LINE}')
links = [l for l in fresh('InterDocumentTypeTransactionType') if l.get('DocumentTypeId') != doc]
links.append({'Key': link, 'IdSup': None, 'Active': True, 'DocumentTypeId': doc, 'TransactionTypeId': line,
              'ElementDebitValueElementsId': None, 'ElementCreditValueElementsId': None})
save('InterDocumentTypeTransactionType', links)
fill = next(f for f in load('TransactionFill') if f['DocumentTypeTransactionTypeId'] == TEMPLATE_LINK)
fills = fresh('TransactionFill')
fills.append({**fill, 'Key': key('transaction_fill', f'{CODE}:{LINE}'), 'DocumentTypeTransactionTypeId': link})
save('TransactionFill', fills)

# Posting: what the goods cost leaves stock for the waste expense, both on the place (as a production's waste).
template_scenario = next(s for s in load('Scenario') if s['DocumentTypeTransactionTypeId'] == TEMPLATE_LINK)
scenario = key('scenario', f'{CODE}:{LINE}')
scenarios = fresh('Scenario')
scenarios.append({**template_scenario, 'Key': scenario, 'Name': {'en': 'Written-off goods'}, 'DocumentTypeTransactionTypeId': link})
save('Scenario', scenarios)
confs = fresh('ScenarioConf')
for n, (side, chart) in enumerate(((False, 'role:waste'), (True, 'role:goods_purchases')), 1):
    confs.append({'Key': key('scenario_conf', f'{CODE}:{LINE}:{n}'), 'IdSup': None, 'Active': True, 'ScenarioId': scenario, 'ChartId': chart, 'ChartName': None,
                  'Side': side, 'SideValue': 'Credit' if side else 'Debit', 'Value': 8, 'ValueName': 'Line stock cost', 'ValueElementsId': COST,
                  'Place': None, 'CostCenterPlace': 1})
save('ScenarioConf', confs)

# Names in every pack language (names.tsv: en, sq, it, el; base/translations/<lang>.tsv for the others).
NAMES = {
    'Stock write-off': ('Asgjësim malli', 'Scarico per perdita merce', 'Διαγραφή αποθέματος'),
    'Written-off goods': ('Mall i asgjësuar', 'Merce scaricata', 'Διαγραμμένα είδη'),
}
TRANSLATIONS = {
    'bg': ('Отписване на стоки', 'Отписани стоки'), 'cs': ('Odpis zásob', 'Odepsané zboží'), 'da': ('Lagernedskrivning', 'Nedskrevne varer'),
    'de': ('Warenabschreibung', 'Abgeschriebene Ware'), 'es': ('Baja de existencias', 'Mercancía dada de baja'), 'et': ('Varude mahakandmine', 'Mahakantud kaup'),
    'fi': ('Varaston alaskirjaus', 'Poistetut tavarat'), 'fr': ('Mise au rebut de stock', 'Marchandises mises au rebut'), 'hr': ('Otpis zaliha', 'Otpisana roba'),
    'hu': ('Készletselejtezés', 'Selejtezett áru'), 'lt': ('Atsargų nurašymas', 'Nurašytos prekės'), 'lv': ('Krājumu norakstīšana', 'Norakstītās preces'),
    'mk': ('Отпис на залиха', 'Отпишана стока'), 'nl': ('Voorraadafboeking', 'Afgeboekte goederen'), 'pl': ('Likwidacja zapasów', 'Zlikwidowany towar'),
    'pt': ('Abate de existências', 'Mercadoria abatida'), 'ro': ('Scoatere din gestiune', 'Mărfuri scoase din gestiune'), 'sk': ('Odpis zásob', 'Odpísaný tovar'),
    'sl': ('Odpis zalog', 'Odpisano blago'), 'sv': ('Lagerutrangering', 'Utrangerade varor'),
}
named = [(doc, 'Stock write-off'), (line, 'Written-off goods')]
path = os.path.join(BASE, 'names.tsv')
kept = [l for l in open(path, encoding='utf-8') if l.split('\t', 1)[0] not in {k for k, _ in named}]
kept += [f'{k}\t{field}\t{n}\t' + '\t'.join(NAMES[n]) + '\n' for k, n in named for field in ('Name', 'Description')]
open(path, 'w', encoding='utf-8', newline='\n').writelines(kept)
english = list(NAMES)
for lang, texts in TRANSLATIONS.items():
    path = os.path.join(BASE, 'translations', f'{lang}.tsv')
    kept = [l for l in open(path, encoding='utf-8') if l.split('\t', 1)[0] not in english]
    kept += [f'{en}\t{text}\n' for en, text in zip(english, texts)]
    open(path, 'w', encoding='utf-8', newline='\n').writelines(kept)

# Every activity that buys goods gets it (base/profiles, by key).
for f in sorted(glob.glob(os.path.join(BASE, 'profiles', '*.json'))):
    profile = json.load(open(f, encoding='utf-8'))
    if 'PURCHASE_INVOICE_GOODS' in profile['DocumentType'] and CODE not in profile['DocumentType']:
        profile['DocumentType'] = profile['DocumentType'] + [CODE, f'REVERSAL_{CODE}']
        with open(f, 'w', encoding='utf-8', newline='\n') as o:
            o.write(json.dumps(profile, ensure_ascii=False, indent=1) + '\n')

# Each country's number code, in its own words; a code already taken gets a 2.
CODES = {'sq': 'ASG', 'it': 'SCP', 'el': 'ΔΙΑ', 'de': 'WAB', 'fr': 'MAR', 'es': 'BAJ', 'pt': 'ABT', 'cs': 'ODP', 'sk': 'ODP', 'ro': 'SDG',
         'mk': 'ОТП', 'nl': 'VAB', 'pl': 'LIK', 'hr': 'OTP', 'sl': 'ODZ', 'bg': 'ОТС'}
for path in sorted(glob.glob(os.path.join(os.path.dirname(BASE), '*', 'country.json'))):
    text = open(path, encoding='utf-8').read()
    conf = json.loads(text)
    codes = conf['document_codes']
    if codes.get('JOURNAL_PAYMENT') == 'PAY':
        short = 'WOF'
    else:
        short = CODES.get(conf['language'], 'WOF')
    codes.pop(CODE, None)
    while short in codes.values():
        short += '2'
    codes[CODE] = short
    nl = '\r\n' if '\r\n' in text else '\n'
    indent = 2 if '\n  "' in text.replace('\r\n', '\n') else 1
    open(path, 'w', encoding='utf-8', newline='').write(json.dumps(conf, ensure_ascii=False, indent=indent).replace('\n', nl) + nl)
print('stock write-off: 1 document type, 1 line type, 1 scenario; profiles and codes in every country')
