using Gamma.Erp.Services;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace Gamma.Erp.Api.Mcp;

/// <summary>
/// Checks a Claude tool's declared rule (<see cref="RightsAttribute"/>) before the tool runs, as the routes' filter does for the screens: one place
/// for both. A screen or report rule needs a place first (the menu is the place's).
/// </summary>
internal static class McpRights
{
    public static McpRequestHandler<CallToolRequestParams, CallToolResult> Filter(McpRequestHandler<CallToolRequestParams, CallToolResult> next) =>
        async (context, ct) =>
        {
            if (context.MatchedPrimitive is McpServerTool tool && tool.Metadata.OfType<RightsAttribute>().FirstOrDefault() is { } rule && context.Services is { } services)
            {
                var refusal = rule is ScreenAttribute or ReportAttribute && services.GetRequiredService<RequestContext>().NodeId == Guid.Empty
                    ? "Choose where to work first: list_workplaces, then choose_workplace."
                    : await rule.RefusalAsync(services, ct).ConfigureAwait(false);
                if (refusal is not null)
                {
                    return new CallToolResult { IsError = true, Content = [new TextContentBlock { Text = $"rights: {refusal}" }] };
                }
            }

            return await next(context, ct).ConfigureAwait(false);
        };
}
