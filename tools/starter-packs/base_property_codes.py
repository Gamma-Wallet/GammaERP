"""
Company property codes (audit 2026-12-22, MCP findings 3.5): every company property gets its own code, so Claude and imports can set it by code.
- The three "Negative stock allowed (...)" properties shared NEGATIVE_STOCK; each gets its own code, NEGATIVE_STOCK_<ENTITY>. The engine still
  tells them apart by the entity they point at and reads any code that starts with NEGATIVE_STOCK, so a company that has not applied the
  update keeps working.
- Website gets WEBSITE; "Fiscal year starts (month)" gets FISCAL_YEAR_START (the engine reads the code, and the English name while the
  update is not applied).
Only the Code column changes. It patches the base and every built pack's CostCenterTypeInfo.json in place, so no rebuild is needed (a rebuild of
AL would drop its hand-made rows); build_country.py picks the base up later as usual. Then run make_update.py.
"""
import glob
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
FILES = [os.path.join(HERE, 'base', 'CostCenterTypeInfo.json')] + sorted(
    glob.glob(os.path.join(HERE, '..', '..', 'src', 'backend', 'Gamma.Erp.Seed', 'Packs', '*', 'CostCenterTypeInfo.json')))
CODES = {
    'cost_center_type_info:23': 'NEGATIVE_STOCK_COST_CENTERS',
    'cost_center_type_info:24': 'NEGATIVE_STOCK_PARTNERS',
    'cost_center_type_info:25': 'NEGATIVE_STOCK_EMPLOYEES',
    'cost_center_type_info:11': 'WEBSITE',
    'cost_center_type_info:fiscal_year': 'FISCAL_YEAR_START',
}
EXPECTED = {
    'cost_center_type_info:23': 'Negative stock allowed (cost centres)',
    'cost_center_type_info:24': 'Negative stock allowed (partners)',
    'cost_center_type_info:25': 'Negative stock allowed (employees)',
    'cost_center_type_info:11': 'Website',
    'cost_center_type_info:fiscal_year': 'Fiscal year starts (month)',
}


def patch(path):
    rows = json.load(open(path, encoding='utf-8'))
    done = 0
    for row in rows:
        code = CODES.get(row['Key'])
        if code is None:
            continue
        if row['Name'].get('en') != EXPECTED[row['Key']]:
            raise SystemExit(f"{path}: {row['Key']} is '{row['Name'].get('en')}', not '{EXPECTED[row['Key']]}'")
        # Code goes last, as in the other rows that have one.
        row.pop('Code', None)
        row['Code'] = code
        done += 1
    if done != len(CODES):
        raise SystemExit(f'{path}: found {done} of {len(CODES)} rows')
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps(rows, ensure_ascii=False, indent=1) + '\n')


def build():
    for path in FILES:
        patch(path)
    print(f'Company property codes: {len(CODES)} codes in {len(FILES)} files')


if __name__ == '__main__':
    build()
