# ADR 0001: Platform and build

```meta
date: 2026-12-23
related: [".devbook/tech/shared.md", ".devbook/tech/tooling.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0001 (dated 2026-12-20,
`defaults/arc42/adr/0001-platform-and-build.md`), imported 2026-12-23.

## Decision

- **Runtime.** Every app follows the newest GA .NET release, STS included: today .NET 11 and
  C# 15. A repository moves within three months of GA. `global.json` pins the SDK with
  `rollForward: latestFeature`, and the C# version is the SDK's default. Preview language and
  runtime features are never used.
- **Build policy**, set once in the root `Directory.Build.props`: latest analysis level, code
  style enforced in the build, every warning an error in every configuration, and CS8509 an error,
  so a `switch` over a union that misses a case does not compile.
- One root `.editorconfig` holds every style and analyzer severity.
- The pull request pipeline builds with this same policy.

## How Backlog applies it

- The root `Directory.Build.props` sets `net11.0` and the whole build policy, and adds `CS8524`
  to `NoWarn`, the unnamed-enum-value variant of CS8509. `BuildPolicyTests` holds the policy.
- The MAUI heads, `Backlog.Desktop`, `Backlog.DevPcs` and `Backlog.Mobile`, override the framework
  with their platform targets. That is the same baseline per platform, not an exception.
- `global.json` pins SDK 11.0.100 and selects the Microsoft Testing Platform runner.
- The VS Code extension (`src/App/Backlog.Ide.VsCode`) is TypeScript and outside this decision.

## Deviations and gaps

- None.

## History

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | Package versions, lock files and the publish age move to [0002](0002-package-management.md), and scripts to [0015](0015-scripts.md). | app-defaults split its ADR 0001. |
| 2026-12-22 | How Backlog applies it: a package no project references is declared only as an advisory pin, its comment naming the advisory, and a committed lock file resolves it at the declared version. | Carried from main commit c113c549d (PR #2800), which pinned YamlDotNet 18.1.2 past GHSA-r5w3-c3gf-w53h and recorded the rule in the guideline this one replaces, `guidelines/0002-central-package-management.md`. |
