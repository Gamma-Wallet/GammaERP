using Gamma.Erp.Services;

namespace Gamma.Erp.Api;

/// <summary>
/// The services' refusals as problem details: 403 when the request lacks the right, 422 otherwise, with the reason per field (each starting
/// with its code, e.g. "StockError: …"), in the language the request names.
/// </summary>
public sealed class ErrorMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext http)
    {
        ArgumentNullException.ThrowIfNull(http);
        try
        {
            await next(http).ConfigureAwait(false);
        }
        catch (ValidationException refused) when (!http.Response.HasStarted)
        {
            var status = refused.Errors.ContainsKey("rights") ? StatusCodes.Status403Forbidden : StatusCodes.Status422UnprocessableEntity;
            await WriteAsync(http, refused, status, status == StatusCodes.Status403Forbidden ? "Not allowed" : "Refused").ConfigureAwait(false);
        }
        catch (Exception failure) when (!http.Response.HasStarted && ErrorCodes.Conflict(failure) is { } conflict)
        {
            // Another save got there first (a changed row, a unique row, postings waiting on each other), or a posting waited past its limit
            // (busy): nothing was written; 409, not 500.
            await WriteAsync(http, conflict, StatusCodes.Status409Conflict, conflict.Errors.ContainsKey("busy") ? "Busy" : "Changed meanwhile").ConfigureAwait(false);
        }
    }

    private static Task WriteAsync(HttpContext http, ValidationException refused, int status, string title)
    {
        var language = http.Request.Query["language"].ToString();
        return Results.ValidationProblem(refused.Errors.ToDictionary(e => e.Key, e => new[] { Messages.Translate(e.Value, language) }), statusCode: status, title: title)
            .ExecuteAsync(http);
    }
}
