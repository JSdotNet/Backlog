# Dev PC Management

```meta
type: model
```

> Structural view of the domain model for this bounded context: aggregates,
> entities, value objects, and their relationships. Keep this in sync with
> `domain.md` (which describes responsibilities/invariants in prose) — this
> file focuses on structure and relationships.

## Model diagram

```mermaid
classDiagram
    class MachineRegistry {
        <<aggregate root>>
        +PcFolder[] pc_folders
        +TeamToolsBaseline baselines
        +FleetAnalytics analytics
    }
    class PcFolder {
        <<value object>>
        +String key
        +String name
    }
    class FleetRecord {
        <<entity>>
        +MachineId machine_id
        +String os
        +String os_version
        +String ip_local
        +String ip_public
        +String mac_address
        +MachineStatus status
        +Timestamp last_heartbeat
        +Version desktop_version
        +Boolean baseline_compliance
    }
    class ToolVersion {
        <<value object>>
        +String tool_name
        +Version version
        +Timestamp last_checked_at
    }
    class PendingUpdate {
        <<value object>>
        +String tool_name
        +Version target_version
        +String status
    }
    class UptimeMetric {
        <<value object>>
        +Date date
        +Percentage uptime_pct
    }
    class ComplianceSnapshot {
        <<value object>>
        +Date date
        +Percentage compliance_score
    }
    class UpdateRecord {
        <<value object>>
        +Date date
        +String tool_name
        +String status
    }
    class TeamToolsBaseline {
        <<value object>>
        +Map~ToolName,ToolBaseline~ tools
    }
    class FleetAnalytics {
        <<value object>>
        +Map fleet_health
        +TrendMetrics fleet_uptime_trends
    }
    class MachineStatus {
        <<enumeration>>
        online
        sleeping
        offline
    }

    MachineRegistry "1" *-- "0..*" PcFolder : keeps choices in
    MachineRegistry "1" *-- "0..*" FleetRecord : would keep per Machine
    MachineRegistry "1" *-- "1" TeamToolsBaseline : enforces
    MachineRegistry "1" *-- "1" FleetAnalytics : aggregates
    FleetRecord "1" *-- "0..*" ToolVersion : has installed
    FleetRecord "1" *-- "0..*" PendingUpdate : queues
    FleetRecord "1" *-- "0..*" UptimeMetric : records daily
    FleetRecord "1" *-- "0..*" ComplianceSnapshot : records daily
    FleetRecord "1" *-- "0..*" UpdateRecord : logs
    FleetRecord --> MachineStatus : has status
```

## Relationship notes

- `FleetRecord` is no term of this context and is not built. It stands for what the
  [Machine Registry](domain.md#machine-registry) would keep for one Machine. The Machine
  itself is [Sessions'](../sessions/domain.md#machine), referred to by its `MachineId`.
- Queued and executed updates are deliberately split
  (`PendingUpdate` → `UpdateRecord`), as the
  [Tool update lifecycle](features.md#remote-tool-updates) shows.
- Sessions are not on this diagram ([context](context.md)).
  [Sessions](../sessions/model.md) models them per environment rather than per
  machine.
- `ToolBaseline` and `TrendMetrics` (see `domain.md`) are nested value objects of
  `TeamToolsBaseline` and `FleetAnalytics` respectively.
