"""
Pack updates (the founder's approval, 2026-12-21): what changed in the built packs since a git commit, as one update file per country, for companies
that already exist. A new company loads the whole pack; a company made before the change applies the update by hand (Configuration > Updates):
the server previews it, then adds, changes and switches off rows, all or nothing, and records it.

    python make_update.py --name 2026-12-21-exchange-and-revaluation --title "..." --since cf7460b6 [AL AT ...]

Run it after build_country.py. It compares src/backend/Gamma.Erp.Seed/Packs/<CC>/*.json in the working tree with the same files at --since and
writes Packs/<CC>/_updates/<name>.json (nothing when a country has no change). Each entry:
- add: a row the pack has now and did not have (row = the whole pack row);
- change: a row whose columns changed (before / after = only the changed columns);
- off: a row the pack no longer has.
Rows are named by their pack key. Every key a row points at, and every changed or removed row, gets an anchor: how to find that row in a company
that exists, since a company keeps no pack keys. A row is found by its Code when the code is unique in the pack, otherwise by all its columns
except translated texts (a reference column is matched through the anchor of the row it points at). The server refuses nothing silently: a row
whose anchor it cannot find is left out, with the rows that need it, and the preview says so.
"""
import argparse
import datetime
import json
import os
import subprocess
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
PACKS = os.path.join(ROOT, 'src', 'backend', 'Gamma.Erp.Seed', 'Packs')
REL = 'src/backend/Gamma.Erp.Seed/Packs'
IGNORED = {'Key', 'Active'}
# A type's number counter and range: they move as a company works, so they never tell a row apart.
COUNTERS = {'CodeStart', 'CodeCurrent', 'CodeEnd'}


def git_show(ref, path):
    out = subprocess.run(['git', 'show', f'{ref}:{path}'], cwd=ROOT, capture_output=True)
    return json.loads(out.stdout.decode('utf-8')) if out.returncode == 0 else None


def models_of(country):
    folder = os.path.join(PACKS, country)
    return sorted(f[:-5] for f in os.listdir(folder) if f.endswith('.json') and not f.startswith('_'))


def is_text(value):
    return isinstance(value, dict)


def is_key(value, keys):
    return isinstance(value, str) and value in keys


COLUMNS = {}
SHARED = {}


def identity(row, model=None):
    """All columns of the model but translated texts (a column the row leaves out as empty); a row with nothing else by its English name."""
    match = {c: None for c in COLUMNS.get(model, ()) if c not in IGNORED}
    match.update({c: v for c, v in row.items() if c not in IGNORED})
    match = {c: v for c, v in match.items() if not is_text(v) and c not in COUNTERS}
    # Columns alone that more rows of the pack share (or none at all): the English name tells them apart.
    if SHARED.get(model, {}).get(json.dumps(match, sort_keys=True), 0) > 1 or not any(v is not None for v in match.values()):
        match.update({c: {'en': v['en']} for c, v in row.items() if is_text(v) and v.get('en')})
    return match


def build(country, ref, name, title, until=None, leave_out=()):
    """leave_out: pack keys, or Model.Column, the update does not carry."""
    now = {m: (git_show(until, f'{REL}/{country}/{m}.json') or []) if until else json.load(open(os.path.join(PACKS, country, f'{m}.json'), encoding='utf-8'))
           for m in models_of(country)}
    before = {m: (git_show(ref, f'{REL}/{country}/{m}.json') or []) for m in now}
    external = json.load(open(os.path.join(PACKS, country, '_external.json'), encoding='utf-8')) if os.path.exists(os.path.join(PACKS, country, '_external.json')) else {}
    # Every row of the pack, now and before, by key: anchors are made from the row as the company got it (before) when it existed then.
    old_rows = {r['Key']: (m, r) for m, rows in before.items() for r in rows}
    new_rows = {r['Key']: (m, r) for m, rows in now.items() for r in rows}
    keys = set(old_rows) | set(new_rows) | set(external)
    unique_codes = {}
    for m in set(now) | set(before):
        COLUMNS[m] = sorted({c for r in now.get(m, []) + before.get(m, []) for c, v in r.items() if not is_text(v)})
    for m in set(now) | set(before):
        SHARED[m] = {}
        for r in {r['Key']: r for r in before.get(m, []) + now.get(m, [])}.values():
            plain = {c: None for c in COLUMNS[m] if c not in IGNORED}
            plain.update({c: v for c, v in r.items() if c not in IGNORED and not is_text(v)})
            k = json.dumps(plain, sort_keys=True)
            SHARED[m][k] = SHARED[m].get(k, 0) + 1
    def by_code(rows):
        codes = [r.get('Code') for r in rows]
        return None not in codes and len(codes) == len(set(codes))

    # A code names a row only when it did so before the change too: a company made then may hold it twice.
    for m, rows in now.items():
        unique_codes[m] = bool(rows) and by_code(rows) and by_code(before[m])

    entries = []
    for m in now:
        old = {r['Key']: r for r in before[m]}
        new = {r['Key']: r for r in now[m]}
        for key, row in new.items():
            if key in leave_out:
                continue
            if key not in old:
                entries.append({'op': 'add', 'model': m, 'key': key, 'row': row})
            else:
                changed = [c for c in row if c not in IGNORED and row.get(c) != old[key].get(c)] + [c for c in old[key] if c not in row and c not in IGNORED]
                changed = [c for c in changed if f'{m}.{c}' not in leave_out]
                if changed:
                    entries.append({'op': 'change', 'model': m, 'key': key, 'before': {c: old[key].get(c) for c in changed}, 'after': {c: row.get(c) for c in changed}})
        for key in old:
            if key not in new:
                entries.append({'op': 'off', 'model': m, 'key': key})

    if not entries:
        return None

    def by_code_and_parent(model, row):
        """The code, with the parent when rows share the code: the settings of such a row are the company's to change. None when that is not enough."""
        if row.get('Code') is None:
            return None
        same = [r for r in {**{r['Key']: r for r in now.get(model, [])}, **{r['Key']: r for r in before.get(model, [])}}.values() if r.get('Code') == row['Code']]
        if len(same) == 1:
            return {'Code': row['Code']}
        return {'Code': row['Code'], 'IdSup': row.get('IdSup')} if sum(r.get('IdSup') == row.get('IdSup') for r in same) == 1 else None

    added = {e['key'] for e in entries if e['op'] == 'add'}
    anchors = {}

    def anchor(key):
        if key in anchors or key in added:
            return
        if key in external:
            anchors[key] = {'organisation': external[key]}
            return
        model, row = old_rows.get(key) or new_rows[key]
        if unique_codes.get(model) and row.get('Code') is not None:
            match = {'Code': row['Code']}
        else:
            match = by_code_and_parent(model, row) or identity(row, model)
        anchors[key] = {'model': model, 'match': match}
        for v in match.values():
            if is_key(v, keys):
                anchor(v)

    for e in entries:
        if e['op'] == 'add':
            for v in e['row'].values():
                if is_key(v, keys):
                    anchor(v)
            # How to see that a company has the row already (made by hand, or the update applied by other means).
            model, row = e['model'], e['row']
            e['match'] = {'Code': row['Code']} if unique_codes.get(model) and row.get('Code') is not None else by_code_and_parent(model, row) or identity(row, model)
            for v in e['match'].values():
                if is_key(v, keys) and v != e['key']:
                    anchor(v)
        else:
            anchor(e['key'])
            for v in list(e.get('after', {}).values()) + list(e.get('before', {}).values()):
                if is_key(v, keys):
                    anchor(v)

    return {'name': name, 'title': title, 'country': country, 'since': ref, 'made': datetime.date.today().isoformat(), 'entries': entries, 'anchors': anchors}


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument('--name', required=True)
    parser.add_argument('--title', required=True)
    parser.add_argument('--since', required=True)
    parser.add_argument('--until', help='compare with the packs at this commit instead of the working tree (a change made earlier and never shipped as an update)')
    parser.add_argument('--leave-out', action='append', default=[], help='a pack key, or Model.Column, the update does not carry (may be repeated)')
    parser.add_argument('countries', nargs='*')
    args = parser.parse_args()
    countries = args.countries or sorted(c for c in os.listdir(PACKS) if os.path.isdir(os.path.join(PACKS, c)) and not c.startswith('_'))
    for country in countries:
        update = build(country, args.since, args.name, args.title, args.until, set(args.leave_out))
        path = os.path.join(PACKS, country, '_updates', f'{args.name}.json')
        if update is None:
            print(f'{country}: no change')
            continue
        os.makedirs(os.path.dirname(path), exist_ok=True)
        with open(path, 'w', encoding='utf-8', newline='\n') as f:
            f.write(json.dumps(update, ensure_ascii=False, indent=1) + '\n')
        ops = {op: sum(1 for e in update['entries'] if e['op'] == op) for op in ('add', 'change', 'off')}
        print(f"{country}: {ops['add']} to add, {ops['change']} to change, {ops['off']} to switch off, {len(update['anchors'])} anchors")


if __name__ == '__main__':
    sys.exit(main())
