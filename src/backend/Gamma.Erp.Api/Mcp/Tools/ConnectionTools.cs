using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Banking;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Gamma.Erp.Api.Mcp.Tools;

/// <summary>
/// The company's outside connections through Claude (the founder, 2026-12-19): open banking, the card gateway, Gamma Wallet, e-invoicing and the tax
/// authority (other than Fiskalizimi). The same services as their settings screens; administrators only. The open banking private key is set only on its
/// screen, never through a chat. Passwords, secrets, tokens and certificates
/// are taken only with an explicit yes, sealed by the server and never given back: what a tool answers says only whether one is set.
/// </summary>
[McpServerToolType]
public sealed class ConnectionTools(BankProviders bank, CardProviders card, WalletProviders wallet, EInvoiceProviders einvoicing,
    FiscalProviders fiscal)
{
    private const string KeyOnScreen = "The open banking private key is set only on the screen Currencies and payments › Open banking, never through a chat: ask the user to save the provider with its key there first; this tool then changes the other settings.";
    private const string SecretNote = " Say only that a secret is given, never repeat it back.";

    [Administrator]
    [McpServerTool(Name = "connections", Title = "The company's outside connections", ReadOnly = true)]
    [Description("The company's connections as set: open banking (provider, environment, application id, whether the key is set, redirect, payments), card gateway (JCC), Gamma Wallet (business, currency, whether the token is set), e-invoicing (network, client id, codes) and the tax authority (kind, issuer tax number, codes); never a key, password, secret, token or certificate. Also the kinds the ERP has adapters for. Albania's easyPos is the fiskalizimi tool. Administrators only.")]
    public Task<object> ConnectionsAsync(CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            return new
            {
                openBanking = await bank.GetAsync(ct).ConfigureAwait(false),
                openBankingKinds = BankProviders.Kinds,
                maxAccessDays = BankProviders.MaxAccessDays,
                card = await card.GetAsync(ct).ConfigureAwait(false),
                gammaWallet = await wallet.GetAsync(ct).ConfigureAwait(false),
                eInvoicing = await einvoicing.GetAsync(ct).ConfigureAwait(false),
                fiscal = await fiscal.GetAsync(ct).ConfigureAwait(false),
                fiscalKinds = fiscal.Kinds(),
            };
        });

    [Administrator]
    [McpServerTool(Name = "save_open_banking", Title = "Set the open banking provider", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Sets the company's open banking provider (connections lists the kinds): what is left out keeps its saved value; the private key (or Bank of Cyprus client secret) is never taken here: it is set only on the screen Currencies and payments › Open banking, so a new provider or another kind is first saved there with its key, after which this tool changes the rest. Payments: paymentsEnabled turns bank payment links on, with their return page and minutes. Administrators only. Show the user every change and get an explicit yes; then confirm=true." + SecretNote)]
    public Task<object> SaveOpenBankingAsync(
        [Description("True only after the user said yes.")] bool confirm,
        [Description("Optional: the provider kind (connections › openBankingKinds).")] string? kind = null,
        [Description("Optional: the application id at the provider.")] string? applicationId = null,
        [Description("Optional: the redirect URL registered at the provider.")] string? redirectUrl = null,
        [Description("Optional: Sandbox or Production.")] string? environment = null,
        [Description("Optional: days a bank consent lasts.")] int? accessDays = null,
        [Description("Optional: a name for the connection.")] string? name = null,
        [Description("Optional: the provider's API address (https).")] string? apiBase = null,
        [Description("Optional: the secret the provider signs its answers with. Left out: kept.")] string? responseSecret = null,
        [Description("Optional: bank payment links on or off.")] bool? paymentsEnabled = null,
        [Description("Optional: the page the payer returns to.")] string? paymentReturnUrl = null,
        [Description("Optional: minutes a payment link is open.")] int? paymentLinkMinutes = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the open banking settings to change");
            var now = await bank.GetAsync(ct).ConfigureAwait(false);
            if (now is null || !now.KeySet || (kind is not null && !string.Equals(kind, now.Kind, StringComparison.OrdinalIgnoreCase)))
            {
                throw new McpException(KeyOnScreen);
            }

            return await bank.SaveAsync(new BankProviderInput(kind ?? now.Kind,
                applicationId ?? now.ApplicationId, null, redirectUrl ?? now?.RedirectUrl,
                environment ?? now?.Environment, accessDays ?? now?.AccessDays, name ?? now?.Name, apiBase ?? now?.ApiBase, responseSecret,
                paymentsEnabled ?? now?.PaymentsEnabled, paymentReturnUrl ?? now?.PaymentReturnUrl, paymentLinkMinutes ?? now?.PaymentLinkMinutes), ct).ConfigureAwait(false);
        });

    [Administrator]
    [McpServerTool(Name = "save_card_payments", Title = "Set the card gateway", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Sets the company's card gateway (JCC): what is left out keeps its saved value; a new one needs the API user (<login>-api), its password and the callback key. Administrators only. Show the user every change and get an explicit yes; then confirm=true." + SecretNote)]
    public Task<object> SaveCardAsync(
        [Description("True only after the user said yes.")] bool confirm,
        [Description("Optional: the merchant's API user.")] string? apiUser = null,
        [Description("Optional: its password. Left out: kept.")] string? password = null,
        [Description("Optional: the callback key. Left out: kept.")] string? callbackKey = null,
        [Description("Optional: the page the payer returns to.")] string? returnUrl = null,
        [Description("Optional: the gateway's API address (https).")] string? apiBase = null,
        [Description("Optional: Test or Production.")] string? environment = null,
        [Description("Optional: a name for the connection.")] string? name = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the card gateway settings to change");
            var now = await card.GetAsync(ct).ConfigureAwait(false);
            return await card.SaveAsync(new CardProviderInput(apiUser ?? now?.ApiUser ?? throw new McpException("Give the apiUser."), password, callbackKey,
                returnUrl ?? now?.ReturnUrl, apiBase ?? now?.ApiBase, environment ?? now?.Environment, name ?? now?.Name, now?.Kind ?? JccConnector.KindName), ct)
                .ConfigureAwait(false);
        });

    [Administrator]
    [McpServerTool(Name = "switch_off_connection", Title = "Switch an outside connection off", ReadOnly = false, Destructive = true, Idempotent = true)]
    [Description("Switches the company's open-banking provider (its bank connections can no longer read the bank) , card gateway (card payments stop) or e-invoicing network (invoices can no longer be sent or checked) off until set again. Nothing else is deleted. Administrators only. Tell the user what stops and get an explicit yes; then confirm=true.")]
    public Task<object> SwitchOffAsync([Description("True only after the user said yes.")] bool confirm, [Description("open-banking, card or e-invoicing.")] string which,
        CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the connection to switch off");
            switch (which.Trim().ToLowerInvariant())
            {
                case "open-banking":
                    await bank.SwitchOffAsync(ct).ConfigureAwait(false);
                    break;
                case "card":
                    await card.SwitchOffAsync(ct).ConfigureAwait(false);
                    break;
                case "e-invoicing":
                    await einvoicing.SwitchOffAsync(ct).ConfigureAwait(false);
                    break;
                default:
                    throw new McpException("which is open-banking, card or e-invoicing.");
            }

            return new { switchedOff = which };
        });

    [Administrator]
    [McpServerTool(Name = "save_gamma_wallet_connection", Title = "Set the Gamma Wallet connection", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Sets the company's Gamma Wallet connection: the retailer's integration token (GWINT_…, from Gamma Business) is checked with Gamma, sealed and never given back; the answer names the Gamma business and its currency. Left out, the saved token is kept. Administrators only. Get an explicit yes; then confirm=true." + SecretNote)]
    public Task<object> SaveWalletAsync(
        [Description("True only after the user said yes.")] bool confirm,
        [Description("Optional: the GWINT_ token. Left out: kept.")] string? token = null,
        [Description("Optional: Gamma's API address (https); left out the saved or default one.")] string? apiBase = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the Gamma Wallet connection");
            return await wallet.SaveAsync(new WalletProviderInput(token, apiBase), ct).ConfigureAwait(false);
        });

    [Administrator]
    [McpServerTool(Name = "einvoicing_setup", Title = "The e-invoicing settings and choices (Cyprus)", ReadOnly = true)]
    [Description("Cyprus only: whether the company may use Jinius (its country), its connection and codes, and what they are chosen from: Jinius's VAT and unit codes, the company's VAT groups, units, document types, cost centres and the properties that may hold a tax number. A company of another country gets the reason it may not. Administrators only.")]
    public Task<object> EInvoicingSetupAsync([Description("Optional: the language of the names, e.g. en or el.")] string? language = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () => await einvoicing.SetupAsync(language ?? "en", ct).ConfigureAwait(false));

    [Administrator]
    [McpServerTool(Name = "save_einvoicing", Title = "Set the e-invoicing connection", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Cyprus only (a company of another country is refused): sets the company's e-invoicing network connection (Jinius): what is left out keeps its saved value; a new one needs the API address, client id and client secret. codes is merged into the saved codes key by key (each given key replaces that key whole), e.g. documentTypes, the properties holding the tax numbers, the network's VAT and unit codes; read einvoicing_setup first. Then test_einvoicing. Administrators only. Show the user every change and get an explicit yes; then confirm=true." + SecretNote)]
    public Task<object> SaveEInvoicingAsync(
        [Description("True only after the user said yes.")] bool confirm,
        [Description("Optional: the network's API address (https).")] string? apiBase = null,
        [Description("Optional: the client id.")] string? clientId = null,
        [Description("Optional: the client secret. Left out: kept.")] string? clientSecret = null,
        [Description("Optional: codes to merge, as a JSON object.")] Dictionary<string, JsonElement>? codes = null,
        [Description("Optional: Test or Production.")] string? environment = null,
        [Description("Optional: a name for the connection.")] string? name = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the e-invoicing settings to change");
            var now = await einvoicing.GetAsync(ct).ConfigureAwait(false);
            return await einvoicing.SaveAsync(new EInvoiceProviderInput(apiBase ?? now?.ApiBase ?? throw new McpException("Give the apiBase."),
                clientId ?? now?.ClientId ?? throw new McpException("Give the clientId."), Merge(now?.Codes, codes), clientSecret, environment ?? now?.Environment,
                name ?? now?.Name, now?.Kind), ct).ConfigureAwait(false);
        });

    [Administrator]
    [McpServerTool(Name = "test_einvoicing", Title = "Test the e-invoicing connection", ReadOnly = true)]
    [Description("Tests the e-invoicing connection: whether the network gives a token, and whether it knows the company by the tax numbers its properties hold. Administrators only.")]
    public Task<object> TestEInvoicingAsync(CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            return await einvoicing.TestAsync(ct).ConfigureAwait(false);
        });

    [Administrator]
    [McpServerTool(Name = "save_fiscal_connection", Title = "Set the tax authority connection", ReadOnly = false, Destructive = false, Idempotent = true)]
    [Description("Sets the company's tax authority connection for the countries with an adapter (connections › fiscalKinds; Albania uses save_fiskalizimi): what is left out keeps its saved value; kind, API address and issuer tax number are needed, the certificate (base64) when the kind asks for one. codes is merged into the saved codes key by key; read connections first. Administrators only. Show the user every change and get an explicit yes; then confirm=true." + SecretNote)]
    public Task<object> SaveFiscalAsync(
        [Description("True only after the user said yes.")] bool confirm,
        [Description("Optional: the kind (connections › fiscalKinds).")] string? kind = null,
        [Description("Optional: the authority's API address (https).")] string? apiBase = null,
        [Description("Optional: the issuer's tax number.")] string? issuerTaxNumber = null,
        [Description("Optional: codes to merge, as a JSON object.")] Dictionary<string, JsonElement>? codes = null,
        [Description("Optional: the certificate, base64. Left out: kept.")] string? certificate = null,
        [Description("Optional: the certificate's number.")] string? certificateNumber = null,
        [Description("Optional: the software code the authority gave.")] string? softwareCode = null,
        [Description("Optional: Test or Production.")] string? environment = null,
        [Description("Optional: a name for the connection.")] string? name = null, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the tax authority settings to change");
            var now = await fiscal.GetAsync(ct).ConfigureAwait(false);
            return await fiscal.SaveAsync(new FiscalProviderInput(kind ?? now?.Kind ?? throw new McpException("Give the kind."),
                apiBase ?? now?.ApiBase ?? throw new McpException("Give the apiBase."), issuerTaxNumber ?? now?.IssuerTaxNumber ?? throw new McpException("Give the issuerTaxNumber."),
                Merge(now?.Codes, codes), certificate, certificateNumber ?? now?.CertificateNumber, softwareCode ?? now?.SoftwareCode, environment ?? now?.Environment,
                name ?? now?.Name), ct).ConfigureAwait(false);
        });

    /// <summary>The saved codes with the given keys replaced whole.</summary>
    private static JsonObject Merge(JsonNode? saved, Dictionary<string, JsonElement>? given)
    {
        var merged = saved?.DeepClone() as JsonObject ?? [];
        foreach (var (key, value) in given ?? [])
        {
            merged[key] = JsonNode.Parse(value.GetRawText());
        }

        return merged;
    }
}
