"""Document type codes in each country's own language.

Many countries carried English codes (INV, PINV, PAY…) for every type, and most others for the types added later (repairs, orders,
production); North Macedonia had Albanian ones for opening stock. A code is now taken from a country of the same language that has its
own (Cyprus from Greece, Kosovo from Albania, Austria from Germany, Belgium and Luxembourg from France), or made from the initials of the
type's name in the country's language. Codes stay unique within a country. Patches each country's country.json (document_codes) and its
built pack in place, as the other base_* scripts do, so hand-made rows (Albania's Fiskalizimi) stay.

    python base_local_codes.py            # writes the review list only
    python base_local_codes.py --apply    # patches country.json and the built packs
"""
import json
import os
import re
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PACKS = os.path.join(HERE, '..', '..', 'src', 'backend', 'Gamma.Erp.Seed', 'Packs')

# Small words that do not make a letter of a code.
STOP = {
    'bg': {'за', 'на', 'от', 'и', 'в', 'с', 'към', 'по', 'до'},
    'cs': {'na', 'za', 'od', 'z', 'ze', 'do', 'a', 'pro', 'v', 've', 's'},
    'da': {'til', 'af', 'og', 'fra', 'for', 'med', 'i', 'på', 'en', 'et'},
    'de': {'für', 'von', 'und', 'der', 'die', 'das', 'aus', 'zum', 'zur', 'an', 'vom', 'im', 'in', 'am'},
    'el': {'για', 'από', 'και', 'του', 'της', 'των', 'σε', 'το', 'τα', 'η', 'ο', 'στο', 'στη', 'στην'},
    'es': {'de', 'del', 'la', 'el', 'y', 'para', 'a', 'en', 'por', 'los', 'las', 'al'},
    'et': {'ja', 'ning'},
    'fi': {'ja'},
    'fr': {'de', 'du', 'des', 'la', 'le', 'les', 'et', 'pour', 'à', 'au', 'aux', 'en', 'd', 'l', 'un', 'une'},
    'hr': {'za', 'od', 'i', 'na', 'u', 's', 'iz', 'prema', 'do'},
    'hu': {'a', 'az', 'és', 'egy'},
    'it': {'di', 'del', 'della', 'per', 'e', 'a', 'al', 'da', 'dei', 'degli', 'delle', 'il', 'la', 'lo', 'in', 'dal', 'dalla'},
    'lt': {'ir', 'už', 'iš', 'į', 'su'},
    'lv': {'un', 'par', 'no', 'uz', 'ar'},
    'mk': {'за', 'на', 'од', 'и', 'во', 'со', 'кон', 'до'},
    'nl': {'van', 'voor', 'en', 'de', 'het', 'naar', 'uit', 'op', 'een', 'aan', 'bij', 'in'},
    'pl': {'za', 'na', 'od', 'do', 'i', 'z', 'w', 'ze', 'dla', 'o'},
    'pt': {'de', 'do', 'da', 'dos', 'das', 'e', 'para', 'a', 'em', 'por', 'o', 'ao'},
    'ro': {'de', 'pentru', 'și', 'la', 'din', 'a', 'al', 'cu', 'în', 'pe'},
    'sk': {'na', 'za', 'od', 'z', 'zo', 'do', 'a', 'pre', 'v', 's'},
    'sl': {'za', 'na', 'od', 'in', 'iz', 'v', 's', 'z', 'do', 'k'},
    'sq': {'e', 'i', 'për', 'të', 'nga', 'në', 'së', 'me'},
    'sv': {'för', 'av', 'och', 'till', 'från', 'på', 'i', 'en', 'ett', 'med'},
}

# The country whose codes others of its language take.
REFERENCE = {'el': 'GR', 'sq': 'AL', 'de': 'DE', 'fr': 'FR', 'en': 'IE'}

# Codes chosen by hand (approved 2026-12-22): Albanian point-of-sale types named after their Albanian names.
CHOSEN = {
    'sq': {'POS_RECEIPT': 'FPOS', 'POS_REVERSAL': 'FSPOS', 'POS_ORDER': 'PPOS', 'OPENING_STOCK': 'CGJ', 'OPENING_STOCK_REVERSAL': 'KCGJ'},
    'mk': {'OPENING_STOCK': 'ПС', 'OPENING_STOCK_REVERSAL': 'СПС'},
}

# Opening-stock names, for built packs made before build_country named them per language.
OPENING_NAMES = {'mk': {'document_type:OPENING_STOCK': 'Почетна состојба на стоки', 'document_type:OPENING_STOCK_REVERSAL': 'Сторно на почетна состојба',
                        'scenario:OPENING_STOCK': 'Почетна состојба', 'scenario:OPENING_STOCK_REVERSAL': 'Почетна состојба'}}


def rows_of(cc, model):
    with open(os.path.join(PACKS, cc, f'{model}.json'), encoding='utf-8') as f:
        data = json.load(f)
    return data if isinstance(data, list) else data['rows']


def country(cc):
    with open(os.path.join(HERE, cc, 'country.json'), encoding='utf-8') as f:
        return json.load(f)


def countries():
    return sorted(d for d in os.listdir(PACKS) if len(d) == 2 and os.path.exists(os.path.join(HERE, d, 'country.json')))


def initials(name, lang):
    words = [w for w in re.split(r"[^\w]+", name.lower()) if w and w not in STOP.get(lang, set())]
    if not words:
        return ''
    code = ''.join(w[0] for w in words)
    if len(code) < 2:
        code = words[0][:3]
    return code.upper()


# The journal mark in non-Latin scripts (Greece and North Macedonia chose theirs; Bulgarian журнал); J elsewhere, as the Latin-script countries use.
JOURNAL_MARK = {'el': 'Η', 'mk': 'Н', 'bg': 'Ж'}

SHEETS = {'JOURNAL_SHEET', 'DEPRECIATION_SHEET', 'REVALUATION_SHEET', 'GENERAL_JOURNAL_ENTRY'}

# Root codes chosen by hand where the initials read badly, per language.
ROOTS = {
    'de': {'REPAIR_INTAKE': 'RA', 'REPAIR_OFFER': 'RAN', 'PRODUCTION': 'PROD', 'PURCHASE_REQUEST': 'BANF', 'PURCHASE_ORDER': 'BEST', 'SALES_ORDER': 'KA',
           'POS_ORDER': 'KASB'},
    'it': {'REPAIR_INTAKE': 'AR', 'REPAIR_OFFER': 'ORI', 'PRODUCTION': 'PROD', 'PURCHASE_REQUEST': 'RDA', 'PURCHASE_ORDER': 'ODA', 'SALES_ORDER': 'ODV',
           'POS_ORDER': 'OPV'},
    'fr': {'PRODUCTION': 'PROD'},
    'et': {'GOODS_TRANSFER_STAFF_TO_CLIENT': 'TÖO'},
}


def words_of(name, lang):
    return [w for w in re.split(r"[^\w]+", name.lower()) if w and w not in STOP.get(lang, set())]


def marker(names, lang, key, base_key):
    """The letter a language marks reversals (or recurring) with: the first word of the marked type's name its plain type's name lacks."""
    plain = set(words_of(names.get(base_key) or '', lang))
    extra = [w for w in words_of(names.get(key) or '', lang) if w not in plain]
    return extra[0][0].upper() if extra else None


def compose(key, root, rev, rec, j='J'):
    """A code from the codes of the types it is made of, as the countries with codes of their own build them (Italy: PAG, PAGJ, SPAG, PAGR, SPAGRJ)."""
    if key.startswith('REVERSAL_'):
        inner = key[len('REVERSAL_'):]
        code = rev + compose(inner, root, rev, rec, j)
        return code + j if inner in SHEETS or inner.startswith('RECURRING_') else code
    if key.startswith('RECURRING_JOURNAL_') and key != 'RECURRING_JOURNAL_SHEET':
        return compose(key[len('RECURRING_JOURNAL_'):], root, rev, rec, j) + rec
    if key.startswith('RECURRING_'):
        return compose(key[len('RECURRING_'):], root, rev, rec, j) + rec
    if key.startswith('JOURNAL_') and key != 'JOURNAL_SHEET':
        return compose(key[len('JOURNAL_'):], root, rev, rec, j) + j
    return root(key)


def is_root(key):
    return not (key.startswith('REVERSAL_') or key.startswith('RECURRING_') or (key.startswith('JOURNAL_') and key != 'JOURNAL_SHEET'))


def plan():
    english = {r['Key']: r.get('Code') for r in rows_of('IE', 'DocumentType')}
    albanian = {r['Key']: r.get('Code') for r in rows_of('AL', 'DocumentType')}
    confs = {cc: country(cc) for cc in countries()}
    changes = {}

    def wrong(cc, key, code):
        lang = confs[cc]['language']
        bare = key.split(':', 1)[1]
        if bare in CHOSEN.get(lang, {}):
            return CHOSEN[lang][bare] != code
        if lang != 'en' and code == english.get(key) and len(code or '') > 1:
            return True
        if lang not in ('sq', 'fr') and code == albanian.get(key) and code != english.get(key):
            return True
        return False

    order = sorted(confs, key=lambda cc: (REFERENCE.get(confs[cc]['language']) != cc, cc))
    final = {}
    for cc in order:
        lang = confs[cc]['language']
        rows = rows_of(cc, 'DocumentType')
        codes = {r['Key'].split(':', 1)[1]: r.get('Code') for r in rows}
        names = {r['Key'].split(':', 1)[1]: (r.get('Name') or {}).get(lang) or (r.get('Name') or {}).get('en') for r in rows}
        bad = {k for k, c in codes.items() if wrong(cc, 'document_type:' + k, c)}
        if not bad:
            final[cc] = codes
            continue
        ref = REFERENCE.get(lang)
        full = len(bad) > len(codes) / 2
        rev = marker(names, lang, 'REVERSAL_PAYMENT', 'PAYMENT') or 'S'
        rec = marker(names, lang, 'RECURRING_DEPRECIATION_SHEET', 'DEPRECIATION_SHEET') or marker(names, lang, 'RECURRING_JOURNAL_SHEET', 'JOURNAL_SHEET') or 'R'
        if rec == rev:
            rec = 'P' if rev != 'P' else 'R'
        taken = {c for k, c in codes.items() if k not in bad}
        made = {}

        def root(k):
            if k in made:
                return made[k]
            if k not in bad:
                return codes[k]
            code = CHOSEN.get(lang, {}).get(k) or ROOTS.get(lang, {}).get(k)
            if not code and ref and ref != cc and k in final.get(ref, {}):
                code = final[ref][k]
            if not code:
                w = words_of(names[k], lang)
                code = (''.join(x[0] for x in w) if len(w) > 1 else (w[0][:3] if w else k[:3])).upper()
                # More of the first word, then of the last (Inkoopcontract goederen: ICG, INCG…); a number only as a last resort.
                tries = []
                if w:
                    for n in range(2, len(w[0]) + 1):
                        tries.append((w[0][:n] + ''.join(x[0] for x in w[1:])).upper())
                    if len(w) > 1:
                        for n in range(2, len(w[-1]) + 1):
                            tries.append((''.join(x[0] for x in w[:-1]) + w[-1][:n]).upper())
                tries = [t for t in tries if len(t) <= 6]
                code = next((t for t in [code] + tries if t not in taken), None) or next(f'{code}{n}' for n in range(2, 99) if f'{code}{n}' not in taken)
            taken.add(code)
            made[k] = code
            return code

        for k in codes:
            if k in bad and is_root(k):
                root(k)
        fixed = {}
        for k in codes:
            if k not in bad:
                continue
            new = CHOSEN.get(lang, {}).get(k)
            if not new and ref and ref != cc and k in final.get(ref, {}):
                new = final[ref][k]
            if not new:
                new = root(k) if is_root(k) else compose(k, root, rev, rec, JOURNAL_MARK.get(lang, 'J'))
            if new in taken and new != made.get(k) and not (is_root(k) and made.get(k) == new):
                n = 2
                while f'{new}{n}' in taken:
                    n += 1
                new = f'{new}{n}'
            taken.add(new)
            fixed['document_type:' + k] = new
        final[cc] = {**codes, **{k.split(':', 1)[1]: v for k, v in fixed.items()}}
        changes[cc] = fixed
        changes.setdefault('_markers', {})[cc] = (rev, rec, full)
    return confs, changes


def apply(confs, changes):
    for cc, fixed in changes.items():
        if cc == '_markers':
            continue
        conf = confs[cc]
        for key, code in fixed.items():
            conf['document_codes'][key.split(':', 1)[1]] = code
        with open(os.path.join(HERE, cc, 'country.json'), 'w', encoding='utf-8', newline='\n') as f:
            f.write(json.dumps(conf, ensure_ascii=False, indent=2) + '\n')
        path = os.path.join(PACKS, cc, 'DocumentType.json')
        with open(path, encoding='utf-8') as f:
            data = json.load(f)
        rows = data if isinstance(data, list) else data['rows']
        for r in rows:
            if r['Key'] in fixed:
                r['Code'] = fixed[r['Key']]
        write_pack(path, data)
    for cc, conf in confs.items():
        names = OPENING_NAMES.get(conf['language'])
        if not names:
            continue
        for model in ('DocumentType', 'Scenario'):
            path = os.path.join(PACKS, cc, f'{model}.json')
            with open(path, encoding='utf-8') as f:
                data = json.load(f)
            rows = data if isinstance(data, list) else data['rows']
            for r in rows:
                if r.get('Key') in names:
                    r['Name'] = {**(r.get('Name') or {}), conf['language']: names[r['Key']]}
            write_pack(path, data)


def write_pack(path, data):
    # The built packs' layout (as base_property_codes writes them).
    with open(path, 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps(data, ensure_ascii=False, indent=1) + '\n')


if __name__ == '__main__':
    confs, changes = plan()
    out = os.path.join(os.environ.get('REVIEW_DIR', HERE), 'local-codes-review.txt')
    with open(out, 'w', encoding='utf-8') as f:
        markers = changes.get('_markers', {})
        for cc, fixed in changes.items():
            if cc == '_markers':
                continue
            lang = confs[cc]['language']
            names = {r['Key']: (r.get('Name') or {}).get(lang) for r in rows_of(cc, 'DocumentType')}
            old = {r['Key']: r.get('Code') for r in rows_of(cc, 'DocumentType')}
            f.write(f'== {cc} ({lang}) {len(fixed)}  reversal {markers.get(cc, ("", ""))[0]}  recurring {markers.get(cc, ("", ""))[1]}\n')
            for key, code in fixed.items():
                f.write(f'  {old[key]:8} -> {code:8} {names.get(key)}\n')
    print(f'{sum(len(v) for k, v in changes.items() if k != "_markers")} codes; review: {out}')
    if '--apply' in sys.argv:
        apply(confs, changes)
        print('applied')
