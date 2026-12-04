# Invariants

```meta
type: invariants
```

What each aggregate on [`domain.md`](domain.md) enforces, one chapter per aggregate: each rule, where it is enforced, and the unit test that proves it.

## Machine Registry

```meta
type: invariants
related: [.devbook/domain/dev-pc-management/domain.md#machine-registry, .devbook/domain/dev-pc-management/domain.md#machine]
```

> The rules the Machine Registry holds its machines and their [updates](domain.md#pending-update) to.

### Invariant: A machine is known by its device identity

```meta
type: invariant
rule: dev-pc-management.machine-registry.machine-is-known-by-its-device-identity
tests: [unit:dotnet:Backlog.Modules.DevPc.Adapters.UnitTests.Rules.DevPcRuleProofs.A_machine_that_sent_two_records_and_this_device_echoed_back_are_one_row_each, unit:dotnet:Backlog.Modules.DevPc.Adapters.UnitTests.FileSystem.SessionMachineRegistryTests]
```

A machine's `MachineId` is the device identity Sync pairs on, never its name. The
registry lists a machine once per id, this device first, and passes over a
record whose environment id is not a device identity.

Enforced at: `SessionMachineRegistry.MachineIsKnownByItsDeviceIdentity` (`dev-pc-management.machine-registry.machine-is-known-by-its-device-identity`), in `SessionMachineRegistry.GetMachinesAsync()`

### Invariant: Per-PC choices follow the machine

```meta
type: invariant
rule: dev-pc-management.machine-registry.per-pc-choices-follow-the-machine
tests: [unit:dotnet:Backlog.Modules.DevPc.Adapters.UnitTests.Rules.DevPcRuleProofs.The_choices_kept_under_the_machines_name_are_read_under_its_id, unit:dotnet:Backlog.Modules.DevPc.Adapters.UnitTests.DevToolMachineFolderTests]
```

The tools pane keeps a machine's choices and last run under its `MachineId`, so a
rename keeps them. A folder named after the machine is copied under the id once,
when none exists there yet. The copy never overwrites the id's folder and
leaves the name's folder for older builds. A copy the disk refuses reads and
writes the name's folder instead, so no choice is lost.

Enforced at: `DevToolConfiguration.PerPcChoicesFollowTheMachine` (`dev-pc-management.machine-registry.per-pc-choices-follow-the-machine`), in `DevToolConfiguration.AdoptLegacyPcFolder()`

### Invariant: All machine changes go through the registry

```meta
type: invariant
```

A registered machine changes only through the Machine Registry.

Enforced at: open

### Invariant: Updates go only to registered machines

```meta
type: invariant
```

A machine receives tool updates only once it is registered.

Enforced at: open

### Invariant: Connections go only to registered machines

```meta
type: invariant
```

A remote connection is made only to a registered machine.

Enforced at: open

### Invariant: Coming online needs a heartbeat

```meta
type: invariant
```

A machine moves from `offline` to `online` only on an explicit heartbeat ([Machine status lifecycle](domain.md#machine-status)).

Enforced at: open

### Invariant: Pending updates are bounded

```meta
type: invariant
```

A machine's `pending_updates` holds no more than a fixed number of updates.

Enforced at: open

### Invariant: A finished update moves to history

```meta
type: invariant
```

A completed or failed update leaves `pending_updates` and joins `updates_history` as an [Update Record](domain.md#update-record).

Enforced at: open
