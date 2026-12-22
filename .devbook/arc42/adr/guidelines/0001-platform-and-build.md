# ADR 0001: Platform and build

```meta
date: 2026-12-22
related: [".devbook/tech/shared.md", ".devbook/arc42/adr/0062-repository-automation-stays-powershell-and-node.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0001 (dated 2026-12-15,
`defaults/arc42/adr/0001-platform-and-build.md`), imported 2026-12-20.

## Decision

- **Runtime.** Every app follows the newest GA .NET release, STS included: today .NET 11 and
  C# 15. A repository moves within three months of GA. `global.json` pins the SDK with
  `rollForward: latestFeature`. Preview language and runtime features are never used.
- **Packages.** Every version lives in the root `Directory.Packages.props`, exact and never
  floating, with transitive pinning on. Each project commits a `packages.lock.json`.
- **Publish age.** The root `nuget.config` sets `minPublishAgeHours="72"` on its one source, so
  `dotnet package add` and `update` never pick a version younger than three days. A package the
  team publishes itself is listed in `<minPublishAgeExceptions>`.
- **Build policy**, set once in the root `Directory.Build.props`: latest analysis level, code
  style enforced in the build, every warning an error, and CS8509 an error, so a `switch` over a
  union that misses a case does not compile. One root `.editorconfig` holds every severity.
- **CI** restores with `--locked-mode`. A Dependabot NuGet pull request regenerates every lock
  file before its checks run.
- **Scripts** are C# file-based apps in `scripts/`, one `verb-noun.cs` each.

## How Backlog applies it

- The root `Directory.Build.props` sets `net11.0` and the whole build policy, and adds `CS8524`
  to `NoWarn`, the unnamed-enum-value variant of CS8509. `BuildPolicyTests` holds the policy.
- The MAUI heads, `Backlog.Desktop` and `Backlog.Mobile`, override the framework with their
  platform targets. That is the same baseline per platform, not an exception.
- `global.json` pins SDK 11.0.100 and selects the Microsoft Testing Platform runner.
- `Directory.Packages.props` is the single version catalog, with
  `CentralPackageTransitivePinningEnabled` on. `tests/Directory.Build.props` holds the packages
  every test project shares.
- A package no project references is declared only as an advisory pin: its `PackageVersion`
  entry lifts a vulnerable transitive copy past an advisory, and the comment right above it
  names the advisory, says why the pin is needed, and says when to drop it, once the dependency
  that brings the package asks for a patched version itself. Each lift shows in the committed
  lock files. `BuildPolicyTests` holds YamlDotNet to that: its entry needs a comment naming a
  GHSA advisory and a committed lock file that resolves it at exactly the declared version. A
  declared version below what a dependency asks for fails restore with NU1109: the entry is
  raised, and pinning stays on.
- `nuget.config` sets the 72 hours and exempts `JSdotNet.*`.
- The pull request and nightly workflows restore `Backlog.WithoutAppHeads.slnf` with
  `--locked-mode`. `dependabot-lockfiles.yml` regenerates the lock files.
- The VS Code extension (`src/App/Backlog.Ide.VsCode`) is TypeScript and outside this decision.

## Deviations and gaps

- **Repository automation stays PowerShell and Node**
  ([local ADR 0062](../0062-repository-automation-stays-powershell-and-node.md)). There is no
  `scripts/` folder and no C# file-based app.
- **The two MAUI heads keep no lock file.** Their restore graph changes with the runtime
  identifier, so one committed file cannot match every restore. The app-heads job, the release
  and the deploy workflows restore unlocked.
- **One CI job restores unlocked**: the `c4` job of `devbook-metadata.yml`, over the solution filter.
- **The AppHost's lock file depends on `AspireUseCliBundle`.** With that property off, the file
  would hold packages for the restoring machine's own runtime identifier.

## History

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-22 | How Backlog applies it: a package no project references is declared only as an advisory pin, its comment naming the advisory, and a committed lock file resolves it at the declared version. | Carried from main commit c113c549d (PR #2800), which pinned YamlDotNet 18.1.2 past GHSA-r5w3-c3gf-w53h and recorded the rule in the guideline this one replaces, `guidelines/0002-central-package-management.md`. |
