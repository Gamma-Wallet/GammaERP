namespace Gamma.Erp.Services.Fiscalisation;

/// <summary>
/// The documents posted during one request (Fiskalizimi): the posting notes each one here, and once the request's database work is committed they are
/// reported (<see cref="EasyPosFiscalisation.ReportPostedAsync"/>). A bill posted inside a transaction that rolls back is then no longer posted, and is skipped.
/// </summary>
public sealed class PostedDocuments
{
    private readonly List<Guid> ids = [];
    private readonly Lock gate = new();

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
