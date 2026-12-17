# Invariants

```meta
type: invariants
```

What each aggregate on [`domain.md`](domain.md) enforces, one chapter per aggregate: each rule, where it is enforced, and the unit test that proves it.

## Machine Registry

```meta
type: invariants
related: [.devbook/domain/dev-pc-management/domain.md#machine-registry, .devbook/domain/dev-pc-management/domain.md#machine, .devbook/domain/dev-pc-management/domain.md#tool-catalog-entry, .devbook/domain/dev-pc-management/domain.md#version-authority]
```

> The rules the Machine Registry holds its machines, their [updates](domain.md#pending-update) and their [catalog entries](domain.md#tool-catalog-entry) to.

No code yet keeps the fleet half of the registry, so its rules are not invariants yet. Once built, the registry is to hold that:

- a registered machine changes only through the Machine Registry;
- a machine receives tool updates only once it is registered;
- a remote connection is made only to a registered machine;
- a machine moves from `offline` to `online` only on an explicit heartbeat ([Machine status lifecycle](domain.md#machine-status));
- a machine's `pending_updates` holds no more than a fixed number of updates;
- a completed or failed update leaves `pending_updates` and joins `updates_history` as an [Update Record](domain.md#update-record).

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

### Invariant: Versions are compared only within one authority

```meta
type: invariant
related: [.devbook/domain/dev-pc-management/domain.md#version-authority]
tests: [unit:dotnet:Backlog.Modules.DevPc.Adapters.UnitTests.DevToolVersionAuthorityTests]
```

A tool's installed and available versions are compared only when both come from the
same [Version Authority](domain.md#version-authority) or at least one is
`Unattributed`. Update installs from one source, so it could never clear a difference
between two.

Enforced at: structure — `DevToolHostState.ComparableAuthorities`, which `ReportsUpdate` and `DevToolInfo.AvailableVersionKnown` both ask; its ordinary test is `DevToolVersionAuthorityTests`

### Invariant: Only a newer dotted version is an update

```meta
type: invariant
related: [.devbook/domain/dev-pc-management/domain.md#tool-catalog-entry]
tests: [unit:dotnet:Backlog.Modules.DevPc.Adapters.UnitTests.DevToolVersionComparisonTests.An_installed_version_ahead_of_the_available_one_is_not_an_update, unit:dotnet:Backlog.Modules.DevPc.Adapters.UnitTests.DevToolVersionComparisonTests.A_newer_available_version_is_an_update, unit:dotnet:Backlog.Modules.DevPc.Adapters.UnitTests.DevToolVersionComparisonTests.The_same_number_at_two_widths_is_the_same_version]
```

Between two versions made only of dotted numbers, the available one is an update only
when it is newer. An application that updates itself often runs ahead of the source the
catalog reads.

Enforced at: structure — `DevToolInfo.VersionDiffers()`; its ordinary test is `DevToolVersionComparisonTests`

### Invariant: A version without an order updates on any difference

```meta
type: invariant
related: [.devbook/domain/dev-pc-management/domain.md#tool-catalog-entry]
tests: [unit:dotnet:Backlog.Modules.DevPc.Adapters.UnitTests.DevToolVersionComparisonTests.A_version_that_is_not_a_dotted_number_compares_as_text, unit:dotnet:Backlog.Modules.DevPc.Adapters.UnitTests.DevToolVersionComparisonTests.Two_different_commits_differ_in_either_direction, unit:dotnet:Backlog.Modules.DevPc.Adapters.UnitTests.DevToolVersionComparisonTests.The_same_commit_twice_is_not_an_update]
```

Between two versions of which at least one is not a dotted number, such as two commits,
any difference is an update.

Enforced at: structure — `DevToolInfo.VersionDiffers()`; its ordinary test is `DevToolVersionComparisonTests`

### Invariant: An extension's available version is never a pre-release

```meta
type: invariant
related: [.devbook/domain/dev-pc-management/domain.md#tool-catalog-entry]
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolOutputTests.A_pre_release_is_not_the_available_version, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolOutputTests.An_extension_whose_only_answer_is_a_pre_release_reports_nothing]
```

The available version of a VS Code extension is the latest stable one its marketplace
lists, never a pre-release. VS Code installs the stable one, so an update to a
pre-release would never arrive.

Enforced at: structure — `DevToolOutput.ParseMarketplaceExtensionVersions()`; its ordinary test is `DevToolOutputTests`

### Invariant: The only missing tools Update all takes are marketplaces and installable applications

```meta
type: invariant
related: [.devbook/domain/dev-pc-management/domain.md#tool-catalog-entry, .devbook/domain/dev-pc-management/features.md#local-tool-enablement-and-updates]
tests: [unit:dotnet:Backlog.Modules.DevPc.Adapters.UnitTests.DevToolRunProgressTests.Update_all_takes_a_row_behind_a_missing_marketplace_and_an_installable_application, unit:dotnet:Backlog.Modules.DevPc.Adapters.UnitTests.DevToolRunProgressTests.Update_all_leaves_out_a_missing_plugin_and_what_is_switched_off_or_not_installable]
```

Update all takes every switched-on tool with an update the app can install, and a missing
one only when it is a marketplace or an application the app can install. Every Claude
plugin needs its marketplace, and an application the app cannot install would fail on
every run.

Enforced at: structure — `DevToolRunQueueItem.InUpdateAll()`, which both the run and the pane's queue ask; its ordinary test is `DevToolRunProgressTests`
