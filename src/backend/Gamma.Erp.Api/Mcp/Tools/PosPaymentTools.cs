using System.ComponentModel;
using Gamma.Erp.Api.Banking;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Banking;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Fiscalisation;
using Gamma.Erp.Services.Pos;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using PaymentMethod = Gamma.Erp.Models.Payments.PaymentMethod;

namespace Gamma.Erp.Api.Mcp.Tools;

/// <summary>
/// The till's payments beyond cash through Claude (the founder, 2026-12-19): the payment request (bank QR code, card or Gamma payment link), one check of
/// the payment (bank, card gateway, the bank's notices, the link), paying by the bank line found, a card refund, and the bills' fiscal receipts and Gamma
/// Wallet bills with Send again. The same services and the same checks as the till's pay screen; needs the POS screen.
/// </summary>
[McpServerToolType]
public sealed class PosPaymentTools(ErpDbContext db, RequestContext request, Visibility visibility, PosService pos, PosBankPayments bank, PaymentLinks links,
    PaymentLinkSettlement settlement, FiscalReceipts fiscal, EasyPosFiscalisation easyPos, GammaWalletBills wallet)
{
    private const string PointHelp = "The point of sale or till: id or exact code.";

    [McpServerTool(Name = "pos_payment_request", Title = "Start a bank, card or Gamma payment at the till", ReadOnly = false, Destructive = false)]
    [Description("For a payment method that shows a QR code or a payment link (bank transfer QR, card link, Pay with Gamma app): makes the payment request for open bills of one client, as the till's pay screen does when that method is chosen — the amount due (in cents) and the bills' codes as the reference. Answers with the holder, IBAN, amount, reference, the EPC QR text (payload), whether the bank can be checked, the provider and, for a link method, its payToken. Give the payload or link to the customer; then check_pos_payment. A link method sends the request to the Gamma app of the point of sale. Needs the POS screen. Tell the user the bills, amount and method and get an explicit yes; then confirm=true.")]
    public Task<object> PaymentRequestAsync(
        [Description("True only after the user said yes.")] bool confirm,
        [Description(PointHelp)] string pointOfSale,
        [Description("The payment method: id, code or name.")] string method,
        [Description("Optional: the ids of the bills (unpaid_pos_bills lists them).")] IReadOnlyList<Guid>? bills = null,
        [Description("Optional: every open bill of this table or place (id or exact code).")] string? table = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the bills, the amount and the payment method of the payment request");
            var (point, _, methodId, chosen) = await BillsAsync(pointOfSale, method, bills, table, ct).ConfigureAwait(false);
            var (amount, reference) = Due(chosen);
            var qr = await bank.QrAsync(point, methodId, amount, reference, ct).ConfigureAwait(false)
                ?? throw new McpException("This payment method shows no QR code or link at this point of sale (Currencies and payments › Payment methods by cost centre).");
            return new { qr.Bank, qr.Iban, qr.Bic, qr.Holder, qr.Amount, qr.Currency, qr.Reference, qr.Payload, qr.CanCheck, qr.Provider, qr.PayToken, qr.Note,
                bills = chosen.Select(b => new { b.Id, b.Code, b.Open }), next = "When the customer has paid: check_pos_payment with the same amount and reference." };
        });

    [McpServerTool(Name = "check_pos_payment", Title = "Check a bank, card or Gamma payment", ReadOnly = false, Destructive = false)]
    [Description("Checks whether the customer paid a payment request (pos_payment_request): the card gateway for a card method; otherwise a Bank of Cyprus payment link at the bank (a paid link is settled here, which pays the bills), else the bank account's money-in lines of that amount (one read of the bank), and the bank's own notices. With payToken also the link's own state (Paid with its payment, or why it could not pay the bills). Lines found are paid with pay_pos_bills_by_bank and the line's externalId. Needs the POS screen. A paid link is settled by this check: tell the user and get an explicit yes; then confirm=true.")]
    public Task<object> CheckPaymentAsync(
        [Description("True only after the user said yes.")] bool confirm,
        [Description(PointHelp)] string pointOfSale,
        [Description("The payment method: id, code or name.")] string method,
        [Description("The amount of the request.")] decimal amount,
        [Description("The reference of the request (the bills' codes).")] string reference,
        [Description("Optional: the request's payToken (link methods).")] string? payToken = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "checking the payment (a paid link pays the bills)");
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, "pos", ct).ConfigureAwait(false);
            var point = await PlaceAsync(pointOfSale, ct).ConfigureAwait(false);
            var methodRow = await MethodAsync(method, ct).ConfigureAwait(false);
            IReadOnlyList<BankPaymentLine> lines;
            string? linkStatus = null;
            if (string.Equals(methodRow.ProviderKind, "Jcc", StringComparison.OrdinalIgnoreCase))
            {
                lines = await bank.CheckCardAsync(point, methodRow.Id, amount, reference, ct).ConfigureAwait(false);
            }
            else if (await bank.CheckLinkAsync(point, methodRow.Id, amount, reference, ct).ConfigureAwait(false) is { } link)
            {
                await settlement.SettleTokenAsync(link.PayToken, ct).ConfigureAwait(false);
                (lines, linkStatus) = (link.Lines, link.Status);
            }
            else
            {
                lines = await bank.CheckAsync(point, methodRow.Id, amount, reference, new PsuPresence(null, null), ct).ConfigureAwait(false);
            }

            var notices = await bank.NoticesAsync(point, methodRow.Id, amount, reference, ct).ConfigureAwait(false);
            var company = await visibility.CompanyAsync(ct).ConfigureAwait(false);
            var till = payToken is { Length: > 0 } && company is { } c ? await links.TillStatusAsync(c, payToken, ct).ConfigureAwait(false) : null;
            return new { lines, notices, bankStatus = linkStatus, link = till,
                next = lines.Count + notices.Count == 0 ? "Not paid yet: check again in a moment." : "Pay with pay_pos_bills_by_bank and the right line's externalId (a link shown Paid has paid the bills already)." };
        });

    [McpServerTool(Name = "pay_pos_bills_by_bank", Title = "Pay a till's bills by a bank line", ReadOnly = false, Destructive = true)]
    [Description("Pays open bills of one client by the bank or card line check_pos_payment found, as the till's Paid does: the receipt is posted into the method's bank (final), that bank line is kept on the bank's statement already matched, the bills are declared to the tax authority where a fiscal service asks for it, and the payment's Gamma Wallet bill follows. The line is found again by its externalId with the same check. Needs the POS screen. Show the user the bills, the amount and the line, say it is final, and get an explicit yes; then confirm=true.")]
    public Task<object> PayByBankAsync(
        [Description("True only after the user said yes.")] bool confirm,
        [Description(PointHelp)] string pointOfSale,
        [Description("The payment method: id, code or name.")] string method,
        [Description("The externalId of the line check_pos_payment found.")] string externalId,
        [Description("Optional: the ids of the bills.")] IReadOnlyList<Guid>? bills = null,
        [Description("Optional: every open bill of this table or place.")] string? table = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the bills, the amount and the bank line, and that the payment is posted at once (final)");
            var (point, settings, methodId, chosen) = await BillsAsync(pointOfSale, method, bills, table, ct).ConfigureAwait(false);
            var (amount, reference) = Due(chosen);
            var methodRow = await MethodAsync(method, ct).ConfigureAwait(false);
            var found = string.Equals(methodRow.ProviderKind, "Jcc", StringComparison.OrdinalIgnoreCase)
                ? await bank.CheckCardAsync(point, methodId, amount, reference, ct).ConfigureAwait(false)
                : [.. await bank.NoticesAsync(point, methodId, amount, reference, ct).ConfigureAwait(false),
                    .. await bank.CheckAsync(point, methodId, amount, reference, new PsuPresence(null, null), ct).ConfigureAwait(false)];
            var line = found.FirstOrDefault(l => l.ExternalId == externalId)
                ?? throw new McpException("That line is not (or no longer) among the bank's lines for this amount: check_pos_payment again.");
            var paid = await Endpoints.PayByBankAsync(pos, bank, fiscal, wallet, new PayByBankRequest(new PayBillsRequest(settings.BillTypeId!.Value, settings.MoneyInTypeId!.Value,
                settings.CashDeskId!.Value, [.. chosen.Select(b => b.Id)], null, false, methodId, null, point), line), ct).ConfigureAwait(false);
            return new
            {
                payments = paid.Select(d => new { d.Id, d.Code, d.Posted }),
                fiscalReceipts = await fiscal.OfBillsAsync([.. chosen.Select(b => b.Id)], ct).ConfigureAwait(false),
                walletBills = await wallet.OfPaymentsAsync([.. paid.Select(d => d.Id!.Value)], ct).ConfigureAwait(false),
            };
        });

    [McpServerTool(Name = "refund_card_payment", Title = "Refund a card payment", ReadOnly = false, Destructive = true)]
    [Description("Gives money back to the card of a card payment made through a payment link (its payToken), all or part of it, through the card gateway, as the till's card refund does. Needs the POS screen. Show the user the payment and the amount and get an explicit yes; then confirm=true.")]
    public Task<object> RefundCardAsync(
        [Description("True only after the user said yes.")] bool confirm,
        [Description("The card payment link's payToken.")] string payToken,
        [Description("The amount to give back.")] decimal amount, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the card payment and the amount to refund");
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, "pos", ct).ConfigureAwait(false);
            return await bank.RefundCardAsync(payToken, amount, ct).ConfigureAwait(false);
        });

    [McpServerTool(Name = "pos_fiscal_receipts", Title = "The bills' fiscal receipts", ReadOnly = true)]
    [Description("What the tax authority answered for bills: each receipt's status (Confirmed with its codes and the QR text, Declared = sent without an answer, Refused with the errors), as the till shows after a payment. Not confirmed ones are sent again with pos_fiscal_send_again. Needs the POS screen.")]
    public Task<object> FiscalReceiptsAsync([Description("The bills' ids.")] IReadOnlyList<Guid> bills, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, "pos", ct).ConfigureAwait(false);
            return await fiscal.OfBillsAsync(bills, ct).ConfigureAwait(false);
        });

    [McpServerTool(Name = "pos_fiscal_send_again", Title = "Send a bill's fiscal receipt again", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Sends a bill's fiscal receipt that was not confirmed again, as the till's Send again: easyPos (Fiskalizimi) with the same docId, other fiscal services by their own rule; a Gamma Wallet bill held for this confirmation is sent once it is confirmed. Needs the POS screen. Tell the user which bill and get an explicit yes; then confirm=true.")]
    public Task<object> FiscalSendAgainAsync([Description("True only after the user said yes.")] bool confirm, [Description("The fiscal receipt's id.")] Guid receiptId,
        CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the bill's fiscal receipt to send again");
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, "pos", ct).ConfigureAwait(false);
            var receipt = await easyPos.IsEasyPosAsync(receiptId, ct).ConfigureAwait(false)
                ? await easyPos.SendAgainAsync(receiptId, ct).ConfigureAwait(false) : await fiscal.SendAgainAsync(receiptId, ct).ConfigureAwait(false);
            if (receipt.Status == "Confirmed" && await visibility.CompanyAsync(ct).ConfigureAwait(false) is { } company)
            {
                await wallet.ReleaseHeldAsync(company, ct).ConfigureAwait(false);
            }

            return receipt;
        });

    [McpServerTool(Name = "gamma_wallet_bills", Title = "Payments' Gamma Wallet bills", ReadOnly = false, Destructive = false)]
    [Description("The Gamma Wallet bills of payments (the reward the customer claims by scanning): action list (default) gives each one's state (Waiting with its QR text, Claimed, Held while the tax authority has not confirmed, Failed with the reason); check-claim asks Gamma whether the customer claimed it; send-again sends a Held or Failed one again. Needs the POS screen. send-again: tell the user and get an explicit yes; then confirm=true.")]
    public Task<object> WalletBillsAsync(
        [Description("list (default), check-claim or send-again.")] string action = "list",
        [Description("list: the payments' ids (pay_pos_bills answers them).")] IReadOnlyList<Guid>? payments = null,
        [Description("check-claim, send-again: the Gamma bill's id.")] Guid? walletBill = null,
        [Description("send-again: true only after the user said yes.")] bool confirm = false, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, "pos", ct).ConfigureAwait(false);
            switch (action.Trim().ToLowerInvariant())
            {
                case "list":
                    return await wallet.OfPaymentsAsync(payments ?? throw new McpException("Give the payments."), ct).ConfigureAwait(false);
                case "check-claim":
                    return await wallet.CheckClaimAsync(walletBill ?? throw new McpException("Give the walletBill."), ct).ConfigureAwait(false);
                case "send-again":
                    Erp.NeedsYes(confirm, "the Gamma bill to send again");
                    return await wallet.SendAgainAsync(walletBill ?? throw new McpException("Give the walletBill."), ct).ConfigureAwait(false);
                default:
                    throw new McpException("action is list, check-claim or send-again.");
            }
        });

    // ---------- Helpers ----------

    /// <summary>The point of sale, its settings, the method and the chosen open bills (one client, as one payment pays one client's bills).</summary>
    private async Task<(Guid Point, PosSettingsDto Settings, Guid Method, IReadOnlyList<UnpaidBillDto> Bills)> BillsAsync(string pointOfSale, string method,
        IReadOnlyList<Guid>? bills, string? table, CancellationToken ct)
    {
        Erp.NeedsPlace(request);
        await Registers.Screen(visibility, "pos", ct).ConfigureAwait(false);
        var point = await PlaceAsync(pointOfSale, ct).ConfigureAwait(false);
        var settings = await pos.SettingsAsync(point, Registers.English, ct).ConfigureAwait(false);
        if (settings.BillTypeId is not { } billType || settings.MoneyInTypeId is null || settings.CashDeskId is null)
        {
            throw new McpException($"The point of sale is not set up to take money yet; missing: {string.Join(", ", settings.Missing)}.");
        }

        if (table is null && bills is not { Count: > 0 })
        {
            throw new McpException("Name the bills or a table.");
        }

        var tableId = table is null ? (Guid?)null : await PlaceAsync(table, ct).ConfigureAwait(false);
        var open = await pos.UnpaidAsync(billType, null, tableId, ct, settings.PointOfSaleId ?? point).ConfigureAwait(false);
        var chosen = tableId is not null ? open : [.. open.Where(b => bills!.Contains(b.Id))];
        if (chosen.Count == 0 || chosen.Select(b => b.ClientId).Distinct().Count() != 1)
        {
            throw new McpException("One payment pays the open bills of one client: name open bills of the same client.");
        }

        var methodId = (await MethodAsync(method, ct).ConfigureAwait(false)).Id;
        return (settings.PointOfSaleId ?? point, settings, methodId, chosen);
    }

    /// <summary>The amount due in cents and the bills' codes as the reference, as the till builds them.</summary>
    private static (decimal Amount, string Reference) Due(IReadOnlyList<UnpaidBillDto> bills)
    {
        var reference = string.Join(' ', bills.Select(b => b.Code).Where(c => !string.IsNullOrEmpty(c)));
        return (decimal.Round(bills.Sum(b => b.Open), 2, MidpointRounding.AwayFromZero), reference.Length > 140 ? reference[..140] : reference);
    }

    private async Task<Guid> PlaceAsync(string given, CancellationToken ct) =>
        await Registers.ElementAsync(s => Registers.CostCenters(db, request, visibility).LookupAsync(null, null, s, Registers.English, 1, Registers.MaxPage, ct), given, "cost centre")
            .ConfigureAwait(false);

    private async Task<PaymentMethod> MethodAsync(string given, CancellationToken ct)
    {
        var key = given.Trim();
        var methods = await db.Set<PaymentMethod>().AsNoTracking().Where(m => m.Active).ToListAsync(ct).ConfigureAwait(false);
        var found = methods.Where(m => Registers.Is(m.Id, key) || string.Equals(m.Code, key, StringComparison.OrdinalIgnoreCase)
            || string.Equals(m.Name?.In(Registers.English), key, StringComparison.OrdinalIgnoreCase)).ToList();
        return found.Count == 1 ? found[0]
            : throw new McpException($"No single payment method \"{key}\". Known: {string.Join(", ", methods.Select(m => m.Code ?? m.Name?.In(Registers.English)))}.");
    }
}
