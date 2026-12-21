using System.ComponentModel;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services;
using Gamma.Erp.Services.Documents;
using Gamma.Erp.Services.Entities;
using Gamma.Erp.Services.Posting;
using Microsoft.EntityFrameworkCore;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace Gamma.Erp.Api.Mcp.Tools;

/// <summary>Re-map a period: a chart's past entries brought to today's account mapping, behind the Re-map a period screen as its routes are.</summary>
[McpServerToolType]
public sealed class ChartRemapTools(ChartRemap remap, DocumentService documents, ErpDbContext db, RequestContext request, Visibility visibility)
{
    private const string Screen = "chart-remap";

    [McpServerTool(Name = "remap_preview", Title = "Re-map a period: preview", ReadOnly = true)]
    [Description("What re-mapping a chart's period would write after the company changed its account mapping: per account of the chart, what today's mapping of the period's statutory entries gives (debit − credit), what the chart holds from mapping and earlier re-maps (adjustments posted to it by hand are left out), and the difference. Also the statutory accounts today's mapping leaves out or names twice (map them first), the chart's group adjustment journals, and a re-map draft not posted yet. Changes nothing. Needs the Re-map a period screen.")]
    public Task<object> RemapPreviewAsync(
        [Description("The chart (chart category): id, code or name; not the statutory chart.")] string chart,
        [Description("First day of the period (yyyy-mm-dd).")] DateOnly from,
        [Description("Last day of the period (yyyy-mm-dd).")] DateOnly to, CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, Screen, ct).ConfigureAwait(false);
            return await remap.PreviewAsync(new RemapInput(await ChartAsync(chart, ct).ConfigureAwait(false), from, to), ct).ConfigureAwait(false);
        });

    [McpServerTool(Name = "remap_make_draft", Title = "Re-map a period: make the draft", ReadOnly = false, Destructive = false, Idempotent = false)]
    [Description("Makes a DRAFT re-map of a chart's period (never posted): one sheet of the chart's group adjustment journal, dated the period's last day, with one row per account whose difference is not zero (debit when positive, credit when negative). Posting it (post_document with the returned id) writes the differences to that chart only; entries are never changed. Refused while the mapping leaves a statutory account out or names it twice, or while an earlier re-map draft of the chart is not posted. First show the user the preview and get an explicit yes; then confirm=true. Needs the Re-map a period screen.")]
    public Task<object> RemapMakeDraftAsync(
        [Description("True only after the user said yes to the preview.")] bool confirm,
        [Description("The chart (chart category): id, code or name; not the statutory chart.")] string chart,
        [Description("First day of the period (yyyy-mm-dd).")] DateOnly from,
        [Description("Last day of the period (yyyy-mm-dd).")] DateOnly to,
        [Description("Which of the chart's group adjustment journals takes it (id, code or name); may be left out when the chart has one.")] string? journalType = null,
        CancellationToken ct = default) =>
        Erp.Run<object>(async () =>
        {
            Erp.NeedsYes(confirm, "the re-map preview of that chart and period");
            Erp.NeedsPlace(request);
            await Registers.Screen(visibility, Screen, ct).ConfigureAwait(false);
            Guid? journal = journalType is null ? null : Registers.Type(await documents.Entities.TypesAsync(ct).ConfigureAwait(false), journalType, "document").Id;
            var draft = await remap.MakeDraftAsync(new RemapInput(await ChartAsync(chart, ct).ConfigureAwait(false), from, to, journal), ct).ConfigureAwait(false);
            return new { draft.Id, draft.Code, draft.Lines, posted = false };
        });

    private async Task<Guid> ChartAsync(string chart, CancellationToken ct)
    {
        var company = await visibility.CompanyAsync(ct).ConfigureAwait(false) ?? throw new McpException("Choose one of the company's nodes first.");
        var charts = await db.Set<Gamma.Erp.Models.Charts.ChartCategory>().AsNoTracking().Where(c => c.Active && c.OwnerId == company).ToListAsync(ct).ConfigureAwait(false);
        var key = chart.Trim();
        return charts.FirstOrDefault(c => c.Id.ToString() == key || string.Equals(c.Code, key, StringComparison.OrdinalIgnoreCase)
                || string.Equals(c.Name.In(Registers.English), key, StringComparison.OrdinalIgnoreCase))?.Id
            ?? throw new McpException($"There is no chart \"{chart}\". Charts: {string.Join(", ", charts.Select(c => c.Code ?? c.Name.In(Registers.English)))}.");
    }
}
