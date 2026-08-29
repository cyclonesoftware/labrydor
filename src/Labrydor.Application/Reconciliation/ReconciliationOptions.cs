namespace Labrydor.Application.Reconciliation;

/// <summary>
/// Tuning for reconciliation inventory scans. Defaults are conservative: recursive scanning with a
/// bounded entry cap so a large tree degrades to a failed (visible) reconciliation rather than
/// exhausting memory.
/// </summary>
public sealed record ReconciliationOptions
{
    public bool Recursive { get; init; } = true;

    public int MaxEntries { get; init; } = 100_000;
}
