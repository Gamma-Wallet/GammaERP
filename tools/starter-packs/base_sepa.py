"""
Payment runs and SEPA files (the founder's approval of the open-gaps plan, 2026-12-21): Currencies and payments › Payment run lists the open supplier
invoices due by a day and makes one draft payment per supplier; a posted or approved payment gives a SEPA credit transfer file (pain.001.001.09).

This script gives:
- the partner types a supplier can be (Person, SME, Ltd, Group company) two text properties, IBAN (code IBAN) and BIC (code BIC), where the file sends
  each transfer; the bank account's own IBAN and BIC are typed on the bank account (Bank statements);
- the menu item under Currencies and payments.
Every row it made before is replaced (keys with ":sepa:"); nothing else is touched. Run it before build_country.py.
"""
import json
import os

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'base')
MARK = ':sepa:'
TYPES = ['PERSON', 'SME', 'LTD', 'GROUP_COMPANY']
PROPERTIES = [('IBAN', 'IBAN', 6), ('BIC', 'BIC', 7)]
MENU = {'Key': f'menu{MARK}PAYMENT_RUN', 'IdSup': 'menu:CURRENCIES_AREA', 'Active': True, 'IsElement': True, 'Code': 'PAYMENT_RUN',
        'Name': {'en': 'Payment run'}, 'SortOrder': 16, 'Screen': 'payment-run', 'Parameter': None, 'DocumentCategoryId': None,
        'Icon': 'credit-card', 'AdminOnly': False}
RUN = {
    'bg': 'Пакетно плащане', 'cs': 'Platební dávka', 'da': 'Betalingskørsel', 'de': 'Zahlungslauf', 'el': 'Μαζική πληρωμή', 'es': 'Remesa de pagos',
    'et': 'Maksete koondamine', 'fi': 'Maksuajo', 'fr': 'Campagne de paiement', 'hr': 'Skupno plaćanje', 'hu': 'Fizetési futtatás', 'it': 'Distinta di pagamento',
    'lt': 'Mokėjimų paketas', 'lv': 'Maksājumu pakete', 'mk': 'Збирно плаќање', 'nl': 'Betaalrun', 'pl': 'Przebieg płatności', 'pt': 'Lote de pagamentos',
    'ro': 'Lot de plăți', 'sk': 'Platobná dávka', 'sl': 'Paketno plačilo', 'sq': 'Pagesa në grup', 'sv': 'Betalningskörning',
}


def load(model):
    return json.load(open(os.path.join(BASE, f'{model}.json'), encoding='utf-8'))


def save(model, rows):
    with open(os.path.join(BASE, f'{model}.json'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps(rows, ensure_ascii=False, indent=1) + '\n')


def build():
    infos = [r for r in load('PartnerTypeInfo') if MARK not in r['Key']]
    keys = []
    for kind in TYPES:
        for code, name, order in PROPERTIES:
            key = f'partner_type_info{MARK}{kind}_{code}'
            keys.append((key, name))
            infos.append({'Key': key, 'IdSup': None, 'Active': True, 'TypeId': f'partner_type:{kind}', 'Name': {'en': name}, 'Description': {'en': name},
                          'Required': False, 'Kind': 1, 'SortOrder': float(order), 'ElementsId': None, 'IsFile': False, 'Code': code})
    save('PartnerTypeInfo', infos)
    menu = [r for r in load('Menu') if MARK not in r['Key']]
    menu.append(MENU)
    save('Menu', menu)
    names = os.path.join(BASE, 'names.tsv')
    lines = [l for l in open(names, encoding='utf-8').readlines() if MARK not in l.split('\t', 1)[0]]
    for key, name in keys:
        lines.append(f'{key}\tName\t{name}\t{name}\t{name}\t{name}\n')
        lines.append(f'{key}\tDescription\t{name}\t{name}\t{name}\t{name}\n')
    open(names, 'w', encoding='utf-8', newline='\n').writelines(lines)
    for lang, text in RUN.items():
        p = os.path.join(BASE, 'translations', f'{lang}.tsv')
        kept = [l for l in open(p, encoding='utf-8').readlines() if l.split('\t', 1)[0] != 'Payment run']
        kept = [l for l in kept if l.split('\t', 1)[0] not in ('IBAN', 'BIC')]
        # IBAN and BIC are written the same in every language.
        open(p, 'w', encoding='utf-8', newline='\n').writelines(kept + [f'Payment run\t{text}\n', 'IBAN\tIBAN\n', 'BIC\tBIC\n'])
    print(f'SEPA: {len(keys)} partner properties, 1 menu item')


if __name__ == '__main__':
    build()
