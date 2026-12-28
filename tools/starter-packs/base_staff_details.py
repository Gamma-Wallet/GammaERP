"""
Staff details (the founder, 2026-12-28): every type of employee gets the properties a payslip needs (personal number, social insurance number, personal tax
number, address, job title, employed since, bank, IBAN, BIC). ShownOnPayslip says which of them its payslips print; a company changes both under System
settings > Types and categories > Employees. None is required.

It writes the base and every built pack in place (EmployeeTypeInfo.json, all its rows are this script's), so no pack is built again and Albania keeps its own
rows; build_country.py gives the same rows. Then run make_update.py.
"""
import glob
import json
import os

HERE = os.path.dirname(os.path.abspath(__file__))
BASE = os.path.join(HERE, 'base')
PACKS = os.path.join(HERE, '..', '..', 'src', 'backend', 'Gamma.Erp.Seed', 'Packs')
MARK = ':staff:'
TEXT, DATE = 1, 4
# Code, English name, kind, printed on the payslip. IBAN and BIC are the codes the ERP reads (the account the net pay goes to).
PROPERTIES = [
    ('JOB_TITLE', 'Job title', TEXT, True), ('PERSONAL_NUMBER', 'Personal number', TEXT, True), ('SOCIAL_INSURANCE_NUMBER', 'Social insurance number', TEXT, True),
    ('PERSONAL_TAX_NUMBER', 'Personal tax number', TEXT, True), ('HOME_ADDRESS', 'Address', TEXT, True), ('EMPLOYED_SINCE', 'Employed since', DATE, True),
    ('BANK_NAME', 'Bank', TEXT, True), ('IBAN', 'IBAN', TEXT, True), ('BIC', 'BIC', TEXT, False),
]
ENGLISH = [p[1] for p in PROPERTIES]
TEXTS = {
    'sq': 'Pozicioni i punës|Numri personal|Numri i sigurimeve shoqërore|Numri tatimor personal|Adresa|I punësuar që nga|Banka',
    'it': 'Mansione|Codice personale|Numero di previdenza sociale|Codice fiscale personale|Indirizzo|Assunto dal|Banca',
    'el': 'Θέση εργασίας|Αριθμός ταυτότητας|Αριθμός κοινωνικής ασφάλισης|Προσωπικός φορολογικός αριθμός|Διεύθυνση|Ημερομηνία πρόσληψης|Τράπεζα',
    'bg': 'Длъжност|Личен номер|Осигурителен номер|Личен данъчен номер|Адрес|На работа от|Банка',
    'cs': 'Pracovní pozice|Osobní číslo|Číslo sociálního pojištění|Osobní daňové číslo|Adresa|Zaměstnán od|Banka',
    'da': 'Stilling|Personnummer|Socialsikringsnummer|Personligt skattenummer|Adresse|Ansat siden|Bank',
    'de': 'Berufsbezeichnung|Personennummer|Sozialversicherungsnummer|Persönliche Steuernummer|Adresse|Beschäftigt seit|Bank',
    'es': 'Puesto de trabajo|Número personal|Número de la seguridad social|Número fiscal personal|Dirección|Empleado desde|Banco',
    'et': 'Ametikoht|Isikukood|Sotsiaalkindlustuse number|Isiklik maksukohustuslase number|Aadress|Tööl alates|Pank',
    'fi': 'Tehtävänimike|Henkilötunnus|Sosiaaliturvatunnus|Henkilökohtainen verotunniste|Osoite|Työsuhteessa alkaen|Pankki',
    'fr': 'Emploi|Numéro personnel|Numéro de sécurité sociale|Numéro fiscal personnel|Adresse|Employé depuis|Banque',
    'hr': 'Radno mjesto|Osobni broj|Broj socijalnog osiguranja|Osobni porezni broj|Adresa|Zaposlen od|Banka',
    'hu': 'Munkakör|Személyi szám|Társadalombiztosítási szám|Személyes adószám|Cím|Alkalmazva ettől|Bank',
    'lt': 'Pareigos|Asmens kodas|Socialinio draudimo numeris|Asmeninis mokesčių mokėtojo kodas|Adresas|Dirba nuo|Bankas',
    'lv': 'Amats|Personas kods|Sociālās apdrošināšanas numurs|Personīgais nodokļu numurs|Adrese|Strādā kopš|Banka',
    'mk': 'Работно место|Матичен број|Број на социјално осигурување|Личен даночен број|Адреса|Вработен од|Банка',
    'nl': 'Functie|Persoonsnummer|Socialezekerheidsnummer|Persoonlijk belastingnummer|Adres|In dienst sinds|Bank',
    'pl': 'Stanowisko|Numer osobisty|Numer ubezpieczenia społecznego|Osobisty numer podatkowy|Adres|Zatrudniony od|Bank',
    'pt': 'Função|Número pessoal|Número de segurança social|Número fiscal pessoal|Morada|Empregado desde|Banco',
    'ro': 'Funcție|Cod personal|Număr de asigurare socială|Cod fiscal personal|Adresă|Angajat din|Bancă',
    'sk': 'Pracovná pozícia|Osobné číslo|Číslo sociálneho poistenia|Osobné daňové číslo|Adresa|Zamestnaný od|Banka',
    'sl': 'Delovno mesto|Osebna številka|Številka socialnega zavarovanja|Osebna davčna številka|Naslov|Zaposlen od|Banka',
    'sv': 'Befattning|Personnummer|Socialförsäkringsnummer|Personligt skattenummer|Adress|Anställd sedan|Bank',
}
LOCAL = {lang: dict(zip(ENGLISH, [*t.split('|'), 'IBAN', 'BIC'], strict=True)) for lang, t in TEXTS.items()}


def rows(lang):
    types = json.load(open(os.path.join(BASE, 'EmployeeType.json'), encoding='utf-8'))
    named = lambda en: {'en': en} if lang == 'en' else {'en': en, lang: LOCAL[lang][en]}
    return [{'Key': f'employee_type_info{MARK}{t["Code"]}_{code}', 'IdSup': None, 'Active': True, 'TypeId': t['Key'], 'Name': named(en), 'Description': None, 'Required': False,
             'Kind': kind, 'SortOrder': float(n), 'ElementsId': None, 'IsFile': False, 'Code': code, 'ShownOnPayslip': printed}
            for t in types for n, (code, en, kind, printed) in enumerate(PROPERTIES, 1)]


def save(folder, lang):
    with open(os.path.join(folder, 'EmployeeTypeInfo.json'), 'w', encoding='utf-8', newline='\n') as f:
        f.write(json.dumps(rows(lang), ensure_ascii=False, indent=1) + '\n')


save(BASE, 'en')
path = os.path.join(BASE, 'names.tsv')
kept = [l for l in open(path, encoding='utf-8') if MARK not in l.split('\t', 1)[0]]
kept += ['\t'.join([r['Key'], 'Name', r['Name']['en'], *(LOCAL[l][r['Name']['en']] for l in ('sq', 'it', 'el'))]) + '\n' for r in rows('en')]
open(path, 'w', encoding='utf-8', newline='\n').writelines(kept)
# The other languages are kept by the English text: one already there keeps its translation, and this script uses it.
for lang in TEXTS:
    path = os.path.join(BASE, 'translations', f'{lang}.tsv')
    known = dict(l.rstrip('\n').split('\t', 1) for l in open(path, encoding='utf-8') if '\t' in l and not l.startswith('#'))
    if lang not in ('sq', 'it', 'el'):
        LOCAL[lang].update({en: known[en] for en in ENGLISH if en in known})
    new = [en for en in ENGLISH if en not in known]
    if new:
        open(path, 'a', encoding='utf-8', newline='\n').writelines(f'{en}\t{LOCAL[lang][en]}\n' for en in new)
countries = 0
for conf in sorted(glob.glob(os.path.join(HERE, '*', 'country.json'))):
    country = json.load(open(conf, encoding='utf-8'))
    save(os.path.join(PACKS, os.path.basename(os.path.dirname(conf))), country['language'])
    countries += 1
print(f'staff details: {len(PROPERTIES)} properties on each type of employee, {countries} packs')
