using System.ComponentModel;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Banking;
using Gamma.Erp.Services.Entities;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Gamma.Erp.Api.Mcp.Tools;

/// <summary>
/// B2B e-invoices through Claude (the founder, 2026-12-19: every action of the ERP also from Claude): Send and Check a posted sales invoice, the invoices
/// suppliers sent with Approve, Reject and Enter (a draft purchase invoice), and whether a partner is on the network. The same services as the documents
/// screen; every exchange is a person's yes.
/// </summary>
[McpServerToolType]
public sealed class EInvoiceTools(RequestContext request, Visibility visibility, EInvoices einvoices, EInvoiceProviders providers)
{
    [Screen("documents")]
    [McpServerTool(Name = "einvoice_of_document", Title = "A document's e-invoice", ReadOnly = true)]
    [Description("Whether a posted sales document may go to the e-invoicing network (the company has a connection and its codes allow the document's type), the network's name, and what was sent and last heard of it (status, payment status, errors). Needs the documents screen.")]
    public Task<object> OfDocumentAsync([Description("The document's id.")] Guid documentId, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            return await einvoices.OfDocumentAsync(documentId, ct).ConfigureAwait(false);
        });

    [Screen("documents")]
    [McpServerTool(Name = "send_einvoice", Title = "Send a sales invoice as an e-invoice", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Sends a posted sales invoice to the e-invoicing network as a structured e-invoice with its PDF; one already sent is not sent twice. The buyer must be on the network (einvoice_partner). Needs the documents screen. Tell the user the invoice and the buyer and get an explicit yes; then confirm=true.")]
    public Task<object> SendAsync([Description("True only after the user said yes.")] bool confirm, [Description("The posted sales invoice's id.")] Guid documentId,
        CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the invoice to send to the e-invoicing network");
            Erp.NeedsPlace(request);
            return await einvoices.SendAsync(documentId, ct).ConfigureAwait(false);
        });

    [Screen("documents")]
    [McpServerTool(Name = "check_einvoice", Title = "Check a sent e-invoice", ReadOnly = false, Destructive = false)]
    [Description("Asks the network what became of a sent e-invoice. When the network shows it paid, the payment is booked against that invoice in full, as a payment line naming it. Needs the documents screen. Say that a paid invoice gets its payment booked and get an explicit yes; then confirm=true.")]
    public Task<object> CheckAsync([Description("True only after the user said yes.")] bool confirm, [Description("The sales invoice's id.")] Guid documentId,
        CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "checking the e-invoice (a paid one gets its payment booked)");
            Erp.NeedsPlace(request);
            return await einvoices.CheckAsync(documentId, ct).ConfigureAwait(false);
        });

    [Screen("documents")]
    [McpServerTool(Name = "received_einvoices", Title = "E-invoices suppliers sent", ReadOnly = true)]
    [Description("The e-invoices suppliers sent the company through the network (one read of the network): each one's id (linkId), number, supplier, amount, status and the purchase document made from it. Act on one with act_on_received_einvoice. Needs the documents screen.")]
    public Task<object> ReceivedAsync(CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            return await einvoices.ReceivedAsync(ct).ConfigureAwait(false);
        });

    [Screen("documents")]
    [McpServerTool(Name = "act_on_received_einvoice", Title = "Approve, reject or enter a received e-invoice", ReadOnly = false, Destructive = false)]
    [Description("For an e-invoice a supplier sent: approve (the supplier is told it is accepted), reject (with the reason the supplier reads) or enter (made into a DRAFT purchase invoice, never posted, to check and post on the documents screen). Needs the documents screen. Tell the user the invoice and the action and get an explicit yes; then confirm=true.")]
    public Task<object> ActAsync(
        [Description("True only after the user said yes.")] bool confirm,
        [Description("The received e-invoice's linkId (received_einvoices).")] Guid linkId,
        [Description("approve, reject or enter.")] string action,
        [Description("reject: the reason the supplier reads.")] string? reason = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the received e-invoice and what to do with it");
            Erp.NeedsPlace(request);
            return action.Trim().ToLowerInvariant() switch
            {
                "approve" => await einvoices.ApproveAsync(linkId, ct).ConfigureAwait(false),
                "reject" => await einvoices.RejectAsync(linkId, reason, ct).ConfigureAwait(false),
                "enter" => await einvoices.EnterAsync(linkId, ct).ConfigureAwait(false),
                _ => throw new McpException("action is approve, reject or enter."),
            };
        });

    [Screen("documents")]
    [McpServerTool(Name = "einvoice_partner", Title = "Is a partner on the e-invoicing network", ReadOnly = true)]
    [Description("Whether the network knows a client or supplier by the tax numbers its properties hold (VAT, tax id, registration number), and the name the network has for it. Needs the documents screen.")]
    public Task<object> PartnerAsync([Description("The partner's id.")] Guid partnerId, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            return await providers.PartnerAsync(partnerId, ct).ConfigureAwait(false);
        });

    private async Task NeedsScreenAsync(CancellationToken ct)
    {
        Erp.NeedsPlace(request);
        await Registers.Screen(visibility, "documents", ct).ConfigureAwait(false);
    }
}
