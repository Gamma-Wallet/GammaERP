using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AwesomeAssertions;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Payments;
using Gamma.Erp.Models.Users;
using Gamma.Erp.Persistence;
using Gamma.Erp.Persistence.Tenancy;
using Gamma.Erp.Seed;
using Gamma.Erp.Services.Banking;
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
/// open says so.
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
}
