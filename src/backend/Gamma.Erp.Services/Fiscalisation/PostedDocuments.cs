namespace Gamma.Erp.Services.Fiscalisation;

/// <summary>
/// The documents posted during one request (Fiskalizimi): the posting notes each one here, and once the request's database work is committed they are
/// reported (<see cref="EasyPosFiscalisation.ReportPostedAsync"/>). A bill posted inside a transaction that rolls back is then no longer posted, and is skipped.
/// Shifts opened are noted too: the day's opening cash is reported for them (<see cref="EasyPosFiscalisation.ReportOpeningCashAsync"/>), whichever route
/// opened the shift (the till, Claude).
/// </summary>
public sealed class PostedDocuments
{
    private readonly List<Guid> ids = [];
    private readonly List<Guid> shifts = [];
    private readonly Lock gate = new();

    public void AddShift(Guid shiftId)
    {
        lock (gate)
        {
            shifts.Add(shiftId);
        }
    }

    /// <summary>The shifts opened so far, emptying the list.</summary>
    public IReadOnlyList<Guid> TakeShifts()
    {
        lock (gate)
        {
            var taken = shifts.Distinct().ToList();
            shifts.Clear();
            return taken;
        }
    }

    public void Add(Guid id)
    {
        lock (gate)
        {
            ids.Add(id);
        }
    }

    /// <summary>The documents noted so far, emptying the list.</summary>
    public IReadOnlyList<Guid> Take()
    {
        lock (gate)
        {
            var taken = ids.Distinct().ToList();
            ids.Clear();
            return taken;
        }
    }
}
