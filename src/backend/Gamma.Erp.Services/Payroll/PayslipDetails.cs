using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Gamma.Erp.Models.Base;
using Gamma.Erp.Models.Documents;
using Gamma.Erp.Models.Employees;
using Gamma.Erp.Models.Transactions;
using Gamma.Erp.Persistence;
using Gamma.Erp.Services.Entities;
using Microsoft.EntityFrameworkCore;

namespace Gamma.Erp.Services.Payroll;

/// <summary>One of the employee's details as a payslip prints it.</summary>
public sealed record PayslipLine(string? Code, string Label, string Value);

/// <summary>
/// The employee's details a payslip prints: the properties ticked "Show on the payslip" that have a value. A posted payslip keeps those it had when it was
/// posted, and its reversal the same ones. A payslip is any document with an employee on one of its sides whose configuration gives its kinds of line a sign in
/// the total (an earning, a deduction, an employer's cost): no document type is named here.
/// </summary>
public sealed class PayslipDetails(ErpDbContext db, Visibility visibility)
{
    /// <summary>The employee the payslip is for; null when the document is not a payslip.</summary>
    public async Task<Guid?> EmployeeAsync(Guid typeId, Guid? fromId, Guid? toId, CancellationToken ct)
    {
        if (!await db.Set<InterDocumentTypeTransactionType>().AsNoTracking().AnyAsync(l => l.DocumentTypeId == typeId && l.TotalSign != null, ct).ConfigureAwait(false))
        {
            return null;
        }

        return await db.Set<Employee>().AsNoTracking().Where(e => e.Id == fromId || e.Id == toId).Select(e => (Guid?)e.Id).FirstOrDefaultAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Keeps the details with a payslip that is being posted; saved with the posting. Any other document is left alone.</summary>
    public async Task KeepAsync(Document document, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(document);
        if (await EmployeeAsync(document.TypeId, document.FromId, document.ToId, ct).ConfigureAwait(false) is not { } employee)
        {
            return;
        }

        // A reversal says what the payslip it undoes said.
        var lines = document.ReversedDocumentId is { } reversed ? await KeptAsync(reversed, ct).ConfigureAwait(false) : [];
        if (lines.Count == 0)
        {
            lines = await CurrentAsync(employee, ct).ConfigureAwait(false);
        }

        db.AddRange(lines.Select((l, i) => new PayslipDetail
        {
            OwnerId = document.OwnerId, CompanyId = document.CompanyId, DocumentId = document.Id, EmployeeId = employee, Code = l.Code, Label = l.Label, Value = l.Value, SortOrder = i + 1,
        }));
    }

    /// <summary>What a payslip prints: the details kept when it was posted, or the employee's own today while it is a draft.</summary>
    public async Task<IReadOnlyList<PayslipLine>> OfAsync(Guid documentId, bool posted, Guid employeeId, CancellationToken ct) =>
        posted ? await KeptAsync(documentId, ct).ConfigureAwait(false) : await CurrentAsync(employeeId, ct).ConfigureAwait(false);

    private async Task<IReadOnlyList<PayslipLine>> KeptAsync(Guid documentId, CancellationToken ct) =>
        await db.Set<PayslipDetail>().AsNoTracking().Where(d => d.DocumentId == documentId).OrderBy(d => d.SortOrder)
            .Select(d => new PayslipLine(d.Code, d.Label, d.Value)).ToListAsync(ct).ConfigureAwait(false);

    private async Task<IReadOnlyList<PayslipLine>> CurrentAsync(Guid employeeId, CancellationToken ct)
    {
        var language = await visibility.CompanyLanguageAsync(ct).ConfigureAwait(false);
        var type = await db.Set<Employee>().AsNoTracking().Where(e => e.Id == employeeId).Select(e => e.TypeId).FirstAsync(ct).ConfigureAwait(false);
        var properties = await db.Set<EmployeeTypeInfo>().AsNoTracking().Where(p => p.TypeId == type && p.ShownOnPayslip).OrderBy(p => p.SortOrder).ToListAsync(ct).ConfigureAwait(false);
        var ids = properties.Select(p => p.Id).ToList();
        var values = (await db.Set<EmployeeInfo>().AsNoTracking().Where(v => v.ElementId == employeeId && ids.Contains(v.TypeInfoId)).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(v => v.TypeInfoId).ToDictionary(g => g.Key, g => g.First().Value);
        var choices = await db.Set<EmployeeTypeInfoChoice>().AsNoTracking().Where(c => ids.Contains(c.TypeInfoId)).ToDictionaryAsync(c => c.Id, c => c.Name.In(language) ?? "", ct).ConfigureAwait(false);
        return [.. properties.Where(p => EmployeeTypeInfo.Prints(p.Kind))
            .Select(p => new PayslipLine(p.Code, p.Name.In(language) ?? p.Code ?? "", Shown(p.Kind, values.GetValueOrDefault(p.Id), choices, language)))
            .Where(l => l.Value.Length > 0)];
    }

    /// <summary>A property's value as text, by its kind.</summary>
    private static string Shown(PropertyKind kind, JsonNode? value, Dictionary<Guid, string> choices, string language)
    {
        var culture = Printing.PdfLayout.Culture(language);
        return value switch
        {
            null => "",
            JsonArray many => string.Join(", ", many.Select(v => Shown(kind == PropertyKind.MultiText ? PropertyKind.Text : PropertyKind.List, v, choices, language)).Where(t => t.Length > 0)),
            JsonObject texts => (texts[language] ?? texts[TranslatedText.DefaultLanguage] ?? texts.FirstOrDefault().Value)?.ToString() ?? "",
            _ when kind == PropertyKind.Number && value.GetValueKind() == JsonValueKind.Number => decimal.Parse(value.ToJsonString(), NumberStyles.Float, CultureInfo.InvariantCulture).ToString("#,0.######", culture),
            _ when kind == PropertyKind.Date && DateOnly.TryParseExact(value.ToString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) => day.ToString("d", culture),
            _ when kind == PropertyKind.DateTime && DateTimeOffset.TryParse(value.ToString(), CultureInfo.InvariantCulture, out var moment) => moment.ToString("g", culture),
            _ when kind is PropertyKind.List && Guid.TryParse(value.ToString(), out var choice) => choices.GetValueOrDefault(choice, ""),
            _ => value.ToString(),
        };
    }
}
