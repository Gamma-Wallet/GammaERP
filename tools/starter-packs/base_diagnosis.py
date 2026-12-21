"""
Diagnosis charge on a refused repair (the founder's approval of the open-gaps plan, 2026-12-21): when the client refuses a repair's offer, the board's
"Bill the diagnosis" makes a draft invoice with the repair point's diagnosis service (tbl_point_of_sale_setting.diagnosis_product_id).

This script gives:
- the service "Diagnosis" (code DIAGNOSIS, type Service, category Services, unit Piece, standard VAT), without a price: the company sets its price;
- the repair shops' settings (kind POS_REPAIRS) pointing at it;
- the activity profiles: the repair ones (car service, computer shop, electronics service) keep it, the others leave it out ("Product": []).
Every row it made before is replaced (keys with ":diagnosis:" and the product's own key); nothing else is touched. Run it before build_country.py.
"""
import json
import os

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'base')
MARK = ':diagnosis:'
PRODUCT = 'product:DIAGNOSIS'
EN = 'Diagnosis'
REPAIR_PROFILES = {'CAR_SERVICE', 'COMPUTER_SHOP', 'ELECTRONICS_SERVICE'}
T = {
    'bg': 'Диагностика', 'cs': 'Diagnostika', 'da': 'Diagnose', 'de': 'Diagnose', 'el': 'Διάγνωση', 'es': 'Diagnóstico', 'et': 'Diagnostika',
    'fi': 'Vianmääritys', 'fr': 'Diagnostic', 'hr': 'Dijagnostika', 'hu': 'Diagnosztika', 'it': 'Diagnosi', 'lt': 'Diagnostika', 'lv': 'Diagnostika',
    'mk': 'Дијагностика', 'nl': 'Diagnose', 'pl': 'Diagnostyka', 'pt': 'Diagnóstico', 'ro': 'Diagnosticare', 'sk': 'Diagnostika', 'sl': 'Diagnostika',
    'sq': 'Diagnostikim', 'sv': 'Felsökning',
}


def path(model):
    return os.path.join(BASE, f'{model}.json')


def load(model):
    return json.load(open(path(model), encoding='utf-8')) if os.path.exists(path(model)) else []


def save(model, rows):
    with open(path(model), 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps(rows, ensure_ascii=False, indent=1) + '\n')


def mine(r):
    return MARK in r['Key'] or r['Key'] == PRODUCT


def build():
    products = [r for r in load('Product') if not mine(r)]
    products.append({'Key': PRODUCT, 'IdSup': None, 'Active': True, 'TypeId': 'product_type:SERVICE', 'Code': 'DIAGNOSIS', 'Name': {'en': EN},
                     'Description': None, 'IsComposite': False, 'VatGroupId': 'vat_group:STANDARD'})
    save('Product', products)
    categories = [r for r in load('InterProductCategory') if not mine(r)]
    categories.append({'Key': f'inter_product_category{MARK}DIAGNOSIS', 'IdSup': None, 'Active': True, 'ElementId': PRODUCT, 'CategoryId': 'product_category:SERVICE'})
    save('InterProductCategory', categories)
    units = [r for r in load('InterProductSpecificUnit') if not mine(r)]
    units.append({'Key': f'inter_product_specific_unit{MARK}DIAGNOSIS', 'IdSup': None, 'Active': True, 'ProductId': PRODUCT, 'UnitId': 'unit:PIECE', 'SortOrder': 1.0})
    save('InterProductSpecificUnit', units)
    settings = load('PointOfSaleSetting')
    for r in settings:
        if r['Key'] == 'point_of_sale_setting:POS_REPAIRS':
            r['DiagnosisProductId'] = PRODUCT
    save('PointOfSaleSetting', settings)
    for name in os.listdir(os.path.join(BASE, 'profiles')):
        p = os.path.join(BASE, 'profiles', name)
        profile = json.load(open(p, encoding='utf-8'))
        profile['Product'] = ['DIAGNOSIS'] if name[:-5] in REPAIR_PROFILES else []
        with open(p, 'w', encoding='utf-8', newline='\n') as f:
            f.write(json.dumps(profile, ensure_ascii=False, indent=1) + '\n')
    names = os.path.join(BASE, 'names.tsv')
    lines = [l for l in open(names, encoding='utf-8').readlines() if l.split('\t', 1)[0] != PRODUCT]
    lines.append(f"{PRODUCT}\tName\t{EN}\t{T['sq']}\t{T['it']}\t{T['el']}\n")
    open(names, 'w', encoding='utf-8', newline='\n').writelines(lines)
    for lang, text in T.items():
        p = os.path.join(BASE, 'translations', f'{lang}.tsv')
        kept = [l for l in open(p, encoding='utf-8').readlines() if l.split('\t', 1)[0] != EN]
        open(p, 'w', encoding='utf-8', newline='\n').writelines(kept + [f'{EN}\t{text}\n'])
    print('Diagnosis: 1 service, its category and unit, the repair shops\' setting, 10 profiles')


if __name__ == '__main__':
    build()
