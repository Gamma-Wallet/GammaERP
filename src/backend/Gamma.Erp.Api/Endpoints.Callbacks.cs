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
    private static void MapCallbacks(WebApplication app, RouteGroupBuilder api)
    {
        // The bank's signed "payment received" message (confirmation 1, the founder 2026-11-16): no sign-in; the signature is the company's secret. It
        // only writes a bank notice. Answers 2xx when kept (or already held) so the bank stops retrying, 4xx when refused.
        app.MapPost("/api/bank-responses/{providerId:guid}", async (Gamma.Erp.Services.Banking.BankNotices s, Gamma.Erp.Services.Banking.PaymentLinks links,
            Banking.PaymentLinkSettlement settle, HttpContext http, Guid providerId, CancellationToken ct) =>
        {
            if (http.Request.ContentLength is > Gamma.Erp.Services.Banking.BankNotices.MaxBodyBytes)
            {
                return Results.Problem("The message is too large.", statusCode: StatusCodes.Status413PayloadTooLarge);
            }

            using var reader = new StreamReader(http.Request.Body, System.Text.Encoding.UTF8);
            var buffer = new char[Gamma.Erp.Services.Banking.BankNotices.MaxBodyBytes + 1];
            var read = await reader.ReadBlockAsync(buffer, ct);
            if (read > Gamma.Erp.Services.Banking.BankNotices.MaxBodyBytes)
            {
                return Results.Problem("The message is too large.", statusCode: StatusCodes.Status413PayloadTooLarge);
            }

            var result = await s.ReceiveAsync(providerId, http.Request.Headers["X-Bank-Timestamp"].ToString(), http.Request.Headers["X-Bank-Signature"].ToString(),
                new string(buffer, 0, read), ct);
            // Plan 10: money on the shop's account for an open "Pay with Gamma app" request pays its bills now (its method pays on confirmation).
            if (result.NoticeId is { } kept && await links.MatchNoticeAsync(kept, ct) is { } token)
            {
                await settle.SettleTokenAsync(token, ct);
            }

            return result.Kept ? Results.Ok(new { received = true, message = result.Message }) : Results.Problem(result.Message, statusCode: result.Status);
        }).AllowAnonymous().DisableAntiforgery().WithTags("open banking");

        // JCC's callback (no sign-in; the checksum is the merchant's key): GET with the parameters in the query, or POST as a form. It only writes a card
        // notice. 200 when taken (JCC stops retrying), 401 for a wrong checksum.
        async Task<IResult> CardCallback(Gamma.Erp.Services.Banking.PaymentLinks s, Banking.PaymentLinkSettlement settle, HttpContext http, Guid providerId, CancellationToken ct)
        {
            var parameters = http.Request.Query.ToDictionary(q => q.Key, q => q.Value.ToString(), StringComparer.Ordinal);
            if (http.Request.HasFormContentType)
            {
                foreach (var f in await http.Request.ReadFormAsync(ct))
                {
                    parameters[f.Key] = f.Value.ToString();
                }
            }

            var status = await s.CardCallbackAsync(providerId, parameters, ct);
            if (status == 200)
            {
                // A paid order pays its bill now when its method says so (the founder, 2026-11-19).
                await settle.SettleOrderAsync(parameters.GetValueOrDefault("mdOrder"), ct);
            }

            return status == 200 ? Results.Ok() : Results.StatusCode(status);
        }

        app.MapGet("/api/card-callbacks/{providerId:guid}", CardCallback).AllowAnonymous().WithTags("open banking");
        app.MapPost("/api/card-callbacks/{providerId:guid}", CardCallback).AllowAnonymous().DisableAntiforgery().WithTags("open banking");
    }
}
