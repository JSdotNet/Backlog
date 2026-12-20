# Dev PC Management

```meta
type: domain
```

## Machine Registry

```meta
type: aggregate
related: [.devbook/domain/dev-pc-management/features.md#copilot-tool-catalog, .devbook/domain/insights/features.md#personal-productivity-dashboard, .devbook/arc42/08-crosscutting-concepts.md#shared-data-types, .devbook/domain/dev-pc-management/domain.invariants.md#machine-registry]
aliases: [MachineRegistry]
```

The global singleton that owns all registered machines, the team tool baseline,
and fleet analytics.

A machine's baseline compliance is computed from its installed tools against the
team baseline, and fleet analytics are aggregated from daily snapshots. The rules
the registry holds are in [its invariants](domain.invariants.md#machine-registry).

### Machine

```meta
type: entity
aliases: [machine_id, MachineId, IMachineRegistry]
related: [.devbook/domain/dev-pc-management/domain.invariants.md#machine-registry, .devbook/arc42/adr/0085-solution-structure-modules-use-case-files-and-contracts.md, .devbook/domain/work/domain.md#device]
```

A single development PC. This context owns it (local ADR 0085 §3). It is built
over Sync's device identity, the [Device](../work/domain.md#device) the shared
kernel mints once per installation:

- `MachineId` is that identity, a GUID that survives a rename;
- `name` is what the operating system calls the box now, for a person to
  recognise and never a key, because two machines can share a name.

`Machine` and `MachineId` are in `Backlog.Modules.DevPc.Abstractions`, with the
`IMachineRegistry` port. The registry answers the current machine and every
machine known since a date: this device, then each machine whose session
records Sync replicated here, by name
([a machine is known by its device identity](domain.invariants.md#invariant-a-machine-is-known-by-its-device-identity)). An infrastructure
adapter answers it, because it joins the kernel's identity to
[Sessions](../sessions/domain.session-log.md#session-log)' records. Insights' machine filter
and the tools pane read it.

The tools pane keeps this machine's own choices and its
[last run](#last-tool-run) in a per-PC folder named by `MachineId`
([per-PC choices follow the machine](domain.invariants.md#invariant-per-pc-choices-follow-the-machine)).

A machine also holds:

- its network identity: `ip_local`, `ip_public`, `mac_address`, `rdp_port`;
- `status`, `last_heartbeat`, and `desktop_version`, the desktop app's version;
- its installed tool versions and compliance flag;
- its queued updates, and its daily uptime, compliance and update history.

An `Environment` in [Sessions](../sessions/domain.md#environment) corresponds to
a Machine when the two name the same box. This is a lookup, not shared
identity: a Machine is registered, wakeable and compliance-tracked; an
environment is wherever an agent can run. [context.md](context.md) says why it holds no sessions.

### Tool Version

```meta
type: value-object
```

An installed tool's version: `tool_name`, `version`, `last_checked_at`. Equality
by `(tool_name, version)`.

### Pending Update

```meta
type: value-object
```

A queued tool update. It holds:

- `tool_name`, `target_version` and `status`;
- `requested_by` and `requested_at`;
- an optional `error_message`.

### Uptime Metric

```meta
type: value-object
```

Daily uptime: `date`, `uptime_pct`, `last_heartbeat`, `downtime_min`.

### Compliance Snapshot

```meta
type: value-object
```

Daily tool compliance: `date`, `compliant_tools_count`,
`outdated_tools_count`, and `compliance_score`, computed as
`compliance_score = compliant / (compliant + outdated) * 100`.

### Update Record

```meta
type: value-object
```

A completed tool update. It holds:

- `date`, `tool_name` and `target_version`;
- `status` (success/failed/rollback);
- `duration_sec` and `initiated_by` (auto/manual/user-id).

### Last Tool Run

```meta
type: value-object
aliases: [DevToolLastRun, last run]
related: [.devbook/domain/dev-pc-management/features.md#last-run-record]
```

The most recent finished run of the System tools pane on one machine. It holds:

- `kind` (Update all, Update, Install, Clear stale cache);
- `started_at` and `finished_at`;
- `outcome` (succeeded, failed, partly failed);
- one Tool Run Step per tool the run touched;
- the full `transcript` of the commands it ran and the message it ended on.

Its invariants are:

- A machine holds at most one, kept beside its per-PC tool choices.
- Each finished run replaces the one before it, and no history or trend is kept.
- A run still in progress is never recorded.
- The outcome is partly failed exactly when at least one step succeeded and at
  least one failed.

A missing or unreadable record reads as none.

The transcript is redacted before the record is written, because the record can
sit inside a synced storage root. The MCP escape hatch's `BACKLOG_MCP_TOKEN`, where a debug setting switched it on, is masked by value.
Every known secret shape a tool's output can carry is masked too, whoever passed it in:

- a `Bearer` credential;
- an upper-case `…_TOKEN=`, `…_API_KEY=` or similar assignment;
- a non-`Bearer` `Authorization:` header;
- an `X-Api-Key:`-style header;
- a `?token=`-style query value;
- a token its issuer marks by prefix (`ghp_`, `github_pat_`, `sk-`, `xox…-`,
  `AKIA`, a signed JWT).

Each masked value reads `[redacted]`. A `${…}` placeholder and text matching no
shape are kept byte for byte.

### Tool Run Step

```meta
type: value-object
aliases: [DevToolRunStep]
```

One tool's part in a Last Tool Run: `name`, `from_version` (none for an
install), `to_version` (the version the run was taking it to), `outcome`
(succeeded or failed), and `duration`.

### Tool Catalog Entry

```meta
type: value-object
aliases: [DevToolApplication, DevToolMcpServer, catalog entry]
related: [.devbook/domain/dev-pc-management/features.md#copilot-tool-catalog, .devbook/domain/dev-pc-management/features.md#overview-tab, .devbook/domain/dev-pc-management/domain.invariants.md#machine-registry]
```

One tool the repository's catalog declares. It holds:

- its kind (plugin, marketplace, MCP server, application);
- the id it is addressed by;
- how it is installed;
- the hosts it is for;
- whether it is enabled;
- for an application or an MCP server, an optional `download` page, where somebody
  installing it by hand gets it.

Its invariants are:

- The id is what every per-PC override and every action addresses, so an entry
  without one is refused.
- A property the entry leaves out means its default, so a catalog written before
  `download` existed reads as naming no page.
- The Add tool path writes `download` only as an http or https address. A
  hand-edited value is kept as written and only ever linked when it is one.

### Version Authority

```meta
type: enum
aliases: [DevToolVersionAuthority]
related: [.devbook/domain/dev-pc-management/domain.invariants.md#invariant-versions-are-compared-only-within-one-authority, .devbook/domain/dev-pc-management/features.md#copilot-tool-catalog]
```

The source that a tool's update installs from, and that its installed or available
version speaks for. Each of the two versions names its own, because
[only versions from one authority are compared](domain.invariants.md#invariant-versions-are-compared-only-within-one-authority).
An authority is not the command that read the version: two different lookups can speak
for one source.

| Member | The update installs from |
|---|---|
| `Unattributed` | A source nobody named. This is the default, and what every entry except a plugin has |
| `ClaudeMarketplace` | Claude's copy of the marketplace |
| `CopilotSource` | The default branch of the plugin's source repository |
| `RepositoryMirror` | The app's own clone of a repository, for an entry that copies skills or canvases out of it |

The available version of a Claude plugin is looked up in its source repository. It speaks
for Claude's copy only once this check has refreshed that copy, and is unknown otherwise.

### Tool Baseline

```meta
type: value-object
```

Version requirement for one tool: `tool_name`, `min_version`,
`recommended_version`.

### Team Tools Baseline

```meta
type: value-object
aliases: [TeamToolsBaseline]
```

The team's required versions for all tracked tools: `tools`
(name → Tool Baseline), `last_updated`, `updated_by`. The
[tool catalog](features.md#copilot-tool-catalog) declares it, and this context
owns it (local ADR 0085 §1).

### Fleet Health Snapshot

```meta
type: value-object
```

Aggregate fleet status: `date`, `total_machines`, `online_count`,
`offline_count`, `average_uptime_pct`, `average_compliance_score`.

### Trend Metrics

```meta
type: value-object
```

Multi-period rolling averages: 7-day, 30-day, 90-day.

### Fleet Analytics

```meta
type: value-object
```

Aggregated fleet metrics: daily `fleet_health`, `fleet_uptime_trends`,
`fleet_compliance_trends`.

### Machine Status

```meta
type: enum
aliases: [MachineStatus]
```

**Machine status lifecycle**

```mermaid
stateDiagram-v2
    [*] --> Online : Registers and sends heartbeat
    Online --> Sleeping : OS sleeps (heartbeat pauses)
    Sleeping --> Online : WoL received; heartbeat resumes
    Online --> Offline : Heartbeat timeout
    Sleeping --> Offline : Heartbeat timeout
    Offline --> Online : Desktop app restarts and heartbeats
```

Current state of a machine: `online`, `sleeping`, `offline`.

## Remote Control

```meta
type: domain-service
related: [.devbook/arc42/06-runtime-view.md#remote-pc-wake-and-status-update, .devbook/arc42/07-deployment-view.md#cloud-deployment-azure]
```

Coordinates out-of-band actions on registered machines:

- [Wake-on-LAN](features.md#wake-on-lan), local and cloud-relayed, with wake
  verification;
- remote desktop brokering, over RDP or VNC, with an optional relay for machines
  behind NAT or a firewall;
- authorization and encryption of every wake and connect.

It is a service because these actions span the cloud relay, connection
brokering, and the target OS, not one machine's stored state. A command invokes it.

## Remote Update

```meta
type: domain-service
related: [.devbook/domain/dev-pc-management/features.md#copilot-tool-catalog]
```

Queues and executes tool updates across machines, singly, targeted or in bulk.
It requires authorization. The desktop app runs each update through the
machine's native package manager and reports progress, with rollback on
failure. [Tool update lifecycle](features.md#remote-tool-updates) draws the states.

It is a service because it orchestrates queued work against offline and online
machines and external package managers. A command invokes it.

## MachineStatusChanged

```meta
type: domain-event
related: [.devbook/domain/dev-pc-management/domain.md#machine-registry]
```

Published when a registered machine changes runtime status.

### Payload

- `machine_id` - the [Machine](#machine)'s `MachineId`.
- `previous_status` - prior `Machine Status`.
- `new_status` - new `Machine Status`.
- `last_heartbeat` - latest heartbeat observed.
- `changed_at` - time the change was recognized.

### Consumers

- Insights, which would show machine state on the dashboard. Not built.

### Published language rules

- This context owns runtime status. Consumers do not infer compliance or session
  state from this event unless the payload explicitly carries that meaning.

## ComplianceUpdated

```meta
type: domain-event
related: [.devbook/domain/dev-pc-management/domain.md#machine-registry]
```

Published when a machine's compliance score is recalculated against the current
team tools baseline.

### Payload

- `machine_id` - the [Machine](#machine)'s `MachineId`.
- `compliance_score` - current score.
- `baseline_version` - baseline snapshot used for the calculation.
- `out_of_date_tools` - tools outside the baseline.
- `updated_at` - time the score was recalculated.

### Consumers

- Insights, which would show compliance health. Not built.

### Published language rules

- Compliance meaning is anchored to the supplied baseline snapshot; consumers do
  not reinterpret the score without the corresponding baseline context.

## Shared Enums

```meta
type: shared-enums
```

> Enums used by more than one aggregate in this bounded context.

Dev PC Management has a single aggregate; `Machine Status` is documented under
it. This chapter is reserved for future cross-aggregate enums.
