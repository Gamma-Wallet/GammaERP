"""
CAMT.053 bank statements (the founder's approval, 2026-12-21): a statement format of kind camt053, which reads the ISO 20022 statement file (entries and
its opening and closing balances) and ignores the column settings. The row it made before is replaced; nothing else is touched. Run it before
build_country.py.
"""
import json
import os

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'base')
KEY = 'bank_statement_format:CAMT053'
ROW = {'Key': KEY, 'IdSup': None, 'Active': True, 'Name': {'en': 'CAMT.053 (ISO 20022)'}, 'Kind': 'camt053', 'Separator': ',', 'HeaderLines': 0,
       'DateColumn': 0, 'DateFormat': 'yyyy-MM-dd', 'TextColumn': 0, 'ReferenceColumn': None, 'AmountColumn': None, 'MoneyInColumn': None,
       'MoneyOutColumn': None, 'DecimalComma': False}


def build():
    path = os.path.join(BASE, 'BankStatementFormat.json')
    rows = [r for r in json.load(open(path, encoding='utf-8')) if r['Key'] != KEY]
    rows.append(ROW)
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps(rows, ensure_ascii=False, indent=1) + '\n')
    print('CAMT.053: 1 statement format')


if __name__ == '__main__':
    build()
