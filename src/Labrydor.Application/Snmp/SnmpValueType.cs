namespace Labrydor.Application.Snmp;

/// <summary>SNMP data types used by Labrydor metrics and trap varbinds. Domain-neutral; no SNMP library types.</summary>
public enum SnmpValueType
{
    Integer = 1,
    Gauge = 2,
    Counter = 3,
    TimeTicks = 4,
    OctetString = 5,
    ObjectIdentifier = 6
}
