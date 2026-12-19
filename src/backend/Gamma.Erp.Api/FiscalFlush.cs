using Gamma.Erp.Services.Fiscalisation;

namespace Gamma.Erp.Api;

/// <summary>
/// Fiskalizimi (the founder, 2026-12-19): the documents a request posted are reported to the tax system once its database work is done. On the API it runs
/// before the answer is written, so the till asking for the bill's fiscal receipt right after finds it; the middleware catches what other routes posted
/// (the bank's notice of a paid payment link, the MCP tools). easyPos's answer never fails the request: a bill it did not confirm shows Not fiscalised.
/// </summary>
public static partial class FiscalFlush
{
    /// <summary>The filter for the API group.</summary>
    public static async ValueTask<object?> FilterAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        try
        {
            return await next(context);
        }
        finally
        {
            await FlushAsync(context.HttpContext);
        }
    }

    /// <summary>The middleware: whatever is still noted after the request.</summary>
    public static async Task MiddlewareAsync(HttpContext http, RequestDelegate next)
    {
        ArgumentNullException.ThrowIfNull(http);
        ArgumentNullException.ThrowIfNull(next);
        try
        {
            await next(http);
        }
        finally
        {
            await FlushAsync(http);
        }
    }

    private static async Task FlushAsync(HttpContext http)
    {
        var posted = http.RequestServices.GetService<PostedDocuments>();
        var ids = posted?.Take() ?? [];
        if (ids.Count == 0)
        {
            return;
        }

        try
        {
            await http.RequestServices.GetRequiredService<EasyPosFiscalisation>().ReportPostedAsync(ids, CancellationToken.None);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            Failed(http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(FiscalFlush)), ids.Count, e);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Fiskalizimi: {Count} posted documents could not be reported.")]
    private static partial void Failed(ILogger logger, int count, Exception error);
}
