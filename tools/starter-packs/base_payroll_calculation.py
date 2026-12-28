"""
The Payroll menu's Rates and formulas (the founder, 2026-12-28): the screen where a company keeps the rates, tax bands and formulas its payslips are worked out
with. Its parameter is the category of documents. No country's rates or formulas are here: they come from an accountant.

It writes the base and every built pack that has the Payroll menu in place, so no pack is built again and Albania keeps its own rows. Then run make_update.py.
"""
import glob
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
BASE = os.path.join(HERE, 'base')
PACKS = os.path.join(HERE, '..', '..', 'src', 'backend', 'Gamma.Erp.Seed', 'Packs')
KEY, AFTER, ENGLISH = 'menu:payroll:RATES_AND_FORMULAS', 'menu:payroll:PAY_SETTINGS', 'Rates and formulas'
TEXTS = {
    'sq': 'Normat dhe formulat', 'it': 'Aliquote e formule', 'el': 'Συντελεστές και τύποι', 'bg': 'Ставки и формули', 'cs': 'Sazby a vzorce', 'da': 'Satser og formler',
    'de': 'Sätze und Formeln', 'es': 'Tipos y fórmulas', 'et': 'Määrad ja valemid', 'fi': 'Prosentit ja kaavat', 'fr': 'Taux et formules', 'hr': 'Stope i formule',
    'hu': 'Mértékek és képletek', 'lt': 'Tarifai ir formulės', 'lv': 'Likmes un formulas', 'mk': 'Стапки и формули', 'nl': 'Tarieven en formules', 'pl': 'Stawki i wzory',
    'pt': 'Taxas e fórmulas', 'ro': 'Cote și formule', 'sk': 'Sadzby a vzorce', 'sl': 'Stopnje in formule', 'sv': 'Satser och formler',
}


def put(folder, lang):
    path = os.path.join(folder, 'Menu.json')
    before = open(path, encoding='utf-8').read()
    menu = [r for r in json.loads(before) if r['Key'] != KEY]
    at = next((i for i, r in enumerate(menu) if r['Key'] == AFTER), None)
    if at is None:
        return False
    row = {**menu[at], 'Key': KEY, 'Code': 'RATES_AND_FORMULAS', 'Name': {'en': ENGLISH, **({} if lang == 'en' else {lang: TEXTS[lang]})}, 'SortOrder': 17,
           'Screen': 'calculations', 'Parameter': 'PAYSLIPS', 'Icon': 'percent'}
    menu.insert(at + 1, row)
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps(menu, ensure_ascii=False, indent=1) + ('\n' if before.endswith('\n') else ''))
    return True


put(BASE, 'en')
path = os.path.join(BASE, 'names.tsv')
lines = [l for l in open(path, encoding='utf-8') if not l.startswith(KEY + '\t')]
at = next(i for i, l in enumerate(lines) if l.startswith(AFTER + '\t'))
lines.insert(at + 1, '\t'.join([KEY, 'Name', ENGLISH, TEXTS['sq'], TEXTS['it'], TEXTS['el']]) + '\n')
open(path, 'w', encoding='utf-8', newline='\n').writelines(lines)
for lang, text in TEXTS.items():
    path = os.path.join(BASE, 'translations', f'{lang}.tsv')
    if not any(l.startswith(ENGLISH + '\t') for l in open(path, encoding='utf-8')):
        open(path, 'a', encoding='utf-8', newline='\n').write(f'{ENGLISH}\t{text}\n')
done = [os.path.basename(os.path.dirname(c)) for c in sorted(glob.glob(os.path.join(HERE, '*', 'country.json')))
        if put(os.path.join(PACKS, os.path.basename(os.path.dirname(c))), json.load(open(c, encoding='utf-8'))['language'])]
print(f'{ENGLISH}: {len(done)} packs: {" ".join(done)}')
