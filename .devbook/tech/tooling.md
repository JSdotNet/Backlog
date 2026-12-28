# Build and Governance Tooling

```meta
rating: adopted
related: [".devbook/tech/technology-graph.md", ".devbook/tech/ai-development.md"]
```

> Technologies used to build, package, deploy, and govern this repository rather
> than to run the product. The agent harnesses and their plugins are a layer of
> their own, in [`ai-development.md`](ai-development.md).

## Git

```meta
rating: adopted
type: tool
```

Source control for the repository and its worktree-based session model.

- **Used for** — versioning code, the devbook folders, and all governance
  assets. `GitFileHistoryService` in `Backlog.Infrastructure.GitHub` also reads
  history as a product signal.
- **Why** — it is the non-negotiable baseline, and worktrees are how parallel
  agent sessions stay isolated.

## MSBuild

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/tooling.md#net-sdk"]
related: [".devbook/tech/tooling.md#central-package-management"]
```

The build engine, and the directory-scoped property files that configure it.

| File | Sets | Why there |
|---|---|---|
| `Directory.Build.props` | `net11.0`, `Nullable`, `ImplicitUsings`, the product identity, `$(MauiVersion)`, and the warning policy: `AnalysisLevel` latest, `EnforceCodeStyleInBuild`, `TreatWarningsAsErrors` in every build, CS8509 an error | Every project needs them; org ADR 0001 puts the warning policy in every build, not only the pull request's. |
| `tests/Directory.Build.props` | The shared runner and coverage package set, `OutputType=Exe`, the `Xunit` using, and the linked `tests/Shared/` helpers `RepositoryRoot.cs`, `Polling.cs` and `TemporaryDirectory.cs` | Every test project runs the same way. |
| `src/Harness/Directory.Build.props` | The non-publishable flags | An accidental `dotnet publish` of a harness fails loudly. |

Each subtree file re-imports the root one, because MSBuild loads only the nearest.

No analyzer is held back. The .NET 11 move suppressed the new Blazor analyzers BL0012 (a
`StateHasChanged` Blazor already does) and BL0016 (script interop outside a try/catch) with
`NoWarn`. Each site has since been fixed and the suppression removed, so both fail the build
like any other warning. A component method bound as a handler leaves rendering to Blazor. Its
callers from a timer, a script or a service's event run it through `HandlerRendering`, which
renders the way Blazor renders around a handler.

No project sets `LangVersion`: the C# version is the default of the SDK `global.json` pins
(org ADR 0001), and `BuildPolicyTests` fails a project file or props that sets one.

The solution is `Backlog.slnx`, the XML solution format (org ADR 0004).
`Backlog.WithoutAppHeads.slnf` names it and lists every project but the three MAUI heads; the
pull request and nightly runs restore, build and test that filter.

## .NET SDK

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/shared.md#net-runtime"]
related: [".devbook/tech/testing.md#microsofttestingplatform"]
```

The build and test toolchain for every C# component.

- **Used for** — `dotnet build`, `dotnet test`, and `dotnet publish` across the
  desktop, mobile, cloud, and harness projects.
- **Why** — the single toolchain for the .NET side. `global.json` selects
  Microsoft.Testing.Platform as the test runner, which changes the command-line
  contract of `dotnet test`.

## .NET MAUI Workloads

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/tooling.md#net-sdk", ".devbook/tech/shared.md#net-maui"]
```

The optional SDK workloads the three app heads need to build.

- **Used for** — `dotnet workload restore` in the pull-request workflow, and the
  targeted `dotnet workload install maui-windows` or `maui-android` in the
  build jobs of `release-all`.
- **Why** — the MAUI heads do not build without them, and installing only the
  platform workload a release job needs keeps that job short.

## NuGet

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/tooling.md#net-sdk"]
```

The package manager for .NET dependencies.

- **Used for** — restoring the packages `Directory.Packages.props` pins.
- **Why** — the standard .NET package ecosystem.
- **How** — the root `nuget.config` clears every inherited source and names
  nuget.org alone, with `minPublishAgeHours="72"` (org ADR 0002).
  - `dotnet package add` and `dotnet package update` never pick a version
    younger than 72 hours; restoring a floating version fails with NU1020.
  - The owner's own packages, `JSdotNet.*`, are the only exception: they may be
    taken the moment they are published.
  - Restore does not check an exact version's age, so the reviewed pin in
    `Directory.Packages.props` guards the rest.
  - The pull request and nightly runs restore with `--locked-mode` against the
    committed `packages.lock.json` files.

## Central Package Management

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/tooling.md#nuget"]
related: [".devbook/tech/shared.md#yamldotnet"]
```

One file declaring every package version in the solution.

- **Used for** — `Directory.Packages.props`, per org ADR 0002. Project files
  reference packages by name only. A project-local `Version` attribute needs a
  justifying comment.
- **Why** — one place to see and change what the solution resolves.
- **How** — `CentralPackageTransitivePinningEnabled` is on (org ADR 0002).
  - A package the file declares resolves at that version wherever it appears,
    transitively too, and each lift shows in the committed lock files.
  - A declared version below what a dependency asks for fails restore with
    NU1109; raise the entry rather than turning pinning off. `Polly.Core` stays
    at 8.7.0 or later for that reason, the version `Aspire.Hosting.AppHost` asks for.
  - A package the file does not declare still resolves where the graph lands
    it. One no project references is declared only as an advisory pin, whose
    comment names the advisory and when to drop it — `YamlDotNet` 18.1.2, for
    GHSA-r5w3-c3gf-w53h.
  - Each package's chapter carries its current version in its `version` field.

## npm

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/shared.md#nodejs"]
```

The package manager that installs Node.js command-line tools on a developer machine.

- **Used for** — global installs, such as the Playwright CLI and the OpenSpec CLI.
  No project in the repository restores packages with it.
- **Why** — the default package manager of Node.js. The repository's own Node
  tooling avoids it on purpose, so `tools/devbook` runs on a bare Node install.

## PowerShell

```meta
rating: adopted
type: language
```

The scripting language for build, release, and hook automation on Windows.

- **Used for** — the `run:` steps of the release and deploy workflows, and the
  scripts under `build/`:
  - packaging;
  - `Deploy-Azure.ps1`;
  - `Get-SyncServiceVersion.ps1`;
  - `Install-AndroidApp.ps1`;
  - `stop-aspire-before-pr.ps1`.
- **Why** — the release workflows run on Windows runners, where packaging,
  signing, and certificate handling are PowerShell-native.

## Bicep

```meta
rating: adopted
type: language
depends-on: [".devbook/tech/tooling.md#azure-cli"]
related: [".devbook/architecture/07-deployment-view.md#provisioning-and-delivery"]
```

The infrastructure-as-code language for this repository's Azure resources.

- **Used for** — `infra/sync/main.bicep`, which declares the cloud sync tier:
  - Cosmos DB;
  - a storage account with its `attachments` blob container;
  - a container registry;
  - Container Apps;
  - Key Vault;
  - Web PubSub;
  - Notification Hubs;
  - Log Analytics;
  - Application Insights.
- **Why** — first-party and typed, with a what-if preview before deploying.

## Azure CLI

```meta
rating: adopted
type: tool
related: [".devbook/tech/tooling.md#github-actions"]
```

The deployment and diagnostics entry point for Azure.

- **Used for** — `build/Deploy-Azure.ps1`, which validates, previews, and deploys
  the sync tier from a developer machine; the deployed-version lookup in
  `deploy-sync`; and the `app-insights-exceptions` report.
- **Why** — a signed-in session is the one prerequisite. When it is missing, the
  script fails with an explicit message rather than deploying into the wrong
  subscription.

## Azure Developer CLI

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/tooling.md#bicep"]
related: [".devbook/tech/cloud.md#azure-cosmos-db", ".devbook/tech/cloud.md#azure-container-apps", ".devbook/tech/tooling.md#github-actions", ".devbook/architecture/07-deployment-view.md#provisioning-and-delivery"]
alternatives: ["Azure CLI"]
```

The provision-and-deploy driver for the cloud sync tier.

- **Used for** — `azure.yaml` and `.github/workflows/deploy-sync.yml`, which
  provision `infra/sync/main.bicep` and then build, push, and deploy
  `Backlog.Sync.Api` as a container app.
- **Why** — the Azure CLI deploys a template but does not build and push a
  container image. `azd` does both from one service definition, so the workflow
  needs no hand-rolled build, tag, push, and update sequence.
- **How** — it is scoped to a resource group, so `azd` deploys into a group
  created by hand. With `azd auth login --federated-credential-provider github`
  the workflow stores no secret; the runner mints a short-lived OpenID Connect
  (OIDC) token. See `docs/deployment/sync.md`.

## Aspire CLI

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/shared.md#net-aspire"]
```

The local orchestration and diagnostics entry point.

- **Used for** — `aspire start --isolated --non-interactive --apphost …` for
  local runs. During QA it also gives logs, traces, and deployment artifacts.
  `aspire resource <resource> <command>` runs the AppHost's resource commands:
  `reset-local-data` on `desktop-web-harness` and `forget-pairing` on
  `mobile-web-harness`, which the end-to-end suite runs too. `aspire agent init`
  installed the [Aspire agent skills](ai-development.md#aspire-agent-skills).
- **Why** — the paired CLI for the app model. `--isolated` keeps parallel
  worktree sessions from fighting over ports and user-secrets state. How
  `dotnet run` reaches this CLI is in [.NET Aspire](shared.md#net-aspire).

## GitHub Actions

```meta
rating: adopted
type: service
depends-on: [".devbook/tech/shared.md#github-platform"]
related: [".devbook/architecture/07-deployment-view.md#release"]
```

The CI/CD automation platform.

- **Used for** — the workflows under `.github/workflows/`:
  - `pull-request`: builds the solution and runs the .NET suite across three runners,
    builds the app heads, runs the plugins' Node tests, and uploads the TRX artifacts.
  - `nightly-tests`: the same suite at default parallelism, so a parallel flake
    surfaces there first.
  - `auto-merge`: turns on auto-merge for every pull request that is not a draft.
  - `codeql`.
  - `dependabot-lockfiles`: regenerates the lock files on a Dependabot NuGet branch.
  - `branch-cleanup`: deletes the head branches of merged pull requests.
  - `devbook-meta` and `devbook-metadata`: the two halves of the devbook gate.
  - `deploy-sync` and `deploy-all`.
  - `release-all`: one release of the desktop MSIX, the Dev PCs MSIX, the Android
    APK, and the sync service under one `vX.Y.Z` number, nightly and on demand.
  - `evidence`: publishes the nightly test evidence to the `evidence/main` branch, and
    deletes the evidence branches of closed pull requests.
  - `app-insights-exceptions`: the exceptions report, run by hand only.
  - `sync-key-rotation-reminder`: opens a quarterly issue to rotate the sync signing key.
- **Why** — native to the repository host, with least-privilege and OIDC support.
- **How** — every third-party action is pinned to a full commit SHA with the
  version in a trailing comment, so a moved tag cannot change what runs.

## CodeQL

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/tooling.md#github-actions"]
```

Static application security testing.

- **Used for** — scanning on push and schedule (`.github/workflows/codeql.yml`).
- **Why** — first-party scanning with no extra infrastructure.

## Dependabot

```meta
rating: adopted
type: service
depends-on: [".devbook/tech/shared.md#github-platform"]
related: [".devbook/tech/tooling.md#central-package-management"]
```

Automated dependency and security updates.

- **Used for** — keeping NuGet and GitHub Actions dependencies current
  (`.github/dependabot.yml`), weekly. NuGet updates are grouped, with an `aspire`
  group for `Aspire.*` whose major versions are ignored: a major Aspire move
  rewrites the AppHost by hand.
- **Why** — low-effort supply-chain hygiene for a single-maintainer project.

## devbook-meta Generator

```meta
rating: adopted
type: tool
version: "1.51.0"
depends-on: [".devbook/tech/shared.md#nodejs", ".devbook/tech/shared.md#json", ".devbook/tech/ai-development.md#devbook-plugin"]
related: [".devbook/tech/tooling.md#github-actions", ".devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md"]
```

The devbook plugin's checker for the `meta` blocks and the references between
chapters.

- **Used for** — `node .devbook/_tools/devbook-meta/build.mjs --check`, which
  resolves every `depends-on` and `related` reference and reports a broken one.
  It also lints every click demo (`*.demo.html`) and resolves each `demo`
  address. The check writes nothing and keeps no `_meta/` output; the repository
  reads the [database](#devbook-database-writer) built from the same exported
  modules. `devbook:init` materialized the tool under
  `.devbook/_tools/devbook-meta/`, and `devbook:update` refreshes it.
- **Sync units** — `units.mjs --groups` lists the sync units, their effective
  `sync` direction, and what a sync sweep would skip. That is the orphans, and the
  groups it sets aside as mixed or oversized.
  [Sync direction](../../.agents/rules/devbook-chapter-metadata.md#sync-direction)
  defines a sync unit and what a sweep does with one.
- **Parse** — a `#` line inside a code fence does not start a chapter, and a
  comma inside a quoted list entry stays part of that entry. The
  [Devbook Database Writer](#devbook-database-writer) parses the same way, so its two writers agree with the generator.
- **Why** — it makes the metadata convention checkable and catches a broken
  reference.
- **Caveat** — it checks the `.devbook/` layout only. The product still reads a
  root-level `.domain/` or `.arc42/` as the legacy fallback, but no check
  covers one (local ADR 0089 §2).

| Workflow | Runs | Owned by | Fails a pull request on |
|---|---|---|---|
| `devbook-meta.yml` | `build.mjs --check` | the devbook plugin, which installs it beside the check | a reference that does not resolve |
| `devbook-metadata.yml` | `tools/devbook/check-metadata.mjs`, a caller of the generator's exported `validateDocument` | this repository | a status outside a folder's ladder, an unknown `type`, a field no schema defines, a `dotnet` `tests` entry that names no real test, or a dead devbook link in a code comment |

`--check` says nothing about the values in a `meta` block, hence the second
check. It is a separate script in a separate workflow because everything under `.devbook/_tools/` is
refreshed rather than edited here.

`check-metadata.mjs` also checks the links that point from code to the devbook,
which `--check` never reads. On a comment line of a tracked `.cs`, `.razor`,
`.mjs`, `.js` or `.ts` file under `src/` or `tests/`, every path into a devbook
folder must exist, its `#anchor` must be a heading the chapter renders, and every
`local ADR nnnn` must have its record. A test's deliberately fake path is listed in
`tools/devbook/comment-link-fixtures.json`, and nothing else may be: a listed path
that exists, or that no comment cites, fails too.

It also resolves every `dotnet` entry of a chapter's `tests` field, which the
generator checks for form only. The entry must name a class under `tests/` that
declares a `[Fact]` or `[Theory]` method, or a method of that class carrying one,
by the namespace the source declares now. Renaming a test namespace therefore
fails until every chapter naming its tests is updated.

## devbook-tech Inventory Scripts

```meta
rating: trial
type: tool
depends-on: [".devbook/tech/shared.md#nodejs", ".devbook/tech/shared.md#json", ".devbook/tech/ai-development.md#devbook-plugin"]
related: [".devbook/tech/tooling.md#central-package-management", ".devbook/tech/tooling.md#npm"]
```

The devbook plugin's deterministic package scanners, materialized at
`.devbook/_tools/devbook-tech/`.

- **Used for** — `dotnet-packages.mjs` reads `Directory.Packages.props`,
  `global.json` and every project file. `frontend-packages.mjs` reads every
  `package.json` and lock file. Both print sorted JSON with no timestamp, which
  `devbook:tech-update` compares against the `version` fields in this folder. The
  output is not committed.
- **Why `trial`** — they were run by hand for the first refresh on 2026-09-27.
  The `tech-update` schedule has published refreshes from them since 2026-09-30;
  a person has yet to raise the rating.

## Devbook Database Writer

```meta
rating: adopted
type: tool
depends-on: [".devbook/tech/shared.md#nodejs", ".devbook/tech/shared.md#sqlite"]
related: [".devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md", ".devbook/domain/devbook/context.md"]
```

The two writers of the generated devbook database: the desktop app's C# builder
in `Backlog.Modules.Devbook` and the repo-native Node writer it is held to.
Where the database lives, what it holds, how the writers stay in step and why the
app builds it are [Devbook Database](../domain/devbook/context.md).

- **Used for** — `node tools/devbook/build-database.mjs` builds the database's
  tables from the command line. `--check` builds to a temporary file and deletes
  it, `--out <file>` writes where it is told, and `--brain --root <folder>` builds
  a Brain (local ADR 0092 §1) by `tools/devbook/brain.mjs`. Neither writes into a
  repository.
- **Why** — the derived layer is a generated local database built in
  app storage ([local ADR 0089 §6](../architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md#6-one-database-per-repository-path-in-the-apps-storage)).
- **Package facts** — `node:sqlite` provides SQLite and FTS5, so the Node writer
  adds no dependency. It imports the devbook-meta generator rather than forking
  it. The schema is one text, `tools/devbook/devbook-schema.sql`, which the Node
  tooling reads and the C# assembly embeds. `.github/workflows/devbook-metadata.yml`
  runs the writer's tests and then `--check` as a blocking step, and the .NET test
  job installs Node for `DevbookBuilderParityTests`.

## Archify

```meta
rating: retired
type: tool
version: "2.16.0"
depends-on: [".devbook/tech/shared.md#nodejs", ".devbook/tech/shared.md#mermaid"]
related: [".devbook/tech/tooling.md#ajv", ".devbook/tech/tooling.md#simple-icons", ".devbook/architecture/adr/0091-chapter-diagrams-are-mermaid-drawn-on-demand.md"]
date: 2026-11-19
```

A JSON-IR diagram renderer, once vendored under `tools/archify/`.

- **Used for** — nothing now. It re-authored a chapter's mermaid fence as a
  specification and rendered a self-contained HTML artifact from it, which the
  desktop app showed in place of the mermaid behind the `archify-diagrams` flag.
- **Why `retired`** — Mermaid draws every chapter diagram
  ([local ADR 0091 §2](../architecture/adr/0091-chapter-diagrams-are-mermaid-drawn-on-demand.md)).

## c4hero

```meta
rating: adopted
type: tool
version: "0.4.0"
depends-on: [".devbook/tech/shared.md#nodejs"]
related: [".devbook/tech/tooling.md#archify", ".devbook/design/component-libraries.md#c4-workspaces"]
```

A browser-based visual editor for C4 architecture diagrams that saves Structurizr
DSL, under the Apache-2.0 licence. It is **not vendored and not a runtime
dependency**.

- **Used for** — authoring `.devbook/architecture/workspace.dsl`, the C4 model kept
  beside the architecture chapters. The desktop app reads that DSL and draws it
  itself on the Architecture panel's C4 surface, which is always on.
  [C4 workspaces](../design/component-libraries.md#c4-workspaces) holds the
  surface's rules.
- **Why** — the model wanted a real editor, and this repository wanted no new
  build. c4hero is local-first and saves plain `.dsl` through the File System
  Access API. So the authored artifact is reviewable text in git, and the editor
  is no part of the product. Structurizr DSL is the format because Structurizr
  Lite, Studio and the JSON exporters already read it.
- **How** — a person opens it at `app.c4hero.com`, or runs it from a clone
  (Node 22+), and points it at the `.devbook/architecture/` folder. Nothing here
  installs, vendors, or shells out to it, and it has no CLI. The app reads the DSL
  with its own reader in `src/Core/Backlog.SharedKernel/C4/`, a second
  implementation of c4hero's dialect. It is pinned against c4hero's conformance
  fixture and must report what it cannot read rather than guess;
  `tools/diagrams/C4.md` says why.

## Ajv

```meta
rating: retired
type: package
version: "^8.17.1"
depends-on: [".devbook/tech/tooling.md#archify", ".devbook/tech/shared.md#json"]
date: 2026-11-19
```

JSON Schema validation.

- **Used for** — nothing now. It validated an Archify specification before it
  rendered, through the validators `tools/archify/scripts/generate-validators.mjs`
  generated.
- **Why `retired`** — Archify was its only user, and it leaves with it (local
  ADR 0091 §2).

## simple-icons

```meta
rating: retired
type: package
version: "16.28.0"
depends-on: [".devbook/tech/tooling.md#archify"]
date: 2026-11-19
```

The brand-mark icon set.

- **Used for** — nothing now. It supplied the technology marks Archify drew into
  an artifact, generated into the renderer by `generate-brand-marks.mjs`.
- **Why `retired`** — Archify was its only user, and it leaves with it (local
  ADR 0091 §2).
