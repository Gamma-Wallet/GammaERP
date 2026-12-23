using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace Gamma.Erp.Services.Fiscalisation;

/// <summary>
/// easyPos's answer to one call: done (the completion code is there), refused (fix it first), or not answered / not finished (send the same docId again).
/// </summary>
/// <param name="Status">The HTTP status; empty when easyPos could not be reached.</param>
/// <param name="Json">The body as given (the answer, or the error body).</param>
/// <param name="Error">The first error, as easyPos or the tax system wrote it (usually Albanian).</param>
/// <param name="Retryable">Sending the same request again may finish it: no answer, 5xx, a busy device, or a tax system server error.</param>
public sealed record EasyPosResult(HttpStatusCode? Status, JsonNode? Json, string? Error, bool Retryable)
{
    public bool Answered => Status == HttpStatusCode.OK && Json is not null;

    /// <summary>The value of a field of the answer, as text.</summary>
    public string? Text(string field) => Json?[field] is JsonValue v ? v.ToString() : null;
}

/// <summary>
/// The easyPos Cloud Fiscalization API (https://easypos.al/api/cloud, v2.4.0): every call is a POST of JSON with the device's bearer token, which names the
/// business and the device. It keeps nothing; <see cref="EasyPosFiscalisation"/> keeps the docId and the exact body before the first call.
/// </summary>
public sealed class EasyPosClient(HttpClient http)
{
    /// <summary>The tax system's answer when today's opening cash was not reported before a cash bill: report it, then send the same bill again.</summary>
    public const string MissingOpeningCash = "Nuk është bërë raportimi i balancës ditore";

    /// <summary>The device is busy with another request of the same kind (10 seconds at most).</summary>
    public const string Busy = "Një kërkesë tjetër po përpunohet";

    /// <summary>The status lookup's answer for a docId the business does not have.</summary>
    public const string NotFound = "Fatura nuk gjendet";

    public Task<EasyPosResult> RegisterAsync(EasyPosConnection c, JsonNode body, CancellationToken ct) => PostAsync(c, "/invoice/register", body, ct);

    public Task<EasyPosResult> CancelAsync(EasyPosConnection c, JsonNode body, CancellationToken ct) => PostAsync(c, "/invoice/cancel", body, ct);

    public Task<EasyPosResult> StatusAsync(EasyPosConnection c, string docId, CancellationToken ct) =>
        PostAsync(c, "/invoice/status", new JsonObject { ["docId"] = docId }, ct);

    /// <summary>A4 (PDF), receipt (PNG, paper 58/80/110) or eInvoice (the tax system's PDF), as base64.</summary>
    public Task<EasyPosResult> PdfAsync(EasyPosConnection c, string iic, string pdfType, int? paperWidth, string? lang, CancellationToken ct)
    {
        var body = new JsonObject { ["iic"] = iic, ["pdfType"] = pdfType };
        if (paperWidth is { } width)
        {
            body["paperWidth"] = width;
        }

        if (lang is { Length: > 0 })
        {
            body["lang"] = lang;
        }

        return PostAsync(c, "/invoice/pdf", body, ct);
    }

    /// <summary>A cash report: initiate (the day's opening cash), deposit or withdraw.</summary>
    public Task<EasyPosResult> BalanceAsync(EasyPosConnection c, string kind, JsonNode body, CancellationToken ct) => PostAsync(c, "/balance/" + kind, body, ct);

    public Task<EasyPosResult> OperatorsAsync(EasyPosConnection c, CancellationToken ct) => PostAsync(c, "/utilities/get-operators", new JsonObject(), ct);

    public Task<EasyPosResult> TaxpayersAsync(EasyPosConnection c, string searchTerm, CancellationToken ct) =>
        PostAsync(c, "/utilities/get-taxpayers", new JsonObject { ["searchTerm"] = searchTerm }, ct);

    /// <summary>The invoices the business's suppliers registered with it as the buyer: a period's page (no lines), or one invoice with its lines by FIC.</summary>
    public Task<EasyPosResult> PurchasesAsync(EasyPosConnection c, JsonNode body, CancellationToken ct) => PostAsync(c, "/utilities/cis-invoices/purchases", body, ct);

    private async Task<EasyPosResult> PostAsync(EasyPosConnection c, string path, JsonNode body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, c.ApiBase.TrimEnd('/') + path) { Content = JsonContent.Create(body) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", c.Token);
        if (c.IntegrationApp is { Length: > 0 } app)
        {
            request.Headers.TryAddWithoutValidation("integration-app", app);
        }

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct).ConfigureAwait(false);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            return new EasyPosResult(null, null, "easyPos can't be reached: " + e.Message, true);
        }

        using (response)
        {
            JsonNode? json = null;
            try
            {
                json = await response.Content.ReadFromJsonAsync<JsonNode>(ct).ConfigureAwait(false);
            }
            catch (System.Text.Json.JsonException)
            {
                // Not JSON.
            }

            var status = response.StatusCode;
            if ((int)status >= 500)
            {
                return new EasyPosResult(status, json, $"easyPos answered {(int)status}.", true);
            }

            if (status == HttpStatusCode.Unauthorized)
            {
                return new EasyPosResult(status, json, "easyPos does not recognise the token in this environment (Fiskalizimi, connection).", false);
            }

            if (status != HttpStatusCode.OK)
            {
                var message = Message(json) ?? $"easyPos answered {(int)status}.";
                return new EasyPosResult(status, json, message, message.Contains(Busy, StringComparison.Ordinal));
            }

            // A 200 can still carry the tax system's error for the document (not finished). Lists (operators, taxpayers, purchases) come as a bare array.
            return (json as JsonObject)?["error"] is JsonObject error ? Failed(status, json, error) : new EasyPosResult(status, json, null, false);
        }
    }

    private static EasyPosResult Failed(HttpStatusCode status, JsonNode json, JsonObject error)
    {
        var cis = error["cisError"];
        var other = (string?)error["otherError"];
        var text = cis is not null ? string.Join(" ", new[] { (string?)cis["faultCode"], (string?)cis["faultString"] }.Where(s => !string.IsNullOrWhiteSpace(s)))
            : other ?? error.ToJsonString();
        var retry = other is not null || (string?)cis?["faultEnv"] == "env:SERVER";
        return new EasyPosResult(status, json, string.IsNullOrWhiteSpace(text) ? "The tax system did not finish the document." : text, retry);
    }

    private static string? Message(JsonNode? json) =>
        json is JsonObject o ? ((string?)o["message"] is { } m ? ((string?)o["field"] is { } f ? $"{f}: {m}" : m) : null)?.Replace("<br>", "; ", StringComparison.Ordinal) : null;
}

/// <summary>Where and with which token the company's device is reached (the token opened from its seal for this call only).</summary>
public sealed record EasyPosConnection(string ApiBase, string Token, string? IntegrationApp);
