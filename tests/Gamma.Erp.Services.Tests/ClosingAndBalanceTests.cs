using AwesomeAssertions;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Charts;
using Gamma.Erp.Models.CostCenters;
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
using Gamma.Erp.Services.Currencies;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Reports;
using Microsoft.EntityFrameworkCore;
using Testcontainers.PostgreSql;
using Xunit;

namespace Gamma.Erp.Services.Tests;

/// <summary>
/// Year closing (a lock, refused while a draft is left), the revaluation of open invoices in another currency, and the engine's promise that every
/// posted document balances (audit 2026-12-22, item 28): on a shop of the Albanian pack selling through account lines (705, VAT 20 %).
/// </summary>
public sealed class ClosingAndBalanceTests : IAsyncLifetime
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

    /// <summary>A shop of its own (each test has its own tenant), signed in as its administrator, with a client and what a sale needs.</summary>
    private sealed record Shop(ErpDbContext Db, RequestContext Request, Visibility Visibility, DocumentService Documents, CurrencyService Currencies,
        Func<DateOnly, decimal, Guid?, CancellationToken, Task<DocumentDto>> Draft)
    {
        public async Task<DocumentDto> SellAsync(DateOnly date, decimal price, CancellationToken ct, Guid? currency = null) =>
            await Documents.PostAsync((await Draft(date, price, currency, ct)).Id!.Value, ct);
    }

    private async Task<Shop> ShopAsync(CancellationToken ct)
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
        var client = new Partner { TypeId = (await context.Set<PartnerType>().SingleAsync(t => t.Code == "LTD", ct)).Id, Code = "C1", Name = TranslatedText.English("Client"),
            TenantId = tenantId, OwnerId = company.Corporate };
        context.Add(client);
        // In Clients, as every client is: the pack's revaluation lines take partners by category.
        context.Add(new InterPartnerCategory { ElementId = client.Id, CategoryId = (await context.Set<PartnerCategory>().SingleAsync(c => c.Code == "CLIENTS", ct)).Id,
            TenantId = tenantId, OwnerId = company.Corporate });
        await context.SaveChangesAsync(ct);
        var warehouse = await context.Set<CostCenter>().SingleAsync(c => c.Code == "WH", ct);
        var income = await context.Set<Chart>().SingleAsync(c => c.Code == "705", ct);
        var lineType = (await context.Set<TransactionType>().SingleAsync(t => t.Code == "ACCOUNT", ct)).Id;
        var vat20 = (await context.Set<VatGroup>().SingleAsync(v => v.Rate == 20, ct)).Id;
        var sales = await context.Set<DocumentCategory>().SingleAsync(c => c.Code == "SALES", ct);
        var inSales = context.Set<InterDocumentTypeCategory>().Where(l => l.CategoryId == sales.Id).Select(l => l.TypeId);
        var sale = await context.Set<DocumentType>().SingleAsync(t => t.Code == "FSHM" && inSales.Contains(t.Id), ct);
        Task<DocumentDto> Draft(DateOnly date, decimal price, Guid? currency, CancellationToken token) => documents.SaveAsync(new DocumentDto
        {
            TypeId = sale.Id, CategoryIds = [sales.Id], DocumentDate = date, PostingDate = date, FromId = warehouse.Id, FromName = "Magazina", ToId = client.Id, ToName = "Client",
            Transactions = [new TransactionDto { TypeId = lineType, ElementId = income.Id, ElementTypeId = income.TypeId, ElementName = "Goods", Price = price, VatGroupId = vat20,
                CurrencyId = currency }],
        }, token);
        return new Shop(context, request, visibility, documents, new CurrencyService(context, request, visibility), Draft);
    }

    [Fact]
    public async Task A_year_closes_only_without_drafts_and_with_its_books_agreeing_and_nothing_is_posted_into_it_afterwards()
    {
        var ct = TestContext.Current.CancellationToken;
        var shop = await ShopAsync(ct);
        await using var db = shop.Db;
        var closing = new YearClosing(db, shop.Request, shop.Visibility, new ReportService(db, shop.Visibility));
        var midYear = new DateOnly(2026, 6, 1);

        await shop.SellAsync(new DateOnly(2026, 3, 10), 100, ct);
        var draft = await shop.Draft(new DateOnly(2026, 11, 5), 50, null, ct);
        var year = await closing.CheckAsync(midYear, ct);
        (year.From, year.To, year.Drafts, year.Closed, year.CanClose).Should().Be((new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), 1, false, false));
        year.Debit.Should().Be(year.Credit, "every posted document balances");

        var withDraft = async () => await closing.CloseAsync(midYear, ct);
        (await withDraft.Should().ThrowAsync<ValidationException>()).Which.Message.Should().Contain(ErrorCodes.PeriodClosedError).And.Contain("not posted yet");
        (await closing.CheckAsync(midYear, ct)).Closed.Should().BeFalse("a refused close locks nothing");

        // The draft posted: the year closes; it writes nothing to the books, it only locks them.
        var entriesBefore = await db.Set<ChartValue>().CountAsync(ct);
        await shop.Documents.PostAsync(draft.Id!.Value, ct);
        var closed = await closing.CloseAsync(midYear, ct);
        (closed.Closed, closed.ClosedUntil).Should().Be((true, new DateOnly(2026, 12, 31)));
        (await db.Set<ChartValue>().CountAsync(ct)).Should().Be(entriesBefore + (await db.Set<ChartValue>().CountAsync(v => v.DocumentId == draft.Id, ct)),
            "closing adds no entry of its own");
        (await closing.CloseAsync(midYear, ct)).Should().Be(closed, "closing again changes nothing");

        // Nothing is posted into the closed year, not even a reversal; the next year is open.
        var intoClosed = async () => await shop.SellAsync(new DateOnly(2026, 12, 20), 10, ct);
        (await intoClosed.Should().ThrowAsync<ValidationException>()).Which.Message.Should().Contain(ErrorCodes.PeriodClosedError);
        var reversedIntoClosed = async () => await shop.Documents.ReverseAsync(draft.Id!.Value, null, new DateOnly(2026, 12, 20), ct);
        await reversedIntoClosed.Should().ThrowAsync<ValidationException>();
        (await shop.SellAsync(new DateOnly(2027, 1, 4), 10, ct)).Posted.Should().BeTrue();
        (await shop.Documents.ReverseAsync(draft.Id!.Value, null, new DateOnly(2027, 1, 5), ct)).Posted.Should().BeTrue("the correction lands in the open year");
    }

    [Fact]
    public async Task An_open_invoice_in_euro_is_revalued_at_the_days_rate_and_the_revaluation_posts_balanced_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var shop = await ShopAsync(ct);
        await using var db = shop.Db;
        var euro = (await shop.Currencies.CurrenciesAsync("en", ct)).Single(c => c.Code == "EUR").Id;
        await shop.Currencies.SetRateAsync(new SetRateRequest(euro, new DateOnly(2026, 10, 1), 100), ct);
        var invoice = await shop.SellAsync(new DateOnly(2026, 10, 20), 10, ct, euro);
        var revaluation = new CurrencyRevaluation(db, shop.Visibility, new OpenItems(db, shop.Visibility), shop.Documents);

        // At the invoice's own rate nothing changes in value.
        (await revaluation.PreviewAsync(new DateOnly(2026, 10, 31), ct)).Rows.Where(r => r.DocumentId == invoice.Id).Should()
            .AllSatisfy(r => (r.Difference ?? 0).Should().Be(0));

        // 12 EUR open (10 + 20 % VAT): carried at 100 = 1,200; at 110 worth 1,320, a gain of 120 on a receivable.
        await shop.Currencies.SetRateAsync(new SetRateRequest(euro, new DateOnly(2026, 12, 31), 110), ct);
        var preview = await revaluation.PreviewAsync(new DateOnly(2026, 12, 31), ct);
        preview.DocumentTypeId.Should().NotBeNull("the Albanian pack has a revaluation document type");
        var row = preview.Rows.Should().ContainSingle(r => r.DocumentId == invoice.Id).Which;
        (row.Receivable, row.CurrencyCode, row.OpenInCurrency, row.Rate, row.Carried, row.Revalued, row.Difference)
            .Should().Be((true, "EUR", 12m, 110m, 1200m, 1320m, 120m));

        var draft = await revaluation.MakeDraftAsync(new DateOnly(2026, 12, 31), ct);
        draft.Lines.Should().Be(1);
        // The draft is a sheet: its entries are booked on the journals under it.
        var sheetAndJournals = await db.Set<Gamma.Erp.Models.Documents.Document>().Where(d => d.Id == draft.Id || d.IdSup == draft.Id).Select(d => (Guid?)d.Id).ToListAsync(ct);
        (await db.Set<ChartValue>().CountAsync(v => sheetAndJournals.Contains(v.DocumentId), ct)).Should().Be(0, "the draft is not posted by itself");
        await shop.Documents.PostAsync(draft.Id, ct);
        var entries = await db.Set<ChartValue>().Where(v => sheetAndJournals.Contains(v.DocumentId)).ToListAsync(ct);
        entries.Should().NotBeEmpty();
        entries.Sum(e => e.Debit ?? 0).Should().Be(entries.Sum(e => e.Credit ?? 0)).And.Be(120m);

        // Revalued once: the same day finds nothing left to change.
        (await revaluation.PreviewAsync(new DateOnly(2026, 12, 31), ct)).Rows.Where(r => r.DocumentId == invoice.Id).Should()
            .AllSatisfy(r => (r.Difference ?? 0).Should().Be(0));
    }

    [Fact]
    public async Task Every_posted_document_balances_in_the_company_currency_whatever_its_amounts_currency_and_reversals()
    {
        var ct = TestContext.Current.CancellationToken;
        var shop = await ShopAsync(ct);
        await using var db = shop.Db;
        var euro = (await shop.Currencies.CurrenciesAsync("en", ct)).Single(c => c.Code == "EUR").Id;
        await shop.Currencies.SetRateAsync(new SetRateRequest(euro, new DateOnly(2026, 1, 1), 103.37m), ct);

        // Amounts that round: odd cents, thirds, large and tiny values, some in euro; a seeded random so a failure repeats.
        var random = new Random(20261222);
        var posted = new List<Guid>();
        for (var i = 0; i < 40; i++)
        {
            var price = Math.Round((decimal)random.NextDouble() * (i % 5 == 0 ? 100_000 : 100), 2) + 0.01m;
            var day = new DateOnly(2026, 1 + (i % 12), 1 + (i % 27));
            posted.Add((await shop.SellAsync(day, price, ct, i % 3 == 0 ? euro : null)).Id!.Value);
        }

        foreach (var original in posted.Where((_, i) => i % 4 == 0).ToList())
        {
            posted.Add((await shop.Documents.ReverseAsync(original, null, new DateOnly(2026, 12, 31), ct)).Id!.Value);
        }

        var entries = await db.Set<ChartValue>().Where(v => v.DocumentId != null && posted.Contains(v.DocumentId.Value)).ToListAsync(ct);
        foreach (var document in posted)
        {
            var own = entries.Where(e => e.DocumentId == document).ToList();
            own.Should().NotBeEmpty($"document {document} was posted");
            own.Sum(e => e.Debit ?? 0).Should().Be(own.Sum(e => e.Credit ?? 0), $"document {document} balances");
            own.Should().AllSatisfy(e => ((e.Debit ?? 0) == 0 || (e.Credit ?? 0) == 0).Should().BeTrue("an entry is a debit or a credit, not both (the other side is 0)"));
        }

        // A reversal mirrors its original: together they leave every account where it was.
        var reversed = posted.Where((_, i) => i < 40 && i % 4 == 0).ToHashSet();
        var reversals = posted.Skip(40).ToHashSet();
        foreach (var account in entries.Where(e => reversed.Contains(e.DocumentId!.Value) || reversals.Contains(e.DocumentId!.Value)).GroupBy(e => e.ChartId))
        {
            account.Sum(e => (e.Debit ?? 0) - (e.Credit ?? 0)).Should().Be(0, $"account {account.Key} is back where it was");
        }
    }
}
