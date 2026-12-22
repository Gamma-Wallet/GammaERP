using System.Text;
using AwesomeAssertions;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Documents;
using Xunit;

namespace Gamma.Erp.Services.Tests;

/// <summary>Reading a camt.053 bank statement: booked entries, signs, texts, references, balances, and refusing what is not one (audit item 28).</summary>
public sealed class CamtStatementTests
{
    private static CamtRead Read(string xml) => CamtStatement.Read(new MemoryStream(Encoding.UTF8.GetBytes(xml)));

    private const string Statement = """
        <?xml version="1.0" encoding="UTF-8"?>
        <Document xmlns="urn:iso:std:iso:20022:tech:xsd:camt.053.001.08">
          <BkToCstmrStmt>
            <Stmt>
              <Acct><Id><IBAN>CY17002001280000001200527600</IBAN></Id><Ccy>EUR</Ccy></Acct>
              <Bal><Tp><CdOrPrtry><Cd>OPBD</Cd></CdOrPrtry></Tp><Amt Ccy="EUR">1000.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><Dt><Dt>2026-12-01</Dt></Dt></Bal>
              <Bal><Tp><CdOrPrtry><Cd>CLBD</Cd></CdOrPrtry></Tp><Amt Ccy="EUR">50.00</Amt><CdtDbtInd>DBIT</CdtDbtInd><Dt><Dt>2026-12-31</Dt></Dt></Bal>
              <Ntry>
                <Amt Ccy="EUR">250.50</Amt><CdtDbtInd>CRDT</CdtDbtInd><Sts><Cd>BOOK</Cd></Sts>
                <BookgDt><Dt>2026-12-03</Dt></BookgDt><AcctSvcrRef>BANK-1</AcctSvcrRef>
                <NtryDtls><TxDtls>
                  <Refs><EndToEndId>INV-42</EndToEndId></Refs>
                  <RltdPties><Dbtr><Pty><Nm>Client One</Nm></Pty></Dbtr><DbtrAcct><Id><IBAN>de89 3704 0044 0532 0130 00</IBAN></Id></DbtrAcct></RltdPties>
                  <RmtInf><Ustrd>Invoice 42</Ustrd><Ustrd>thank you</Ustrd></RmtInf>
                </TxDtls></NtryDtls>
              </Ntry>
              <Ntry>
                <Amt Ccy="EUR">1300.50</Amt><CdtDbtInd>DBIT</CdtDbtInd><Sts><Cd>BOOK</Cd></Sts>
                <BookgDt><Dt>2026-12-10</Dt></BookgDt><AcctSvcrRef>BANK-2</AcctSvcrRef><AddtlNtryInf>Rent December</AddtlNtryInf>
                <NtryDtls><TxDtls>
                  <Refs><EndToEndId>NOTPROVIDED</EndToEndId></Refs>
                  <RltdPties><Cdtr><Nm>Landlord</Nm></Cdtr></RltdPties>
                  <RmtInf><Strd><CdtrRefInf><Ref>RF18539007547034</Ref></CdtrRefInf></Strd></RmtInf>
                </TxDtls></NtryDtls>
              </Ntry>
              <Ntry>
                <Amt Ccy="EUR">99.00</Amt><CdtDbtInd>CRDT</CdtDbtInd><Sts><Cd>PDNG</Cd></Sts><BookgDt><Dt>2026-12-30</Dt></BookgDt>
              </Ntry>
            </Stmt>
          </BkToCstmrStmt>
        </Document>
        """;

    [Fact]
    public void Booked_entries_become_lines_with_their_sign_text_reference_and_other_party()
    {
        var read = Read(Statement);

        read.Lines.Should().HaveCount(2, "a pending entry is not booked yet");
        var paid = read.Lines[0];
        paid.LineDate.Should().Be(new DateOnly(2026, 12, 3));
        paid.Amount.Should().Be(250.50m);
        paid.Text.Should().Be("Invoice 42 thank you");
        paid.Reference.Should().Be("INV-42");
        paid.ExternalId.Should().Be("BANK-1");
        paid.CounterpartyName.Should().Be("Client One", "money in: the other party is the debtor");
        paid.CounterpartyIban.Should().Be("DE89370400440532013000");

        var rent = read.Lines[1];
        rent.Amount.Should().Be(-1300.50m, "money out is negative");
        rent.Text.Should().Be("Rent December", "without remittance text the entry's own information is used");
        rent.Reference.Should().Be("RF18539007547034", "NOTPROVIDED is no end-to-end id, so the creditor reference is used");
        rent.CounterpartyName.Should().Be("Landlord", "money out: the other party is the creditor");
    }

    [Fact]
    public void The_balances_currency_and_period_come_from_the_statement()
    {
        var read = Read(Statement);

        read.Currency.Should().Be("EUR");
        read.Opening.Should().Be(1000m);
        read.OpeningDate.Should().Be(new DateOnly(2026, 12, 1));
        read.Closing.Should().Be(-50m, "a debit balance is below zero");
        read.From.Should().Be(new DateOnly(2026, 12, 1));
        read.To.Should().Be(new DateOnly(2026, 12, 31));
    }

    [Fact]
    public void A_file_that_is_not_XML_or_has_no_statement_is_refused()
    {
        FluentActions.Invoking(() => Read("not xml")).Should().Throw<ValidationException>();
        FluentActions.Invoking(() => Read("<Document><Other/></Document>")).Should().Throw<ValidationException>();
    }

    [Fact]
    public void An_entry_without_a_date_refuses_the_whole_file()
    {
        var broken = Statement.Replace("<BookgDt><Dt>2026-12-03</Dt></BookgDt>", string.Empty, StringComparison.Ordinal);
        FluentActions.Invoking(() => Read(broken)).Should().Throw<ValidationException>();
    }

    [Fact]
    public void A_DTD_is_never_read()
    {
        const string withDtd = """<?xml version="1.0"?><!DOCTYPE d [<!ENTITY x SYSTEM "file:///etc/passwd">]><Document><BkToCstmrStmt><Stmt>&x;</Stmt></BkToCstmrStmt></Document>""";
        FluentActions.Invoking(() => Read(withDtd)).Should().Throw<ValidationException>();
    }
}
