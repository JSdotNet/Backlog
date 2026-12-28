# Invariants

```meta
type: invariants
```

What each aggregate on [`domain.md`](domain.md) enforces, one chapter per aggregate: each rule, where it is enforced, and the unit test that proves it.

## Machine Registry

```meta
type: invariants
related: [.devbook/domain/dev-pc-management/domain.md#machine-registry, .devbook/domain/dev-pc-management/domain.md#pc-folder, .devbook/domain/dev-pc-management/domain.md#tool-catalog-entry, .devbook/domain/dev-pc-management/domain.md#version-authority]
```

> The rules the Machine Registry holds each [PC folder](domain.md#pc-folder), the [updates](domain.md#pending-update) and the [catalog entries](domain.md#tool-catalog-entry) to.

No code yet keeps the fleet half of the registry, so its rules are not invariants yet. Once built, the registry is to hold that:

- a registered machine changes only through the Machine Registry;
- a machine receives tool updates only once it is registered;
- a remote connection is made only to a registered machine;
- a machine moves from `offline` to `online` only on an explicit heartbeat ([Machine status lifecycle](domain.md#machine-status));
- a machine's `pending_updates` holds no more than a fixed number of updates;
- a completed or failed update leaves `pending_updates` and joins `updates_history` as an [Update Record](domain.md#update-record).

### Invariant: Per-PC choices follow the machine

```meta
type: invariant
rule: dev-pc-management.machine-registry.per-pc-choices-follow-the-machine
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.Rules.DevPcRuleProofs.The_choices_kept_under_the_machines_name_are_read_under_its_id, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolMachineFolderTests]
```

Where an app keeps a PC's choices and last run beside the tool list, they are kept under the
key of its [PC folder](domain.md#pc-folder), so a rename keeps them. No app does now: Dev PCs
keeps them beside its settings, where a rename does not reach. A folder named after the PC is
copied under the key once, when none exists there yet. The copy never overwrites the key's
folder and leaves the name's folder for older builds. A copy the disk refuses reads and
writes the name's folder instead, so no choice is lost.

Enforced at: `DevToolConfiguration.PerPcChoicesFollowTheMachine` (`dev-pc-management.machine-registry.per-pc-choices-follow-the-machine`), in `DevToolConfiguration.AdoptLegacyPcFolder()`

### Invariant: Versions are compared only within one authority

```meta
type: invariant
rule: dev-pc-management.machine-registry.versions-are-compared-within-one-authority
related: [.devbook/domain/dev-pc-management/domain.md#version-authority]
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.Rules.DevPcRuleProofs.Two_columns_from_two_authorities_are_never_an_update, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolVersionAuthorityTests]
```

A tool's installed and available versions are compared only when both come from the
same [Version Authority](domain.md#version-authority) or at least one is
`Unattributed`. Update installs from one source, so it could never clear a difference
between two.

Enforced at: `DevToolHostState.VersionsAreComparedWithinOneAuthority` (`dev-pc-management.machine-registry.versions-are-compared-within-one-authority`), in `DevToolHostState.ComparableAuthorities`, which `ReportsUpdate` and `DevToolInfo.AvailableVersionKnown` both ask

### Invariant: Only a newer dotted version is an update

```meta
type: invariant
rule: dev-pc-management.machine-registry.only-a-newer-dotted-version-is-an-update
related: [.devbook/domain/dev-pc-management/domain.md#tool-catalog-entry]
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.Rules.DevPcRuleProofs.An_installed_version_ahead_of_the_available_one_is_not_an_update, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolVersionComparisonTests.An_installed_version_ahead_of_the_available_one_is_not_an_update, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolVersionComparisonTests.A_newer_available_version_is_an_update, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolVersionComparisonTests.The_same_number_at_two_widths_is_the_same_version]
```

Between two versions made only of dotted numbers, the available one is an update only
when it is newer. An application that updates itself often runs ahead of the source the
catalog reads.

Enforced at: `DevToolInfo.OnlyANewerDottedVersionIsAnUpdate` (`dev-pc-management.machine-registry.only-a-newer-dotted-version-is-an-update`), in `DevToolInfo.VersionDiffers()`

### Invariant: A version without an order updates on any difference

```meta
type: invariant
rule: dev-pc-management.machine-registry.a-version-without-an-order-updates-on-any-difference
related: [.devbook/domain/dev-pc-management/domain.md#tool-catalog-entry]
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.Rules.DevPcRuleProofs.Two_different_commits_differ_in_either_direction, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolVersionComparisonTests.A_version_that_is_not_a_dotted_number_compares_as_text, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolVersionComparisonTests.Two_different_commits_differ_in_either_direction, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolVersionComparisonTests.The_same_commit_twice_is_not_an_update]
```

Between two versions of which at least one is not a dotted number, such as two commits,
any difference is an update.

Enforced at: `DevToolInfo.AVersionWithoutAnOrderUpdatesOnAnyDifference` (`dev-pc-management.machine-registry.a-version-without-an-order-updates-on-any-difference`), in `DevToolInfo.VersionDiffers()`

### Invariant: An extension's available version is never a pre-release

```meta
type: invariant
rule: dev-pc-management.machine-registry.an-extensions-available-version-is-never-a-pre-release
related: [.devbook/domain/dev-pc-management/domain.md#tool-catalog-entry]
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.Rules.DevPcRuleProofs.A_pre_release_is_not_the_available_version, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolOutputTests.A_pre_release_is_not_the_available_version, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolOutputTests.An_extension_whose_only_answer_is_a_pre_release_reports_nothing]
```

The available version of a VS Code extension is the latest stable one its marketplace
lists, never a pre-release. VS Code installs the stable one, so an update to a
pre-release would never arrive.

Enforced at: `DevToolOutput.AnExtensionsAvailableVersionIsNeverAPreRelease` (`dev-pc-management.machine-registry.an-extensions-available-version-is-never-a-pre-release`), in `DevToolOutput.ParseMarketplaceExtensionVersions()`

### Invariant: The only missing tools Update all takes are marketplaces and installable applications

```meta
type: invariant
rule: dev-pc-management.machine-registry.update-all-takes-only-missing-marketplaces-and-installable-applications
related: [.devbook/domain/dev-pc-management/domain.md#tool-catalog-entry, .devbook/domain/dev-pc-management/features.md#local-tool-enablement-and-updates]
tests: [unit:dotnet:Backlog.Modules.DevPc.UnitTests.Rules.DevPcRuleProofs.Update_all_leaves_out_a_missing_plugin_and_an_application_that_cannot_be_installed, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolRunProgressTests.Update_all_takes_a_row_behind_a_missing_marketplace_and_an_installable_application, unit:dotnet:Backlog.Modules.DevPc.UnitTests.DevToolRunProgressTests.Update_all_leaves_out_a_missing_plugin_and_what_is_switched_off_or_not_installable]
```

Update all takes every switched-on tool with an update the app can install, and a missing
one only when it is a marketplace or an application the app can install. Every Claude
plugin needs its marketplace, and an application the app cannot install would fail on
every run.

Enforced at: `DevToolRunQueueItem.UpdateAllTakesOnlyMissingMarketplacesAndInstallableApplications` (`dev-pc-management.machine-registry.update-all-takes-only-missing-marketplaces-and-installable-applications`), in `DevToolRunQueueItem.InUpdateAll()`, which both the run and the Overview's count ask
