"""
Lists the screen texts that a language file of the web app lacks (run by hand: python tools/i18n/check_web_keys.py [--json]).
A text is a key when the code writes t('English') or 'English' | t; the English text is the key (src/web/src/app/core/i18n.ts), so a missing
key shows in English. Texts built at run time (a variable passed to t) cannot be found this way.
"""
import glob, json, os, re, sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..'))
APP = os.path.join(ROOT, 'src', 'web', 'src', 'app')
I18N = os.path.join(ROOT, 'src', 'web', 'public', 'i18n')

# An apostrophe inside a template written in a TypeScript string is \\' (the template then reads \'): both forms are one apostrophe.
STRING = r"'((?:[^'\\]|\\\\'|\\.)*)'"
PATTERNS = [re.compile(r"\bt\(\s*" + STRING), re.compile(STRING + r"\s*\|\s*t\b")]


def unescape(text):
    return text.replace("\\\\'", "'").replace("\\'", "'").replace('\\\\', '\\')


def keys_in_code():
    found = {}
    for path in glob.glob(os.path.join(APP, '**', '*.*'), recursive=True):
        if not path.endswith(('.ts', '.html')) or path.endswith('.spec.ts'):
            continue
        text = open(path, encoding='utf-8').read()
        for pattern in PATTERNS:
            for match in pattern.finditer(text):
                key = unescape(match.group(1))
                if key.strip():
                    found.setdefault(key, os.path.relpath(path, APP))
    return found


def main():
    keys = keys_in_code()
    missing = {}
    for path in sorted(glob.glob(os.path.join(I18N, '*.json'))):
        words = json.load(open(path, encoding='utf-8'))
        lacks = sorted(k for k in keys if k not in words)
        if lacks:
            missing[os.path.basename(path)[:-5]] = lacks
    if '--json' in sys.argv:
        print(json.dumps({'keys': len(keys), 'missing': missing, 'where': {k: keys[k] for ks in missing.values() for k in ks}}, ensure_ascii=False, indent=1))
        return
    print(f'{len(keys)} texts in the code.')
    every = sorted(set.intersection(*(set(v) for v in missing.values()))) if len(missing) == len(glob.glob(os.path.join(I18N, '*.json'))) else []
    for key in every:
        print(f'  missing in every language: {key!r}  ({keys[key]})')
    for language, lacks in missing.items():
        rest = [k for k in lacks if k not in every]
        if rest:
            print(f'  {language}: {len(rest)} more: ' + ', '.join(repr(k) for k in rest[:10]) + (' …' if len(rest) > 10 else ''))
    sys.exit(1 if missing else 0)


main()
