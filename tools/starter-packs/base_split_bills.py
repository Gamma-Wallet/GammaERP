"""Split bills (the founder, 2026-12-21): bars and restaurants split a table's bill, so the restaurant kind's point-of-sale settings allow it.
Every other kind leaves it empty (not allowed); an administrator turns it on wherever it is wanted. Run once; running again changes nothing."""
import json, pathlib

base = pathlib.Path(__file__).parent / 'base'
path = base / 'PointOfSaleSetting.json'
text = path.read_text(encoding='utf-8')
rows = json.loads(text)
for r in rows:
    if r['Key'] == 'point_of_sale_setting:POS_RESTAURANT':
        r['SplitBills'] = True
path.write_text(json.dumps(rows, ensure_ascii=False, indent=1) + '\n', encoding='utf-8', newline='\r\n' if '\r\n' in text else '\n')
print('POS_RESTAURANT: SplitBills = true')
