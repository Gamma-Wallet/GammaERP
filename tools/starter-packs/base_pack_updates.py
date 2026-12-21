"""
Pack updates (the founder's approval, 2026-12-21): System settings > Configuration updates, where an administrator previews and applies the updates
of the company's pack (new and changed configuration rows for a company made before them; see make_update.py). Administrators only.
Every row it made before is replaced (keys with ":pack_updates:"); nothing else is touched. Run it before build_country.py.
"""
import json
import os

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'base')
MARK = ':pack_updates:'
MENU = {'Key': f'menu{MARK}PACK_UPDATES', 'IdSup': 'menu:SYSTEM_SETTINGS', 'Active': True, 'IsElement': True, 'Code': 'PACK_UPDATES',
        'Name': {'en': 'Configuration updates'}, 'SortOrder': 110, 'Screen': 'pack-updates', 'Parameter': None, 'DocumentCategoryId': None,
        'Icon': 'menu', 'AdminOnly': True}


def build():
    path = os.path.join(BASE, 'Menu.json')
    rows = [r for r in json.load(open(path, encoding='utf-8')) if MARK not in r['Key']]
    rows.append(MENU)
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps(rows, ensure_ascii=False, indent=1) + '\n')
    print('Configuration updates: 1 menu item')


if __name__ == '__main__':
    build()
