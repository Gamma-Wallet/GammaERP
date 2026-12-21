namespace Gamma.Erp.Api.Setup;

/// <summary>
/// While database migrations are missing (<see cref="DatabaseMigrations.OutOfDate"/>), the screens' API answers 503 with what to do; sign-in, /health and
/// the MCP server (whose database tools run the migrations) still answer.
/// </summary>
public static class DatabaseMigrationsGate
{
    public static async Task MiddlewareAsync(HttpContext context, Func<Task> next)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(next);
        if (DatabaseMigrations.OutOfDate && context.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
            await context.Response.WriteAsJsonAsync(new
            {
                errors = new Dictionary<string, string>
                {
                    ["database"] = "The database is out of date: an administrator runs the missing migrations (MCP apply_migrations), or the server is restarted to migrate.",
                },
            }).ConfigureAwait(false);
            return;
        }

        await next().ConfigureAwait(false);
    }
}
