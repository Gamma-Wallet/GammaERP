using Gamma.Erp.Models.Base;
using System.Globalization;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Partners;
using Gamma.Erp.Models.Payments;
using Gamma.Erp.Models.Products;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Banking;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Fiscalisation;

/// <summary>
/// Fiskalizimi through easyPos (Albania, the founder 2026-12-19). Every posted document of a type marked Fiscalise is reported when it is issued, however it is
/// paid: a till bill or a sales invoice as a normal fiscal bill, or as an e-invoice when the buyer has a NIPT and pays non-cash (the company must have the
/// e-invoice subscription). A reversal of a fiscalised bill cancels it (all of it) or corrects it (some lines); the original then shows Cancelled or Corrected.
/// Cash added to or taken from the till is reported as a deposit or withdrawal, the day's opening cash when the first shift opens. The docId and the exact body
/// are kept before the first call, so Send again (a person's press) never makes a second fiscal document. Nothing retries by itself, and the posting is never
/// undone: a bill easyPos did not confirm shows Not fiscalised.
/// </summary>
public sealed partial class EasyPosFiscalisation(ErpDbContext db, Visibility visibility, ISecretBox secrets, EasyPosClient easyPos, TimeProvider? clock = null)
{
    /// <summary>The provider kind (<see cref="FiscalProvider.Kind"/>).</summary>
    public const string Kind = "EasyPos";

    /// <summary>The name the requests carry in the integration-app header, unless the screen sets another.</summary>
    public const string DefaultIntegrationApp = "Gamma ERP";

    /// <summary>easyPos's servers (their documentation); a token works only on the one it was issued for.</summary>
    public static readonly IReadOnlyList<FiskalizimiEnvironment> Environments =
    [
        new("Development", "https://api.dev.easypos.al/fiscalisation-service/v1"),
        new("Production", "https://api.easypos.al/fiscalisation-service/v1"),
    ];

    // The payment types that make a cash bill in the tax system; any other first payment makes it non-cash (the tax system's own classification).
    private static readonly HashSet<string> CashTypes = ["CASH", "BANKNOTE", "CARD", "CHECK", "SVOUCHER", "COMPANY", "ORDER"];

    private readonly TimeProvider time = clock ?? TimeProvider.System;

    /// <summary>The connection of a provider row, the token opened from its seal; null when it can no longer be opened.</summary>
    public static EasyPosConnection? Connection(FiscalProvider row, ISecretBox secrets)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(secrets);
        return row.AccessToken is { Length: > 0 } sealedToken && secrets.Open(sealedToken) is { } token
            ? new EasyPosConnection(row.ApiBase, token, row.IntegrationApp ?? DefaultIntegrationApp) : null;
    }

    /// <summary>A receipt as the till and the register show it, the QR drawn from the verification link.</summary>
    public static FiscalReceiptDto Dto(FiscalReceipt r, string? documentCode)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new FiscalReceiptDto(r.Id, r.DocumentId, documentCode, r.Status, r.Number, r.AuthorityCode, r.QrText,
            r.QrText is { Length: > 0 } qr ? PosBankPayments.Svg(qr) : null, r.Errors, r.Attempts, r.Operation, r.InvoiceNumber, r.Hash, r.Eic, r.Amount, r.DeclaredOn,
            r.ConfirmedOn, r.CancelledByReceiptId);
    }

    /// <summary>
    /// Reports what was just posted (called once the request's database work is committed): bills and invoices of a Fiscalise type, reversals of fiscalised
    /// bills, and cash moves of the till. Documents of a company without an easyPos connection are left alone. Never throws for easyPos's answer.
    /// </summary>
    public async Task<IReadOnlyList<FiscalReceiptDto>> ReportPostedAsync(IReadOnlyCollection<Guid> documentIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(documentIds);
        var done = new List<FiscalReceiptDto>();
        foreach (var id in documentIds.Distinct())
        {
            var document = await db.Set<Document>().AsNoTracking().FirstOrDefaultAsync(d => d.Id == id && d.Posted && d.Active && d.ArchiveReference == null, ct).ConfigureAwait(false);
            if (document is null)
            {
                continue;
            }

            var provider = await ProviderAsync(document.CompanyId, ct).ConfigureAwait(false);
            if (provider is null || await db.Set<FiscalReceipt>().AsNoTracking().AnyAsync(r => r.Active && r.DocumentId == id, ct).ConfigureAwait(false))
            {
                continue;
            }

            var receipt = await PlanAsync(document, provider, ct).ConfigureAwait(false);
            if (receipt is null)
            {
                continue;
            }

            db.Add(receipt);
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            await SendAsync(receipt, provider, ct).ConfigureAwait(false);
            done.Add(Dto(receipt, document.Code));
        }

        return done;
    }

    /// <summary>Reports the day's opening cash when a shift opens, once a day for the company's device (unless the device reports 0 by itself).</summary>
    public async Task<FiscalReceiptDto?> ReportOpeningCashAsync(Guid shiftId, CancellationToken ct)
    {
        var shift = await db.Set<PosShift>().AsNoTracking().FirstOrDefaultAsync(s => s.Id == shiftId, ct).ConfigureAwait(false);
        if (shift is null)
        {
            return null;
        }

        var provider = await ProviderAsync(shift.CompanyId, ct).ConfigureAwait(false);
        if (provider is null || provider.AutoOpeningCash)
        {
            return null;
        }

        var (start, end) = Today();
        var reported = await db.Set<FiscalReceipt>().AsNoTracking().AnyAsync(r => r.Active && r.OwnerId == shift.CompanyId && r.Operation == "OpeningCash"
            && r.Status == "Confirmed" && r.CreatedOn >= start && r.CreatedOn < end, ct).ConfigureAwait(false);
        if (reported)
        {
            return null;
        }

        var receipt = await OpeningCashAsync(provider, shift.CompanyId, shift.TenantId, shift.OpeningCash, shift.Id, ct).ConfigureAwait(false);
        return Dto(receipt, null);
    }

    /// <summary>Send again (a person's press): the same docId and body; a confirmed operation is only shown.</summary>
    public async Task<FiscalReceiptDto> SendAgainAsync(Guid receiptId, CancellationToken ct)
    {
        var nodes = await visibility.NodesAsync(ct).ConfigureAwait(false);
        var receipt = await db.Set<FiscalReceipt>().FirstOrDefaultAsync(r => r.Active && r.Id == receiptId, ct).ConfigureAwait(false);
        if (receipt is null || receipt.OwnerId is not { } company || !nodes.Contains(company))
        {
            throw ValidationException.For("receiptId", "There is no such fiscal receipt.");
        }

        var code = receipt.DocumentId is { } d ? await db.Set<Document>().AsNoTracking().Where(x => x.Id == d).Select(x => x.Code).FirstOrDefaultAsync(ct).ConfigureAwait(false) : null;
        if (receipt.Status is "Confirmed" or "Cancelled" or "Corrected" || receipt.Operation == "SupplierInvoice")
        {
            return Dto(receipt, code);
        }

        var provider = await db.Set<FiscalProvider>().AsNoTracking().FirstOrDefaultAsync(p => p.Active && p.Id == receipt.FiscalProviderId, ct).ConfigureAwait(false)
            ?? throw ValidationException.For("provider", "The company's Fiskalizimi connection is switched off.");
        if (receipt.RequestBody is null && receipt.DocumentId is { } documentId)
        {
            // Refused before it could be built (a code missing then): build it again now the configuration may be fixed.
            var document = await db.Set<Document>().AsNoTracking().FirstAsync(x => x.Id == documentId, ct).ConfigureAwait(false);
            var plan = await PlanAsync(document, provider, ct).ConfigureAwait(false);
            if (plan is not null)
            {
                (receipt.Operation, receipt.DocId, receipt.RequestBody, receipt.Errors, receipt.Amount) = (plan.Operation, plan.DocId, plan.RequestBody, plan.Errors, plan.Amount);
                receipt.Status = plan.Status;
            }
        }

        await SendAsync(receipt, provider, ct).ConfigureAwait(false);
        return Dto(receipt, code);
    }

    /// <summary>Whether a receipt is one of Fiskalizimi's (easyPos), so its Send again goes here.</summary>
    public Task<bool> IsEasyPosAsync(Guid receiptId, CancellationToken ct) =>
        (from r in db.Set<FiscalReceipt>().AsNoTracking() join p in db.Set<FiscalProvider>().AsNoTracking() on r.FiscalProviderId equals p.Id
         where r.Id == receiptId && p.Kind == Kind select r.Id).AnyAsync(ct);

    /// <summary>The receipts of documents (the till, the print).</summary>
    public async Task<IReadOnlyList<FiscalReceiptDto>> OfDocumentsAsync(IReadOnlyList<Guid> documentIds, CancellationToken ct)
    {
        var nodes = await visibility.NodesAsync(ct).ConfigureAwait(false);
        var rows = await db.Set<FiscalReceipt>().AsNoTracking()
            .Where(r => r.Active && r.DocumentId != null && documentIds.Contains(r.DocumentId.Value) && r.OwnerId != null && nodes.Contains(r.OwnerId.Value))
            .ToListAsync(ct).ConfigureAwait(false);
        var codes = await db.Set<Document>().AsNoTracking().Where(d => documentIds.Contains(d.Id)).ToDictionaryAsync(d => d.Id, d => d.Code, ct).ConfigureAwait(false);
        return [.. rows.Select(r => Dto(r, codes.GetValueOrDefault(r.DocumentId!.Value)))];
    }

    // ---------- What a posted document becomes ----------

    /// <summary>The operation a posted document needs, with its body built; null when it needs none. A missing code makes it Refused with the reason.</summary>
    private async Task<FiscalReceipt?> PlanAsync(Document document, FiscalProvider provider, CancellationToken ct)
    {
        var type = await db.Set<DocumentType>().AsNoTracking().FirstAsync(t => t.Id == document.TypeId, ct).ConfigureAwait(false);
        var receipt = new FiscalReceipt
        {
            TenantId = document.TenantId, OwnerId = document.CompanyId, DocumentId = document.Id, FiscalProviderId = provider.Id, DocId = document.Id.ToString(),
            PaymentMethodId = document.PaymentMethodId, Status = "Declared",
        };
        try
        {
            if (document.ReversedDocumentId is { } originalId)
            {
                var original = await db.Set<FiscalReceipt>().FirstOrDefaultAsync(r => r.Active && r.DocumentId == originalId && r.Operation == "Invoice", ct).ConfigureAwait(false);
                if (original is null)
                {
                    return null;
                }

                if (original.Status != "Confirmed" || original.Hash is null)
                {
                    return Refuse(receipt, "Cancellation", "The reversed bill was never confirmed by the tax system: send it first (Send again), then reverse it.");
                }

                var full = await IsFullReversalAsync(document, originalId, ct).ConfigureAwait(false);
                receipt.Operation = full ? "Cancellation" : "Correction";
                receipt.RequestBody = full
                    ? CancelBody(receipt.DocId!, original, provider)
                    : await InvoiceBodyAsync(document, provider, original, ct).ConfigureAwait(false);
                return receipt;
            }

            if (type.Fiscalise)
            {
                receipt.Operation = "Invoice";
                receipt.RequestBody = await InvoiceBodyAsync(document, provider, null, ct).ConfigureAwait(false);
                return receipt;
            }

            var cash = provider.Codes?["cash"] as JsonObject;
            var kind = Ids(cash?["deposit"]).Contains(type.Id) ? "Deposit" : Ids(cash?["withdraw"]).Contains(type.Id) ? "Withdraw" : null;
            // A payment of a bill (made from it) is not a cash move of the till.
            if (kind is null || await db.Set<InterDocumentDocument>().AsNoTracking().AnyAsync(l => l.Active && l.Document2Id == document.Id, ct).ConfigureAwait(false))
            {
                return null;
            }

            var amount = Math.Abs(await db.Set<Transaction>().AsNoTracking().Where(t => t.Active && t.DocumentId == document.Id).SumAsync(t => t.ValueVatLcu ?? 0, ct)
                .ConfigureAwait(false));
            receipt.Operation = kind;
            receipt.Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero);
            receipt.RequestBody = BalanceBody(receipt.DocId!, receipt.Amount.Value, provider, document.Code);
            return receipt;
        }
        catch (FiscalConfigurationException e)
        {
            return Refuse(receipt, receipt.Operation, e.Message);
        }
    }

    private static FiscalReceipt Refuse(FiscalReceipt receipt, string operation, string why)
    {
        (receipt.Operation, receipt.Status, receipt.Errors, receipt.RequestBody) = (operation, "Refused", why, null);
        return receipt;
    }

    /// <summary>A reversal of everything left of the bill (no earlier corrections, the same total) cancels it; anything less corrects it.</summary>
    private async Task<bool> IsFullReversalAsync(Document reversal, Guid originalId, CancellationToken ct)
    {
        var earlier = await db.Set<Document>().AsNoTracking().AnyAsync(d => d.ReversedDocumentId == originalId && d.Posted && d.Id != reversal.Id, ct).ConfigureAwait(false);
        if (earlier)
        {
            return false;
        }

        var original = await db.Set<Transaction>().AsNoTracking().Where(t => t.Active && t.DocumentId == originalId).SumAsync(t => t.ValueVatLcu ?? 0, ct).ConfigureAwait(false);
        var reversed = await db.Set<Transaction>().AsNoTracking().Where(t => t.Active && t.DocumentId == reversal.Id).SumAsync(t => t.ValueVatLcu ?? 0, ct).ConfigureAwait(false);
        return Math.Abs(Math.Abs(original) - Math.Abs(reversed)) < 0.01m;
    }

    /// <summary>
    /// The register body of a bill or invoice (or, with <paramref name="corrects"/>, of a correction: the reversed lines with negative quantities): lines with
    /// their VAT codes and units, the payment, the buyer when it has a NIPT, and the e-invoice fields when the buyer has a NIPT and pays non-cash.
    /// </summary>
    private async Task<JsonObject> InvoiceBodyAsync(Document document, FiscalProvider provider, FiscalReceipt? corrects, CancellationToken ct)
    {
        var codes = provider.Codes as JsonObject ?? throw new FiscalConfigurationException("Set the codes on the Fiskalizimi screen first.");
        var currency = await db.Set<Models.Currencies.Currency>().AsNoTracking().Where(c => c.Active && c.IsBase && c.OwnerId == document.CompanyId).Select(c => c.Code)
            .FirstOrDefaultAsync(ct).ConfigureAwait(false);
        if (currency is not null && !string.Equals(currency, "ALL", StringComparison.OrdinalIgnoreCase))
        {
            throw new FiscalConfigurationException($"The company's currency is {currency}: easyPos takes bills in lek (ALL).");
        }

        var lines = await db.Set<Transaction>().AsNoTracking().Where(t => t.Active && t.DocumentId == document.Id && t.ValueVatLcu != null && t.VatGroupId != null)
            .OrderBy(t => t.CreatedOn).ToListAsync(ct).ConfigureAwait(false);
        if (lines.Count == 0)
        {
            throw new FiscalConfigurationException("The bill has no lines with VAT to report.");
        }

        var products = await db.Set<Product>().AsNoTracking().Where(p => lines.Select(l => l.ElementId).Contains(p.Id)).ToDictionaryAsync(p => p.Id, p => p.Code, ct)
            .ConfigureAwait(false);
        var sign = corrects is null ? 1 : -1;
        var articles = new JsonArray();
        decimal total = 0;
        foreach (var line in lines)
        {
            var vat = (string?)codes["vat"]?[line.VatGroupId!.Value.ToString()]
                ?? throw new FiscalConfigurationException($"The VAT group of {line.ElementName} has no easyPos VAT code (Fiskalizimi › VAT codes).");
            var unit = (line.UnitId is { } u ? (string?)codes["unit"]?[u.ToString()] : null) ?? (string?)codes["defaultUnit"]
                ?? throw new FiscalConfigurationException($"The unit {line.UnitName} of {line.ElementName} has no easyPos unit code (Fiskalizimi › Units).");
            var quantity = Math.Abs(line.Quantity ?? 1);
            quantity = quantity == 0 ? 1 : quantity;
            var gross = decimal.Round(Math.Abs(line.ValueVatLcu!.Value), 2, MidpointRounding.AwayFromZero);
            total += sign * gross;
            var code = line.ElementId is { } e ? products.GetValueOrDefault(e) ?? e.ToString() : line.Id.ToString();
            articles.Add(new JsonObject
            {
                ["articleId"] = Cut(code, 100), ["name"] = Cut(line.ElementName ?? line.Name.In(Models.Base.TranslatedText.DefaultLanguage) ?? "Item", 100),
                ["vatCode"] = vat, ["price"] = decimal.Round(gross / quantity, 2, MidpointRounding.AwayFromZero), ["units"] = sign * quantity, ["totalPrice"] = sign * gross,
                ["soldIn"] = unit,
            });
        }

        var payType = (document.PaymentMethodId is { } m ? (string?)codes["payment"]?[m.ToString()] : null) ?? (string?)codes["unpaidPayment"]
            ?? throw new FiscalConfigurationException("The bill's payment method has no easyPos payment type (Fiskalizimi › Payment methods).");
        var payment = new JsonObject { ["type"] = payType, ["amount"] = total };
        if (payType == "ACCOUNT")
        {
            payment["details"] = new JsonArray(BankDetails(codes));
        }

        var body = new JsonObject { ["docId"] = document.Id.ToString(), ["articles"] = articles, ["payment"] = new JsonArray(payment) };
        if ((string?)codes["operator"] is { Length: > 0 } op)
        {
            body["operatorCode"] = op;
        }

        var buyer = await BuyerAsync(document, ct).ConfigureAwait(false);
        if (buyer is not null)
        {
            body["buyer"] = buyer;
        }

        var nuisBuyer = (string?)buyer?["buyerIDType"] == "NUIS";
        var einvoice = corrects is not null ? corrects.Eic is not null : nuisBuyer && !CashTypes.Contains(payType);
        if (einvoice)
        {
            if (!provider.EInvoicing)
            {
                throw new FiscalConfigurationException("This invoice must be an e-invoice (a business with a NIPT paying non-cash): e-invoicing is not enabled on the Fiskalizimi screen.");
            }

            body["isEinvoice"] = true;
            body["selectedProcess"] = corrects is null ? "P1" : "P9";
            var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
            if (corrects is null && document.DueDate is { } due && due >= today && due.Year == today.Year)
            {
                body["payDeadline"] = due.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
        }

        if (corrects is not null)
        {
            body["correctiveInvoice"] = new JsonObject { ["iicRef"] = corrects.Hash };
        }

        if (document.Code is { Length: > 0 } number)
        {
            body["invoiceNotes"] = Cut(number, 500);
        }

        return body;
    }

    private static JsonObject CancelBody(string docId, FiscalReceipt original, FiscalProvider provider)
    {
        var body = new JsonObject { ["docId"] = docId, ["correctiveInvoice"] = new JsonObject { ["iicRef"] = original.Hash } };
        if ((string?)provider.Codes?["operator"] is { Length: > 0 } op)
        {
            body["operatorCode"] = op;
        }

        return body;
    }

    private static JsonObject BalanceBody(string docId, decimal amount, FiscalProvider provider, string? note)
    {
        var body = new JsonObject { ["docId"] = docId, ["amount"] = amount };
        if ((string?)provider.Codes?["operator"] is { Length: > 0 } op)
        {
            body["operatorCode"] = op;
        }

        if (note is { Length: > 0 })
        {
            body["notes"] = note;
        }

        return body;
    }

    /// <summary>The company's bank account, for a bill paid on account (Fiskalizimi › Bank details).</summary>
    private static JsonObject BankDetails(JsonObject codes)
    {
        var bank = codes["bank"] as JsonObject;
        string Need(string field, string label) => (string?)bank?[field] is { Length: > 0 } v ? v
            : throw new FiscalConfigurationException($"A bill paid on account needs the company's {label} (Fiskalizimi › Bank details).");
        return new JsonObject
        {
            ["idNumber"] = Need("iban", "IBAN"), ["name"] = Need("holder", "account holder"), ["bankName"] = Need("bankName", "bank name"),
            ["swift_code"] = Need("swift", "SWIFT code"), ["country"] = (string?)bank?["country"] ?? "Albania", ["countryCode"] = (string?)bank?["countryCode"] ?? "AL",
            ["currency"] = (string?)bank?["currency"] ?? "ALL",
        };
    }

    /// <summary>The buyer when the client has a NIPT (an Albanian business): its name, address and town; a client without one is a private buyer (none sent).</summary>
    private async Task<JsonObject?> BuyerAsync(Document document, CancellationToken ct)
    {
        if (document.ToId is not { } client)
        {
            return null;
        }

        var nipt = (await PartnerPropertyAsync(client, CompanyFacts.TaxNumber, ct).ConfigureAwait(false))?.Trim().ToUpperInvariant();
        if (nipt is null || !Nuis().IsMatch(nipt))
        {
            return null;
        }

        var name = await db.Set<Partner>().AsNoTracking().Where(p => p.Id == client).Select(p => p.Name).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        var address = await PartnerPropertyAsync(client, CompanyFacts.Address, ct).ConfigureAwait(false);
        var town = await PartnerPropertyAsync(client, PropertyCodes.City, ct).ConfigureAwait(false);
        if (address is null || town is null)
        {
            throw new FiscalConfigurationException($"The client {document.ToName} has a NIPT: fill in its address and city (the client's properties), the tax system needs them.");
        }

        return new JsonObject
        {
            ["buyerIDType"] = "NUIS", ["buyerIDNum"] = nipt, ["buyerName"] = name?.In(Models.Base.TranslatedText.DefaultLanguage) ?? document.ToName ?? nipt,
            ["buyerAddress"] = address, ["buyerTown"] = town, ["buyerCountry"] = "ALB", ["buyerCountryCode"] = "AL",
        };
    }

    private async Task<string?> PartnerPropertyAsync(Guid partner, string code, CancellationToken ct)
    {
        var values = await (from v in db.Set<PartnerInfo>().AsNoTracking()
                            join p in db.Set<PartnerTypeInfo>().AsNoTracking() on v.TypeInfoId equals p.Id
                            where v.ElementId == partner && v.Active && p.Active && p.Code == code
                            select v.Value).ToListAsync(ct).ConfigureAwait(false);
        var text = values.FirstOrDefault() switch
        {
            JsonObject translated => (string?)translated[Models.Base.TranslatedText.DefaultLanguage] ?? translated.Select(p => (string?)p.Value).FirstOrDefault(),
            JsonValue value => value.ToString(),
            _ => null,
        };
        return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
    }

    // ---------- Sending ----------

    /// <summary>
    /// Sends the operation with its kept docId and body and keeps the answer. A cash bill refused for want of today's opening cash reports it (the open
    /// shift's cash, else 0) and sends the bill again, as easyPos prescribes; no answer asks for the status once.
    /// </summary>
    private async Task SendAsync(FiscalReceipt receipt, FiscalProvider provider, CancellationToken ct)
    {
        if (receipt.RequestBody is null)
        {
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return;
        }

        var connection = Connection(provider, secrets);
        (receipt.Attempts, receipt.DeclaredOn) = (receipt.Attempts + 1, time.GetUtcNow());
        if (connection is null)
        {
            (receipt.Status, receipt.Errors) = ("Refused", "The server can no longer open the easyPos token: paste it again on the Fiskalizimi screen.");
            await db.SaveChangesAsync(ct).ConfigureAwait(false);
            return;
        }

        var result = await CallAsync(connection, receipt, ct).ConfigureAwait(false);
        if (receipt.Operation is "Invoice" or "Correction" && result.Error?.Contains(EasyPosClient.MissingOpeningCash, StringComparison.Ordinal) == true)
        {
            var cash = await OpenShiftCashAsync(receipt.OwnerId!.Value, ct).ConfigureAwait(false);
            var opening = await OpeningCashAsync(provider, receipt.OwnerId!.Value, receipt.TenantId, cash.Amount, cash.ShiftId, ct).ConfigureAwait(false);
            if (opening.Status == "Confirmed")
            {
                result = await CallAsync(connection, receipt, ct).ConfigureAwait(false);
            }
        }
        else if (result.Retryable && receipt.Operation is "Invoice" or "Correction" or "Cancellation")
        {
            await Task.Delay(TimeSpan.FromSeconds(1), time, ct).ConfigureAwait(false);
            var status = await easyPos.StatusAsync(connection, receipt.DocId!, ct).ConfigureAwait(false);
            if (status.Answered && status.Error is null)
            {
                result = status;
            }
        }

        Keep(receipt, result);
        if (receipt.Status == "Confirmed" && receipt.Operation is "Cancellation" or "Correction" && receipt.DocumentId is { } reversal)
        {
            var originalId = await db.Set<Document>().AsNoTracking().Where(d => d.Id == reversal).Select(d => d.ReversedDocumentId).FirstOrDefaultAsync(ct).ConfigureAwait(false);
            var original = await db.Set<FiscalReceipt>().FirstOrDefaultAsync(r => r.Active && r.DocumentId == originalId && r.Operation == "Invoice", ct).ConfigureAwait(false);
            if (original is not null)
            {
                (original.Status, original.CancelledByReceiptId) = (receipt.Operation == "Cancellation" ? "Cancelled" : "Corrected", receipt.Id);
            }
        }

        await db.SaveChangesAsync(ct).ConfigureAwait(false);
    }

    private Task<EasyPosResult> CallAsync(EasyPosConnection connection, FiscalReceipt receipt, CancellationToken ct) => receipt.Operation switch
    {
        "Cancellation" => easyPos.CancelAsync(connection, receipt.RequestBody!, ct),
        "OpeningCash" => easyPos.BalanceAsync(connection, "initiate", receipt.RequestBody!, ct),
        "Deposit" => easyPos.BalanceAsync(connection, "deposit", receipt.RequestBody!, ct),
        "Withdraw" => easyPos.BalanceAsync(connection, "withdraw", receipt.RequestBody!, ct),
        _ => easyPos.RegisterAsync(connection, receipt.RequestBody!, ct),
    };

    /// <summary>Keeps easyPos's answer: complete with the FIC (and the EIC for an e-invoice; the FCDC for a cash report), else what stopped it.</summary>
    private void Keep(FiscalReceipt receipt, EasyPosResult result)
    {
        receipt.Answer = result.Json?.DeepClone();
        if (!result.Answered || result.Error is not null)
        {
            (receipt.Status, receipt.Errors) = (result.Retryable ? "Declared" : "Refused", result.Error ?? "easyPos did not answer.");
            return;
        }

        var cashReport = receipt.Operation is "OpeningCash" or "Deposit" or "Withdraw";
        var code = result.Text(cashReport ? "fcdc" : "fic");
        var einvoice = receipt.RequestBody?["isEinvoice"] is JsonValue flag && flag.GetValue<bool>();
        var eic = result.Text("eic");
        (receipt.Hash, receipt.AuthorityCode, receipt.Eic, receipt.QrText) = (result.Text("iic") ?? receipt.Hash, code, eic, result.Text("link") ?? receipt.QrText);
        receipt.InvoiceNumber = result.Text("invoiceNumber") ?? receipt.InvoiceNumber;
        receipt.Number = int.TryParse(result.Text("invoiceOrderNumber"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : receipt.Number;
        if (code is null || (einvoice && eic is null))
        {
            (receipt.Status, receipt.Errors) = ("Declared", einvoice && code is not null ? "The tax system has not given the e-invoice's EIC yet: Send again." : "easyPos did not finish it yet: Send again.");
            return;
        }

        (receipt.Status, receipt.Errors, receipt.ConfirmedOn) = ("Confirmed", null, time.GetUtcNow());
    }

    /// <summary>Reports an opening cash amount now (its own docId), and keeps it.</summary>
    private async Task<FiscalReceipt> OpeningCashAsync(FiscalProvider provider, Guid company, Guid tenant, decimal amount, Guid? shiftId, CancellationToken ct)
    {
        var docId = "OPEN-" + Guid.CreateVersion7().ToString("N");
        var receipt = new FiscalReceipt
        {
            TenantId = tenant, OwnerId = company, FiscalProviderId = provider.Id, Operation = "OpeningCash", DocId = docId, PosShiftId = shiftId,
            Amount = decimal.Round(amount, 2, MidpointRounding.AwayFromZero), Status = "Declared",
        };
        receipt.RequestBody = BalanceBody(docId, receipt.Amount.Value, provider, null);
        db.Add(receipt);
        await db.SaveChangesAsync(ct).ConfigureAwait(false);
        await SendAsync(receipt, provider, ct).ConfigureAwait(false);
        return receipt;
    }

    /// <summary>The opening cash of the company's shift open now (the newest), else 0.</summary>
    private async Task<(decimal Amount, Guid? ShiftId)> OpenShiftCashAsync(Guid company, CancellationToken ct)
    {
        var shift = await db.Set<PosShift>().AsNoTracking().Where(s => s.CompanyId == company && s.ClosedOn == null).OrderByDescending(s => s.OpenedOn)
            .Select(s => new { s.Id, s.OpeningCash }).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return shift is null ? (0m, null) : (shift.OpeningCash, shift.Id);
    }

    private async Task<FiscalProvider?> ProviderAsync(Guid company, CancellationToken ct) =>
        await db.Set<FiscalProvider>().AsNoTracking().FirstOrDefaultAsync(p => p.Active && p.OwnerId == company && p.Kind == Kind && p.AccessToken != null, ct)
            .ConfigureAwait(false);

    /// <summary>Today in Albania's time (the tax system's day), as a UTC range.</summary>
    private (DateTimeOffset Start, DateTimeOffset End) Today()
    {
        TimeZoneInfo zone;
        try
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Tirane");
        }
        catch (TimeZoneNotFoundException)
        {
            zone = TimeZoneInfo.FindSystemTimeZoneById("Central Europe Standard Time");
        }

        var local = TimeZoneInfo.ConvertTime(time.GetUtcNow(), zone);
        var start = new DateTimeOffset(local.Date, local.Offset);
        return (start.ToUniversalTime(), start.AddDays(1).ToUniversalTime());
    }

    private static HashSet<Guid> Ids(JsonNode? node) =>
        node is JsonArray list ? [.. list.Select(v => Guid.TryParse((string?)v, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty)] : [];

    private static string Cut(string text, int max) => text.Length <= max ? text : text[..max];

    [GeneratedRegex("^[A-Z][0-9]{8}[A-Z]$")]
    private static partial Regex Nuis();
}

/// <summary>A code or detail Fiskalizimi needs is missing: the operation is Refused with this reason until it is set and sent again.</summary>
public sealed class FiscalConfigurationException(string message) : Exception(message);
