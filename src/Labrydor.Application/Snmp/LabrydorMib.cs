namespace Labrydor.Application.Snmp;

/// <summary>
/// Draft Labrydor MIB object identifiers. The enterprise number is a placeholder until an IANA PEN
/// is assigned; operators who need a production OID should substitute their own PEN.
/// </summary>
public static class LabrydorMib
{
    /// <summary>Placeholder Private Enterprise Number. Not IANA-assigned.</summary>
    public const int PlaceholderEnterpriseNumber = 61123;

    public const string EnterpriseOid = "1.3.6.1.4.1.61123";

    public const string Objects = EnterpriseOid + ".1";
    public const string Traps = EnterpriseOid + ".2";
    public const string TrapObjects = EnterpriseOid + ".3";

    public static class Node
    {
        public const string Prefix = Objects + ".1";
        public const string Name = Prefix + ".1.0";
        public const string Status = Prefix + ".2.0";
        public const string Version = Prefix + ".3.0";
        public const string OverallHealth = Prefix + ".4.0";
    }

    public static class Queue
    {
        public const string Prefix = Objects + ".2";
        public const string Pending = Prefix + ".1.0";
        public const string Processing = Prefix + ".2.0";
        public const string Processed = Prefix + ".3.0";
        public const string Failed = Prefix + ".4.0";
        public const string Pressure = Prefix + ".5.0";
    }

    public static class Watches
    {
        public const string Prefix = Objects + ".3";
        public const string Configured = Prefix + ".1.0";
        public const string Paused = Prefix + ".2.0";
        public const string Active = Prefix + ".3.0";
        public const string Reconciling = Prefix + ".4.0";
        public const string ReconciliationFailed = Prefix + ".5.0";
    }

    public static class Workflows
    {
        public const string Prefix = Objects + ".4";
        public const string Running = Prefix + ".1.0";
        public const string Failed = Prefix + ".2.0";
        public const string WaitingRetry = Prefix + ".3.0";
        public const string ActionsSucceeded = Prefix + ".4.0";
        public const string ActionsFailed = Prefix + ".5.0";
    }

    public static class Trap
    {
        public const string HealthChanged = Traps + ".1";
        public const string QueuePressure = Traps + ".2";
        public const string WatchUnhealthy = Traps + ".3";
        public const string WorkflowFailed = Traps + ".4";
        public const string ActionFailed = Traps + ".5";

        public const string NodeName = TrapObjects + ".1";
        public const string WatchId = TrapObjects + ".2";
        public const string WorkflowId = TrapObjects + ".3";
        public const string ActionId = TrapObjects + ".4";
        public const string Path = TrapObjects + ".5";
        public const string Error = TrapObjects + ".6";
        public const string Status = TrapObjects + ".7";
        public const string CorrelationId = TrapObjects + ".8";
        public const string IdempotencyToken = TrapObjects + ".9";
    }

    public static int ToStatusInteger(Domain.Nodes.OperationalStatus status) => (int)status;

    public static int ToPressureInteger(Health.QueuePressureLevel pressure) => (int)pressure;
}
