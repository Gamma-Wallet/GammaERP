"""Checks every activity profile of every pack the way the loader applies it (StarterPacks.LeftOut): reports each listed code the loader
would still drop (because a row it points at is left out), and each point-of-sale setting lost for a point-of-sale kind the profile keeps."""
import glob, json, os, sys

PACKS = os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'src', 'backend', 'Gamma.Erp.Seed', 'Packs')
SOFT = {'DefaultElementId'}

def left_out(models, profile):
    left = set()
    for model, codes in profile.items():
        rows = models[model]; by_key = {r['Key']: r for r in rows}
        listed = {c.upper() for c in codes}
        kept = {r['Key'] for r in rows if (r.get('Code') or '').upper() in listed}
        grew = True
        while grew:
            more = {by_key[k].get('IdSup') for k in kept} | {k for k, r in by_key.items() if r.get('ReversedDocumentTypeId') in kept}
            more = {k for k in more if k in by_key and k not in kept}
            kept |= more; grew = bool(more)
        left |= set(by_key) - kept
    rows = [r for m in models.values() for r in m]
    grew = True
    while grew:
        more = {r['Key'] for r in rows if r['Key'] not in left and any(k != 'Key' and k not in SOFT and isinstance(v, str) and v in left for k, v in r.items())}
        left |= more; grew = bool(more)
    return left

problems = 0
for pack in sorted(glob.glob(os.path.join(PACKS, '[A-Z][A-Z]'))):
    models = {os.path.splitext(os.path.basename(f))[0]: json.load(open(f, encoding='utf-8')) for f in glob.glob(os.path.join(pack, '*.json')) if not os.path.basename(f).startswith('_')}
    for f in sorted(glob.glob(os.path.join(pack, 'profiles', '*.json'))):
        profile = json.load(open(f, encoding='utf-8')); left = left_out(models, profile)
        name = f'{os.path.basename(pack)} {os.path.basename(f)[:-5]}'
        for model, codes in profile.items():
            dropped = sorted({r['Code'] for r in models[model] if r.get('Code') in codes and r['Key'] in left})
            if dropped: print(name, model, 'dropped:', dropped); problems += 1
        kinds = {r['Key'] for r in models['CostCenterType'] if r['Key'] not in left}
        lost = [r['Key'] for r in models.get('PointOfSaleSetting', []) if r.get('PointOfSaleTypeId') in kinds and r['Key'] in left]
        if lost: print(name, 'point-of-sale settings lost:', lost); problems += 1
print('problems:', problems); sys.exit(1 if problems else 0)
