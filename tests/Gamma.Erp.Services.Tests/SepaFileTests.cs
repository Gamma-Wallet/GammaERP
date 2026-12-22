using System.Xml.Linq;
using AwesomeAssertions;
using Gamma.Erp.Services.Banking;
using Xunit;

namespace Gamma.Erp.Services.Tests;

/// <summary>The SEPA credit transfer file (pain.001.001.09): counts and sums, execution day, texts in the SEPA character set (audit item 28).</summary>
public sealed class SepaFileTests
{
    private static readonly XNamespace Ns = "urn:iso:std:iso:20022:tech:xsd:pain.001.001.09";
    private static readonly DateOnly Today = new(2026, 12, 22);

    private static XDocument Write(params SepaBatch[] batches) =>
        XDocument.Parse(SepaFile.Write("RUN-1", new DateTimeOffset(2026, 12, 22, 10, 0, 0, TimeSpan.FromHours(1)), "Gamma Test Ltd", batches, Today));

    private static SepaBatch Batch(string id, DateOnly date, params SepaTransfer[] transfers) =>
        new(id, date, "Gamma Test Ltd", "DE89370400440532013000", null, transfers);

    [Fact]
    public void The_header_and_each_payment_count_and_sum_their_transfers()
    {
        var xml = Write(
            Batch("P1", Today, new SepaTransfer("E1", 100.10m, "Supplier A", "FR1420041010050500013M02606", "BNPAFRPP", "Invoice 1"),
                new SepaTransfer("E2", 0.205m, "Supplier B", "IT60X0542811101000000123456", null, "Invoice 2")),
            Batch("P2", Today, new SepaTransfer("E3", 50m, "Supplier C", "ES9121000418450200051332", null, "Invoice 3")));

        var header = xml.Descendants(Ns + "GrpHdr").Single();
        header.Element(Ns + "NbOfTxs")!.Value.Should().Be("3");
        header.Element(Ns + "CtrlSum")!.Value.Should().Be("150.31", "amounts are summed first, then rounded to cents");
        header.Element(Ns + "CreDtTm")!.Value.Should().Be("2026-12-22T09:00:00Z", "the time is written in UTC");

        var payments = xml.Descendants(Ns + "PmtInf").ToList();
        payments.Should().HaveCount(2);
        payments[0].Element(Ns + "NbOfTxs")!.Value.Should().Be("2");
        payments[0].Element(Ns + "CtrlSum")!.Value.Should().Be("100.31");
        payments[1].Element(Ns + "CtrlSum")!.Value.Should().Be("50.00");
        xml.Descendants(Ns + "InstdAmt").Select(a => (string?)a.Attribute("Ccy")).Should().AllBe(SepaFile.Euro);
        xml.Descendants(Ns + "ChrgBr").Select(c => c.Value).Should().AllBe("SLEV");
    }

    [Fact]
    public void A_day_already_gone_is_asked_for_today_and_a_later_day_is_kept()
    {
        var xml = Write(Batch("P1", Today.AddDays(-3), new SepaTransfer("E1", 1m, "A", "DE89370400440532013000", null, "x")),
            Batch("P2", Today.AddDays(5), new SepaTransfer("E2", 1m, "B", "DE89370400440532013000", null, "y")));

        xml.Descendants(Ns + "ReqdExctnDt").Select(d => d.Element(Ns + "Dt")!.Value).Should().Equal("2026-12-22", "2026-12-27");
    }

    [Fact]
    public void The_debtor_bank_without_a_BIC_is_not_provided_and_a_creditor_bank_without_one_is_left_out()
    {
        var xml = Write(Batch("P1", Today, new SepaTransfer("E1", 1m, "A", "DE89370400440532013000", null, "x")));

        xml.Descendants(Ns + "DbtrAgt").Single().Descendants(Ns + "Id").Single().Value.Should().Be("NOTPROVIDED");
        xml.Descendants(Ns + "CdtrAgt").Should().BeEmpty();
    }

    [Theory]
    [InlineData("Çaj & Kafe Ëlbasan", 70, "Caj Kafe Elbasan")]
    [InlineData("Straße Øresund Łódź", 70, "Strase oresund Lodz")]
    [InlineData("  two   spaces  ", 70, "two spaces")]
    [InlineData("abcdefghij", 4, "abcd")]
    [InlineData(null, 10, "")]
    public void Texts_keep_to_the_SEPA_character_set_and_length(string? text, int length, string expected) =>
        SepaFile.Text(text, length).Should().Be(expected);

    [Fact]
    public void Identifiers_lose_their_spaces_and_are_cut_to_35()
    {
        var id = new string('A', 40);
        var xml = Write(Batch("P 1", Today, new SepaTransfer(id, 1m, "A", "DE89370400440532013000", null, "x"),
            new SepaTransfer("  ", 1m, "B", "DE89370400440532013000", null, "y")));

        xml.Descendants(Ns + "PmtInfId").Single().Value.Should().Be("P1");
        xml.Descendants(Ns + "EndToEndId").Select(e => e.Value).Should().Equal(new string('A', 35), "NOTPROVIDED");
    }
}
