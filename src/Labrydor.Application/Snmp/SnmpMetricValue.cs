namespace Labrydor.Application.Snmp;

/// <summary>A pollable scalar from the local Agent, keyed by the draft Labrydor MIB OID.</summary>
public sealed record SnmpMetricValue(string Oid, string Name, SnmpValueType Type, string Value);
