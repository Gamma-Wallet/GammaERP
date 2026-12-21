"""
Back-dated stock documents (the founder's approval, 2026-12-21): posting refuses a stock line dated before the last posted movement of its
product at its place. A company property with code ALLOW_BACKDATED_STOCK (Company type, number: 1 = allowed, empty = refused) switches the
check off for a company that accepts that later costs are not worked out again. The row it made before is replaced; nothing else is touched.
Run it before build_country.py.
"""
import json
import os

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'base')
KEY = 'cost_center_type_info:allow_backdated_stock'
EN = 'Back-dated stock documents allowed'
ROW = {'Key': KEY, 'IdSup': None, 'Active': True, 'TypeId': 'cost_center_type:COMPANY', 'Name': {'en': EN}, 'Required': False, 'Kind': 2,
       'SortOrder': 32, 'IsFile': False, 'Code': 'ALLOW_BACKDATED_STOCK'}
T = {
    'bg': 'Разрешени складови документи с минала дата', 'cs': 'Povoleny skladové doklady se zpětným datem', 'da': 'Tilbagedaterede lagerbilag tilladt',
    'de': 'Rückdatierte Lagerbelege erlaubt', 'el': 'Επιτρέπονται αναδρομικά έγγραφα αποθήκης', 'es': 'Documentos de existencias con fecha anterior permitidos',
    'et': 'Tagasiulatuva kuupäevaga laodokumendid lubatud', 'fi': 'Takautuvasti päivätyt varastotositteet sallittu', 'fr': 'Documents de stock antidatés autorisés',
    'hr': 'Dopušteni skladišni dokumenti s ranijim datumom', 'hu': 'Visszadátumozott készletbizonylatok engedélyezve', 'it': 'Documenti di magazzino retrodatati consentiti',
    'lt': 'Leidžiami atsargų dokumentai atgaline data', 'lv': 'Atļauti krājumu dokumenti ar atpakaļejošu datumu', 'mk': 'Дозволени документи за залиха со претходен датум',
    'nl': 'Antedateerde voorraaddocumenten toegestaan', 'pl': 'Dozwolone dokumenty magazynowe z datą wsteczną', 'pt': 'Documentos de stock com data anterior permitidos',
    'ro': 'Documente de stoc cu dată anterioară permise', 'sk': 'Povolené skladové doklady so spätným dátumom', 'sl': 'Dovoljeni zalogovni dokumenti s preteklim datumom',
    'sq': 'Lejohen dokumentet e magazinës me datë të mëparshme', 'sv': 'Bakåtdaterade lagerdokument tillåtna',
}


def build():
    path = os.path.join(BASE, 'CostCenterTypeInfo.json')
    rows = [r for r in json.load(open(path, encoding='utf-8')) if r['Key'] != KEY]
    rows.append(ROW)
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps(rows, ensure_ascii=False, indent=1) + '\n')
    names = os.path.join(BASE, 'names.tsv')
    lines = [l for l in open(names, encoding='utf-8').readlines() if not l.startswith(KEY + '\t')]
    lines.append(f"{KEY}\tName\t{EN}\t{T['sq']}\t{T['it']}\t{T['el']}\n")
    open(names, 'w', encoding='utf-8', newline='\n').writelines(lines)
    for lang, text in T.items():
        p = os.path.join(BASE, 'translations', f'{lang}.tsv')
        kept = [l for l in open(p, encoding='utf-8').readlines() if l.split('\t', 1)[0] != EN]
        open(p, 'w', encoding='utf-8', newline='\n').writelines(kept + [f'{EN}\t{text}\n'])
    print('Back-dated stock: 1 company property')


if __name__ == '__main__':
    build()
