"""
Payslips (the founder, 2026-12-28): a payslip is a financial document like a bill. The employee is on its from side (what is owed goes on their credit, as a
supplier's on a purchase invoice) and the company or one of its places on the to side. Its lines are pay items (products of their own type) of three kinds:
an earning adds to what is paid, a deduction takes away (total sign -1), an employer's cost is only posted (total sign 0). Every amount is positive.
- an earning: the wage expense debited, wages payable credited;
- a deduction: wages payable debited, the insurance or the income tax payable credited, by the pay item's category;
- an employer's cost: its expense debited, the insurance payable credited.
The existing wage payment pays it. Its reversal has the sides swapped and the entries mirrored. The accounts are roles of country.json; a country that does not
name them yet is built without payslips (build_country.py, PAYROLL_ROLES). Nothing is set in code: a company can make or change the same rows on its screens.

Every row this script made before is replaced. Run build_country.py after it.
"""
import glob
import json
import os

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'base')
MARK = ':payroll:'
VALUE, WITH_VAT = 'elements:174', 'elements:180'
DOC, REV = 'document_type:PAYSLIP', 'document_type:REVERSAL_PAYSLIP'
EXPENSE, PAYABLE, INSURANCE, TAX, EMPLOYER = ('role:wage_expense', 'role:wages_payable', 'role:social_insurance_payable', 'role:employee_tax_payable',
                                              'role:employer_insurance_expense')
# Line kind: sign in the total, then for each category of pay items its posting (debit role, credit role).
KINDS = {
    'EARNING': (1, 'Earning', 'EARNINGS', {'EARNINGS': (EXPENSE, PAYABLE)}),
    'DEDUCTION': (-1, 'Deduction', 'DEDUCTIONS', {'EMPLOYEE_INSURANCE': (PAYABLE, INSURANCE), 'EMPLOYEE_TAX': (PAYABLE, TAX)}),
    'EMPLOYER_COST': (0, 'Employer cost', 'EMPLOYER_COSTS', {'EMPLOYER_COSTS': (EMPLOYER, INSURANCE)}),
}
# Category of pay items: parent, English name.
CATEGORIES = {'PAY_ITEMS': (None, 'Pay items'), 'EARNINGS': ('PAY_ITEMS', 'Earnings'), 'DEDUCTIONS': ('PAY_ITEMS', 'Deductions'),
              'EMPLOYEE_INSURANCE': ('DEDUCTIONS', 'Employee insurance'), 'EMPLOYEE_TAX': ('DEDUCTIONS', 'Employee income tax'), 'EMPLOYER_COSTS': ('PAY_ITEMS', 'Employer costs')}

ENGLISH = ['Payslip', 'Reversal of payslip', 'Payslips', 'Payroll', 'Pay item', 'Pay items', 'Earning', 'Earnings', 'Deduction', 'Deductions', 'Employer cost', 'Employer costs',
           'Employee insurance', 'Employee income tax', 'Shift', 'Pay settings']
TEXTS = {
    'sq': ['Fletë page', 'Stornim: Fletë page', 'Fletë pagash', 'Pagat', 'Zë page', 'Zërat e pagës', 'Shtesë page', 'Shtesat e pagës', 'Ndalesë', 'Ndalesat', 'Kosto e punëdhënësit', 'Kostot e punëdhënësit', 'Sigurimet e punonjësit', 'Tatimi mbi të ardhurat e punonjësit', 'Turn', 'Cilësimet e pagave'],
    'it': ['Busta paga', 'Storno: Busta paga', 'Buste paga', 'Paghe', 'Voce di paga', 'Voci di paga', 'Competenza', 'Competenze', 'Trattenuta', 'Trattenute', 'Costo del datore di lavoro', 'Costi del datore di lavoro', 'Contributi del dipendente', 'Imposta sul reddito del dipendente', 'Turno', 'Impostazioni paga'],
    'el': ['Απόδειξη μισθοδοσίας', 'Αντιλογισμός: Απόδειξη μισθοδοσίας', 'Αποδείξεις μισθοδοσίας', 'Μισθοδοσία', 'Στοιχείο μισθοδοσίας', 'Στοιχεία μισθοδοσίας', 'Αποδοχή', 'Αποδοχές', 'Κράτηση', 'Κρατήσεις', 'Εργοδοτικό κόστος', 'Εργοδοτικά κόστη', 'Ασφάλιση εργαζομένου', 'Φόρος εισοδήματος εργαζομένου', 'Βάρδια', 'Ρυθμίσεις αμοιβών'],
    'bg': ['Фиш за заплата', 'Сторно: Фиш за заплата', 'Фишове за заплати', 'Заплати', 'Елемент на заплатата', 'Елементи на заплатата', 'Начисление', 'Начисления', 'Удръжка', 'Удръжки', 'Разход на работодателя', 'Разходи на работодателя', 'Осигуровки на служителя', 'Данък върху доходите на служителя', 'Смяна', 'Настройки на заплатите'],
    'cs': ['Výplatní páska', 'Storno: Výplatní páska', 'Výplatní pásky', 'Mzdy', 'Mzdová složka', 'Mzdové složky', 'Příjem', 'Příjmy ze mzdy', 'Srážka', 'Srážky', 'Náklad zaměstnavatele', 'Náklady zaměstnavatele', 'Pojištění zaměstnance', 'Daň z příjmu zaměstnance', 'Směna', 'Nastavení mezd'],
    'da': ['Lønseddel', 'Tilbageførsel: Lønseddel', 'Lønsedler', 'Løn', 'Lønart', 'Lønarter', 'Løntillæg', 'Lønindtægter', 'Fradrag i løn', 'Fradrag', 'Arbejdsgiveromkostning', 'Arbejdsgiveromkostninger', 'Medarbejderens sociale bidrag', 'Medarbejderens indkomstskat', 'Vagt', 'Lønindstillinger'],
    'de': ['Gehaltsabrechnung', 'Storno: Gehaltsabrechnung', 'Gehaltsabrechnungen', 'Lohn und Gehalt', 'Lohnart', 'Lohnarten', 'Bezug', 'Bezüge', 'Abzug', 'Abzüge', 'Arbeitgeberkosten', 'Arbeitgeberkosten (gesamt)', 'Sozialversicherung des Arbeitnehmers', 'Lohnsteuer des Arbeitnehmers', 'Schicht', 'Lohneinstellungen'],
    'es': ['Recibo de nómina', 'Anulación: Recibo de nómina', 'Recibos de nómina', 'Nóminas', 'Concepto salarial', 'Conceptos salariales', 'Devengo', 'Devengos', 'Deducción', 'Deducciones', 'Coste de la empresa', 'Costes de la empresa', 'Seguridad social del empleado', 'Impuesto sobre la renta del empleado', 'Turno', 'Ajustes de nómina'],
    'et': ['Palgaleht', 'Tühistamine: Palgaleht', 'Palgalehed', 'Palgaarvestus', 'Palgaliik', 'Palgaliigid', 'Tasu', 'Tasud', 'Kinnipidamine', 'Kinnipidamised', 'Tööandja kulu', 'Tööandja kulud', 'Töötaja kindlustus', 'Töötaja tulumaks', 'Vahetus', 'Palgaseaded'],
    'fi': ['Palkkalaskelma', 'Peruutus: Palkkalaskelma', 'Palkkalaskelmat', 'Palkanlaskenta', 'Palkkalaji', 'Palkkalajit', 'Ansio', 'Ansiot', 'Vähennys', 'Vähennykset', 'Työnantajakulu', 'Työnantajakulut', 'Työntekijän vakuutusmaksut', 'Työntekijän tulovero', 'Työvuoro', 'Palkka-asetukset'],
    'fr': ['Bulletin de paie', 'Annulation: Bulletin de paie', 'Bulletins de paie', 'Paie', 'Rubrique de paie', 'Rubriques de paie', 'Gain', 'Gains', 'Retenue', 'Retenues', "Charge de l'employeur", "Charges de l'employeur", 'Cotisations du salarié', 'Impôt sur le revenu du salarié', 'Poste de travail', 'Paramètres de paie'],
    'hr': ['Platna lista', 'Storno: Platna lista', 'Platne liste', 'Plaće', 'Stavka plaće', 'Stavke plaće', 'Primitak', 'Primici', 'Obustava', 'Obustave', 'Trošak poslodavca', 'Troškovi poslodavca', 'Doprinosi radnika', 'Porez na dohodak radnika', 'Smjena', 'Postavke plaća'],
    'hu': ['Bérjegyzék', 'Sztornó: Bérjegyzék', 'Bérjegyzékek', 'Bérszámfejtés', 'Bérelem', 'Bérelemek', 'Járandóság', 'Járandóságok', 'Levonás', 'Levonások', 'Munkáltatói költség', 'Munkáltatói költségek', 'Munkavállalói járulék', 'Munkavállaló jövedelemadója', 'Műszak', 'Bérbeállítások'],
    'lt': ['Atlyginimo lapelis', 'Atšaukimas: Atlyginimo lapelis', 'Atlyginimo lapeliai', 'Darbo užmokestis', 'Atlyginimo elementas', 'Atlyginimo elementai', 'Priskaitymas', 'Priskaitymai', 'Išskaita', 'Išskaitos', 'Darbdavio sąnauda', 'Darbdavio sąnaudos', 'Darbuotojo draudimas', 'Darbuotojo pajamų mokestis', 'Pamaina', 'Atlyginimų nustatymai'],
    'lv': ['Algas lapa', 'Stornēšana: Algas lapa', 'Algas lapas', 'Algu aprēķins', 'Algas elements', 'Algas elementi', 'Piemaksa', 'Piemaksas', 'Ieturējums', 'Ieturējumi', 'Darba devēja izmaksa', 'Darba devēja izmaksas', 'Darbinieka apdrošināšana', 'Darbinieka ienākuma nodoklis', 'Maiņa', 'Algu iestatījumi'],
    'mk': ['Платен лист', 'Сторно: Платен лист', 'Платни листови', 'Плати', 'Ставка на плата', 'Ставки на плата', 'Примање', 'Примања', 'Задршка', 'Задршки', 'Трошок на работодавачот', 'Трошоци на работодавачот', 'Придонеси на вработениот', 'Данок на доход на вработениот', 'Смена', 'Поставки за плати'],
    'nl': ['Loonstrook', 'Storno: Loonstrook', 'Loonstroken', 'Loonadministratie', 'Looncomponent', 'Looncomponenten', 'Beloning', 'Beloningen', 'Inhouding', 'Inhoudingen', 'Werkgeverslast', 'Werkgeverslasten', 'Werknemerspremies', 'Loonbelasting van de werknemer', 'Dienst (ploeg)', 'Looninstellingen'],
    'pl': ['Pasek płacowy', 'Storno: Pasek płacowy', 'Paski płacowe', 'Płace', 'Składnik płacy', 'Składniki płacy', 'Należność płacowa', 'Należności płacowe', 'Potrącenie', 'Potrącenia', 'Koszt pracodawcy', 'Koszty pracodawcy', 'Ubezpieczenie pracownika', 'Podatek dochodowy pracownika', 'Zmiana', 'Ustawienia płac'],
    'pt': ['Recibo de vencimento', 'Anulação: Recibo de vencimento', 'Recibos de vencimento', 'Salários', 'Rubrica salarial', 'Rubricas salariais', 'Abono', 'Abonos', 'Desconto salarial', 'Descontos salariais', 'Encargo da entidade patronal', 'Encargos da entidade patronal', 'Segurança social do trabalhador', 'Imposto sobre o rendimento do trabalhador', 'Turno', 'Definições salariais'],
    'ro': ['Fluturaș de salariu', 'Stornare: Fluturaș de salariu', 'Fluturași de salariu', 'Salarizare', 'Element de salariu', 'Elemente de salariu', 'Venit salarial', 'Venituri salariale', 'Reținere', 'Rețineri', 'Cost al angajatorului', 'Costuri ale angajatorului', 'Contribuțiile angajatului', 'Impozitul pe venit al angajatului', 'Tură', 'Setări de salarizare'],
    'sk': ['Výplatná páska', 'Storno: Výplatná páska', 'Výplatné pásky', 'Mzdy', 'Mzdová zložka', 'Mzdové zložky', 'Príjem', 'Príjmy zo mzdy', 'Zrážka', 'Zrážky', 'Náklad zamestnávateľa', 'Náklady zamestnávateľa', 'Poistenie zamestnanca', 'Daň z príjmu zamestnanca', 'Zmena', 'Nastavenia miezd'],
    'sl': ['Plačilna lista', 'Storno: Plačilna lista', 'Plačilne liste', 'Plače', 'Postavka plače', 'Postavke plače', 'Prejemek', 'Prejemki', 'Odtegljaj', 'Odtegljaji', 'Strošek delodajalca', 'Stroški delodajalca', 'Prispevki zaposlenega', 'Dohodnina zaposlenega', 'Izmena', 'Nastavitve plač'],
    'sv': ['Lönebesked', 'Makulering: Lönebesked', 'Lönebesked (flera)', 'Lön', 'Löneart', 'Lönearter', 'Lönetillägg', 'Löneinkomster', 'Löneavdrag', 'Avdrag', 'Arbetsgivarkostnad', 'Arbetsgivarkostnader', 'Anställds sociala avgifter', 'Anställds inkomstskatt', 'Arbetspass', 'Löneinställningar'],
}
# The payslip's number code in each language; its reversal's has the language's reversal letter in front.
CODES = {'sq': 'FPG', 'it': 'BP', 'el': 'ΑΜ', 'de': 'GA', 'fr': 'BPA', 'es': 'NOM', 'pt': 'RV', 'cs': 'VP', 'sk': 'VP', 'ro': 'FLS', 'mk': 'ПЛ', 'nl': 'LS', 'pl': 'PPL', 'hr': 'PLA',
         'sl': 'PLL', 'bg': 'ФЗ', 'hu': 'BJ', 'da': 'LON', 'sv': 'LB', 'fi': 'PAL', 'et': 'PL', 'lv': 'AL', 'lt': 'ATL'}
REVERSED = {'sq': 'K', 'de': 'S', 'fr': 'A', 'cs': 'S', 'sk': 'S', 'es': 'A', 'it': 'S', 'mk': 'С', 'pt': 'A', 'ro': 'S', 'el': 'Α'}
# The accounts, where they are known: Gamma's general chart (the charts of Cyprus, Ireland and Malta have the same numbers) and the Albanian one (Kosovo's too).
GENERAL = {'wage_expense': '7001', 'employer_insurance_expense': '7002', 'social_insurance_payable': '4204', 'employee_tax_payable': '4404'}
ALBANIAN = {'wage_expense': '6413', 'employer_insurance_expense': '6443', 'social_insurance_payable': '431', 'employee_tax_payable': '442'}


def load(model):
    return json.load(open(os.path.join(BASE, f'{model}.json'), encoding='utf-8'))


def save(model, rows):
    path = os.path.join(BASE, f'{model}.json')
    nl = '\r\n' if b'\r\n' in open(path, 'rb').read() else '\n'
    open(path, 'w', encoding='utf-8', newline='').write(json.dumps(rows, ensure_ascii=False, indent=1).replace('\n', nl) + nl)


OWN = {DOC, REV, 'document_category:PAYSLIPS', 'product_type:PAY_ITEM', 'unit:SHIFT', *(f'transaction_type:{k}' for k in KINDS), *(f'product_category:{c}' for c in CATEGORIES)}


def put(model, *rows):
    save(model, [r for r in load(model) if MARK not in r['Key'] and r['Key'] not in OWN] + [{'Key': r.pop('Key'), 'IdSup': r.pop('IdSup', None), 'Active': True, **r} for r in rows])


def key(model, name):
    return f'{model}{MARK}{name}'


names = {}


def name(row_key, english):
    names[row_key] = english
    return {'en': english}


# ---------- Pay items: a product type, its categories; the shift as a unit of time ----------
put('ProductType', dict(Key='product_type:PAY_ITEM', IsElement=True, Code='PAY_ITEM', Name=name('product_type:PAY_ITEM', 'Pay item'), SortOrder=40, TracksLot=False, RefusesExpired=True))
put('ProductCategory', *[dict(Key=f'product_category:{c}', IdSup=f'product_category:{up}' if up else None, IsElement=not any(p == c for p, _ in CATEGORIES.values()), Code=c,
                              Name=name(f'product_category:{c}', en), SortOrder=(n + 4) * 10) for n, (c, (up, en)) in enumerate(CATEGORIES.items())])
put('InterProductTypeCategory', dict(Key=key('inter_product_type_category', 'PAY_ITEM'), TypeId='product_type:PAY_ITEM', CategoryId='product_category:PAY_ITEMS'))
put('Unit', dict(Key='unit:SHIFT', TypeId='unit_type:TIME', Code='SHIFT', Name=name('unit:SHIFT', 'Shift'), Description=None))
put('InterUnitCategory', dict(Key=key('inter_unit_category', 'SHIFT'), ElementId='unit:SHIFT', CategoryId='unit_category:TIME'))

# ---------- What the lines and the sides hold ----------
product = next(e for e in load('Elements') if e['Key'] == 'elements:5')
staff = next(e for e in load('Elements') if e['Key'] == 'elements:63')
place = next(e for e in load('Elements') if e['Key'] == 'elements:143')
scopes = [{**product, 'Key': key('elements', c), 'CategoryId': f'product_category:{c}', 'Name': {'en': en}} for c, (up, en) in CATEGORIES.items() if up]
for s in scopes:
    names[s['Key']] = s['Name']['en']
put('Elements', *scopes, {**staff, 'Key': key('elements', 'STAFF')}, {**place, 'Key': key('elements', 'PLACE')})
staff_name, place_name = staff['Name']['en'], place['Name']['en']
names[key('elements', 'STAFF')], names[key('elements', 'PLACE')] = staff_name, place_name

# ---------- The two document types ----------
wage = next(t for t in load('DocumentType') if t['Key'] == 'document_type:WAGE_PAYMENT')
put('DocumentCategory', dict(Key='document_category:PAYSLIPS', IsElement=True, Code='PAYSLIPS', Name=name('document_category:PAYSLIPS', 'Payslips'), Description={'en': 'Payslips'}, SortOrder=9.7))
put('DocumentType', *[{**wage, 'Key': k, 'Code': k.split(':')[1], 'Name': name(k, en), 'Description': {'en': en}, 'SortOrder': order, 'IsReversal': k == REV,
                       'ReversedDocumentTypeId': DOC if k == REV else None, 'AllowsPartialReversal': False} for k, en, order in ((DOC, 'Payslip', 70.0), (REV, 'Reversal of payslip', 70.5))])
put('InterDocumentTypeCategory', dict(Key=key('inter_document_type_category', 'PAYSLIP'), TypeId=DOC, CategoryId='document_category:PAYSLIPS'),
    dict(Key=key('inter_document_type_category', 'REVERSAL_PAYSLIP'), TypeId=REV, CategoryId='document_category:REVERSALS'))
both = ((DOC, 'PAYSLIP'), (REV, 'REVERSAL_PAYSLIP'))
STAFF_SIDE = dict(ElementsId=key('elements', 'STAFF'), BalanceValueElementsId=WITH_VAT, CostLayers=0)
PLACE_SIDE = dict(ElementsId=key('elements', 'PLACE'), CostLayers=0)
put('DocumentTypeConfFrom', *[dict(Key=key('document_type_conf_from', n), DocumentTypeId=k, **(STAFF_SIDE if k == DOC else PLACE_SIDE)) for k, n in both])
put('DocumentTypeConfTo', *[dict(Key=key('document_type_conf_to', n), DocumentTypeId=k, **(PLACE_SIDE if k == DOC else STAFF_SIDE)) for k, n in both])
put('InterDocumentTypeTransactionCategory', *[dict(Key=key('inter_document_type_transaction_category', n), DocumentTypeId=k, TransactionCategoryId='transaction_category:LINES') for k, n in both])
put('InterDocumentTypeVatGroup', *[dict(Key=key('inter_document_type_vat_group', n), DocumentTypeId=k, VatGroupId='vat_group:ZERO') for k, n in both])

# ---------- The kinds of line, how they are filled in, and their posting ----------
service = next(t for t in load('TransactionType') if t['Key'] == 'transaction_type:SERVICE_ITEM')
put('TransactionType', *[{**service, 'Key': f'transaction_type:{k}', 'Code': k, 'Name': name(f'transaction_type:{k}', en), 'Description': {'en': en}, 'SortOrder': 50.0 + n}
                         for n, (k, (_, en, _, _)) in enumerate(KINDS.items())])
put('TransactionTypeConf', *[dict(Key=key('transaction_type_conf', k), TransactionTypeId=f'transaction_type:{k}', ElementsId=key('elements', c), StockDirection=0) for k, (_, _, c, _) in KINDS.items()])
put('InterTransactionTypeCategory', *[dict(Key=key('inter_transaction_type_category', k), TypeId=f'transaction_type:{k}', CategoryId='transaction_category:LINES') for k in KINDS])
links, fills, scenarios, confs = [], [], [], []
for doc, n in both:
    for k, (sign, _, _, postings) in KINDS.items():
        link = key('inter_document_type_transaction_type', f'{n}:{k}')
        links.append(dict(Key=link, DocumentTypeId=doc, TransactionTypeId=f'transaction_type:{k}', ElementDebitValueElementsId=None, ElementCreditValueElementsId=None, TotalSign=sign))
        fills.append(dict(Key=key('transaction_fill', f'{n}:{k}'), DocumentTypeTransactionTypeId=link, TransactionType=1, VatGroup=2, Element=1, Unit=1, Location=2, UnitPriceWithoutVat=0,
                          Discount=2, Quantity=0, PriceWithoutVat=0, Vat=2, DefaultQuantity=1, DefaultDiscount=0))
        for category, (debit, credit) in postings.items():
            scenario = key('scenario', f'{n}:{category}')
            scenarios.append(dict(Key=scenario, Name=name(scenario, CATEGORIES[category][1]), DocumentTypeTransactionTypeId=link, ElementsId=key('elements', category)))
            for i, chart in enumerate((debit, credit), 1):
                side = (i == 2) != (doc == REV)
                confs.append(dict(Key=key('scenario_conf', f'{n}:{category}:{i}'), ScenarioId=scenario, ChartId=chart, ChartName=None, Side=side, SideValue='Credit' if side else 'Debit',
                                  Value=1, ValueName='Line value', ValueElementsId=VALUE, Place=None, CostCenterPlace=1 if doc == REV else 2))
put('InterDocumentTypeTransactionType', *links)
put('TransactionFill', *fills)
put('Scenario', *scenarios)
put('ScenarioConf', *confs)

# ---------- The Payroll menu, between two others so a company that has the menu keeps its order ----------
MENU = [('PAYROLL', None, 55, 'Payroll', None, None, 'id-card'), ('PAYSLIPS', 'PAYROLL', 10, 'Payslips', 'documents', None, 'file-text'),
        ('PAY_SETTINGS', 'PAYROLL', 15, 'Pay settings', 'pay-rates', 'PAY_ITEMS', 'credit-card'),
        ('RATES_AND_FORMULAS', 'PAYROLL', 17, 'Rates and formulas', 'calculations', 'PAYSLIPS', 'percent'),
        ('PAYROLL_EMPLOYEES', 'PAYROLL', 20, 'Employees', 'entities', 'employees', 'id-card'), ('PAYROLL_STAFF_LEDGER', 'PAYROLL', 30, 'Staff ledger', 'report', 'staff-ledger', 'book-open')]
put('Menu', *[dict(Key=key('menu', c), IdSup=key('menu', up) if up else None, IsElement=screen is not None, Code=c, Name=name(key('menu', c), en), SortOrder=order, Screen=screen, Parameter=parameter,
                   DocumentCategoryId='document_category:PAYSLIPS' if c == 'PAYSLIPS' else None, Icon=icon, AdminOnly=False) for c, up, order, en, screen, parameter, icon in MENU])

# ---------- Names in every pack language ----------
local = {lang: dict(zip(ENGLISH, texts, strict=True)) for lang, texts in TEXTS.items()}
path = os.path.join(BASE, 'names.tsv')
lines = open(path, encoding='utf-8').readlines()
known = {l.split('\t')[2]: l.rstrip('\n').split('\t')[3:6] for l in lines if l.count('\t') == 5 and not l.startswith('#')}
kept = [l for l in lines if MARK not in l.split('\t', 1)[0] and l.split('\t', 1)[0] not in OWN]
for k, en in names.items():
    texts = [local[l][en] for l in ('sq', 'it', 'el')] if en in ENGLISH else known[en]
    for field in ('Name', 'Description') if k.split(':')[0] in ('document_type', 'transaction_type', 'document_category') else ('Name',):
        kept.append('\t'.join([k, field, en, *texts]) + '\n')
open(path, 'w', encoding='utf-8', newline='\n').writelines(kept)
for lang, texts in local.items():
    path = os.path.join(BASE, 'translations', f'{lang}.tsv')
    kept = [l for l in open(path, encoding='utf-8') if l.split('\t', 1)[0] not in ENGLISH]
    open(path, 'w', encoding='utf-8', newline='\n').writelines(kept + [f'{en}\t{t}\n' for en, t in texts.items()])

# ---------- Every activity that pays wages gets payslips ----------
for f in sorted(glob.glob(os.path.join(BASE, 'profiles', '*.json'))):
    profile = json.load(open(f, encoding='utf-8'))
    if 'WAGE_PAYMENT' in profile['DocumentType'] and 'PAYSLIP' not in profile['DocumentType']:
        profile['DocumentType'] += ['PAYSLIP', 'REVERSAL_PAYSLIP']
        open(f, 'w', encoding='utf-8', newline='\n').write(json.dumps(profile, ensure_ascii=False, indent=1) + '\n')

# ---------- Each country's accounts and number codes ----------
without = []
for path in sorted(glob.glob(os.path.join(os.path.dirname(BASE), '*', 'country.json'))):
    text = open(path, encoding='utf-8', newline='').read()
    conf = json.loads(text)
    accounts = GENERAL if conf['chart'].get('generic') or conf['country'] in ('CY', 'IE', 'MT') else ALBANIAN if conf['country'] in ('AL', 'XK') else None
    if accounts is None and 'wage_expense' not in conf['roles']:
        without.append(conf['country'])
        continue
    for role, account in (accounts or {}).items():
        conf['roles'].setdefault(role, account)
    codes = conf['document_codes']
    codes.pop('PAYSLIP', None), codes.pop('REVERSAL_PAYSLIP', None)
    for doc, short in (('PAYSLIP', CODES.get(conf['language'], 'PSL')), ('REVERSAL_PAYSLIP', REVERSED.get(conf['language'], 'R') + CODES.get(conf['language'], 'PSL'))):
        while short in codes.values():
            short += '2'
        codes[doc] = short
    nl = '\r\n' if '\r\n' in text else '\n'
    indent = 2 if '\n  "' in text.replace('\r\n', '\n') else 1
    open(path, 'w', encoding='utf-8', newline='').write(json.dumps(conf, ensure_ascii=False, indent=indent).replace('\n', nl) + nl)
print('payslips: 2 document types, 3 kinds of line,', len(scenarios), 'scenarios; without accounts yet:', ' '.join(without))
