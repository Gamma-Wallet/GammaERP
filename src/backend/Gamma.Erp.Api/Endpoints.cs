using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Base.Dto;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Api.Setup;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Depreciation;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Partners;
using Gamma.Erp.Services.Posting;
using Charts = Gamma.Erp.Models.Charts;
using CostCenters = Gamma.Erp.Models.CostCenters;
using Documents = Gamma.Erp.Models.Documents;
using Employees = Gamma.Erp.Models.Employees;
using Opportunities = Gamma.Erp.Models.Opportunities;
using Partners = Gamma.Erp.Models.Partners;
using Products = Gamma.Erp.Models.Products;
using Transactions = Gamma.Erp.Models.Transactions;
using Units = Gamma.Erp.Models.Units;
using Users = Gamma.Erp.Models.Users;

namespace Gamma.Erp.Api;

/// <summary>REST /api/v1 over the services. Every route needs a signed-in user; the services apply the node, the rights and the rules.</summary>
public static partial class Endpoints
{
    public sealed record ReverseRequest(DateOnly PostingDate, Dictionary<Guid, decimal>? Quantities, Dictionary<Guid, IReadOnlyList<string>>? Serials = null);

    public sealed record JournalRequest(DateOnly Date, Guid DocumentTypeId, Guid CategoryId);

    public sealed record ContractPlanRequest(int? EveryMonths, DateOnly? NextDate);

    public sealed record OpportunityMove(Guid StageId, string? LostReason);

    public static void MapApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var api = app.MapGroup("/api/v1").RequireAuthorization();
        // Fiskalizimi: what a request posted is reported before its answer is written.
        api.AddEndpointFilter(FiscalFlush.FilterAsync);


        // The route groups, then each area (one file each: Endpoints.<area>.cs).
        var openBanking = api.MapGroup("/open-banking").WithTags("open banking").RequireAdministrator();
        var cardPayments = api.MapGroup("/card-payments").WithTags("card payments").RequireAdministrator();
        var walletSetup = api.MapGroup("/gamma-wallet").WithTags("gamma wallet").RequireAdministrator();
        var einvoiceSetup = api.MapGroup("/einvoicing").WithTags("e-invoicing").RequireAdministrator();
        var einvoicing = api.MapGroup("/einvoicing").WithTags("e-invoicing");
        var fiscal = api.MapGroup("/fiscal").WithTags("fiscal").RequireAdministrator();
        var fiskalizimi = api.MapGroup("/fiskalizimi").WithTags("fiskalizimi").RequireAdministrator();
        var documents = api.MapGroup("/documents").WithTags("documents");
        var skins = api.MapGroup("/skins").WithTags("skins");
        var reports = api.MapGroup("/reports").WithTags("reports");
        var packUpdates = api.MapGroup("/pack-updates").WithTags("configuration").RequireAdministrator();
        var config = api.MapGroup("/config").WithTags("configuration");
        var pipeline = api.MapGroup("/opportunities").WithTags("opportunities");
        var repairs = api.MapGroup("/repairs").WithTags("documents").RequireScreen("repairs");
        var connections = api.MapGroup("/bank-connections").WithTags("open banking").RequireScreen("bank-statements");
        var statements = api.MapGroup("/bank-statements").WithTags("documents").RequireScreen("bank-statements");
        var billing = api.MapGroup("/contract-billing").WithTags("documents");
        var migration = api.MapGroup("/migration").WithTags("migration");
        var audit = api.MapGroup("/audit").WithTags("audit");
        var lots = api.MapGroup("/lots").WithTags("serials");
        var serials = api.MapGroup("/serials").WithTags("serials");
        var pos = api.MapGroup("/pos").WithTags("pos").RequireScreen("pos");
        var producing = api.MapGroup("/production-display").WithTags("pos").RequireScreen("production-display");
        var posSetup = api.MapGroup("/pos").WithTags("pos");
        var stock = api.MapGroup("/stock").WithTags("stock").RequireScreen("stock-convert");
        var production = api.MapGroup("/production").WithTags("production").RequireScreen("production");
        var files = api.MapGroup("/files").WithTags("files").RequireScreen("files");
        var depreciation = api.MapGroup("/depreciation").WithTags("depreciation");

        MapCallbacks(app, api);
        MapConnections(app, api, openBanking, cardPayments, walletSetup, einvoiceSetup, einvoicing, fiscal, fiskalizimi);
        MapChartsMenuDocuments(app, api, documents);
        MapAccountAndSkins(app, api, skins);
        MapReports(app, api, reports);
        MapConfigurationAndRights(app, api, documents, packUpdates, config);
        MapCrmAndRepairs(app, api, pipeline, repairs);
        MapBanking(app, api, connections, statements);
        MapApprovalsBillingClosing(app, api, reports, billing, migration, audit, lots, serials);
        MapExports(app, api, documents, reports);
        MapPointOfSale(app, api, pos, producing, posSetup);
        MapStockAndProduction(app, api, pos, stock, production);
        MapCurrenciesAndPayments(app, api);
        MapPayroll(api);
        MapFilesDepreciationPartners(app, api, files, depreciation);
    }

    /// <summary>One entity's routes (its nine tables) through the generic entity service.</summary>
    /// <summary>The day a document is done again for, and whether to post it.</summary>
    private sealed record RepeatRequest(DateOnly Date, bool Post = false);

    /// <summary>The query string of a document list.</summary>
    private sealed record DocumentListParameters(Guid Category, Guid? Type, string? Search, string? Code, string? From, string? To, string? ExternalNumber, bool? Posted,
        DateOnly? PostedFrom, DateOnly? PostedTo, DateOnly? DatedFrom, DateOnly? DatedTo, Guid? CreatedBy, DateTimeOffset? CreatedFrom, DateTimeOffset? CreatedTo,
        decimal? TotalFrom, decimal? TotalTo, string? Sort, bool? Descending, int? Page, int? PageSize)
    {
        public DocumentQuery Query() => new(Category, Type, Search, Code, From, To, ExternalNumber, Posted, PostedFrom, PostedTo, DatedFrom, DatedTo, CreatedBy, CreatedFrom,
            CreatedTo, TotalFrom, TotalTo, Sort, Descending ?? false, Page ?? 1, PageSize ?? 50);
    }

    /// <summary>A row of the VAT return sheet: output or input, the VAT group, its rate, base and VAT.</summary>
    private sealed record VatReturnRow(string Side, string? VatGroup, decimal? Rate, decimal Base, decimal Vat);

    private static IResult Xlsx<T>(IEnumerable<T> rows, string name) =>
        Results.File(Gamma.Erp.Services.Printing.ExcelExport.Write(rows, name), Gamma.Erp.Services.Printing.ExcelExport.ContentType, $"{name}.xlsx");

    private static IResult Pdf(Gamma.Erp.Services.Printing.PdfFile pdf) => Results.File(pdf.Content, "application/pdf", pdf.FileName);

    private static void MapEntity<TCategory, TType, TTypeCategory, TTypeInfo, TChoice, TElement, TInfo, TElementCategory, TAccess>(RouteGroupBuilder api, string name,
        bool elements = true, Func<ErpDbContext, Func<ElementDto, CancellationToken, Task>>? check = null)
        where TCategory : Category, new()
        where TType : ElementType, new()
        where TTypeCategory : InterTypeCategory, new()
        where TTypeInfo : TypeInfo, new()
        where TChoice : TypeInfoChoice, new()
        where TElement : Element, new()
        where TInfo : ElementInfo, new()
        where TElementCategory : InterElementCategory, new()
        where TAccess : ElementAccess, new()
    {
        EntityService<TCategory, TType, TTypeCategory, TTypeInfo, TChoice, TElement, TInfo, TElementCategory, TAccess> Service(HttpContext http)
        {
            var db = http.RequestServices.GetRequiredService<ErpDbContext>();
            return new(db, http.RequestServices.GetRequiredService<RequestContext>(), http.RequestServices.GetRequiredService<Visibility>()) { Check = check?.Invoke(db) };
        }

        var group = api.MapGroup($"/{name}").WithTags(name);
        // Types and categories are changed from the register's Set up screen (transaction types from their own register); reading them stays open to the screens that use them.
        string[] setup = name == "transactions" ? ["entities"] : ["setup"];
        group.MapGet("/categories", (HttpContext http, CancellationToken ct) => Service(http).CategoriesAsync(ct)).ServiceChecks("EntityService: the register's read and write rights per category (Rights › Registers)");
        group.MapPost("/categories", (HttpContext http, CategoryDto dto, CancellationToken ct) => Service(http).SaveCategoryAsync(dto, ct)).RequireScreenWith(setup, [name]);
        group.MapGet("/types", (HttpContext http, CancellationToken ct) => Service(http).TypesAsync(ct)).ServiceChecks("EntityService: the register's read and write rights per category (Rights › Registers)");
        group.MapPost("/types", (HttpContext http, ElementTypeDto dto, CancellationToken ct) => Service(http).SaveTypeAsync(dto, ct)).RequireScreenWith(setup, [name]);
        group.MapPost("/types/{id:guid}/properties/copy", (HttpContext http, Guid id, CopyPropertiesRequest body, CancellationToken ct) =>
            Service(http).CopyPropertiesAsync(id, body.FromTypeId, body.PropertyIds, ct)).RequireScreenWith(setup, [name]);
        if (!elements)
        {
            return;
        }

        // ?within= a node above the request's (a till's shop) also lists what is owned there: see Visibility.NodesWithinAsync.
        LookupEndpoints.Register<TElement>((http, category, type, search, language, page, pageSize, ct) =>
            Service(http).LookupAsync(category, type, search, language, page, pageSize, ct,
                Guid.TryParse(http.Request.Query["within"], out var within) ? within : null));

        group.MapGet("/", (HttpContext http, Guid category, Guid? type, string? search, int? page, int? pageSize, CancellationToken ct) =>
            Service(http).ElementsAsync(category, type, search, page ?? 1, pageSize ?? 50, ct)).ServiceChecks("EntityService: the register's read and write rights per category (Rights › Registers)");
        group.MapGet("/without-category", (HttpContext http, CancellationToken ct) => Service(http).WithoutCategoryAsync(ct)).ServiceChecks("EntityService: the register's read and write rights per category (Rights › Registers)");
        group.MapGet("/{id:guid}", async (HttpContext http, Guid id, CancellationToken ct) => await Service(http).ElementAsync(id, ct) is { } e ? Results.Ok(e) : Results.NotFound()).ServiceChecks("EntityService: the register's read and write rights per category (Rights › Registers)");
        group.MapPost("/", (HttpContext http, ElementDto dto, CancellationToken ct) => Service(http).SaveElementAsync(dto, ct)).ServiceChecks("EntityService: the register's read and write rights per category (Rights › Registers)");
        group.MapDelete("/{id:guid}", async (HttpContext http, Guid id, CancellationToken ct) => { await Service(http).DeleteElementAsync(id, ct); return Results.NoContent(); }).ServiceChecks("EntityService: the register's read and write rights per category (Rights › Registers)");
        group.MapGet("/{id:guid}/history", (HttpContext http, Guid id, CancellationToken ct) => Service(http).HistoryAsync(id, ct)).ServiceChecks("EntityService: the register's read and write rights per category (Rights › Registers)");
    }

    /// <summary>The person in front of the screen, sent with a read of the bank.</summary>
    private static Gamma.Erp.Services.Banking.PsuPresence Psu(HttpContext http) =>
        new(http.Connection.RemoteIpAddress?.ToString(), http.Request.Headers.UserAgent.ToString() is { Length: > 0 } agent ? agent : null);

    /// <summary>
    /// Pays bills with the bank line the cashier chose: checked before anything is posted (one client, so one receipt; the line's amount is the amount
    /// due; the line not held yet), then the till's usual payment into the bank, then the line kept on the bank's statement, matched to the receipt.
    /// </summary>
    internal static async Task<IReadOnlyList<Gamma.Erp.Models.Documents.Dto.DocumentDto>> PayByBankAsync(Gamma.Erp.Services.Pos.PosService pos, Gamma.Erp.Services.Banking.PosBankPayments bank,
        Gamma.Erp.Services.Banking.FiscalReceipts fiscal, Gamma.Erp.Services.Banking.GammaWalletBills wallet, Gamma.Erp.Services.Banking.PayByBankRequest request, CancellationToken ct)
    {
        var pay = request.Pay;
        if (pay.PointOfSaleId is not { } place || pay.PaymentMethodId is not { } method)
        {
            throw Gamma.Erp.Services.ValidationException.For("paymentMethodId", "Paying by a bank line needs the point of sale and the payment method.");
        }

        var open = await pos.UnpaidAsync(pay.BillTypeId, null, pay.TableId, ct);
        var chosen = pay.All || pay.TableId is not null ? open : [.. open.Where(b => pay.BillIds?.Contains(b.Id) == true)];
        if (chosen.Count == 0 || chosen.Select(b => b.ClientId).Distinct().Count() != 1)
        {
            throw Gamma.Erp.Services.ValidationException.For("billIds", "One bank payment pays the open bills of one client.");
        }

        var (bankId, _, _) = await bank.BankAsync(place, method, ct);
        // A part of one bill (split bills) is what the bank line must bring; PayAsync checks the point of sale allows it.
        var due = pay.Amount ?? chosen.Sum(b => b.Open);
        await bank.CheckLineAsync(bankId, request.BankLine, due, ct);
        var paid = await pos.PayAsync(pay, ct);
        var lineId = await bank.KeepAsync(bankId, request.BankLine, paid[0].Id!.Value, ct);

        // Confirmation 2 (plan 4.3c): the bills are declared to the tax authority now that the payment is confirmed. A refusal or no answer never undoes
        // the payment: the receipt shows Send again at the till.
        await fiscal.DeclareAsync([.. chosen.Select(b => b.Id)], place, method, lineId, request.BankLine.ExternalId, ct);

        // Then Gamma Wallet (plan 4.5): the payment's bill is sent once the gate allows (held while the tax authority has not confirmed). The reference
        // and total are what the payment link showed, so a customer who paid through it in Gamma Wallet is matched.
        var reference = string.Join(' ', chosen.Select(b => b.Code).Where(c => !string.IsNullOrEmpty(c)));
        await wallet.AfterPaidAsync(paid[0].Id!.Value, [.. chosen.Select(b => b.Id)], method, reference.Length > 140 ? reference[..140] : reference,
            decimal.Round(due, 2, MidpointRounding.AwayFromZero), ct, request.Open);
        return paid;
    }
}

/// <summary>A card refund at the till: the payment link's token and the amount to give back.</summary>
public sealed record CardRefundRequest(string PayToken, decimal Amount);
