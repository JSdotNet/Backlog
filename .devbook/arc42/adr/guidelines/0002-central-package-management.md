# ADR 0002: Central Package Management

```meta
date: 2026-12-22
related: [".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's ADR 0002 (decided 2026-05-28,
`guide/adrs/0002-central-package-management.md`), imported 2026-08-27.

## Decision

1. Every package version is declared once, centrally, in a root
   `Directory.Packages.props`.
2. Project files reference packages **by name only** — no local `Version`
   attribute.
3. A new package is added with a central `PackageVersion` entry in the same
   change.
4. Upgrades happen centrally and are validated across every project they touch.
5. A project-local version override is rare, justified, and carries a short
   rationale comment in the project file. It is an exception, not a convenience.

Shared build defaults (`TargetFramework`, `LangVersion`) belong in
`Directory.Build.props`; a subtree that needs its own default package set gets a
child `Directory.Build.props` that imports the root one.

## How Backlog applies it

- `Directory.Packages.props` at the repository root is the single version
  catalog, with `ManagePackageVersionsCentrally` on.
- `tests/Directory.Build.props` carries the test-only package defaults so test
  dependencies do not leak into production projects.
- `$(MauiVersion)` comes from the root `Directory.Build.props`, which
  `Microsoft.Common.props` imports just before the packages file.
- `RestorePackagesWithLockFile` is on in the root `Directory.Build.props`, so
  every project commits the `packages.lock.json` its restore writes. The pull
  request workflow's `dotnet` job and the nightly run restore
  `Backlog.WithoutAppHeads.slnf` with `--locked-mode`: a package that resolves
  differently from the committed file fails the run with NU1004 instead of
  building. Both cache the NuGet packages folder through `setup-dotnet`, keyed on
  the lock files. A local restore still rewrites the files, so a package change
  commits them with the version it moves (issue #748).
- **Transitive pinning is on** (org ADR 0001). `Directory.Packages.props` sets
  `CentralPackageTransitivePinningEnabled`, so a version declared there lifts
  every transitive copy of that package to it, and one project cannot quietly run
  an older copy than another. Each lift shows in the committed lock files and is
  reviewed with them. A declared version below what a dependency asks for fails
  restore with NU1109: the entry is raised, and pinning stays on.
- **A package no project references is declared only as an advisory pin.** Its
  `PackageVersion` entry exists to lift a vulnerable transitive copy past an
  advisory, and the comment right above it names the advisory, says why the pin
  is needed, and says when to drop it — once the dependency that brings the
  package asks for a patched version itself. `BuildPolicyTests` holds YamlDotNet
  to that: its entry needs a comment naming a GHSA advisory and a committed lock
  file that resolves it at exactly the declared version.

## Deviations and gaps

- **The two MAUI heads keep no lock file.** `Backlog.Desktop` and
  `Backlog.Mobile` set `RestorePackagesWithLockFile` to `false` in their own
  project files. Their restore graph changes with the runtime identifier: the
  pull request restores the desktop head with `RuntimeIdentifierOverride=win-x64`
  and again with `-r win-x64`, the releases add the MSIX properties or restore the
  Android head on ubuntu, and `net10.0-android` brings in the Android runtime
  identifiers. One committed file could not match every one of those restores. So
  the app-heads job restores without `--locked-mode`: the runtime identifier flows
  into every project the heads reference and rewrites those projects' lock files
  on the runner. The release and deploy workflows restore unlocked and uncached.
  The option not taken gives the heads lock files too. It declares a fixed
  `RuntimeIdentifiers` list in each head, replaces the two desktop restores with
  one `RuntimeIdentifierOverride` restore, and runs every head restore in locked
  mode, the release workflows included.
- **The AppHost's lock file is free of host runtime identifiers only while
  `AspireUseCliBundle` is on.** With it off, `Aspire.AppHost.Sdk` adds
  `Aspire.Dashboard.Sdk.<rid>` and `Aspire.Hosting.Orchestration.<rid>` for the
  restoring machine's own runtime identifier. The AppHost's lock file would then
  hold only for machines of that kind: win-x64 on the windows-latest runners and
  the developer machines.
- `.devbook/arc42/09-architecture-decisions.md` recorded this decision as "not adopted"
  until 2026-08-27. That was stale; CPM is adopted.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-22 | A package no project references may be declared as an advisory pin; YamlDotNet is pinned at 18.1.2. | Aspire.Hosting 17.0.2 brings YamlDotNet 18.1.0, whose advisory GHSA-r5w3-c3gf-w53h fails restore with NU1903. |
| 2026-11-25 | Transitive pinning is turned on. | Org ADR 0001 sets it, so every project resolves a declared package at one version. |
| 2026-08-27 | Imported from org ADR 0002: every package version is declared once, in `Directory.Packages.props`. | The organization's default for a .NET solution. |
