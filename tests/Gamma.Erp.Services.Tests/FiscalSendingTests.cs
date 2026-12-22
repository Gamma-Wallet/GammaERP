using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Charts;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Models.Partners;
using Gamma.Erp.Models.Payments;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Models.Transactions.Dto;
using Gamma.Erp.Models.Users;
using Gamma.Erp.Persistence;
using Gamma.Erp.Persistence.Tenancy;
using Gamma.Erp.Seed;
using Gamma.Erp.Services.Banking;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Fiscalisation;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace Gamma.Erp.Services.Tests;

/// <summary>
/// Fiscal receipts sent to easyPos (Albania's Fiskalizimi; audit 2026-12-22, item 28): what easyPos answers becomes the receipt's state. A stub
/// stands in for easyPos, so nothing leaves the test: a complete answer confirms the receipt, the tax system's refusal keeps its reason, an
/// answer that may still finish keeps it declared for Send again, a confirmed receipt is never sent twice, and a token the server can no longer
/// open says so. On a company with posted invoices: a business with a NIPT paying on account gets an e-invoice (refused while e-invoicing is off, confirmed
/// only with its EIC), and a reversal cancels or corrects the confirmed bill, which then shows Cancelled or Corrected.
/// </summary>
public sealed class FiscalSendingTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _db = new PostgreSqlBuilder("postgres:16-alpine").Build();

    public async ValueTask InitializeAsync()
    {
        await _db.StartAsync();
        await using var context = Context(new TenantContext());
        await context.Database.MigrateAsync();
    }

    public async ValueTask DisposeAsync() => await _db.DisposeAsync();

    private ErpDbContext Context(TenantContext tenant) => new((DbContextOptions<ErpDbContext>)PersistenceExtensions.Configure(new DbContextOptionsBuilder<ErpDbContext>(),
        _db.GetConnectionString()).AddInterceptors(new TenantConnectionInterceptor(tenant), new HistoryInterceptor(tenant, TimeProvider.System)).Options);

    /// <summary>A secret box that keeps the text as it is; "lost:" texts can no longer be opened, as after the host lost its keys.</summary>
    private sealed class PlainBox : ISecretBox
    {
        public string Seal(string plain) => "sealed:" + plain;

        public string? Open(string sealedText) => sealedText.StartsWith("sealed:", StringComparison.Ordinal) ? sealedText["sealed:".Length..] : null;
    }

    /// <summary>easyPos as the test says it answers, keeping what it was asked.</summary>
    private sealed class StubEasyPos(Func<HttpRequestMessage, (HttpStatusCode Status, string Json)> answer) : HttpMessageHandler
    {
        public List<(string Path, string? Token, string? App)> Calls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls.Add((request.RequestUri!.AbsolutePath, request.Headers.Authorization?.Parameter,
                request.Headers.TryGetValues("integration-app", out var app) ? app.Single() : null));
            var (status, json) = answer(request);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }

    private sealed record Setup(ErpDbContext Db, EasyPosFiscalisation Fiscal, StubEasyPos EasyPos, Guid Company, Guid Provider);

    private async Task<Setup> SetupAsync(Func<HttpRequestMessage, (HttpStatusCode, string)> answer, string token, CancellationToken ct)
    {
        var tenantId = Guid.CreateVersion7();
        var setup = new CompanySetup("CO", "Dyqani", "AL");
        OrganisationIds company;
        Guid user;
        await using (var db = Context(new TenantContext()))
        {
            company = Organisation.CreateCompany(db, tenantId, setup);
            var staff = new UserType { Code = "STAFF", Name = TranslatedText.English("Staff"), IsElement = true, TenantId = tenantId };
            db.Add(staff);
            await db.SaveChangesAsync(ct);
            var owner = new User { TypeId = staff.Id, Code = "OWNER", Name = TranslatedText.English("Owner"), TenantId = tenantId };
            db.Add(owner);
            await db.SaveChangesAsync(ct);
            user = owner.Id;
        }

        var tenant = new TenantContext();
        tenant.Set(tenantId, user);
        var request = new RequestContext(tenantId, user, company.Corporate, new HashSet<Guid>(), IsAdministrator: true);
        var context = Context(tenant);
        var provider = new FiscalProvider
        {
            Kind = EasyPosFiscalisation.Kind, Environment = "Test", ApiBase = "https://easypos.test/api", IssuerTaxNumber = "L00000000A", AccessToken = token,
            IntegrationApp = "Gamma ERP", TenantId = tenantId, OwnerId = company.Corporate,
        };
        context.Add(provider);
        await context.SaveChangesAsync(ct);
        var stub = new StubEasyPos(answer);
        var fiscal = new EasyPosFiscalisation(context, new Visibility(context, request), new PlainBox(), new EasyPosClient(new HttpClient(stub)));
        return new Setup(context, fiscal, stub, company.Corporate, provider.Id);
    }

    private static async Task<FiscalReceipt> ReceiptAsync(Setup s, string status, CancellationToken ct)
    {
        var receipt = new FiscalReceipt
        {
            TenantId = (await s.Db.Set<FiscalProvider>().SingleAsync(p => p.Id == s.Provider, ct)).TenantId, OwnerId = s.Company, FiscalProviderId = s.Provider,
            Operation = "Invoice", DocId = "DOC-" + Guid.CreateVersion7().ToString("N"), Amount = 120m, Status = status,
            RequestBody = new JsonObject { ["docId"] = "DOC-1", ["isEinvoice"] = false, ["totalPrice"] = 120 },
        };
        s.Db.Add(receipt);
        await s.Db.SaveChangesAsync(ct);
        return receipt;
    }

    [Fact]
    public async Task A_complete_answer_confirms_the_receipt_with_its_codes_and_a_confirmed_receipt_is_never_sent_again()
    {
        var ct = TestContext.Current.CancellationToken;
        var s = await SetupAsync(_ => (HttpStatusCode.OK,
            """{"iic":"IIC123","fic":"FIC-456","link":"https://efiskalizimi-app-test.tatime.gov.al/invoice-check/#/verify?iic=IIC123","invoiceNumber":"7/2026/ab123cd456","invoiceOrderNumber":"7"}"""),
            "sealed:the-token", ct);
        await using var db = s.Db;
        var receipt = await ReceiptAsync(s, "Refused", ct);

        var sent = await s.Fiscal.SendAgainAsync(receipt.Id, ct);
        (sent.Status, sent.AuthorityCode, sent.Hash, sent.InvoiceNumber, sent.Number, sent.Attempts).Should().Be(("Confirmed", "FIC-456", "IIC123", "7/2026/ab123cd456", 7, 1));
        sent.QrText.Should().Contain("verify?iic=IIC123");
        sent.QrSvg.Should().StartWith("<svg", "the till prints the QR of the verification link");
        sent.ConfirmedOn.Should().NotBeNull();
        s.EasyPos.Calls.Should().ContainSingle().Which.Should().Be(("/api/invoice/register", "the-token", "Gamma ERP"), "the opened token and the integration app go with the call");

        (await s.Fiscal.SendAgainAsync(receipt.Id, ct)).Status.Should().Be("Confirmed");
        s.EasyPos.Calls.Should().HaveCount(1, "a confirmed receipt is only shown, never declared twice");
    }

    [Fact]
    public async Task The_tax_systems_refusal_keeps_its_reason_and_an_answer_that_may_still_finish_stays_declared()
    {
        var ct = TestContext.Current.CancellationToken;
        var refuse = true;
        var s = await SetupAsync(r => r.RequestUri!.AbsolutePath.EndsWith("/register", StringComparison.Ordinal)
                ? (HttpStatusCode.OK, refuse
                    ? """{"error":{"cisError":{"faultCode":"58","faultString":"The TCR code is not registered.","faultEnv":"env:CLIENT"}}}"""
                    : """{"iic":"IIC9"}""")
                : (HttpStatusCode.OK, """{"iic":"IIC9"}"""),
            "sealed:the-token", ct);
        await using var db = s.Db;

        var refused = await s.Fiscal.SendAgainAsync((await ReceiptAsync(s, "Declared", ct)).Id, ct);
        (refused.Status, refused.Errors).Should().Be(("Refused", "58 The TCR code is not registered."), "a client fault is the configuration's: fixed, then sent again");

        // easyPos answers without the FIC: not finished yet, so it stays declared for Send again.
        refuse = false;
        var unfinished = await s.Fiscal.SendAgainAsync(refused.Id, ct);
        (unfinished.Status, unfinished.Hash, unfinished.Attempts).Should().Be(("Declared", "IIC9", 2));
        unfinished.Errors.Should().Contain("Send again");
    }

    [Fact]
    public async Task A_token_the_server_can_no_longer_open_refuses_without_calling_easyPos_and_a_server_error_stays_declared()
    {
        var ct = TestContext.Current.CancellationToken;
        var lost = await SetupAsync(_ => (HttpStatusCode.OK, "{}"), "lost:keys", ct);
        await using (lost.Db)
        {
            var receipt = await lost.Fiscal.SendAgainAsync((await ReceiptAsync(lost, "Declared", ct)).Id, ct);
            (receipt.Status, receipt.Attempts).Should().Be(("Refused", 1));
            receipt.Errors.Should().Contain("paste it again");
            lost.EasyPos.Calls.Should().BeEmpty();
        }

        // easyPos down: a 500 may still have gone through, so its status is asked before anything is decided; nothing known, it stays declared.
        var down = await SetupAsync(r => (HttpStatusCode.InternalServerError, """{"message":"down"}"""), "sealed:the-token", ct);
        await using (down.Db)
        {
            var receipt = await down.Fiscal.SendAgainAsync((await ReceiptAsync(down, "Declared", ct)).Id, ct);
            (receipt.Status, receipt.Errors).Should().Be(("Declared", "easyPos answered 500."));
            down.EasyPos.Calls.Select(c => c.Path).Should().HaveCount(2).And.Contain("/api/invoice/register");
        }
    }

    /// <summary>A company with its pack, a client with a NIPT, address and city, and easyPos codes for its VAT group and two payment methods (on account, cash).</summary>
    private sealed record Shop(ErpDbContext Db, EasyPosFiscalisation Fiscal, StubEasyPos EasyPos, DocumentService Documents, FiscalProvider Provider, Guid OnAccount, Guid Cash,
        Func<Guid?, decimal[], CancellationToken, Task<DocumentDto>> SellAsync);

    private async Task<Shop> ShopAsync(Func<HttpRequestMessage, (HttpStatusCode, string)> answer, CancellationToken ct)
    {
        var tenantId = Guid.CreateVersion7();
        var setup = new CompanySetup("CO", "Dyqani", "AL", [("cost_center_type:WAREHOUSE", "WH", "Magazina")]);
        OrganisationIds company;
        Guid user;
        await using (var db = Context(new TenantContext()))
        {
            company = Organisation.CreateCompany(db, tenantId, setup);
            Organisation.SetUpCompany(db, company, setup);
            var staff = new UserType { Code = "STAFF", Name = TranslatedText.English("Staff"), IsElement = true, TenantId = tenantId };
            db.Add(staff);
            await db.SaveChangesAsync(ct);
            var owner = new User { TypeId = staff.Id, Code = "OWNER", Name = TranslatedText.English("Owner"), TenantId = tenantId };
            db.Add(owner);
            await db.SaveChangesAsync(ct);
            user = owner.Id;
        }

        var tenant = new TenantContext();
        tenant.Set(tenantId, user);
        var request = new RequestContext(tenantId, user, company.Corporate, new HashSet<Guid>(), IsAdministrator: true);
        var context = Context(tenant);
        var visibility = new Visibility(context, request);
        var documents = new DocumentService(context, request, visibility, TimeProvider.System);
        var ltd = await context.Set<PartnerType>().SingleAsync(t => t.Code == "LTD", ct);
        var client = new Partner { TypeId = ltd.Id, Code = "C1", Name = TranslatedText.English("Hotel Lura"), TenantId = tenantId, OwnerId = company.Corporate };
        context.Add(client);
        context.Add(new InterPartnerCategory { ElementId = client.Id, CategoryId = (await context.Set<PartnerCategory>().SingleAsync(c => c.Code == "CLIENTS", ct)).Id,
            TenantId = tenantId, OwnerId = company.Corporate });
        var properties = await context.Set<PartnerTypeInfo>().Where(i => i.TypeId == ltd.Id && i.Active && i.Code != null).ToDictionaryAsync(i => i.Code!, i => i.Id, ct);
        foreach (var (code, value) in new[] { (PropertyCodes.TaxNumber, (JsonNode)"L12345678A"), (PropertyCodes.Address, new JsonObject { ["en"] = "Rruga e Kavajës 10" }),
            (PropertyCodes.City, new JsonObject { ["en"] = "Tiranë" }) })
        {
            context.Add(new PartnerInfo { ElementId = client.Id, TypeInfoId = properties[code], Value = value, TenantId = tenantId, OwnerId = company.Corporate });
        }

        var methods = await context.Set<PaymentMethod>().OrderBy(m => m.Id).Select(m => m.Id).Take(2).ToListAsync(ct);
        var vat20 = (await context.Set<VatGroup>().SingleAsync(v => v.Rate == 20, ct)).Id;
        var provider = new FiscalProvider
        {
            Kind = EasyPosFiscalisation.Kind, Environment = "Test", ApiBase = "https://easypos.test/api", IssuerTaxNumber = "L00000000A", AccessToken = "sealed:the-token",
            IntegrationApp = "Gamma ERP", TenantId = tenantId, OwnerId = company.Corporate,
            Codes = new JsonObject
            {
                ["vat"] = new JsonObject { [vat20.ToString()] = "VAT_20" }, ["defaultUnit"] = "C62", ["unpaidPayment"] = "BANKNOTE",
                ["payment"] = new JsonObject { [methods[0].ToString()] = "ACCOUNT", [methods[1].ToString()] = "BANKNOTE" },
                ["bank"] = new JsonObject { ["iban"] = "AL35202111090000000001234567", ["holder"] = "Dyqani", ["bankName"] = "Banka", ["swift"] = "BANKALTR" },
            },
        };
        context.Add(provider);
        await context.SaveChangesAsync(ct);
        var stub = new StubEasyPos(answer);
        var fiscal = new EasyPosFiscalisation(context, visibility, new PlainBox(), new EasyPosClient(new HttpClient(stub)));
        var income = await context.Set<Chart>().SingleAsync(c => c.Code == "705", ct);
        var warehouse = await context.Set<Gamma.Erp.Models.CostCenters.CostCenter>().SingleAsync(c => c.Code == "WH", ct);
        var lineType = (await context.Set<TransactionType>().SingleAsync(t => t.Code == "ACCOUNT", ct)).Id;
        var sales = await context.Set<DocumentCategory>().SingleAsync(c => c.Code == "SALES", ct);
        var inSales = context.Set<InterDocumentTypeCategory>().Where(l => l.CategoryId == sales.Id).Select(l => l.TypeId);
        var sale = await context.Set<DocumentType>().SingleAsync(t => t.Code == "FSHM" && inSales.Contains(t.Id), ct);
        async Task<DocumentDto> SellAsync(Guid? method, decimal[] prices, CancellationToken token) => await documents.PostAsync((await documents.SaveAsync(new DocumentDto
        {
            TypeId = sale.Id, CategoryIds = [sales.Id], DocumentDate = new DateOnly(2026, 12, 1), PostingDate = new DateOnly(2026, 12, 1), FromId = warehouse.Id, FromName = "Magazina", ToId = client.Id,
            ToName = "Hotel Lura", PaymentMethodId = method,
            Transactions = [.. prices.Select(p => new TransactionDto { TypeId = lineType, ElementId = income.Id, ElementTypeId = income.TypeId, ElementName = "Dhoma", Quantity = 1,
                Price = p, VatGroupId = vat20 })],
        }, token)).Id!.Value, token);
        return new Shop(context, fiscal, stub, documents, provider, methods[0], methods[1], SellAsync);
    }

    [Fact]
    public async Task A_business_with_a_NIPT_paying_on_account_gets_an_e_invoice_refused_while_e_invoicing_is_off_and_confirmed_only_with_its_EIC()
    {
        var ct = TestContext.Current.CancellationToken;
        var withEic = false;
        var s = await ShopAsync(_ => (HttpStatusCode.OK, withEic ? """{"iic":"IIC-E","fic":"FIC-E","eic":"EIC-7"}""" : """{"iic":"IIC-E","fic":"FIC-E"}"""), ct);
        await using var db = s.Db;
        var invoice = await s.SellAsync(s.OnAccount, [100m], ct);

        var refused = (await s.Fiscal.ReportPostedAsync([invoice.Id!.Value], ct)).Should().ContainSingle().Subject;
        (refused.Status, refused.Operation).Should().Be(("Refused", "Invoice"));
        refused.Errors.Should().Contain("e-invoicing is not enabled");
        s.EasyPos.Calls.Should().BeEmpty("nothing is declared until it can be an e-invoice");

        // E-invoicing switched on; Send again builds it now: an e-invoice of process P1 to the buyer's NUIS, paid on account with the bank details.
        s.Provider.EInvoicing = true;
        await db.SaveChangesAsync(ct);
        var waiting = await s.Fiscal.SendAgainAsync(refused.Id, ct);
        (waiting.Status, waiting.Hash).Should().Be(("Declared", "IIC-E"), "the FIC alone is not enough for an e-invoice");
        waiting.Errors.Should().Contain("EIC");
        var body = (await db.Set<FiscalReceipt>().AsNoTracking().SingleAsync(r => r.Id == refused.Id, ct)).RequestBody!;
        ((bool)body["isEinvoice"]!, (string?)body["selectedProcess"], (string?)body["buyer"]!["buyerIDType"], (string?)body["buyer"]!["buyerIDNum"])
            .Should().Be((true, "P1", "NUIS", "L12345678A"));
        ((string?)body["payment"]![0]!["type"], (string?)body["payment"]![0]!["details"]![0]!["idNumber"]).Should().Be(("ACCOUNT", "AL35202111090000000001234567"));
        ((decimal)body["payment"]![0]!["amount"]!).Should().Be(120m, "100 and 20 % VAT");

        withEic = true;
        var confirmed = await s.Fiscal.SendAgainAsync(refused.Id, ct);
        (confirmed.Status, confirmed.Eic, confirmed.AuthorityCode).Should().Be(("Confirmed", "EIC-7", "FIC-E"));
        s.EasyPos.Calls.Select(c => c.Path).Should().Equal("/api/invoice/register", "/api/invoice/register");
    }

    [Fact]
    public async Task A_whole_reversal_cancels_the_confirmed_bill_and_a_partial_one_corrects_it_and_the_original_shows_which()
    {
        var ct = TestContext.Current.CancellationToken;
        var issued = 0;
        var s = await ShopAsync(r => r.RequestUri!.AbsolutePath.EndsWith("/cancel", StringComparison.Ordinal)
            ? (HttpStatusCode.OK, """{"iic":"IIC-C","fic":"FIC-C"}""")
            : (HttpStatusCode.OK, $$"""{"iic":"IIC-{{++issued}}","fic":"FIC-{{issued}}"}"""), ct);
        await using var db = s.Db;

        // Paid in cash, so not an e-invoice: confirmed with its FIC.
        var bill = await s.SellAsync(s.Cash, [50m], ct);
        var original = (await s.Fiscal.ReportPostedAsync([bill.Id!.Value], ct)).Should().ContainSingle().Subject;
        (original.Status, original.Hash).Should().Be(("Confirmed", "IIC-1"));

        // Reversed whole: a cancellation pointing at the bill's IIC; the bill then shows Cancelled, by it.
        var reversal = await s.Documents.ReverseAsync(bill.Id!.Value, null, new DateOnly(2026, 12, 2), ct);
        var cancellation = (await s.Fiscal.ReportPostedAsync([reversal.Id!.Value], ct)).Should().ContainSingle().Subject;
        (cancellation.Operation, cancellation.Status).Should().Be(("Cancellation", "Confirmed"));
        s.EasyPos.Calls.Last().Path.Should().Be("/api/invoice/cancel");
        var cancelBody = (await db.Set<FiscalReceipt>().AsNoTracking().SingleAsync(r => r.Id == cancellation.Id, ct)).RequestBody!;
        ((string?)cancelBody["correctiveInvoice"]!["iicRef"]).Should().Be("IIC-1");
        var cancelled = await db.Set<FiscalReceipt>().AsNoTracking().SingleAsync(r => r.Id == original.Id, ct);
        (cancelled.Status, cancelled.CancelledByReceiptId).Should().Be(("Cancelled", cancellation.Id));
        (await s.Fiscal.SendAgainAsync(original.Id, ct)).Status.Should().Be("Cancelled", "a cancelled bill is only shown, never declared again");

        // Two lines, one reversed: a correction with that line's negative units and the bill's IIC; the bill then shows Corrected.
        // A reversal carries no payment method, so the correction is paid as the Fiskalizimi screen's "unpaid" payment type (set here); without it easyPos is not asked.
        var second = await s.SellAsync(s.Cash, [30m, 20m], ct);
        var secondReceipt = (await s.Fiscal.ReportPostedAsync([second.Id!.Value], ct)).Should().ContainSingle().Subject;
        secondReceipt.Hash.Should().Be("IIC-2");
        var lines = await db.Set<Transaction>().AsNoTracking().Where(t => t.DocumentId == second.Id && t.Active && t.VatGroupId != null).OrderBy(t => t.CreatedOn)
            .Select(t => t.Id).ToListAsync(ct);
        var partial = await s.Documents.ReverseAsync(second.Id!.Value, new Dictionary<Guid, decimal> { [lines[0]] = 1, [lines[1]] = 0 }, new DateOnly(2026, 12, 2), ct);
        var correction = (await s.Fiscal.ReportPostedAsync([partial.Id!.Value], ct)).Should().ContainSingle().Subject;
        (correction.Operation, correction.Status).Should().Be(("Correction", "Confirmed"), correction.Errors);
        ((string?)(await db.Set<FiscalReceipt>().AsNoTracking().SingleAsync(r => r.Id == correction.Id, ct)).RequestBody!["payment"]![0]!["type"]).Should().Be("BANKNOTE");
        var correctionBody = (await db.Set<FiscalReceipt>().AsNoTracking().SingleAsync(r => r.Id == correction.Id, ct)).RequestBody!;
        ((string?)correctionBody["correctiveInvoice"]!["iicRef"]).Should().Be("IIC-2");
        correctionBody["articles"]!.AsArray().Select(a => ((decimal)a!["units"]!, (decimal)a["totalPrice"]!)).Should().Equal((-1m, -36m));
        correctionBody["isEinvoice"].Should().BeNull("the bill it corrects was no e-invoice");
        (await db.Set<FiscalReceipt>().AsNoTracking().SingleAsync(r => r.Id == secondReceipt.Id, ct)).Status.Should().Be("Corrected");
    }
}
