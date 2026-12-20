# Invariants

```meta
type: invariants
```

What each aggregate and domain service on [`domain.md`](domain.md) enforces: each rule, where it is enforced, and the unit test that proves it.

## Repository Registry

```meta
type: invariants
related: [.devbook/domain/repositories/domain.md#repository-registry]
```

> The rules the Repository Registry holds every registry edit to, and the rules it will hold its health scoring to. Scanning and health scoring are planned and not built.

Two of its rules have no code yet, so they are not invariants yet: health metrics are to be calculated only for a registered repository, and an [Access Hint](domain.md#access-hint) is to name where a credential is kept and never hold the credential.

### Invariant: Archiving keeps the repository's identity and settings

```meta
type: invariant
rule: repositories.repository-registry.archiving-keeps-identity-and-settings
tests: [unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.Rules.RepositoryRegistryRuleProofs.Archiving_sets_the_flag_and_keeps_the_rest_of_the_row, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.RepositoryArchiveTests.Archiving_and_unarchiving_change_nothing_but_the_flag, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.RepositoryArchiveTests.Every_other_mutator_keeps_the_flag, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.RepositoryArchiveTests.A_re_typed_repositories_list_keeps_the_flag]
```

Archiving or unarchiving a repository changes only whether it is [archived](domain.md#archived-repository): its `RepositoryId`, alias, clone directory, colour, account, token, devbook folder settings and pull request labels stay as they were.
Unarchive restores everything only because Archive never touched it.

Enforced at: `GitHubSettingsStore.ArchivingKeepsIdentityAndSettings` (`repositories.repository-registry.archiving-keeps-identity-and-settings`), in `GitHubSettingsStore.SetRepositoryArchived()`, which changes the flag of the one row and nothing else

### Invariant: The last active repository cannot be archived

```meta
type: invariant
rule: repositories.repository-registry.last-active-repository-stays
tests: [unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.Rules.RepositoryRegistryRuleProofs.Archiving_the_last_active_repository_is_refused_and_leaves_it_active, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.RepositoryArchiveTests.The_last_active_repository_cannot_be_removed_dropped_or_merged_away_while_others_are_archived, unit:dotnet:Backlog.Desktop.UI.UnitTests.SettingsRepositoryArchiveTests.The_last_active_repository_cannot_be_archived_and_says_one_must_stay_active]
```

A registry that holds at least one repository holds at least one [active repository](domain.md#active-repository).
No edit may leave repositories with none active: archiving the last active one, removing it while the others are archived, dropping it from a retyped list, or merging it into an archived one.
Each is refused with "One repository must stay active." (`GitHubSettingsStore.LastActiveRepository`).
Removing every repository is allowed, because an empty registry has nothing to fall back to.
The default repository and every single-repository setup need a repository to fall back to.

Enforced at: `GitHubSettingsStore.LastActiveRepositoryStays` (`repositories.repository-registry.last-active-repository-stays`), in `SetRepositoryArchived()`, `RemoveRepository()`, `SetRepositories()` and the merge in `RenameRepository()`, each refusing with the guard's message, `GitHubSettingsStore.LastActiveRepository`

### Invariant: The default repository is the first active one

```meta
type: invariant
rule: repositories.repository-registry.default-repository-is-first-active
tests: [unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.Rules.RepositoryRegistryRuleProofs.An_archived_first_entry_is_skipped_for_the_default, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.RepositoryArchiveTests.The_default_repository_skips_an_archived_first_entry, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.GitHubIntegrationPullRequestListTests.The_active_repositories_leave_the_archived_ones_out, unit:dotnet:Backlog.Modules.Devbook.Adapters.UnitTests.FileSystem.DevbookFolderSourceBranchTests.An_unscoped_question_falls_back_to_the_first_active_repository]
```

The default repository is the first repository in the registry's order that is not archived, never an archived one.

Enforced at: `GitHubSettings.DefaultRepositoryIsFirstActive` (`repositories.repository-registry.default-repository-is-first-active`), which `GitHubSettings.DefaultRepository` asks of each row in the registry's order

### Invariant: A rename or merge keeps the repository archived

```meta
type: invariant
rule: repositories.repository-registry.rename-keeps-archived
tests: [unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.Rules.RepositoryRegistryRuleProofs.A_renamed_archived_repository_stays_archived, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.RepositoryArchiveTests.A_rename_keeps_an_archived_repository_archived, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.RepositoryArchiveTests.A_merge_keeps_the_repository_it_keeps_archived_as_it_was, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.RepositoryArchiveTests.A_merge_of_an_archived_row_into_an_active_one_leaves_it_active]
```

A rename leaves an archived repository archived, and a merge leaves the repository it keeps archived or active as it was.

Enforced at: `GitHubSettingsStore.RenameKeepsArchived` (`repositories.repository-registry.rename-keeps-archived`), in `GitHubSettingsStore.RenameRepository()`, which gives the renamed row the flag it had; a merge keeps the kept row as it is configured

### Invariant: A rename relabels only an alias that is still its old name

```meta
type: invariant
related: [.devbook/domain/repositories/domain.md#repository-alias, .devbook/arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md]
rule: repositories.repository-registry.rename-relabels-only-an-old-name-alias
tests: [unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.Rules.RepositoryRegistryRuleProofs.A_rename_keeps_an_alias_somebody_chose, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.RepositoryAliasMoveTests.A_rename_relabels_a_repository_whose_alias_is_its_old_name_and_records_the_move, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.RepositoryAliasMoveTests.A_rename_keeps_a_custom_alias_and_records_no_move, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.RepositoryAliasMoveTests.A_change_of_owner_or_of_case_alone_records_no_move, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.RepositoryAliasMoveTests.A_rename_onto_a_name_another_repository_answers_to_takes_the_owner_name_form, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.RepositoryAliasMoveTests.A_merge_moves_the_renamed_alias_to_the_kept_one_even_when_it_was_custom]
```

A rename that is not a merge relabels a repository only when its [alias](domain.md#repository-alias) equals the alias its old name normalizes to, the one it took when registered without one of its own.
The new alias is the new name's, or the `owner-name` form, then a counter, when a different repository holds that name; an alias is never taken from another repository.
An alias the person chose stays, and a change of owner alone or of case alone relabels nothing, because the normalized name does not change.
A merge always moves the renamed row's alias to the kept row's, custom or not.

Enforced at: `GitHubSettingsStore.RenameRelabelsOnlyAnOldNameAlias` (`repositories.repository-registry.rename-relabels-only-an-old-name-alias`), in `GitHubSettingsStore.RenameRepository()`, with `GitHubSettings.UniqueAlias()`

### Invariant: An evidence source git would not take is never saved

```meta
type: invariant
rule: repositories.repository-registry.evidence-source-is-one-git-would-take
related: [.devbook/domain/repositories/requirements.md#requirement-a-branch-or-folder-git-would-not-take-is-refused]
tests: [unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.Rules.EvidenceSourceRuleProofs.A_ref_or_a_folder_git_would_not_take_is_refused_and_nothing_saved, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.EvidenceSourceSettingsTests.A_ref_or_prefix_git_would_not_take_is_refused_and_nothing_saved]
```

A repository's evidence branch never holds a name git would not take, such as one with a space, a leading dash or a `..`, and its evidence folder never climbs out of that branch.

Enforced at: `EvidenceSourceSetting.EvidenceSourceIsOneGitWouldTake` (`repositories.repository-registry.evidence-source-is-one-git-would-take`), asked by `EvidenceSourceSetting.TryCleanRef()` and `EvidenceSourceSetting.TryCleanPrefix()`; `GitHubSettingsStore.SetEvidenceSource()` saves nothing when either refuses the value

### Invariant: Every other registry edit keeps the evidence source

```meta
type: invariant
rule: repositories.repository-registry.other-edits-keep-the-evidence-source
related: [.devbook/domain/repositories/requirements.md#requirement-the-evidence-source-travels-to-a-paired-device]
tests: [unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.Rules.EvidenceSourceRuleProofs.Every_other_registry_edit_keeps_the_evidence_source, unit:dotnet:Backlog.Infrastructure.GitHub.UnitTests.EvidenceSourceSettingsTests.Every_other_mutator_keeps_the_source]
```

Only setting the evidence source changes a repository's evidence branch and folder; retyping the list, a colour, a clone, a devbook source, labels or a rename leave them as they were.

Enforced at: `GitHubSettingsStore.OtherEditsKeepTheEvidenceSource` (`repositories.repository-registry.other-edits-keep-the-evidence-source`), in `GitHubSettingsStore.PreserveExistingRepositorySettings()`, which carries them through `SetRepositories()`; `GitHubSettingsStore.SetEvidenceSource()` is the one mutator that writes them

### Invariant: An environment has one home

```meta
type: invariant
tests: [unit:dotnet:Backlog.Modules.Repositories.UnitTests.EnvironmentsTests.The_no_repository_group_holds_its_own_environments_apart_from_every_repository, unit:dotnet:Backlog.Modules.Repositories.UnitTests.EnvironmentsTests.A_repository_id_names_its_home_whatever_its_case, unit:dotnet:Backlog.Modules.Repositories.UnitTests.EnvironmentsTests.An_environment_is_arranged_only_in_its_own_home]
```

Each [Environment](domain.md#environment) belongs to exactly one repository or to the [No-repository Group](domain.md#no-repository-group).

Enforced at: structure — `Environments` (`src/Modules/Repositories/Backlog.Modules.Repositories/Services/Environments.cs`), which keeps each environment under the one `EnvironmentHome` it was added to and finds it only there

### Invariant: An environment keeps its name and says how to reach it

```meta
type: invariant
rule: repositories.repository-registry.an-environment-has-a-name-and-a-launch-link
tests: [unit:dotnet:Backlog.Modules.Repositories.UnitTests.Rules.EnvironmentRuleProofs.An_environment_without_a_name_or_an_openable_launch_link_is_not_added, unit:dotnet:Backlog.Modules.Repositories.UnitTests.EnvironmentsTests.An_environment_needs_a_name_and_a_launch_link_that_can_be_opened, unit:dotnet:Backlog.Modules.Repositories.UnitTests.EnvironmentsTests.Arranging_an_environment_leaves_its_name_type_and_launch_link_alone]
```

Each [Environment](domain.md#environment) keeps its name for its whole life and has a type and exactly one [Launch Link](domain.md#launch-link).

Enforced at: `Environments.AnEnvironmentHasANameAndALaunchLink` (`repositories.repository-registry.an-environment-has-a-name-and-a-launch-link`), in `Environments.Add()`, which refuses an environment without a name or an openable launch link; no mutator renames one

### Invariant: Arranging an environment leaves its launch link alone

```meta
type: invariant
tests: unit:dotnet:Backlog.Modules.Repositories.UnitTests.EnvironmentsTests.Arranging_an_environment_leaves_its_name_type_and_launch_link_alone
```

Pinning, hiding or reordering an [Environment](domain.md#environment) never changes its launch link.

Enforced at: structure — `Environments.SetPinned()`, `Environments.SetHidden()` and `Environments.Move()`, which change only the pin, the hidden flag and the order

## Repository Scan

```meta
type: invariants
related: [.devbook/domain/repositories/domain.md#repository-scan]
```

> The rules every Repository Scan will keep, whoever starts it.

No code yet runs a scan, so its rules are not invariants yet. Once built, every scan is to:

- populate the repository's [package manifests](domain.md#package-manifest) from the manifest files it parses;
- sync the repository's [GitHub metadata](domain.md#github-metadata);
- generate a [Health Score Snapshot](domain.md#health-score-snapshot).
