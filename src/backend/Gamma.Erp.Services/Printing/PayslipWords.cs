namespace Gamma.Erp.Services.Printing;

/// <summary>The words of a printed payslip in every language of the packs, one text per key, in the keys' order.</summary>
internal static class PayslipWords
{
    private static readonly string[] Keys =
    [
        "month", "employee", "earnings", "gross", "deductions", "totalDeductions", "netToPay", "paidTo", "employerCosts", "totalEmployerCosts",
        "description", "quantity", "unit", "rate", "amount", "notPosted", "date", "page", "reverses",
    ];

    private static readonly Dictionary<string, string> Texts = new(StringComparer.OrdinalIgnoreCase)
    {
        ["en"] = "Month|Employee|Earnings|Gross pay|Deductions|Total deductions|Net to pay|Paid to|Employer costs, not taken from the pay|Total employer costs|Description|Quantity|Unit|Rate|Amount|Not posted|Date|Page|Reverses",
        ["sq"] = "Muaji|Punonjësi|Paga dhe shtesat|Paga bruto|Ndalesat|Totali i ndalesave|Paga neto për t’u paguar|Paguhet në|Kostot e punëdhënësit, nuk zbriten nga paga|Totali i kostove të punëdhënësit|Përshkrimi|Sasia|Njësia|Tarifa|Shuma|E pakontabilizuar|Data|Faqja|Stornim i",
        ["it"] = "Mese|Dipendente|Competenze|Retribuzione lorda|Trattenute|Totale trattenute|Netto da pagare|Accredito su|Costi a carico del datore di lavoro, non trattenuti|Totale costi del datore di lavoro|Descrizione|Quantità|Unità|Tariffa|Importo|Non contabilizzato|Data|Pagina|Storno di",
        ["el"] = "Μήνας|Εργαζόμενος|Αποδοχές|Μικτές αποδοχές|Κρατήσεις|Σύνολο κρατήσεων|Καθαρό πληρωτέο|Πληρωμή σε|Εισφορές εργοδότη, δεν αφαιρούνται από τον μισθό|Σύνολο εισφορών εργοδότη|Περιγραφή|Ποσότητα|Μονάδα|Αμοιβή|Ποσό|Μη καταχωρημένο|Ημερομηνία|Σελίδα|Αντιλογισμός του",
        ["bg"] = "Месец|Служител|Начисления|Брутно възнаграждение|Удръжки|Общо удръжки|Нетно за плащане|Плаща се по|Разходи на работодателя, не се удържат от заплатата|Общо разходи на работодателя|Описание|Количество|Мярка|Ставка|Сума|Неосчетоводен|Дата|Страница|Сторнира",
        ["cs"] = "Měsíc|Zaměstnanec|Příjmy|Hrubá mzda|Srážky|Srážky celkem|Čistá mzda k výplatě|Vyplaceno na|Náklady zaměstnavatele, nesrážejí se ze mzdy|Náklady zaměstnavatele celkem|Popis|Množství|Jednotka|Sazba|Částka|Nezaúčtováno|Datum|Strana|Storno dokladu",
        ["da"] = "Måned|Medarbejder|Løndele|Bruttoløn|Fradrag|Fradrag i alt|Nettoløn til udbetaling|Udbetales til|Arbejdsgiverens omkostninger, trækkes ikke fra lønnen|Arbejdsgiverens omkostninger i alt|Beskrivelse|Antal|Enhed|Sats|Beløb|Ikke bogført|Dato|Side|Tilbagefører",
        ["de"] = "Monat|Mitarbeiter|Bezüge|Bruttolohn|Abzüge|Summe der Abzüge|Auszahlungsbetrag netto|Zahlung an|Arbeitgeberkosten, nicht vom Lohn abgezogen|Summe der Arbeitgeberkosten|Beschreibung|Menge|Einheit|Satz|Betrag|Nicht gebucht|Datum|Seite|Storno von",
        ["es"] = "Mes|Empleado|Devengos|Total devengado|Deducciones|Total deducciones|Líquido a percibir|Se paga en|Costes de la empresa, no se descuentan del salario|Total costes de la empresa|Descripción|Cantidad|Unidad|Tarifa|Importe|Sin contabilizar|Fecha|Página|Anula",
        ["et"] = "Kuu|Töötaja|Tasud|Brutopalk|Kinnipidamised|Kinnipidamised kokku|Netopalk maksmiseks|Makstakse kontole|Tööandja kulud, palgast maha ei arvata|Tööandja kulud kokku|Kirjeldus|Kogus|Ühik|Määr|Summa|Konteerimata|Kuupäev|Lehekülg|Tühistab",
        ["fi"] = "Kuukausi|Työntekijä|Ansiot|Bruttopalkka|Vähennykset|Vähennykset yhteensä|Maksettava nettopalkka|Maksetaan tilille|Työnantajan kulut, ei vähennetä palkasta|Työnantajan kulut yhteensä|Kuvaus|Määrä|Yksikkö|Hinta|Summa|Kirjaamatta|Päivämäärä|Sivu|Peruuttaa",
        ["fr"] = "Mois|Salarié|Gains|Salaire brut|Retenues|Total des retenues|Net à payer|Versé sur|Charges patronales, non retenues sur le salaire|Total des charges patronales|Désignation|Quantité|Unité|Taux|Montant|Non comptabilisé|Date|Page|Annule",
        ["hr"] = "Mjesec|Zaposlenik|Primici|Bruto plaća|Odbici|Ukupno odbici|Neto za isplatu|Isplata na|Troškovi poslodavca, ne odbijaju se od plaće|Ukupno troškovi poslodavca|Opis|Količina|Jedinica|Satnica ili stopa|Iznos|Nije proknjiženo|Datum|Stranica|Stornira",
        ["hu"] = "Hónap|Munkavállaló|Juttatások|Bruttó bér|Levonások|Levonások összesen|Fizetendő nettó bér|Utalás ide|Munkáltatói költségek, a bérből nem vonják le|Munkáltatói költségek összesen|Megnevezés|Mennyiség|Egység|Díj|Összeg|Nincs könyvelve|Dátum|Oldal|Sztornózza",
        ["lt"] = "Mėnuo|Darbuotojas|Priskaitymai|Bruto atlyginimas|Išskaitymai|Iš viso išskaityta|Mokėtina neto suma|Mokama į|Darbdavio sąnaudos, iš atlyginimo neišskaitomos|Iš viso darbdavio sąnaudų|Aprašymas|Kiekis|Vienetas|Įkainis|Suma|Neužregistruota|Data|Puslapis|Stornuoja",
        ["lv"] = "Mēnesis|Darbinieks|Aprēķināts|Bruto alga|Ieturējumi|Ieturējumi kopā|Neto izmaksai|Izmaksa uz|Darba devēja izmaksas, no algas neietur|Darba devēja izmaksas kopā|Apraksts|Daudzums|Mērvienība|Likme|Summa|Nav iegrāmatots|Datums|Lappuse|Stornē",
        ["mk"] = "Месец|Вработен|Примања|Бруто плата|Задршки|Вкупно задршки|Нето за исплата|Се исплаќа на|Трошоци на работодавачот, не се одбиваат од платата|Вкупно трошоци на работодавачот|Опис|Количина|Единица|Стапка|Износ|Некнижен|Датум|Страница|Сторнира",
        ["nl"] = "Maand|Werknemer|Loonbestanddelen|Brutoloon|Inhoudingen|Totaal inhoudingen|Netto te betalen|Betaald op|Werkgeverslasten, niet ingehouden op het loon|Totaal werkgeverslasten|Omschrijving|Aantal|Eenheid|Tarief|Bedrag|Niet geboekt|Datum|Pagina|Storno van",
        ["pl"] = "Miesiąc|Pracownik|Składniki wynagrodzenia|Wynagrodzenie brutto|Potrącenia|Razem potrącenia|Netto do wypłaty|Wypłata na|Koszty pracodawcy, niepotrącane z wynagrodzenia|Razem koszty pracodawcy|Opis|Ilość|Jednostka|Stawka|Kwota|Niezaksięgowany|Data|Strona|Storno dokumentu",
        ["pt"] = "Mês|Trabalhador|Remunerações|Remuneração bruta|Descontos|Total de descontos|Líquido a receber|Pago em|Encargos da entidade patronal, não descontados no salário|Total de encargos da entidade patronal|Descrição|Quantidade|Unidade|Taxa|Valor|Não contabilizado|Data|Página|Estorna",
        ["ro"] = "Luna|Angajat|Venituri|Salariu brut|Rețineri|Total rețineri|Net de plată|Se plătește în|Costurile angajatorului, nereținute din salariu|Total costurile angajatorului|Descriere|Cantitate|Unitate|Tarif|Sumă|Necontabilizat|Data|Pagina|Stornează",
        ["sk"] = "Mesiac|Zamestnanec|Príjmy|Hrubá mzda|Zrážky|Zrážky spolu|Čistá mzda na výplatu|Vyplatené na|Náklady zamestnávateľa, nezrážajú sa zo mzdy|Náklady zamestnávateľa spolu|Popis|Množstvo|Jednotka|Sadzba|Suma|Nezaúčtované|Dátum|Strana|Storno dokladu",
        ["sl"] = "Mesec|Zaposleni|Prejemki|Bruto plača|Odtegljaji|Skupaj odtegljaji|Neto za izplačilo|Izplačilo na|Stroški delodajalca, ne odtegnejo se od plače|Skupaj stroški delodajalca|Opis|Količina|Enota|Postavka|Znesek|Ni knjiženo|Datum|Stran|Stornira",
        ["sv"] = "Månad|Anställd|Löneposter|Bruttolön|Avdrag|Summa avdrag|Nettolön att betala|Betalas till|Arbetsgivarens kostnader, dras inte från lönen|Summa arbetsgivarens kostnader|Beskrivning|Antal|Enhet|Sats|Belopp|Ej bokförd|Datum|Sida|Makulerar",
    };

    public static string Word(string language, string key) => Texts.GetValueOrDefault(language, Texts["en"]).Split('|')[Array.IndexOf(Keys, key)];
}
