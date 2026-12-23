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

public static partial class Endpoints
{
    private static void MapConnections(WebApplication app, RouteGroupBuilder api, RouteGroupBuilder openBanking, RouteGroupBuilder cardPayments, RouteGroupBuilder walletSetup, RouteGroupBuilder einvoiceSetup, RouteGroupBuilder einvoicing, RouteGroupBuilder fiscal, RouteGroupBuilder fiskalizimi)
    {
        // What a new company of a group is started from: the activity catalogue, the countries with a pack, the pack groups. A new customer is made on the server only.
        api.MapGet("/setup/activities", () => Seed.ActivityCatalogue.All).AnyUser("the starter catalogue, the same for everyone").WithTags("setup");
        api.MapGet("/setup/countries", () => SetupService.Countries()).AnyUser("the starter catalogue, the same for everyone").WithTags("setup");
        api.MapGet("/setup/groups", () => Seed.StarterPacks.Groups.Select(g => new { name = g.Key, requires = g.Value.Requires })).AnyUser("the starter catalogue, the same for everyone").WithTags("setup");
        api.MapGet("/setup/bank-providers", () => new
        {
            kinds = Gamma.Erp.Services.Banking.BankProviders.Kinds, environments = Gamma.Erp.Services.Banking.BankProviders.Environments,
            maxAccessDays = Gamma.Erp.Services.Banking.BankProviders.MaxAccessDays,
        }).AnyUser("the list of bank adapters the server has").WithTags("setup");

        // The company's open banking provider (the founder, 2026-11-14): administrators only; the key is written, never read back.
        openBanking.MapGet("/provider", async (Gamma.Erp.Services.Banking.BankProviders s, CancellationToken ct) =>
            await s.GetAsync(ct) is { } provider ? Results.Ok(provider) : Results.NoContent());
        openBanking.MapPut("/provider", (Gamma.Erp.Services.Banking.BankProviders s, Gamma.Erp.Services.Banking.BankProviderInput input, CancellationToken ct) =>
            s.SaveAsync(input, ct));
        // The company's card gateway (JCC; the founder, 2026-11-18/19): card payments, not open banking, so its own group and screen (Card payments).
        // Administrators only; the password and callback key are written, never read back.
        cardPayments.MapGet("/provider", async (Gamma.Erp.Services.Banking.CardProviders s, CancellationToken ct) =>
            await s.GetAsync(ct) is { } card ? Results.Ok(card) : Results.NoContent());
        cardPayments.MapPut("/provider", (Gamma.Erp.Services.Banking.CardProviders s, Gamma.Erp.Services.Banking.CardProviderInput input, CancellationToken ct) =>
            s.SaveAsync(input, ct));
        cardPayments.MapDelete("/provider", async (Gamma.Erp.Services.Banking.CardProviders s, CancellationToken ct) =>
        {
            await s.SwitchOffAsync(ct);
            return Results.NoContent();
        });
        // The company's Gamma Wallet connection (plan 4.5): the retailer's access (GWINT_ token), administrators only; the token is never read back.
        walletSetup.MapGet("/provider", async (Gamma.Erp.Services.Banking.WalletProviders s, CancellationToken ct) =>
            await s.GetAsync(ct) is { } provider ? Results.Ok(provider) : Results.NoContent());
        walletSetup.MapPut("/provider", (Gamma.Erp.Services.Banking.WalletProviders s, Gamma.Erp.Services.Banking.WalletProviderInput input, CancellationToken ct) =>
            s.SaveAsync(input, ct));

        // E-invoicing through Jinius (the founder 2026-11-28): the connection is set by administrators (the secret is written, never read back); every
        // exchange is a person's press: Send / Check a posted sales invoice, list the received ones, Approve / Reject / Enter one.
        einvoiceSetup.MapGet("/provider", async (Gamma.Erp.Services.Banking.EInvoiceProviders s, CancellationToken ct) =>
            await s.GetAsync(ct) is { } provider ? Results.Ok(provider) : Results.NoContent());
        einvoiceSetup.MapPut("/provider", (Gamma.Erp.Services.Banking.EInvoiceProviders s, Gamma.Erp.Services.Banking.EInvoiceProviderInput input, CancellationToken ct) =>
            s.SaveAsync(input, ct));
        // The screen exists only in the Cypriot pack's menu and the service refuses a company of another country.
        einvoiceSetup.MapGet("/setup", (Gamma.Erp.Services.Banking.EInvoiceProviders s, string? language, CancellationToken ct) => s.SetupAsync(language ?? "en", ct));
        einvoiceSetup.MapDelete("/provider", async (Gamma.Erp.Services.Banking.EInvoiceProviders s, CancellationToken ct) =>
        {
            await s.SwitchOffAsync(ct);
            return Results.NoContent();
        });
        einvoiceSetup.MapPost("/provider/test", (Gamma.Erp.Services.Banking.EInvoiceProviders s, CancellationToken ct) => s.TestAsync(ct));
        einvoicing.MapGet("/partners/{partnerId:guid}", (Gamma.Erp.Services.Banking.EInvoiceProviders s, Guid partnerId, CancellationToken ct) => s.PartnerAsync(partnerId, ct)).RequireScreen("documents");
        einvoicing.MapGet("/documents/{documentId:guid}", (Gamma.Erp.Services.Banking.EInvoices s, Guid documentId, CancellationToken ct) =>
            s.OfDocumentAsync(documentId, ct)).RequireScreen("documents");
        einvoicing.MapPost("/documents/{documentId:guid}/send", (Gamma.Erp.Services.Banking.EInvoices s, Guid documentId, CancellationToken ct) => s.SendAsync(documentId, ct)).RequireScreen("documents");
        einvoicing.MapPost("/documents/{documentId:guid}/check", (Gamma.Erp.Services.Banking.EInvoices s, Guid documentId, CancellationToken ct) => s.CheckAsync(documentId, ct)).RequireScreen("documents");
        einvoicing.MapGet("/received", (Gamma.Erp.Services.Banking.EInvoices s, CancellationToken ct) => s.ReceivedAsync(ct)).RequireScreen("documents");
        einvoicing.MapPost("/received/{linkId:guid}/approve", (Gamma.Erp.Services.Banking.EInvoices s, Guid linkId, CancellationToken ct) => s.ApproveAsync(linkId, ct)).RequireScreen("documents");
        einvoicing.MapPost("/received/{linkId:guid}/reject", (Gamma.Erp.Services.Banking.EInvoices s, Guid linkId, Gamma.Erp.Services.Banking.EInvoiceRejectRequest body, CancellationToken ct) =>
            s.RejectAsync(linkId, body?.Reason, ct)).RequireScreen("documents");
        einvoicing.MapPost("/received/{linkId:guid}/enter", (Gamma.Erp.Services.Banking.EInvoices s, Guid linkId, CancellationToken ct) => s.EnterAsync(linkId, ct)).RequireScreen("documents");

        // The company's tax authority connection (plan 4.3c): administrators only; the certificate is written, never read back.
        fiscal.MapGet("/kinds", (Gamma.Erp.Services.Banking.FiscalProviders s) => s.Kinds());
        fiscal.MapGet("/provider", async (Gamma.Erp.Services.Banking.FiscalProviders s, CancellationToken ct) =>
            await s.GetAsync(ct) is { } provider ? Results.Ok(provider) : Results.NoContent());
        fiscal.MapPut("/provider", (Gamma.Erp.Services.Banking.FiscalProviders s, Gamma.Erp.Services.Banking.FiscalProviderInput input, CancellationToken ct) =>
            s.SaveAsync(input, ct));

        // Fiskalizimi (Albania, the founder 2026-12-19): the easyPos connection and codes, the fiscal register, supplier invoices. Administrators only; the
        // screen exists only in the Albanian pack's menu and the service refuses a company of another country.
        fiskalizimi.MapGet("/", (Gamma.Erp.Services.Fiscalisation.Fiskalizimi s, string? language, CancellationToken ct) => s.GetAsync(language ?? "en", ct));
        fiskalizimi.MapPut("/", (Gamma.Erp.Services.Fiscalisation.Fiskalizimi s, Gamma.Erp.Services.Fiscalisation.FiskalizimiInput input, CancellationToken ct) => s.SaveAsync(input, ct));
        fiskalizimi.MapDelete("/", async (Gamma.Erp.Services.Fiscalisation.Fiskalizimi s, CancellationToken ct) =>
        {
            await s.SwitchOffAsync(ct);
            return Results.NoContent();
        });
        fiskalizimi.MapGet("/operators", (Gamma.Erp.Services.Fiscalisation.Fiskalizimi s, CancellationToken ct) => s.OperatorsAsync(ct));
        fiskalizimi.MapGet("/taxpayers", (Gamma.Erp.Services.Fiscalisation.Fiskalizimi s, string term, CancellationToken ct) => s.TaxpayersAsync(term, ct));
        fiskalizimi.MapGet("/register", (Gamma.Erp.Services.Fiscalisation.Fiskalizimi s, DateOnly? from, DateOnly? to, string? status, string? operation, int? page,
            CancellationToken ct) => s.RegisterAsync(new Gamma.Erp.Services.Fiscalisation.FiskalizimiRegisterQuery(from, to, status, operation, page ?? 1), ct));
        fiskalizimi.MapGet("/not-sent", (Gamma.Erp.Services.Fiscalisation.EasyPosFiscalisation s, int? page, CancellationToken ct) => s.NotSentAsync(page ?? 1, ct));
        fiskalizimi.MapPost("/documents/{id:guid}/send", (Gamma.Erp.Services.Fiscalisation.EasyPosFiscalisation s, Guid id, CancellationToken ct) => s.SendNotSentAsync(id, ct));
        fiskalizimi.MapPost("/receipts/{id:guid}/send-again", (Gamma.Erp.Services.Fiscalisation.EasyPosFiscalisation s, Guid id, CancellationToken ct) => s.SendAgainAsync(id, ct));
        fiskalizimi.MapGet("/receipts/{id:guid}/pdf", async (Gamma.Erp.Services.Fiscalisation.SupplierInvoices s, Guid id, string? type, int? width, string? language,
            CancellationToken ct) =>
        {
            var (bytes, contentType, name) = await s.FiscalDocumentAsync(id, type ?? "A4", width, language, ct);
            return Results.File(bytes, contentType, name);
        });
        fiskalizimi.MapGet("/supplier-invoices", (Gamma.Erp.Services.Fiscalisation.SupplierInvoices s, DateOnly? from, DateOnly? to, int? page, CancellationToken ct) =>
            s.ListAsync(from, to, page ?? 1, ct));
        fiskalizimi.MapGet("/products", (Gamma.Erp.Services.Fiscalisation.SupplierInvoices s, string? term, string? language, CancellationToken ct) =>
            s.ProductsAsync(term, language ?? "en", ct));
        fiskalizimi.MapGet("/supplier-invoices/{fic}", (Gamma.Erp.Services.Fiscalisation.SupplierInvoices s, string fic, string? language, CancellationToken ct) =>
            s.InvoiceAsync(fic, language ?? "en", ct));
        fiskalizimi.MapPost("/supplier-invoices/{fic}/draft", (Gamma.Erp.Services.Fiscalisation.SupplierInvoices s, string fic,
            Gamma.Erp.Services.Fiscalisation.SupplierDraftRequest body, CancellationToken ct) => s.CreateDraftAsync(fic, body, ct));
        openBanking.MapDelete("/provider", async (Gamma.Erp.Services.Banking.BankProviders s, CancellationToken ct) =>
        {
            await s.SwitchOffAsync(ct);
            return Results.NoContent();
        });

        MapEntity<Partners.PartnerCategory, Partners.PartnerType, Partners.InterPartnerTypeCategory, Partners.PartnerTypeInfo, Partners.PartnerTypeInfoChoice,
            Partners.Partner, Partners.PartnerInfo, Partners.InterPartnerCategory, Partners.PartnerAccess>(api, "partners");
        MapEntity<Products.ProductCategory, Products.ProductType, Products.InterProductTypeCategory, Products.ProductTypeInfo, Products.ProductTypeInfoChoice,
            Products.Product, Products.ProductInfo, Products.InterProductCategory, Products.ProductAccess>(api, "products");
        MapEntity<CostCenters.CostCenterCategory, CostCenters.CostCenterType, CostCenters.InterCostCenterTypeCategory, CostCenters.CostCenterTypeInfo,
            CostCenters.CostCenterTypeInfoChoice, CostCenters.CostCenter, CostCenters.CostCenterInfo, CostCenters.InterCostCenterCategory, CostCenters.CostCenterAccess>(api, "cost-centers",
            check: db => CostCenterRules.CompanyLevel(db));
        MapEntity<Charts.ChartCategory, Charts.ChartType, Charts.InterChartTypeCategory, Charts.ChartTypeInfo, Charts.ChartTypeInfoChoice,
            Charts.Chart, Charts.ChartInfo, Charts.InterChartCategory, Charts.ChartAccess>(api, "charts");
    }
}
