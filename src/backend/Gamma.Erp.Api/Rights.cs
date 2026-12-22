using Gamma.Erp.Services;
using Gamma.Erp.Services.Entities;
using Microsoft.AspNetCore.Authorization;
using ModelContextProtocol.Server;

namespace Gamma.Erp.Api;

/// <summary>
/// Who may use a route or a Claude tool, declared once on it (the 2026-12-22 review, item 9). Every route under /api and every Claude tool names its
/// rule; the API refuses to start when one names none (<see cref="Rights.CheckEveryRoute"/>, <see cref="Rights.CheckEveryTool"/>), so a new route or
/// tool can't be added without one. A screen, report or administrator rule is checked here, before the work runs, the same for the screens and Claude;
/// "checked by the service" and "any signed-in user" say why nothing is checked here.
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
public abstract class RightsAttribute : Attribute
{
    /// <summary>Why the request may not go on, or null when it may.</summary>
    internal virtual Task<string?> RefusalAsync(IServiceProvider services, CancellationToken ct) => Task.FromResult<string?>(null);
}

/// <summary>Any of these screens (with one of these parameters, when named) in the user's menu opens it (Rights › Menu). Administrators pass.</summary>
public sealed class ScreenAttribute(string[] screens, string[] parameters) : RightsAttribute
{
    public ScreenAttribute(params string[] screens) : this(screens, []) { }

    public string[] Screens { get; } = screens;

    public string[] Parameters { get; } = parameters;

    internal override async Task<string?> RefusalAsync(IServiceProvider services, CancellationToken ct) =>
        await services.GetRequiredService<Visibility>().OpensScreenAsync(Screens, Parameters, ct).ConfigureAwait(false) ? null
            : $"{ErrorCodes.NotAllowedError}: this screen is not in your menu.";
}

/// <summary>Any of these reports (the report screen's parameter) in the user's menu opens it: a report and its PDF and Excel go together.</summary>
public sealed class ReportAttribute(params string[] reports) : RightsAttribute
{
    public string[] Reports { get; } = reports;

    internal override async Task<string?> RefusalAsync(IServiceProvider services, CancellationToken ct) =>
        await services.GetRequiredService<Visibility>().OpensScreenAsync([Rights.ReportScreen], Reports, ct).ConfigureAwait(false) ? null
            : $"{ErrorCodes.NotAllowedError}: this screen is not in your menu.";
}

/// <summary>Only an administrator.</summary>
public sealed class AdministratorAttribute : RightsAttribute
{
    internal override Task<string?> RefusalAsync(IServiceProvider services, CancellationToken ct) =>
        Task.FromResult(services.GetRequiredService<RequestContext>().IsAdministrator ? null : $"{ErrorCodes.NotAllowedError}: only an administrator does this.");
}

/// <summary>The service it calls checks the rights itself, per row or per type (e.g. the document types given to the user); <see cref="Where"/> says which.</summary>
public sealed class ServiceChecksAttribute(string where) : RightsAttribute
{
    public string Where { get; } = where;
}

/// <summary>The rule depends on the arguments (e.g. the configuration model asked for), so the tool checks it itself; <see cref="How"/> says how.</summary>
public sealed class ChecksInsideAttribute(string how) : RightsAttribute
{
    public string How { get; } = how;
}

/// <summary>Every signed-in user may: it touches only their own things or reads nothing restricted; <see cref="Why"/> says why.</summary>
public sealed class AnyUserAttribute(string why) : RightsAttribute
{
    public string Why { get; } = why;
}

public static class Rights
{
    internal const string ReportScreen = "report";

    /// <summary>The rule as route metadata, checked before the handler runs.</summary>
    public static TBuilder Need<TBuilder>(this TBuilder route, RightsAttribute rule) where TBuilder : IEndpointConventionBuilder
    {
        ArgumentNullException.ThrowIfNull(rule);
        route.WithMetadata(rule);
        return route.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            // The rule nearest the route wins (a route's own over its group's).
            var ordered = http.GetEndpoint()?.Metadata.GetOrderedMetadata<RightsAttribute>();
            var nearest = ordered is { Count: > 0 } ? ordered[^1] : rule;
            if (ReferenceEquals(nearest, rule) && await rule.RefusalAsync(http.RequestServices, http.RequestAborted).ConfigureAwait(false) is { } refusal)
            {
                throw ValidationException.For("rights", refusal);
            }

            return await next(context).ConfigureAwait(false);
        });
    }

    /// <summary>The service checks the rights itself (<see cref="ServiceChecksAttribute"/>).</summary>
    public static TBuilder ServiceChecks<TBuilder>(this TBuilder route, string where) where TBuilder : IEndpointConventionBuilder => route.Need(new ServiceChecksAttribute(where));

    /// <summary>Every signed-in user may (<see cref="AnyUserAttribute"/>).</summary>
    public static TBuilder AnyUser<TBuilder>(this TBuilder route, string why) where TBuilder : IEndpointConventionBuilder => route.Need(new AnyUserAttribute(why));

    /// <summary>The handler checks it itself, from its arguments (<see cref="ChecksInsideAttribute"/>).</summary>
    public static TBuilder ChecksInside<TBuilder>(this TBuilder route, string how) where TBuilder : IEndpointConventionBuilder => route.Need(new ChecksInsideAttribute(how));

    /// <summary>
    /// Every route under /api names its rule, or is open to anyone on purpose ([AllowAnonymous]: the sign-in, the public payment pages). Run at start:
    /// a route without one stops the API, with the list.
    /// </summary>
    public static void CheckEveryRoute(IEndpointRouteBuilder app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var missing = app.DataSources.SelectMany(d => d.Endpoints).OfType<RouteEndpoint>()
            .Where(e => e.RoutePattern.RawText?.StartsWith("/api/", StringComparison.Ordinal) == true
                && e.Metadata.GetMetadata<IAllowAnonymous>() is null && e.Metadata.GetMetadata<RightsAttribute>() is null)
            .Select(e => $"{string.Join(",", e.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods ?? [])} {e.RoutePattern.RawText}").Distinct().Order(StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidOperationException($"Routes with no rights rule ({missing.Count}): {string.Join("; ", missing)}. Give each RequireScreen, RequireReport, "
                + "RequireAdministrator, ServiceChecks, ChecksInside or AnyUser.");
        }
    }

    /// <summary>Every Claude tool names its rule. Run at start: a tool without one stops the API, with the list.</summary>
    public static void CheckEveryTool(System.Reflection.Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        var missing = assembly.GetTypes().Where(t => t.GetCustomAttributes(typeof(McpServerToolTypeAttribute), false).Length > 0)
            .SelectMany(t => t.GetMethods()).Select(m => (Method: m, Tool: (McpServerToolAttribute?)Attribute.GetCustomAttribute(m, typeof(McpServerToolAttribute))))
            .Where(x => x.Tool is not null && Attribute.GetCustomAttribute(x.Method, typeof(RightsAttribute)) is null)
            .Select(x => x.Tool!.Name ?? x.Method.Name).Order(StringComparer.Ordinal).ToList();
        if (missing.Count > 0)
        {
            throw new InvalidOperationException($"Claude tools with no rights rule ({missing.Count}): {string.Join(", ", missing)}. Give each [Screen], [Report], "
                + "[Administrator], [ServiceChecks], [ChecksInside] or [AnyUser].");
        }
    }
}
