using Gamma.Erp.Models.Base;
using System.Globalization;
using System.Text.Json.Nodes;
using Gamma.Erp.Models.Base.Dto;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Documents.Dto;
using Gamma.Erp.Models.Partners;
using Gamma.Erp.Models.Payments;
using Gamma.Erp.Models.Products;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Models.Transactions.Dto;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Banking;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Fiscalisation;

/// <summary>A supplier invoice the tax system holds for the company (it is the buyer), and whether it is already in the ERP.</summary>
public sealed record SupplierInvoiceRow(string Fic, string? Number, string? IssuedOn, string? SupplierNipt, string? SupplierName, decimal Total, decimal Vat, string? TypeOfInvoice,
    bool IsEinvoice, string? Eic, bool IsCorrective, Guid? ImportedDocumentId, string? ImportedCode);

/// <summary>A page of supplier invoices (the tax system gives up to 1000 a page).</summary>
public sealed record SupplierInvoicePage(IReadOnlyList<SupplierInvoiceRow> Rows, int Page, bool More);

/// <summary>A line of a supplier invoice, with the product the company pairs it with (remembered, or chosen now).</summary>
public sealed record SupplierInvoiceLine(int Index, string? Code, string Name, string? Unit, decimal Quantity, decimal UnitPriceNet, decimal VatRate, decimal TotalNet,
    decimal TotalGross, Guid? ProductId, string? ProductName, Guid? VatGroupId);

/// <summary>One supplier invoice with its lines, the supplier found by NIPT, and whether every line is paired.</summary>
public sealed record SupplierInvoiceDetail(SupplierInvoiceRow Invoice, Guid? SupplierId, string? SupplierFound, IReadOnlyList<SupplierInvoiceLine> Lines, bool Ready);

/// <summary>The product a line is paired with (remembered for the supplier's item).</summary>
public sealed record SupplierLineChoice(int Index, Guid ProductId);

/// <summary>Make the draft: the pairings chosen for lines not yet paired; an unknown supplier is created from the invoice.</summary>
public sealed record SupplierDraftRequest(IReadOnlyList<SupplierLineChoice>? Lines);

/// <summary>
/// Supplier invoices from the tax system (the founder, 2026-12-19): the invoices other businesses registered with the company's NIPT as the buyer become
/// <b>draft</b> purchase documents, which a person checks and posts; nothing is posted here. The supplier is found by its NIPT (or created from the invoice),
/// each line by the product paired once with the supplier's item; the FIC is kept, so an invoice comes in once.
/// </summary>
public sealed class SupplierInvoices(ErpDbContext db, RequestContext request, Visibility visibility, ISecretBox secrets, EasyPosClient easyPos, DocumentService documents)
{
    /// <summary>A page of the period's supplier invoices, each marked when it is already in the ERP.</summary>
    public async Task<SupplierInvoicePage> ListAsync(DateOnly? from, DateOnly? to, int page, CancellationToken ct)
    {
        var (company, provider, connection) = await ConnectionAsync(ct).ConfigureAwait(false);
        var body = new JsonObject { ["Page"] = Math.Max(1, page) };
        if (from is { } f)
        {
            body["FromDate"] = f.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        if (to is { } t)
        {
            body["ToDate"] = t.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        var answer = await easyPos.PurchasesAsync(connection, body, ct).ConfigureAwait(false);
        if (!answer.Answered || answer.Error is not null)
        {
            throw ValidationException.For("supplierInvoices", answer.Error ?? "easyPos did not answer.");
        }

        var list = (answer.Json as JsonArray ?? []).OfType<JsonObject>().ToList();
        var imported = await ImportedAsync(company, list.Select(i => (string?)i["FIC"]).OfType<string>().ToList(), ct).ConfigureAwait(false);
        _ = provider;
        return new SupplierInvoicePage([.. list.Select(i => Row(i, imported))], Math.Max(1, page), list.Count >= 1000);
    }

    /// <summary>One invoice with its lines, paired where the company already paired the supplier's item.</summary>
    /// <summary>The company's products whose code or name holds the term (up to 20): to pair a supplier's line with.</summary>
    public async Task<IReadOnlyList<FiskalizimiItem>> ProductsAsync(string? term, string language, CancellationToken ct)
    {
        var nodes = await visibility.NodesAsync(ct).ConfigureAwait(false);
        var products = await db.Set<Product>().AsNoTracking().Where(p => p.Active && p.OwnerId != null && nodes.Contains(p.OwnerId.Value)).ToListAsync(ct).ConfigureAwait(false);
        var wanted = term?.Trim() ?? "";
        return [.. products.Select(p => new FiskalizimiItem(p.Id, p.Name.In(language) ?? p.Code ?? "", p.Code))
            .Where(p => wanted.Length == 0 || p.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase) || (p.Code?.Contains(wanted, StringComparison.OrdinalIgnoreCase) ?? false))
            .OrderBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).Take(20)];
    }

    public async Task<SupplierInvoiceDetail> InvoiceAsync(string fic, string language, CancellationToken ct)
    {
        var (company, _, connection) = await ConnectionAsync(ct).ConfigureAwait(false);
        var invoice = await FetchAsync(connection, fic, ct).ConfigureAwait(false);
        var imported = await ImportedAsync(company, [fic], ct).ConfigureAwait(false);
        var supplierNipt = (string?)invoice["Seller"]?["IDNum"];
        var supplier = supplierNipt is null ? null : await SupplierAsync(supplierNipt, ct).ConfigureAwait(false);
        var lines = await LinesAsync(company, invoice, supplier?.Id, language, ct).ConfigureAwait(false);
        return new SupplierInvoiceDetail(Row(invoice, imported), supplier?.Id, supplier?.Name.In(language), lines, lines.All(l => l.ProductId is not null));
    }

    /// <summary>
    /// Makes the draft purchase (never posted): the supplier (created from the invoice when the company does not have it), the lines with the paired products,
    /// the invoice's number, date and due date; the new pairings are remembered and the FIC kept.
    /// </summary>
    public async Task<DocumentDto> CreateDraftAsync(string fic, SupplierDraftRequest body, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(body);
        var (company, provider, connection) = await ConnectionAsync(ct).ConfigureAwait(false);
        if ((await ImportedAsync(company, [fic], ct).ConfigureAwait(false)).TryGetValue(fic, out var already))
        {
            throw ValidationException.For("fic", $"{ErrorCodes.NotAllowedError}: this invoice is already in the ERP ({already.Code}).");
        }

        var invoice = await FetchAsync(connection, fic, ct).ConfigureAwait(false);
        var purchase = provider.Codes?["purchase"] as JsonObject;
        var corrective = invoice["CorrectiveInv"] is JsonObject;
        var typeId = Id(purchase?[corrective ? "creditNoteTypeId" : "documentTypeId"])
            ?? throw ValidationException.For("purchase", $"{ErrorCodes.NotConfiguredError}: choose the purchase document type on the Fiskalizimi screen (Supplier invoices).");
        var into = Id(purchase?["costCenterId"])
            ?? throw ValidationException.For("purchase", $"{ErrorCodes.NotConfiguredError}: choose where purchases go (warehouse or cost centre) on the Fiskalizimi screen.");
        var seller = invoice["Seller"] as JsonObject ?? throw ValidationException.For("fic", "The invoice has no seller.");
        var supplier = await SupplierAsync((string?)seller["IDNum"] ?? "", ct).ConfigureAwait(false)
            ?? await NewSupplierAsync(company, seller, purchase, ct).ConfigureAwait(false);

        var chosen = (body.Lines ?? []).ToDictionary(c => c.Index, c => c.ProductId);
        var items = (invoice["Items"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var transactions = new List<TransactionDto>();
        foreach (var (item, index) in items.Select((x, i) => (x, i)))
        {
            var remembered = await RememberedAsync(company, supplier.Id, item, ct).ConfigureAwait(false);
            var productId = chosen.TryGetValue(index, out var p) ? p : remembered?.ElementId
                ?? throw ValidationException.For($"lines[{index}]", $"Choose the product for {(string?)item["N"]}.");
            var line = await LineAsync(typeId, productId, supplier.Id, item, ct).ConfigureAwait(false);
            transactions.Add(line);
            if (remembered is null || remembered.ElementId != productId)
            {
                Remember(company, supplier.Id, item, line, remembered);
            }
        }

        if (transactions.Count == 0)
        {
            throw ValidationException.For("fic", "The invoice has no lines.");
        }

        var date = Date((string?)invoice["IssueDateTime"]);
        var categories = await db.Set<InterDocumentTypeCategory>().AsNoTracking().Where(l => l.TypeId == typeId).Select(l => l.CategoryId).ToListAsync(ct).ConfigureAwait(false);
        var intoName = await db.Set<Models.CostCenters.CostCenter>().AsNoTracking().Where(c => c.Id == into).Select(c => c.Name).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var draft = await documents.SaveAsync(new DocumentDto
        {
            TypeId = typeId, CategoryIds = categories, DocumentDate = date, PostingDate = date, FromId = supplier.Id, FromName = supplier.Name.In(Models.Base.TranslatedText.DefaultLanguage),
            ToId = into, ToName = intoName?.In(Models.Base.TranslatedText.DefaultLanguage), ExternalNumber = (string?)invoice["InvNum"],
            DueDate = DateOnly.TryParse((string?)invoice["PayDeadline"], CultureInfo.InvariantCulture, out var due) ? due : null,
            Transactions = transactions,
        }, ct).ConfigureAwait(false);
        db.Add(new FiscalReceipt
        {
            TenantId = request.TenantId, OwnerId = company, DocumentId = draft.Id, FiscalProviderId = provider.Id, Operation = "SupplierInvoice", DocId = fic, Status = "Confirmed",
            AuthorityCode = fic, Hash = (string?)invoice["IIC"], Eic = (string?)invoice["EIC"], InvoiceNumber = (string?)invoice["InvNum"], Answer = invoice.DeepClone(),
            Amount = Money(invoice["TotPrice"]), ConfirmedOn = DateTimeOffset.UtcNow,
        });
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        return draft;
    }

    /// <summary>easyPos's own document of a fiscalised bill: A4 (PDF), receipt (PNG) or the e-invoice (the tax system's PDF).</summary>
    public async Task<(byte[] Bytes, string ContentType, string Name)> FiscalDocumentAsync(Guid receiptId, string type, int? width, string? language, CancellationToken ct)
    {
        var (company, _, connection) = await ConnectionAsync(ct).ConfigureAwait(false);
        var receipt = await db.Set<FiscalReceipt>().AsNoTracking().FirstOrDefaultAsync(r => r.Active && r.Id == receiptId && r.OwnerId == company, ct).ConfigureAwait(false)
            ?? throw ValidationException.For("id", "There is no such fiscal receipt.");
        if (receipt.Hash is not { Length: 32 } iic)
        {
            throw ValidationException.For("id", "The bill has no IIC: it was not fiscalised.");
        }

        var kind = type switch { "receipt" => "receipt", "eInvoice" => "eInvoice", _ => "A4" };
        var answer = await easyPos.PdfAsync(connection, iic, kind, kind == "receipt" ? width ?? 80 : null, kind == "A4" ? language : null, ct).ConfigureAwait(false);
        if (!answer.Answered || answer.Text("base64") is not { Length: > 0 } base64)
        {
            throw ValidationException.For("pdf", answer.Error ?? "easyPos did not give the document.");
        }

        var png = kind == "receipt";
        return (Convert.FromBase64String(base64), png ? "image/png" : "application/pdf", $"{receipt.InvoiceNumber?.Replace('/', '-') ?? iic}.{(png ? "png" : "pdf")}");
    }

    // ---------- Lines and pairing ----------

    private async Task<IReadOnlyList<SupplierInvoiceLine>> LinesAsync(Guid company, JsonObject invoice, Guid? supplier, string language, CancellationToken ct)
    {
        var items = (invoice["Items"] as JsonArray ?? []).OfType<JsonObject>().ToList();
        var groups = await db.Set<VatGroup>().AsNoTracking().Where(g => g.Active && g.OwnerId == company).ToListAsync(ct).ConfigureAwait(false);
        var list = new List<SupplierInvoiceLine>();
        foreach (var (item, index) in items.Select((x, i) => (x, i)))
        {
            var remembered = supplier is { } s ? await RememberedAsync(company, s, item, ct).ConfigureAwait(false) : null;
            var product = remembered is null ? null
                : await db.Set<Product>().AsNoTracking().Where(p => p.Id == remembered.ElementId).Select(p => p.Name).FirstOrDefaultAsync(ct).ConfigureAwait(false);
            var rate = Money(item["VR"]);
            list.Add(new SupplierInvoiceLine(index, (string?)item["C"], (string?)item["N"] ?? "", (string?)item["U"], Money(item["Q"]), Money(item["UPB"]), rate,
                Money(item["PB"]), Money(item["PA"]), remembered?.ElementId, product?.In(language), groups.FirstOrDefault(g => g.Rate == rate)?.Id));
        }

        return list;
    }

    /// <summary>The purchase line of a supplier's item: the product's line type on the purchase document type, the net unit price, the VAT group of its rate.</summary>
    private async Task<TransactionDto> LineAsync(Guid typeId, Guid productId, Guid supplier, JsonObject item, CancellationToken ct)
    {
        var product = await db.Set<Product>().AsNoTracking().FirstOrDefaultAsync(p => p.Id == productId && p.Active, ct).ConfigureAwait(false)
            ?? throw ValidationException.For("productId", "There is no such product.");
        var proposal = await documents.LineProposalAsync(typeId, productId, supplier, null, null, Models.Base.TranslatedText.DefaultLanguage, ct).ConfigureAwait(false);
        var lineTypes = await db.Set<InterDocumentTypeTransactionType>().AsNoTracking().Where(l => l.DocumentTypeId == typeId && l.TransactionTypeId != null)
            .Select(l => l.TransactionTypeId!.Value).ToListAsync(ct).ConfigureAwait(false);
        var scope = await db.Set<TransactionTypeConf>().AsNoTracking().Where(c => proposal.ScopeIds.Contains(c.Id) && c.TransactionTypeId != null && lineTypes.Contains(c.TransactionTypeId.Value))
            .Select(c => new { c.Id, TransactionTypeId = c.TransactionTypeId!.Value }).FirstOrDefaultAsync(ct).ConfigureAwait(false)
            ?? throw ValidationException.For("productId", $"{product.Name.In(Models.Base.TranslatedText.DefaultLanguage)} fits none of the lines of the purchase document type.");
        var rate = Money(item["VR"]);
        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false);
        var vat = await db.Set<VatGroup>().AsNoTracking().Where(g => g.Active && g.OwnerId == company && g.Rate == rate).Select(g => (Guid?)g.Id).FirstOrDefaultAsync(ct)
            .ConfigureAwait(false) ?? proposal.VatGroupId;
        var quantity = Math.Abs(Money(item["Q"]));
        return new TransactionDto
        {
            TypeId = scope.TransactionTypeId, TypeConfId = scope.Id, ElementId = productId, ElementTypeId = product.TypeId, ElementName = product.Name.In(Models.Base.TranslatedText.DefaultLanguage),
            UnitId = proposal.UnitId, Quantity = quantity == 0 ? 1 : quantity, Price = Math.Abs(Money(item["UPB"])), VatGroupId = vat, CurrencyId = proposal.CurrencyId,
            ReferenceNumber = (string?)item["C"],
        };
    }

    private async Task<SupplierItem?> RememberedAsync(Guid company, Guid supplier, JsonObject item, CancellationToken ct)
    {
        var code = (string?)item["C"];
        var name = (string?)item["N"] ?? "";
        var rows = db.Set<SupplierItem>().Where(s => s.Active && s.CompanyId == company && s.PartnerId == supplier);
        return code is { Length: > 0 }
            ? await rows.FirstOrDefaultAsync(s => s.SupplierCode == code, ct).ConfigureAwait(false)
            : await rows.FirstOrDefaultAsync(s => s.SupplierCode == null && s.SupplierName == name, ct).ConfigureAwait(false);
    }

    private void Remember(Guid company, Guid supplier, JsonObject item, TransactionDto line, SupplierItem? old)
    {
        if (old is not null)
        {
            (old.TransactionTypeId, old.TypeConfId, old.ElementId, old.ElementTypeId, old.UnitId) = (line.TypeId, line.TypeConfId, line.ElementId!.Value, line.ElementTypeId, line.UnitId);
            return;
        }

        db.Add(new SupplierItem
        {
            TenantId = request.TenantId, OwnerId = company, CompanyId = company, PartnerId = supplier, SupplierCode = (string?)item["C"] is { Length: > 0 } c ? c : null,
            SupplierName = (string?)item["N"] ?? "", TransactionTypeId = line.TypeId, TypeConfId = line.TypeConfId, ElementId = line.ElementId!.Value,
            ElementTypeId = line.ElementTypeId, UnitId = line.UnitId,
        });
    }

    // ---------- The supplier ----------

    private async Task<Partner?> SupplierAsync(string nipt, CancellationToken ct)
    {
        var tax = nipt.Trim().ToUpperInvariant();
        if (tax.Length == 0)
        {
            return null;
        }

        var nodes = await visibility.NodesAsync(ct).ConfigureAwait(false);
        var ids = await (from v in db.Set<PartnerInfo>().AsNoTracking()
                         join p in db.Set<PartnerTypeInfo>().AsNoTracking() on v.TypeInfoId equals p.Id
                         where v.Active && p.Active && p.Code == CompanyFacts.TaxNumber
                         select new { v.ElementId, v.Value }).ToListAsync(ct).ConfigureAwait(false);
        var match = ids.Where(v => v.Value is JsonValue j && string.Equals(j.ToString().Trim(), tax, StringComparison.OrdinalIgnoreCase)).Select(v => v.ElementId).ToList();
        return await db.Set<Partner>().AsNoTracking().FirstOrDefaultAsync(p => p.Active && match.Contains(p.Id) && p.OwnerId != null && nodes.Contains(p.OwnerId.Value), ct)
            .ConfigureAwait(false);
    }

    /// <summary>A supplier made from the invoice's seller: the type and category chosen on the Fiskalizimi screen, its NIPT, address and city.</summary>
    private async Task<Partner> NewSupplierAsync(Guid company, JsonObject seller, JsonObject? purchase, CancellationToken ct)
    {
        var typeId = Id(purchase?["supplierTypeId"]) ?? throw ValidationException.For("purchase",
            $"{ErrorCodes.NotConfiguredError}: the supplier {(string?)seller["Name"]} ({(string?)seller["IDNum"]}) is new: choose the type and category new suppliers get on the Fiskalizimi screen.");
        var categoryId = Id(purchase?["supplierCategoryId"]) ?? throw ValidationException.For("purchase",
            $"{ErrorCodes.NotConfiguredError}: choose the category new suppliers get on the Fiskalizimi screen.");
        var infos = await db.Set<PartnerTypeInfo>().AsNoTracking().Where(i => i.Active && i.TypeId == typeId).ToListAsync(ct).ConfigureAwait(false);
        var values = new Dictionary<Guid, JsonNode?>();
        void Put(string code, string? value)
        {
            if (value is { Length: > 0 } && infos.FirstOrDefault(i => i.Code == code) is { } info)
            {
                values[info.Id] = JsonValue.Create(value);
            }
        }

        Put(CompanyFacts.TaxNumber, (string?)seller["IDNum"]);
        Put(CompanyFacts.Address, (string?)seller["Address"]);
        Put(PropertyCodes.City, (string?)seller["Town"]);
        var partners = new EntityService<PartnerCategory, PartnerType, InterPartnerTypeCategory, PartnerTypeInfo, PartnerTypeInfoChoice, Partner, PartnerInfo, InterPartnerCategory,
            PartnerAccess>(db, request, visibility);
        var name = (string?)seller["Name"] ?? (string?)seller["IDNum"] ?? "Supplier";
        var saved = await partners.SaveElementAsync(new ElementDto
        {
            TypeId = typeId, Code = (string?)seller["IDNum"], Name = new Dictionary<string, string> { [Models.Base.TranslatedText.DefaultLanguage] = name },
            CategoryIds = [categoryId], Values = values,
        }, ct).ConfigureAwait(false);
        _ = company;
        return await db.Set<Partner>().AsNoTracking().FirstAsync(p => p.Id == saved.Id, ct).ConfigureAwait(false);
    }

    // ---------- Helpers ----------

    private async Task<(Guid Company, FiscalProvider Provider, EasyPosConnection Connection)> ConnectionAsync(CancellationToken ct)
    {
        if (!request.IsAdministrator)
        {
            throw ValidationException.For("rights", $"{ErrorCodes.NotAllowedError}: only an administrator uses Fiskalizimi.");
        }

        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw ValidationException.For("company", "Choose one of the company's nodes.");
        var provider = await db.Set<FiscalProvider>().AsNoTracking().FirstOrDefaultAsync(p => p.Active && p.OwnerId == company && p.Kind == EasyPosFiscalisation.Kind, ct)
            .ConfigureAwait(false) ?? throw ValidationException.For("provider", $"{ErrorCodes.NotConfiguredError}: set the easyPos connection first (Fiskalizimi).");
        var connection = EasyPosFiscalisation.Connection(provider, secrets) ?? throw ValidationException.For("token", "The server can no longer open the saved token: paste it again.");
        return (company, provider, connection);
    }

    private async Task<JsonObject> FetchAsync(EasyPosConnection connection, string fic, CancellationToken ct)
    {
        if (!Guid.TryParse(fic, out _))
        {
            throw ValidationException.For("fic", "A FIC is a UUID.");
        }

        var answer = await easyPos.PurchasesAsync(connection, new JsonObject { ["FIC"] = fic }, ct).ConfigureAwait(false);
        if (!answer.Answered || answer.Error is not null)
        {
            throw ValidationException.For("fic", answer.Error ?? "easyPos did not answer.");
        }

        return (answer.Json as JsonArray)?.OfType<JsonObject>().FirstOrDefault() ?? throw ValidationException.For("fic", "The tax system has no such invoice for the company.");
    }

    private async Task<Dictionary<string, (Guid Id, string? Code)>> ImportedAsync(Guid company, IReadOnlyList<string> fics, CancellationToken ct)
    {
        var rows = await (from r in db.Set<FiscalReceipt>().AsNoTracking()
                          join d in db.Set<Document>().AsNoTracking() on r.DocumentId equals d.Id
                          where r.Active && r.OwnerId == company && r.Operation == "SupplierInvoice" && r.AuthorityCode != null && fics.Contains(r.AuthorityCode) && d.Active
                          select new { Fic = r.AuthorityCode!, d.Id, Code = (string?)d.Code }).ToListAsync(ct).ConfigureAwait(false);
        return rows.GroupBy(r => r.Fic, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => (Id: g.First().Id, Code: (string?)g.First().Code), StringComparer.OrdinalIgnoreCase);
    }

    private static SupplierInvoiceRow Row(JsonObject i, Dictionary<string, (Guid Id, string? Code)> imported)
    {
        var fic = (string?)i["FIC"] ?? "";
        var found = imported.TryGetValue(fic, out var d);
        return new SupplierInvoiceRow(fic, (string?)i["InvNum"], (string?)i["IssueDateTime"], (string?)i["Seller"]?["IDNum"], (string?)i["Seller"]?["Name"], Money(i["TotPrice"]),
            Money(i["TotVATAmt"]), (string?)i["TypeOfInv"], (string?)i["IsEinvoice"] == "true", (string?)i["EIC"], i["CorrectiveInv"] is JsonObject,
            found ? d.Id : null, found ? d.Code : null);
    }

    private static decimal Money(JsonNode? value) =>
        value is JsonValue v && decimal.TryParse(v.ToString(), NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : 0m;

    private static DateOnly Date(string? issued) =>
        DateTimeOffset.TryParse(issued, CultureInfo.InvariantCulture, DateTimeStyles.None, out var at) ? DateOnly.FromDateTime(at.DateTime) : DateOnly.FromDateTime(DateTime.Today);

    private static Guid? Id(JsonNode? value) => Guid.TryParse((string?)value, out var id) ? id : null;
}
