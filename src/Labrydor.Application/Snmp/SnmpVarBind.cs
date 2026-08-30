namespace Labrydor.Application.Snmp;

/// <summary>One OID/value pair. Values are strings plus a type so Application stays free of SNMP libraries.</summary>
public sealed record SnmpVarBind(string Oid, SnmpValueType Type, string Value);
