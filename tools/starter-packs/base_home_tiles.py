"""
The home page's operations (the founder, 2026-12-23): base/HomeTile.json, the panels, their buttons and the "To do today" figures every company starts with,
their names in base/names.tsv and base/translations/<lang>.tsv, and the menu item that changes them. A button with no name of its own takes the name of the
screen or document type it opens. The first eight buttons of a panel show, the rest under "More". A button that opens a screen and names a document type
shows only where the company works with that type. Rows of one country only are in <country>/home_tiles.json. Every row this script made before is replaced.
Run it after base_menu.py and before build_country.py.
"""
import json
import os

BASE = os.path.join(os.path.dirname(os.path.abspath(__file__)), 'base')

# A panel: (code, name, icon, [buttons]); a button: (code, name or None, {menu, type, category, partners, query, icon}).
PANELS = [
    ('SUPPLIERS', 'Suppliers', 'truck', [
        ('LIST', 'Suppliers', dict(menu='PARTNERS', partners='SUPPLIERS')),
        ('OFFERS', None, dict(menu='DOCUMENTS_OFFERS')),
        ('CONTRACTS', None, dict(menu='DOCUMENTS_CONTRACTS')),
        ('NEW_INVOICE', 'New purchase invoice', dict(type='PURCHASE_INVOICE_GOODS')),
        ('NEW_INVOICE_SERVICES', 'New purchase invoice, services', dict(type='PURCHASE_INVOICE_SERVICES')),
        ('NEW_PAYMENT', 'New payment', dict(type='PAYMENT', category='BANK')),
        ('REVERSAL', 'Reversal', dict(menu='DOCUMENTS_PURCHASES', query='posted=true', icon='undo')),
        ('BALANCE', 'Balance', dict(menu='PARTNER_STATISTICS', category='PURCHASES', icon='scale')),
        ('NEW_ORDER', 'New order', dict(type='PURCHASE_ORDER')),
        ('PAYMENT_RUN', None, dict(menu='PAYMENT_RUN')),
        ('OPEN_INVOICES', None, dict(menu='OPEN_ITEMS')),
    ]),
    ('CLIENTS', 'Clients', 'users', [
        ('LIST', 'Clients', dict(menu='PARTNERS', partners='CLIENTS')),
        ('OFFERS', None, dict(menu='DOCUMENTS_OFFERS')),
        ('CONTRACTS', None, dict(menu='DOCUMENTS_CONTRACTS')),
        ('NEW_INVOICE', 'New sales invoice', dict(type='SALES_INVOICE_GOODS')),
        ('NEW_INVOICE_SERVICES', 'New sales invoice, services', dict(type='SALES_INVOICE_SERVICES')),
        ('NEW_RECEIPT', 'New receipt', dict(type='RECEIPT', category='BANK')),
        ('REVERSAL', 'Reversal', dict(menu='DOCUMENTS_SALES', query='posted=true', icon='undo')),
        ('BALANCE', 'Balance', dict(menu='PARTNER_STATISTICS', category='SALES', icon='scale')),
        ('NEW_ORDER', 'New order', dict(type='SALES_ORDER')),
        ('INVOICE_RUN', None, dict(menu='INVOICE_RUN')),
        ('OPEN_INVOICES', None, dict(menu='OPEN_ITEMS')),
        ('OPPORTUNITIES', None, dict(menu='OPPORTUNITIES')),
    ]),
    ('ACCOUNTING', 'Accounting', 'book-open', [
        ('JOURNAL_SHEET', None, dict(type='JOURNAL_SHEET')),
        ('RECURRING_JOURNAL', None, dict(menu='DOCUMENTS_RECURRING_JOURNAL')),
        ('DEPRECIATION', None, dict(menu='DEPRECIATION')),
        ('DEPRECIATION_SHEET', None, dict(type='DEPRECIATION_SHEET')),
        ('REVALUATION', None, dict(type='REVALUATION_JOURNAL')),
        ('REVALUATION_SHEET', None, dict(type='REVALUATION_SHEET')),
        ('VAT_RETURN', None, dict(menu='VAT_RETURN')),
        ('TRIAL_BALANCE', None, dict(menu='TRIAL_BALANCE')),
        ('PROFIT_LOSS', None, dict(menu='PROFIT_LOSS')),
        ('BALANCE_SHEET', None, dict(menu='BALANCE_SHEET')),
        ('YEAR_CLOSING', None, dict(menu='YEAR_CLOSING')),
    ]),
    ('PRODUCTS', 'Products and places', 'package', [
        ('COST_CENTERS', None, dict(menu='COST_CENTERS')),
        ('PRODUCTS', None, dict(menu='PRODUCTS')),
        ('RECIPES', None, dict(menu='RECIPES', type='PRODUCTION')),
        ('UNITS', None, dict(menu='UNITS')),
        ('SALE_PRICES', None, dict(menu='SALE_PRICES')),
        ('NEW_TRANSFER', 'New goods transfer', dict(type='GOODS_TRANSFER')),
        ('STOCK', None, dict(menu='STOCK')),
        ('ITEM_TRACKING', None, dict(menu='ITEM_TRACKING')),
        ('WRITE_OFF', None, dict(type='WRITE_OFF')),
        ('ORDERS_TO_PRODUCE', None, dict(menu='ORDERS_TO_PRODUCE', type='PRODUCTION')),
    ]),
    ('CASH_BANK', 'Cash and bank', 'wallet', [
        ('CASH_DESK', None, dict(menu='DOCUMENTS_CASH_DESK')),
        ('BANK', None, dict(menu='DOCUMENTS_BANK')),
        ('NEW_RECEIPT', 'New receipt', dict(type='RECEIPT', category='CASH_DESK')),
        ('NEW_PAYMENT', 'New payment', dict(type='PAYMENT', category='CASH_DESK')),
        ('JOURNAL', 'Cash and bank journal', dict(menu='COST_CENTER_LEDGER')),
        ('ADVANCE', None, dict(type='ADVANCE', category='CASH_DESK')),
        ('BANK_STATEMENTS', None, dict(menu='BANK_STATEMENTS')),
        ('CURRENCY_REVALUATION', None, dict(menu='CURRENCY_REVALUATION')),
    ]),
    ('SHOP', 'Shop or bar', 'shop', [
        ('POINT_OF_SALE', None, dict(menu='POINT_OF_SALE', type='POS_RECEIPT')),
        ('SHIFTS', None, dict(menu='POS_SHIFTS', type='POS_RECEIPT')),
        ('PRODUCTION_DISPLAY', None, dict(menu='PRODUCTION_DISPLAY', type='POS_ORDER')),
    ]),
    ('REPAIRS', 'Repairs', 'settings', [
        ('NEW_REPAIR', 'New repair', dict(type='REPAIR_INTAKE')),
        ('REPAIR_BOARD', None, dict(menu='REPAIR_BOARD', type='REPAIR_INTAKE')),
    ]),
    ('SETUP', 'Set-up', 'settings', [
        ('CHART', None, dict(menu='CHART')),
        ('CURRENCIES', None, dict(menu='CURRENCIES')),
        ('REPORTS', None, dict(menu='REPORTS')),
        ('USERS', None, dict(menu='USERS')),
    ]),
]
# The figures of "To do today": (code, name, what is counted, menu item).
TO_DO = [
    ('TO_APPROVE', 'To approve', 'ToApprove', 'APPROVALS'),
    ('DRAFTS', 'Drafts to post', 'Drafts', None),
    ('OVERDUE_CLIENTS', 'Overdue from clients', 'OverdueClients', 'AGEING'),
    ('DUE_SUPPLIERS', 'To pay suppliers', 'DueSuppliers', 'PAYMENT_RUN'),
    ('BANK_LINES', 'Bank lines to match', 'BankLines', 'BANK_STATEMENTS'),
    ('RENEWALS', 'Contracts to renew', 'Renewals', 'RENEWALS'),
]
MENU_KEY, MENU_EN = 'menu:HOME_TILES', 'Home page buttons'

LANGS = 'bg cs da de el es et fi fr hr hu it lt lv mk nl pl pt ro sk sl sq sv'.split()
T = {
    'Suppliers': 'Доставчици|Dodavatelé|Leverandører|Lieferanten|Προμηθευτές|Proveedores|Tarnijad|Toimittajat|Fournisseurs|Dobavljači|Szállítók|Fornitori|Tiekėjai|Piegādātāji|Добавувачи|Leveranciers|Dostawcy|Fornecedores|Furnizori|Dodávatelia|Dobavitelji|Furnitorë|Leverantörer',
    'Clients': 'Клиенти|Klienti|Kunder|Kunden|Πελάτες|Clientes|Kliendid|Asiakkaat|Clients|Klijenti|Ügyfelek|Clienti|Klientai|Klienti|Клиенти|Klanten|Klienci|Clientes|Clienți|Klienti|Stranke|Klientë|Kunder',
    'Accounting': 'Счетоводство|Účetnictví|Regnskab|Buchhaltung|Λογιστική|Contabilidad|Raamatupidamine|Kirjanpito|Comptabilité|Računovodstvo|Könyvelés|Contabilità|Apskaita|Grāmatvedība|Сметководство|Boekhouding|Księgowość|Contabilidade|Contabilitate|Účtovníctvo|Računovodstvo|Kontabiliteti|Bokföring',
    'Products and places': 'Продукти и места|Produkty a místa|Produkter og steder|Produkte und Orte|Προϊόντα και χώροι|Productos y lugares|Tooted ja kohad|Tuotteet ja paikat|Produits et lieux|Proizvodi i mjesta|Termékek és helyek|Prodotti e luoghi|Produktai ir vietos|Produkti un vietas|Производи и места|Producten en locaties|Produkty i miejsca|Produtos e locais|Produse și locuri|Produkty a miesta|Izdelki in mesta|Produktet dhe vendet|Produkter och platser',
    'Cash and bank': 'Каса и банка|Pokladna a banka|Kasse og bank|Kasse und Bank|Ταμείο και τράπεζα|Caja y banco|Kassa ja pank|Kassa ja pankki|Caisse et banque|Blagajna i banka|Pénztár és bank|Cassa e banca|Kasa ir bankas|Kase un banka|Каса и банка|Kas en bank|Kasa i bank|Caixa e banco|Casă și bancă|Pokladňa a banka|Blagajna in banka|Arka dhe banka|Kassa och bank',
    'Set-up': 'Настройки|Nastavení|Opsætning|Einrichtung|Ρυθμίσεις|Configuración|Seadistus|Asetukset|Configuration|Postavke|Beállítások|Impostazioni|Nustatymai|Iestatījumi|Поставки|Instellingen|Ustawienia|Configuração|Configurare|Nastavenia|Nastavitve|Konfigurimi|Inställningar',
    'Shop or bar': 'Магазин или бар|Obchod nebo bar|Butik eller bar|Laden oder Bar|Κατάστημα ή μπαρ|Tienda o bar|Pood või baar|Myymälä tai baari|Magasin ou bar|Trgovina ili bar|Üzlet vagy bár|Negozio o bar|Parduotuvė ar baras|Veikals vai bārs|Продавница или бар|Winkel of bar|Sklep lub bar|Loja ou bar|Magazin sau bar|Obchod alebo bar|Trgovina ali bar|Dyqan ose bar|Butik eller bar',
    'New purchase invoice': 'Нова фактура за покупка|Nová přijatá faktura|Ny købsfaktura|Neue Eingangsrechnung|Νέο τιμολόγιο αγοράς|Nueva factura de compra|Uus ostuarve|Uusi ostolasku|Nouvelle facture d\'achat|Novi ulazni račun|Új bejövő számla|Nuova fattura di acquisto|Nauja pirkimo sąskaita|Jauns pirkuma rēķins|Нова влезна фактура|Nieuwe inkoopfactuur|Nowa faktura zakupu|Nova fatura de compra|Factură de achiziție nouă|Nová prijatá faktúra|Nov prejeti račun|Faturë blerje e re|Ny inköpsfaktura',
    'New purchase invoice, services': 'Нова фактура за покупка, услуги|Nová přijatá faktura, služby|Ny købsfaktura, ydelser|Neue Eingangsrechnung, Leistungen|Νέο τιμολόγιο αγοράς, υπηρεσίες|Nueva factura de compra, servicios|Uus ostuarve, teenused|Uusi ostolasku, palvelut|Nouvelle facture d\'achat, services|Novi ulazni račun, usluge|Új bejövő számla, szolgáltatások|Nuova fattura di acquisto, servizi|Nauja pirkimo sąskaita, paslaugos|Jauns pirkuma rēķins, pakalpojumi|Нова влезна фактура, услуги|Nieuwe inkoopfactuur, diensten|Nowa faktura zakupu, usługi|Nova fatura de compra, serviços|Factură de achiziție nouă, servicii|Nová prijatá faktúra, služby|Nov prejeti račun, storitve|Faturë blerje e re, shërbime|Ny inköpsfaktura, tjänster',
    'New payment': 'Ново плащане|Nová platba|Ny betaling|Neue Zahlung|Νέα πληρωμή|Nuevo pago|Uus makse|Uusi maksu|Nouveau paiement|Novo plaćanje|Új kifizetés|Nuovo pagamento|Naujas mokėjimas|Jauns maksājums|Ново плаќање|Nieuwe betaling|Nowa płatność|Novo pagamento|Plată nouă|Nová platba|Novo plačilo|Pagesë e re|Ny betalning',
    'Reversal': 'Сторно|Storno|Tilbageførsel|Storno|Αντιλογισμός|Anulación|Storno|Peruutus|Extourne|Storno|Sztornó|Storno|Storno|Storno|Сторно|Storno|Storno|Estorno|Stornare|Storno|Storno|Storno|Återföring',
    'Balance': 'Салдо|Zůstatek|Saldo|Saldo|Υπόλοιπο|Saldo|Saldo|Saldo|Solde|Saldo|Egyenleg|Saldo|Likutis|Bilance|Салдо|Saldo|Saldo|Saldo|Sold|Zostatok|Saldo|Gjendja|Saldo',
    'New order': 'Нова поръчка|Nová objednávka|Ny ordre|Neuer Auftrag|Νέα παραγγελία|Nuevo pedido|Uus tellimus|Uusi tilaus|Nouvelle commande|Nova narudžba|Új rendelés|Nuovo ordine|Naujas užsakymas|Jauns pasūtījums|Нова нарачка|Nieuwe order|Nowe zamówienie|Nova encomenda|Comandă nouă|Nová objednávka|Novo naročilo|Porosi e re|Ny order',
    'New sales invoice': 'Нова фактура за продажба|Nová vydaná faktura|Ny salgsfaktura|Neue Ausgangsrechnung|Νέο τιμολόγιο πώλησης|Nueva factura de venta|Uus müügiarve|Uusi myyntilasku|Nouvelle facture de vente|Novi izlazni račun|Új kimenő számla|Nuova fattura di vendita|Nauja pardavimo sąskaita|Jauns pārdošanas rēķins|Нова излезна фактура|Nieuwe verkoopfactuur|Nowa faktura sprzedaży|Nova fatura de venda|Factură de vânzare nouă|Nová vydaná faktúra|Nov izdani račun|Faturë shitje e re|Ny försäljningsfaktura',
    'New sales invoice, services': 'Нова фактура за продажба, услуги|Nová vydaná faktura, služby|Ny salgsfaktura, ydelser|Neue Ausgangsrechnung, Leistungen|Νέο τιμολόγιο πώλησης, υπηρεσίες|Nueva factura de venta, servicios|Uus müügiarve, teenused|Uusi myyntilasku, palvelut|Nouvelle facture de vente, services|Novi izlazni račun, usluge|Új kimenő számla, szolgáltatások|Nuova fattura di vendita, servizi|Nauja pardavimo sąskaita, paslaugos|Jauns pārdošanas rēķins, pakalpojumi|Нова излезна фактура, услуги|Nieuwe verkoopfactuur, diensten|Nowa faktura sprzedaży, usługi|Nova fatura de venda, serviços|Factură de vânzare nouă, servicii|Nová vydaná faktúra, služby|Nov izdani račun, storitve|Faturë shitje e re, shërbime|Ny försäljningsfaktura, tjänster',
    'New receipt': 'Ново постъпление|Nový příjem|Ny indbetaling|Neue Einzahlung|Νέα είσπραξη|Nuevo cobro|Uus laekumine|Uusi suoritus|Nouvel encaissement|Nova uplata|Új bevétel|Nuovo incasso|Naujos įplaukos|Jauns ieņēmums|Нова уплата|Nieuwe ontvangst|Nowa wpłata|Novo recebimento|Încasare nouă|Nový príjem|Nov prejemek|Arkëtim i ri|Ny inbetalning',
    'New goods transfer': 'Нов трансфер на стоки|Nový převod zboží|Ny vareoverførsel|Neue Warenumlagerung|Νέα μεταφορά αγαθών|Nuevo traslado de mercancías|Uus kaubaliikumine|Uusi tavaransiirto|Nouveau transfert de marchandises|Novi prijenos robe|Új áruátadás|Nuovo trasferimento merci|Naujas prekių perkėlimas|Jauna preču pārvietošana|Нов пренос на стока|Nieuwe goederenoverdracht|Nowe przesunięcie towaru|Nova transferência de mercadorias|Transfer nou de mărfuri|Nový presun tovaru|Nov prenos blaga|Transferim i ri malli|Ny varuöverföring',
    'New repair': 'Нов ремонт|Nová oprava|Ny reparation|Neue Reparatur|Νέα επισκευή|Nueva reparación|Uus remont|Uusi korjaus|Nouvelle réparation|Novi popravak|Új javítás|Nuova riparazione|Naujas remontas|Jauns remonts|Нова поправка|Nieuwe reparatie|Nowa naprawa|Nova reparação|Reparație nouă|Nová oprava|Novo popravilo|Riparim i ri|Ny reparation',
    'Cash and bank journal': 'Дневник на каса и банка|Deník pokladny a banky|Kasse- og bankjournal|Kassen- und Bankjournal|Ημερολόγιο ταμείου και τράπεζας|Diario de caja y banco|Kassa- ja pangapäevik|Kassa- ja pankkipäiväkirja|Journal de caisse et de banque|Dnevnik blagajne i banke|Pénztár- és banknapló|Giornale di cassa e banca|Kasos ir banko žurnalas|Kases un bankas žurnāls|Дневник на каса и банка|Kas- en bankboek|Dziennik kasowy i bankowy|Diário de caixa e banco|Jurnal de casă și bancă|Denník pokladne a banky|Dnevnik blagajne in banke|Ditari i arkës dhe bankës|Kassa- och bankjournal',
    'To approve': 'За одобрение|Ke schválení|Til godkendelse|Zu genehmigen|Προς έγκριση|Por aprobar|Kinnitamiseks|Hyväksyttävänä|À approuver|Za odobrenje|Jóváhagyásra vár|Da approvare|Laukia patvirtinimo|Jāapstiprina|За одобрување|Goed te keuren|Do zatwierdzenia|Por aprovar|De aprobat|Na schválenie|Za odobritev|Për miratim|Att godkänna',
    'Drafts to post': 'Чернови за осчетоводяване|Koncepty k zaúčtování|Kladder til bogføring|Entwürfe zu buchen|Πρόχειρα προς καταχώριση|Borradores por contabilizar|Kandmata mustandid|Kirjattavat luonnokset|Brouillons à comptabiliser|Nacrti za knjiženje|Könyvelendő piszkozatok|Bozze da registrare|Juodraščiai registruoti|Grāmatojami melnraksti|Нацрти за книжење|Te boeken concepten|Szkice do zaksięgowania|Rascunhos por lançar|Ciorne de înregistrat|Koncepty na zaúčtovanie|Osnutki za knjiženje|Drafte për kontabilizim|Utkast att bokföra',
    'Overdue from clients': 'Просрочено от клиенти|Po splatnosti od klientů|Forfaldent fra kunder|Überfällig von Kunden|Ληξιπρόθεσμα από πελάτες|Vencido de clientes|Klientide võlgnevus|Erääntynyt asiakkailta|En retard chez les clients|Dospjelo od klijenata|Lejárt ügyfélkövetelés|Scaduto dai clienti|Klientų pradelsta skola|Kavēts no klientiem|Доспеано од клиенти|Achterstallig van klanten|Zaległe od klientów|Vencido de clientes|Restant de la clienți|Po splatnosti od klientov|Zapadlo od strank|Të vonuara nga klientët|Förfallet från kunder',
    'To pay suppliers': 'За плащане на доставчици|K úhradě dodavatelům|Skal betales til leverandører|An Lieferanten zu zahlen|Προς πληρωμή σε προμηθευτές|Por pagar a proveedores|Tarnijatele maksta|Maksettava toimittajille|À payer aux fournisseurs|Za platiti dobavljačima|Fizetendő szállítóknak|Da pagare ai fornitori|Mokėti tiekėjams|Jāmaksā piegādātājiem|За плаќање на добавувачи|Te betalen aan leveranciers|Do zapłaty dostawcom|A pagar a fornecedores|De plătit furnizorilor|Na úhradu dodávateľom|Za plačilo dobaviteljem|Për t\'u paguar furnitorëve|Att betala leverantörer',
    'Bank lines to match': 'Банкови редове за съпоставяне|Bankovní řádky ke spárování|Banklinjer til afstemning|Bankzeilen zuzuordnen|Γραμμές τράπεζας προς αντιστοίχιση|Líneas bancarias por conciliar|Sidumata pangaread|Kohdistettavat pankkirivit|Lignes bancaires à rapprocher|Bankovne stavke za uparivanje|Párosítandó banki tételek|Righe bancarie da abbinare|Banko eilutės susieti|Saskaņojamās bankas rindas|Банкарски ставки за спојување|Bankregels te koppelen|Pozycje bankowe do dopasowania|Linhas bancárias por conciliar|Linii bancare de asociat|Bankové riadky na spárovanie|Bančne vrstice za uskladitev|Rreshta banke për t\'u lidhur|Bankrader att matcha',
    'Contracts to renew': 'Договори за подновяване|Smlouvy k obnovení|Kontrakter til fornyelse|Verträge zu verlängern|Συμβόλαια προς ανανέωση|Contratos por renovar|Uuendatavad lepingud|Uusittavat sopimukset|Contrats à renouveler|Ugovori za obnovu|Megújítandó szerződések|Contratti da rinnovare|Atnaujintinos sutartys|Atjaunojamie līgumi|Договори за обнова|Te verlengen contracten|Umowy do odnowienia|Contratos por renovar|Contracte de reînnoit|Zmluvy na obnovenie|Pogodbe za podaljšanje|Kontrata për t\'u rinovuar|Avtal att förnya',
    'Repairs': 'Ремонти|Opravy|Reparationer|Reparaturen|Επισκευές|Reparaciones|Remondid|Korjaukset|Réparations|Popravci|Javítások|Riparazioni|Remontai|Remonti|Поправки|Reparaties|Naprawy|Reparações|Reparații|Opravy|Popravila|Riparimet|Reparationer',
    MENU_EN: 'Бутони на началната страница|Tlačítka úvodní stránky|Knapper på forsiden|Schaltflächen der Startseite|Κουμπιά αρχικής σελίδας|Botones de la página de inicio|Avalehe nupud|Etusivun painikkeet|Boutons de la page d\'accueil|Gumbi početne stranice|A kezdőlap gombjai|Pulsanti della pagina iniziale|Pradžios puslapio mygtukai|Sākumlapas pogas|Копчиња на почетната страница|Knoppen op de startpagina|Przyciski strony głównej|Botões da página inicial|Butoanele paginii de start|Tlačidlá úvodnej stránky|Gumbi začetne strani|Butonat e faqes kryesore|Knappar på startsidan',
}


def rows_of(panels, to_do, menu_keys):
    """The rows of panels and figures, as a pack has them."""
    def row(code, name, order, parent=None, menu=None, type=None, category=None, partners=None, query=None, icon=None, count=None):
        return {'Key': f'home_tile:{code}', 'IdSup': f'home_tile:{parent}' if parent else None, 'Active': True, 'Code': code, 'Name': {'en': name} if name else None,
                'MenuId': menu_keys[menu] if menu else None, 'DocumentTypeId': f'document_type:{type}' if type else None,
                'DocumentCategoryId': f'document_category:{category}' if category else None, 'PartnerCategoryId': f'partner_category:{partners}' if partners else None,
                'Query': query, 'Count': count, 'Icon': icon, 'SortOrder': float(order)}
    rows = []
    for n, (code, name, icon, buttons) in enumerate(panels, 1):
        rows.append(row(code, name, n * 10, icon=icon))
        rows += [row(f'{code}_{b}', text, m * 10, parent=code, **opens) for m, (b, text, opens) in enumerate(buttons, 1)]
    return rows + [row(f'TO_DO_{code}', name, n * 10, menu=menu, count=count) for n, (code, name, count, menu) in enumerate(to_do, 1)]


def build():
    path = os.path.join(BASE, 'Menu.json')
    menu = [r for r in json.load(open(path, encoding='utf-8')) if r['Key'] != MENU_KEY]
    menu.append({'Key': MENU_KEY, 'IdSup': 'menu:SYSTEM_SETTINGS', 'Active': True, 'IsElement': True, 'Code': 'HOME_TILES', 'Name': {'en': MENU_EN}, 'SortOrder': 105,
                 'Screen': 'config', 'Parameter': 'home-tiles', 'DocumentCategoryId': None, 'Icon': 'grid', 'AdminOnly': True})
    rows = rows_of(PANELS, TO_DO, {r['Code']: r['Key'] for r in menu})
    for file, content in ((path, menu), (os.path.join(BASE, 'HomeTile.json'), rows)):
        with open(file, 'w', encoding='utf-8', newline='\n') as f:
            f.write(json.dumps(content, ensure_ascii=False, indent=1) + '\n')

    text = {en: dict(zip(LANGS, line.split('|'), strict=True)) for en, line in T.items()}
    names = os.path.join(BASE, 'names.tsv')
    kept = [l for l in open(names, encoding='utf-8') if not l.startswith('home_tile:') and l.split('\t', 1)[0] != MENU_KEY]
    # A name the base has already keeps its translation there.
    known = {p[2]: p[3:] for l in kept if len(p := l.rstrip('\n').split('\t')) == 6}
    named = [(r['Key'], r['Name']['en']) for r in rows if r['Name']] + [(MENU_KEY, MENU_EN)]
    kept += ['\t'.join([key, 'Name', en, *(known.get(en) or [text[en][l] for l in ('sq', 'it', 'el')])]) + '\n' for key, en in named]
    open(names, 'w', encoding='utf-8', newline='\n').writelines(kept)
    for lang in LANGS:
        p = os.path.join(BASE, 'translations', f'{lang}.tsv')
        lines = open(p, encoding='utf-8').readlines()
        have = {l.split('\t', 1)[0] for l in lines}
        lines += [f'{en}\t{text[en][lang]}\n' for en in dict.fromkeys(en for _, en in named) if en not in have]
        open(p, 'w', encoding='utf-8', newline='\n').writelines(lines)
    print(f'{len(rows)} home page rows')


if __name__ == '__main__':
    build()
