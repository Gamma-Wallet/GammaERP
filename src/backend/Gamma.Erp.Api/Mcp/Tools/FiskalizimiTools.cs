using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Fiscalisation;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Gamma.Erp.Api.Mcp.Tools;

/// <summary>
/// Fiskalizimi through Claude (the founder, 2026-12-19: every action of the ERP also from Claude): the company's easyPos connection and codes, the fiscal
/// register with Send again, and the supplier invoices the tax system holds, made into drafts. The same services as Currencies and payments › Fiskalizimi;
/// administrators only; only a company of a country the configuration names. The easyPos token is taken with an explicit yes and never given back.
/// </summary>
[McpServerToolType]
public sealed class FiskalizimiTools(Fiskalizimi fiskalizimi, EasyPosFiscalisation easyPos, SupplierInvoices purchases)
{
    [Administrator]
    [McpServerTool(Name = "fiskalizimi", Title = "Fiskalizimi settings (Albania)", ReadOnly = true)]
    [Description("Albania only. Reads the company's easyPos fiscalisation: whether the company may use it (its country), the connection (server Development/Production, NIPT, whether a token is set — never the token —, operator, e-invoicing, opening cash), the codes (codes.vat: VAT group id → easyPos code A/B/C/D/E/J; codes.payment: payment method id → CASH/CARD/ACCOUNT/…; codes.unit: unit id → easyPos unit; defaultUnit, unpaidPayment, operator, bank, cash.deposit/withdraw document type ids, purchase defaults) and the choices: the company's VAT groups, payment methods, units, document types (fiscalise = reported when posted), cost centres, partner types and categories, with the easyPos code lists. Administrators only.")]
    public Task<object> FiskalizimiAsync(CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            return await fiskalizimi.GetAsync(Registers.English, ct).ConfigureAwait(false);
        });

    [Administrator]
    [McpServerTool(Name = "save_fiskalizimi", Title = "Set the easyPos connection and codes", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Albania only. Sets the company's easyPos connection: what is left out keeps its saved value. The token is tested with easyPos before anything is saved, sealed by the server and never given back. The company's NIPT must be set first. codes is merged into the saved codes key by key (vat, payment, unit, defaultUnit, unpaidPayment, operator, bank, cash, purchase: each given key replaces that key whole). fiscaliseTypeIds, when given, is the full list of document types reported when posted. Read fiskalizimi first for the ids and code lists. Administrators only. Show the user every change (say only that a token is given, never repeat it back) and get an explicit yes; then confirm=true.")]
    public Task<object> SaveFiskalizimiAsync(
        [Description("True only after the user said yes.")] bool confirm,
        [Description("Optional: Development (easyPos test server, needs a test token) or Production.")] string? environment = null,
        [Description("Optional: the easyPos integration token of the company's fiscal device. Left out: the saved one is kept.")] string? token = null,
        [Description("Optional: the integration name sent to easyPos (default Gamma ERP).")] string? integrationApp = null,
        [Description("Optional: the operator code every bill goes out with (fiskalizimi_operators lists them), e.g. ab123cd456.")] string? operatorCode = null,
        [Description("Optional: true = a buyer with a NIPT paying by a non-cash method gets an e-invoice.")] bool? eInvoicing = null,
        [Description("Optional: true = easyPos reports the opening cash by itself (shifts do not report it).")] bool? autoOpeningCash = null,
        [Description("Optional: codes to merge, as a JSON object (see fiskalizimi), e.g. {\"vat\": {\"<vat group id>\": \"B\"}, \"payment\": {\"<method id>\": \"CASH\"}}.")] Dictionary<string, JsonElement>? codes = null,
        [Description("Optional: the full list of document type ids reported when posted.")] IReadOnlyList<Guid>? fiscaliseTypeIds = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the Fiskalizimi settings to change");
            var now = await fiskalizimi.GetAsync(Registers.English, ct).ConfigureAwait(false);
            if (!now.Available)
            {
                throw new McpException(now.Unavailable ?? "Fiskalizimi is not available for this company.");
            }

            var saved = now.Settings;
            var merged = saved?.Codes?.DeepClone() as JsonObject ?? [];
            foreach (var (key, value) in codes ?? [])
            {
                merged[key] = JsonNode.Parse(value.GetRawText());
            }

            if (operatorCode is not null)
            {
                merged["operator"] = string.IsNullOrWhiteSpace(operatorCode) ? null : operatorCode.Trim();
            }

            var result = await fiskalizimi.SaveAsync(new FiskalizimiInput(environment ?? saved?.Environment ?? "Development", token, integrationApp ?? saved?.IntegrationApp, merged,
                autoOpeningCash ?? saved?.AutoOpeningCash ?? false, eInvoicing ?? saved?.EInvoicing ?? false, fiscaliseTypeIds), ct).ConfigureAwait(false);
            return new { saved = result, next = "easyPos accepted the token. Posted documents of the fiscalised types are now reported." };
        });

    [Administrator]
    [McpServerTool(Name = "switch_off_fiskalizimi", Title = "Switch Fiskalizimi off", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Albania only. Switches the company's easyPos connection off: bills are no longer reported to the tax authority until it is set again. Nothing is deleted; the register stays. Administrators only. Tell the user what it means and get an explicit yes; then confirm=true.")]
    public Task<object> SwitchOffFiskalizimiAsync([Description("True only after the user said yes.")] bool confirm, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "switching Fiskalizimi off");
            await fiskalizimi.SwitchOffAsync(ct).ConfigureAwait(false);
            return new { switchedOff = true };
        });

    [Administrator]
    [McpServerTool(Name = "fiskalizimi_operators", Title = "easyPos operators", ReadOnly = true)]
    [Description("Albania only. The operators easyPos knows for the company's device (name and code), to choose the operator code for save_fiskalizimi. Needs the connection set. Administrators only.")]
    public Task<object> OperatorsAsync(CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            return await fiskalizimi.OperatorsAsync(ct).ConfigureAwait(false);
        });

    [Administrator]
    [McpServerTool(Name = "fiskalizimi_taxpayers", Title = "Find an Albanian taxpayer", ReadOnly = true)]
    [Description("Albania only. Looks a business up in the tax system by NIPT or name (3 letters at least), as easyPos answers it: to fill a client's NIPT, name and address. Needs the connection set. Administrators only.")]
    public Task<object> TaxpayersAsync([Description("The NIPT or part of the name, 3 letters at least.")] string term, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            return (object?)await fiskalizimi.TaxpayersAsync(term, ct).ConfigureAwait(false) ?? new { found = 0 };
        });

    [Administrator]
    [McpServerTool(Name = "fiscal_register", Title = "Fiscal register", ReadOnly = true)]
    [Description("Albania only. Every operation sent to easyPos, newest first, 50 a page: bills and invoices, cancellations, corrections, opening cash, deposits, withdrawals and imported supplier invoices, with status (Confirmed = fiscalised, Declared = sent without an answer, Refused, Cancelled, Corrected), the fiscal number, FIC (NIVF), IIC (NSLF), EIC, amount and errors. A row not confirmed can be sent again with fiscal_send_again. Administrators only.")]
    public Task<object> RegisterAsync(
        [Description("Optional: first day, yyyy-MM-dd.")] DateOnly? from = null,
        [Description("Optional: last day, yyyy-MM-dd.")] DateOnly? to = null,
        [Description("Optional: Confirmed, NotFiscalised (sent without an answer or refused), Refused, Cancelled or Corrected.")] string? status = null,
        [Description("Optional: Invoice, Cancellation, Correction, OpeningCash, Deposit, Withdraw or SupplierInvoice.")] string? operation = null,
        [Description("Optional: the page, from 1.")] int page = 1, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            return await fiskalizimi.RegisterAsync(new FiskalizimiRegisterQuery(from, to, status, operation, Math.Max(page, 1)), ct).ConfigureAwait(false);
        });

    [Administrator]
    [McpServerTool(Name = "fiscal_send_again", Title = "Send a fiscal receipt again", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Albania only. Sends a bill (or cancellation, correction, cash operation) that easyPos did not confirm again, with the same docId, so it can never make a second fiscal bill. Answers with the receipt: Confirmed with its codes, or still not fiscalised with easyPos's error. The receipt id comes from fiscal_register. Administrators only. Tell the user which receipt and get an explicit yes; then confirm=true.")]
    public Task<object> SendAgainAsync([Description("True only after the user said yes.")] bool confirm, [Description("The fiscal receipt's id.")] Guid receiptId,
        CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the receipt to send again");
            return await easyPos.SendAgainAsync(receiptId, ct).ConfigureAwait(false);
        });

    [Administrator]
    [McpServerTool(Name = "fiscal_not_sent", Title = "Posted bills never sent to the tax system", ReadOnly = true)]
    [Description("Albania only. The company's posted documents that should have gone to easyPos and have no fiscal receipt at all (the server stopped between posting and sending): bills of a type marked Fiscalise, cash moves named in the Fiskalizimi codes, reversals of a bill that has its receipt. Posted since the connection was first set, older than two minutes. Each row: id, number, posting date, client or supplier, total. Send one with fiscal_send_not_sent. Administrators only.")]
    public Task<object> NotSentAsync([Description("Optional: the page, from 1.")] int page = 1, CancellationToken ct = default) =>
        Erp.Run<object>(async () => await easyPos.NotSentAsync(Math.Max(page, 1), ct).ConfigureAwait(false));

    [Administrator]
    [McpServerTool(Name = "fiscal_send_not_sent", Title = "Send a posted bill to the tax system", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Albania only. Sends a document listed by fiscal_not_sent to easyPos now, as its posting would have, with the document's id as docId so it can never make a second fiscal bill. Answers with the new receipt: Confirmed with its codes, or not fiscalised with easyPos's error (then fiscal_send_again). If it was sent meanwhile, shows that receipt. Administrators only. Tell the user which document and get an explicit yes; then confirm=true.")]
    public Task<object> SendNotSentAsync([Description("True only after the user said yes.")] bool confirm, [Description("The document's id, from fiscal_not_sent.")] Guid documentId,
        CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the document to send to the tax system");
            return await easyPos.SendNotSentAsync(documentId, ct).ConfigureAwait(false);
        });

    [Administrator]
    [McpServerTool(Name = "supplier_invoices", Title = "Supplier invoices from the tax system", ReadOnly = true)]
    [Description("Albania only. The invoices other businesses issued to the company, as the tax system holds them. action list (default): a period's invoices (supplier, NIPT, number, total, VAT, e-invoice or credit note, and the ERP document when already brought in). action open: one invoice by its FIC with its lines, the supplier found by NIPT (or that it will be created), and the product each line is paired with (remembered from earlier invoices). action products: the company's products whose name or code holds term, to pair lines. Then make_supplier_invoice_draft. Administrators only.")]
    public Task<object> SupplierInvoicesAsync(
        [Description("list (default), open or products.")] string action = "list",
        [Description("list: optional first day, yyyy-MM-dd (default the month's first).")] DateOnly? from = null,
        [Description("list: optional last day, yyyy-MM-dd (default today).")] DateOnly? to = null,
        [Description("list: optional page, from 1.")] int page = 1,
        [Description("open: the invoice's FIC (NIVF).")] string? fic = null,
        [Description("products: part of the product's name or code.")] string? term = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            return action.Trim().ToLowerInvariant() switch
            {
                "open" => await purchases.InvoiceAsync(fic ?? throw new McpException("Give the invoice's fic."), Registers.English, ct).ConfigureAwait(false),
                "products" => await purchases.ProductsAsync(term, Registers.English, ct).ConfigureAwait(false),
                "list" => await purchases.ListAsync(from, to, Math.Max(page, 1), ct).ConfigureAwait(false),
                _ => throw new McpException("action is list, open or products."),
            };
        });

    [Administrator]
    [McpServerTool(Name = "make_supplier_invoice_draft", Title = "Make a supplier invoice a draft", ReadOnly = false, Destructive = false)]
    [Description("Albania only. Makes a supplier invoice from the tax system a DRAFT purchase document (a supplier credit note for a corrective invoice) of the type set on Fiskalizimi: never posted, a person checks and posts it. An unknown supplier is created from the invoice (NIPT, address, city) with the type and category set on Fiskalizimi. Every line must be paired with a product: give the pairings for lines supplier_invoices open shows without one; they are remembered for the supplier's item. Administrators only. Show the user the supplier, the lines and their products and get an explicit yes; then confirm=true.")]
    public Task<object> MakeSupplierInvoiceDraftAsync(
        [Description("True only after the user said yes.")] bool confirm,
        [Description("The invoice's FIC (NIVF).")] string fic,
        [Description("Optional: line index → product id, for the lines not paired yet.")] Dictionary<int, Guid>? pairings = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the supplier invoice to bring in as a draft");
            var draft = await purchases.CreateDraftAsync(fic, new SupplierDraftRequest([.. (pairings ?? []).Select(p => new SupplierLineChoice(p.Key, p.Value))]), ct)
                .ConfigureAwait(false);
            return new { draft.Id, draft.Code, posted = false, next = "A draft: check it (get_document) and post it (post_document) when it is right." };
        });
}
