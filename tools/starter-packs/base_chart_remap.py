"""
Re-map a period (the founder's approval of the open-gaps plan, 2026-12-21, item 3c): Accounting setup › Re-map a period brings a chart's past entries to
today's account mapping as a draft of the chart's group adjustment journal.

This script gives the menu item under Accounting setup, with its name in every pack language. Every row it made before is replaced (keys with
":chart_remap:"); nothing else is touched. Run it before build_country.py.
"""
import json
import os

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'base')
MARK = ':chart_remap:'
KEY = f'menu{MARK}CHART_REMAP'
EN = 'Re-map a period'
MENU = {'Key': KEY, 'IdSup': 'menu:ACCOUNTING_SETUP', 'Active': True, 'IsElement': True, 'Code': 'CHART_REMAP', 'Name': {'en': EN}, 'SortOrder': 85,
        'Screen': 'chart-remap', 'Parameter': None, 'DocumentCategoryId': None, 'Icon': 'git-branch', 'AdminOnly': False}
T = {
    'bg': 'Повторно съпоставяне на период', 'cs': 'Přemapovat období', 'da': 'Omkortlæg en periode', 'de': 'Zeitraum neu zuordnen', 'el': 'Νέα αντιστοίχιση περιόδου',
    'es': 'Reasignar un periodo', 'et': 'Perioodi ümberkaardistamine', 'fi': 'Kauden uudelleenkohdistus', 'fr': 'Réaffecter une période', 'hr': 'Ponovno mapiranje razdoblja',
    'hu': 'Időszak újraleképezése', 'it': 'Rimappa un periodo', 'lt': 'Laikotarpio pakartotinis susiejimas', 'lv': 'Perioda pārkartēšana', 'mk': 'Повторно мапирање на период',
    'nl': 'Periode opnieuw toewijzen', 'pl': 'Ponowne mapowanie okresu', 'pt': 'Remapear um período', 'ro': 'Remapare perioadă', 'sk': 'Premapovať obdobie',
    'sl': 'Ponovna preslikava obdobja', 'sq': 'Rihart lidhjet e një periudhe', 'sv': 'Mappa om en period',
}


def path(model):
    return os.path.join(BASE, f'{model}.json')


def build():
    menu = [r for r in json.load(open(path('Menu'), encoding='utf-8')) if MARK not in r['Key']]
    menu.append(MENU)
    with open(path('Menu'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps(menu, ensure_ascii=False, indent=1) + '\n')
    names = os.path.join(BASE, 'names.tsv')
    lines = [l for l in open(names, encoding='utf-8').readlines() if l.split('\t', 1)[0] != KEY]
    lines.append(f"{KEY}\tName\t{EN}\t{T['sq']}\t{T['it']}\t{T['el']}\n")
    open(names, 'w', encoding='utf-8', newline='\n').writelines(lines)
    for lang, text in T.items():
        p = os.path.join(BASE, 'translations', f'{lang}.tsv')
        kept = [l for l in open(p, encoding='utf-8').readlines() if l.split('\t', 1)[0] != EN]
        open(p, 'w', encoding='utf-8', newline='\n').writelines(kept + [f'{EN}\t{text}\n'])
    print('Re-map a period: 1 menu item, 23 translations')


if __name__ == '__main__':
    build()
