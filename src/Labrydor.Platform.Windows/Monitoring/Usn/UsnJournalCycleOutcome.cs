using Labrydor.Application.Monitoring;

namespace Labrydor.Platform.Windows.Monitoring.Usn;

internal sealed record UsnJournalCycleOutcome(
    MonitorContinuityStatus Continuity,
    bool BaselineEstablished,
    int AcceptedRecordCount,
    long NextUsn);
