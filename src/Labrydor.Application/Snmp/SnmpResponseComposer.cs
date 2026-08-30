namespace Labrydor.Application.Snmp;

/// <summary>
/// Builds GET and GETNEXT varbinds from a metric snapshot without binding a UDP socket. Missing OIDs
/// return a noSuchObject marker so a broken NMS query cannot be mistaken for a zero metric.
/// </summary>
public static class SnmpResponseComposer
{
    public const string NoSuchObject = "noSuchObject";

    public static IReadOnlyList<SnmpVarBind> ComposeGet(
        IReadOnlyList<string> requestedOids,
        IReadOnlyList<SnmpMetricValue> metrics)
    {
        ArgumentNullException.ThrowIfNull(requestedOids);
        ArgumentNullException.ThrowIfNull(metrics);

        Dictionary<string, SnmpMetricValue> byOid = metrics.ToDictionary(metric => metric.Oid, StringComparer.Ordinal);

        List<SnmpVarBind> binds = new(requestedOids.Count);
        foreach (string oid in requestedOids)
        {
            if (byOid.TryGetValue(oid, out SnmpMetricValue? metric))
            {
                binds.Add(new SnmpVarBind(metric.Oid, metric.Type, metric.Value));
            }
            else
            {
                binds.Add(new SnmpVarBind(oid, SnmpValueType.OctetString, NoSuchObject));
            }
        }

        return binds;
    }

    public static IReadOnlyList<SnmpVarBind> ComposeGetNext(
        IReadOnlyList<string> requestedOids,
        IReadOnlyList<SnmpMetricValue> metrics)
    {
        ArgumentNullException.ThrowIfNull(requestedOids);
        ArgumentNullException.ThrowIfNull(metrics);

        List<SnmpMetricValue> ordered = metrics
            .OrderBy(metric => metric.Oid, StringComparer.Ordinal)
            .ToList();

        List<SnmpVarBind> binds = new(requestedOids.Count);
        foreach (string oid in requestedOids)
        {
            SnmpMetricValue? next = ordered.FirstOrDefault(metric =>
                string.Compare(metric.Oid, oid, StringComparison.Ordinal) > 0);

            if (next is null)
            {
                binds.Add(new SnmpVarBind(oid, SnmpValueType.OctetString, "endOfMibView"));
            }
            else
            {
                binds.Add(new SnmpVarBind(next.Oid, next.Type, next.Value));
            }
        }

        return binds;
    }
}
