# LABRYDOR-MIB (draft)

Local SNMP polling and trap objects for a single Labrydor Agent.

This is a draft MIB. Labrydor has not registered an IANA Private Enterprise Number.
The enterprise OID used here (`1.3.6.1.4.1.61123`) is a **placeholder**. Operators who
need a production OID should substitute their own PEN and rebuild managers against that
tree. Enterprise-wide SNMP policy, monitoring packs, and fleet rollups belong to
Labrydor Enterprise, not this MIB.

## Identity

```
enterprise        1.3.6.1.4.1.61123
labrydorObjects   1.3.6.1.4.1.61123.1
labrydorTraps     1.3.6.1.4.1.61123.2
labrydorTrapObjects 1.3.6.1.4.1.61123.3
```

## Pollable scalars

| Object | OID | Type | Meaning |
| --- | --- | --- | --- |
| nodeName | `.1.1.1.0` | DisplayString | Local node / machine name |
| nodeStatus | `.1.1.2.0` | Integer | Overall operational status |
| nodeVersion | `.1.1.3.0` | DisplayString | Agent version |
| overallHealth | `.1.1.4.0` | Integer | Same encoding as nodeStatus |
| queuePending | `.1.2.1.0` | Gauge | Durable raw events waiting |
| queueProcessing | `.1.2.2.0` | Gauge | Claimed raw events not finished |
| queueProcessed | `.1.2.3.0` | Counter | Processed raw events |
| queueFailed | `.1.2.4.0` | Gauge | Failed raw events |
| queuePressure | `.1.2.5.0` | Integer | 0 none, 1 warning, 2 critical |
| watchConfigured | `.1.3.1.0` | Gauge | Watches in the active configuration |
| watchPaused | `.1.3.2.0` | Gauge | Operator-paused watches |
| watchActive | `.1.3.3.0` | Gauge | Configured watches that are not paused |
| watchReconciling | `.1.3.4.0` | Gauge | Watches pending or in reconciliation |
| watchReconciliationFailed | `.1.3.5.0` | Gauge | Watches whose reconciliation failed |
| workflowRunning | `.1.4.1.0` | Gauge | Running workflow executions |
| workflowFailed | `.1.4.2.0` | Gauge | Failed workflow executions |
| workflowWaitingRetry | `.1.4.3.0` | Gauge | Executions waiting to retry |
| actionSucceeded | `.1.4.4.0` | Counter | Succeeded action executions |
| actionFailed | `.1.4.5.0` | Gauge | Failed action executions |

`nodeStatus` / `overallHealth` encoding:

| Value | Status |
| --- | --- |
| 0 | Unknown |
| 1 | Healthy |
| 2 | Warning |
| 3 | Degraded |
| 4 | Failed |
| 5 | Offline |
| 6 | Reconciling |
| 7 | Paused |
| 8 | Disabled |

## Traps

| Trap | OID | When |
| --- | --- | --- |
| healthChanged | `.2.1` | Overall health status changed, or first snapshot is Warning or worse |
| queuePressure | `.2.2` | Queue pressure rose to warning or critical |
| watchUnhealthy | `.2.3` | A watch entered reconciliation or reconciliation failed |
| workflowFailed | `.2.4` | A workflow execution failed permanently |
| actionFailed | `.2.5` | A workflow action failed permanently, or `SendSnmpTrap` used the default OID |

Every trap includes these varbinds so a manager can identify the local context without
parsing free text:

| Object | OID | Contents |
| --- | --- | --- |
| trapNodeName | `.3.1` | Node name |
| trapWatchId | `.3.2` | Watch id when relevant |
| trapWorkflowId | `.3.3` | Workflow id when relevant |
| trapActionId | `.3.4` | Action id when relevant |
| trapPath | `.3.5` | Filesystem path when relevant |
| trapError | `.3.6` | Error or finding message |
| trapStatus | `.3.7` | Status name (`Warning`, `Failed`, queue pressure, event kind) |
| trapCorrelationId | `.3.8` | Logical event correlation id when relevant |
| trapIdempotencyToken | `.3.9` | Stable action-attempt token for receiver-side duplicate suppression |

Community strings and SNMPv3 authentication/privacy secrets are stored as local secret
references (`secret://name`). They are never written to logs, trap payloads, or
diagnostics.

## Security notes

- SNMPv2c community and SNMPv3 auth/priv secrets must come from the local secret store.
- The Agent listens only when `Snmp:Enabled` is true.
- This MIB describes one local Agent. It does not inventory other Agents.
