"""
Jinius, Cyprus's e-invoicing network (the founder, 2026-12-23: only in Cyprus): what the Cypriot pack has and no other country's.

- the row that lets a company of Cyprus use the Jinius connection (FiscalKindCountry), as Albania's lets one use easyPos;
- the menu item under Currencies and payments;
- the property Registration number (REG_NUMBER) of the company and of the partner types that are companies: Jinius finds a company by two of its VAT number,
  tax identification number and registration number.
Patches the built pack in place, so run it after build_country.py CY. Rows it made before are replaced (their keys end in ":jinius").

    python country_jinius.py
"""
import json
import os

PACK = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'src', 'backend', 'Gamma.Erp.Seed', 'Packs', 'CY')
MARK = ':jinius'
NAME = {'en': 'Registration number', 'el': 'Αριθμός εγγραφής'}


def patch(model, rows):
    path = os.path.join(PACK, f'{model}.json')
    old, end = [], ''
    if os.path.exists(path):
        text = open(path, encoding='utf-8').read()
        old, end = json.loads(text), '\n' if text.endswith('\n') else ''
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps([r for r in old if not r['Key'].endswith(MARK)] + rows, ensure_ascii=False, indent=1) + end)


def info(table, kind, order, elements):
    return {'Key': f'{table}_info:{kind}_REG_NUMBER{MARK}', 'IdSup': None, 'Active': True, 'TypeId': f'{table}:{kind}', 'Name': NAME, 'Description': NAME, 'Required': False,
            'Kind': 1, 'SortOrder': order, 'ElementsId': elements, 'IsFile': False, 'Code': 'REG_NUMBER'}


patch('FiscalKindCountry', [{'Key': f'fiscal_kind_country{MARK}', 'IdSup': None, 'Active': True, 'Kind': 'Jinius', 'CountryCode': 'CY'}])
patch('Menu', [{'Key': f'menu:JINIUS{MARK}', 'IdSup': 'menu:CURRENCIES_AREA', 'Active': True, 'IsElement': True, 'Code': 'JINIUS', 'Name': {'en': 'Jinius', 'el': 'Jinius'},
                'SortOrder': 70, 'Screen': 'jinius', 'Parameter': None, 'DocumentCategoryId': None, 'Icon': 'receipt', 'AdminOnly': True}])
patch('CostCenterTypeInfo', [info('cost_center_type', 'COMPANY', 2.5, 'elements:1')])
patch('PartnerTypeInfo', [info('partner_type', kind, 1.5, None) for kind in ('SME', 'LTD', 'GROUP_COMPANY')])
