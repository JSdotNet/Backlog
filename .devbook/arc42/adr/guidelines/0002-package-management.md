# ADR 0002: Package management

```meta
date: 2026-12-23
related: [".devbook/tech/tooling.md", ".devbook/arc42/adr/guidelines/0001-platform-and-build.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0002 (dated 2026-12-20,
`defaults/arc42/adr/0002-package-management.md`), imported 2026-12-23.

## Decision

- **Central versions.** Every version lives in the root `Directory.Packages.props`, exact and never
  floating, with transitive pinning on. That file is never nested.
- **Lock files.** Each project commits a `packages.lock.json`, and CI restores with `--locked-mode`.
  A Dependabot NuGet pull request regenerates every lock file before its checks run.
- **Publish age.** The root `nuget.config` sets `minPublishAgeHours="72"` on its one source, so
  `dotnet package add` and `update` never pick a version younger than three days. A package the
  team publishes itself is listed in `<minPublishAgeExceptions>`.
- **Inheritance.** Every project inherits the root files. A nested `Directory.Build.props` imports
  the root one on its first line and only adds to it. A project file never holds a version.

## How Backlog applies it

- `Directory.Packages.props` is the single version catalog, with
  `CentralPackageTransitivePinningEnabled` on. `tests/Directory.Build.props` imports the root and
  holds the packages every test project shares.
- A package no project references is declared only as an advisory pin: its `PackageVersion`
  entry lifts a vulnerable transitive copy past an advisory. The comment right above it
  names the advisory, says why the pin is needed, and says when to drop it: once the dependency
  that brings the package asks for a patched version itself.
- Each lift shows in the committed lock files. `BuildPolicyTests` holds YamlDotNet to that: its
  entry needs a comment naming a GHSA advisory and a committed lock file that resolves it at
  exactly the declared version.
- A declared version below what a dependency asks for fails restore with NU1109: the entry is
  raised, and pinning stays on.
- `nuget.config` sets the 72 hours and exempts `JSdotNet.*`.
- The pull request, nightly and evidence workflows restore `Backlog.WithoutAppHeads.slnf` with
  `--locked-mode`. `dependabot-lockfiles.yml` regenerates the lock files.

## Deviations and gaps

- **The MAUI heads keep no lock file.** Their restore graph changes with the runtime
  identifier, so one committed file cannot match every restore. The app-heads job, the release
  and the deploy workflows restore unlocked.
- **One CI job restores unlocked**: the `c4` job of `devbook-metadata.yml`, over the solution filter.
- **The AppHost's lock file depends on `AspireUseCliBundle`.** With that property off, the file
  would hold packages for the restoring machine's own runtime identifier.

## History

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | A record of its own. Its rules and the row below come from [0001](0001-platform-and-build.md). | app-defaults split its ADR 0001. |
| 2026-12-22 | How Backlog applies it: a package no project references is declared only as an advisory pin, its comment naming the advisory, and a committed lock file resolves it at the declared version. | Carried from main commit c113c549d (PR #2800), which pinned YamlDotNet 18.1.2 past GHSA-r5w3-c3gf-w53h and recorded the rule in the guideline this one replaces, `guidelines/0002-central-package-management.md`. |
