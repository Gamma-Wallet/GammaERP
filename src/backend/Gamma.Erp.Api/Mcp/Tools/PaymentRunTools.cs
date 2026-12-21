using System.ComponentModel;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Banking;
using Gamma.Erp.Services.Entities;
using ModelContextProtocol.Server;

namespace Gamma.Erp.Api.Mcp.Tools;

/// <summary>Payment runs and SEPA files through Claude (the founder's approval of the open-gaps plan, 2026-12-21): the same service as the Payment run screen.</summary>
[McpServerToolType]
public sealed class PaymentRunTools(RequestContext request, Visibility visibility, PaymentRuns runs)
{
    private const string Screen = "payment-run";

    [McpServerTool(Name = "payment_run_preview", Title = "Payment run: open supplier invoices due", ReadOnly = true)]
    [Description("Lists the open supplier invoices due by a day (all suppliers, or the ones given), most overdue first: code, dates, days overdue, supplier, currency, what is open in the invoice's currency and in the company's, and the supplier's IBAN and BIC (empty when the supplier has none: a SEPA file then refuses it). Changes nothing. Needs the Payment run screen.")]
    public Task<object> PaymentRunPreviewAsync(
        [Description("The due day (yyyy-mm-dd): invoices due on or before it.")] DateOnly dueBy,
        [Description("Optional: only these suppliers' ids.")] Guid[]? partnerIds = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, Screen, ct).ConfigureAwait(false);
            return await runs.PreviewAsync(dueBy, partnerIds, ct).ConfigureAwait(false);
        });

    [McpServerTool(Name = "payment_run_make_draft", Title = "Payment run: make the draft payments", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Makes DRAFT payments (never posted) for the invoices given: one payment per supplier from the bank account given, one line per invoice paying all that is open on it (a foreign-currency invoice in its own currency, so posting books the exchange difference). All are made or none. Post them with post_document, then make the bank file with sepa_file. Show the user the invoices, the bank account and the day and get an explicit yes; then confirm=true. Needs the Payment run screen.")]
    public Task<object> PaymentRunMakeDraftAsync(
        [Description("True only after the user said yes.")] bool confirm,
        [Description("The bank account cost centre that pays (bank_accounts lists them).")] Guid bankId,
        [Description("The payment day (yyyy-mm-dd).")] DateOnly date,
        [Description("The invoices' ids from payment_run_preview.")] Guid[] documentIds, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the invoices to pay, the bank account and the day");
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, Screen, ct).ConfigureAwait(false);
            var drafts = await runs.MakeDraftsAsync(new PaymentRunInput(bankId, date, documentIds ?? []), ct).ConfigureAwait(false);
            return new { drafts, posted = false };
        });

    [McpServerTool(Name = "sepa_file", Title = "SEPA credit transfer file of payments", ReadOnly = true)]
    [Description("Writes the SEPA credit transfer file (ISO 20022 pain.001.001.09) of approved or posted payments: one transfer per line to the payment's supplier, the invoice code as the remittance, from the bank account's IBAN. Euro only. Refused, naming them, for drafts, reversed payments, a bank account or supplier without IBAN, or lines in another currency. Returns the file name and the XML as text for the user to upload to their bank. Changes nothing. Needs the Payment run screen.")]
    public Task<object> SepaFileAsync([Description("The payments' ids.")] Guid[] paymentIds, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, Screen, ct).ConfigureAwait(false);
            return await runs.SepaAsync(paymentIds ?? [], ct).ConfigureAwait(false);
        });
}
