"""Writes the activity profiles of base/profiles (document types by key) into every country pack (by that country's codes), without
rebuilding the packs. build_country.py writes the same profiles when a pack is rebuilt. Keys a country's pack does not have are left out."""
import glob, json, os

TOOLS = os.path.dirname(os.path.abspath(__file__))
BASE = os.path.join(TOOLS, 'base')
PACKS = os.path.join(TOOLS, '..', '..', 'src', 'backend', 'Gamma.Erp.Seed', 'Packs')

for pack in sorted(glob.glob(os.path.join(PACKS, '[A-Z][A-Z]'))):
    country = os.path.basename(pack)
    code_of = {r['Key'].split(':', 1)[1]: r['Code'] for r in json.load(open(os.path.join(pack, 'DocumentType.json'), encoding='utf-8'))}
    places = {r['Code'] for r in json.load(open(os.path.join(pack, 'CostCenterType.json'), encoding='utf-8'))}
    for f in sorted(glob.glob(os.path.join(BASE, 'profiles', '*.json'))):
        profile = json.load(open(f, encoding='utf-8'))
        missing = [k for k in profile['DocumentType'] if k not in code_of]
        profile['DocumentType'] = sorted({code_of[k] for k in profile['DocumentType'] if k in code_of})
        if 'CostCenterType' in profile:
            missing += [c for c in profile['CostCenterType'] if c not in places]
            profile['CostCenterType'] = [c for c in profile['CostCenterType'] if c in places]
        with open(os.path.join(pack, 'profiles', os.path.basename(f)), 'w', encoding='utf-8', newline='\n') as o:
            o.write(json.dumps(profile, ensure_ascii=False, indent=1) + '\n')
        if missing:
            print(country, os.path.basename(f), 'not in this pack:', missing)
print('done')
