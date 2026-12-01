# 09. Architecture Decisions

```meta
```

This chapter links to the decision records rather than restating them. Two sets are numbered independently:

- **Inherited decisions** in `.devbook/arc42/adr/guidelines/` are the organization's ADRs, imported on 2026-08-27 and authoritative here since. Nothing is fetched at read time.
- **Local decisions** in `.devbook/arc42/adr/` are Backlog's own.

Both start at 0001, so name the folder when citing one: *guidelines 0003* is Aspire, *local ADR 0003* is SQLite.

The ASP.NET-specific inherited decisions govern the **sync service** directly; the modules, shared kernel and shared component library are .NET too (*Beyond the sync service*). The TypeScript IDE channel stays outside the .NET decision set.

## Sync-service alignments

```meta
related: [".devbook/arc42/adr/guidelines/README.md", ".devbook/arc42/05-building-block-view.md#cloud-service", ".devbook/arc42/07-deployment-view.md#cloud-deployment-azure"]
```

The *alignment* column reads intent, not compliance; each linked document's own **Deviations and gaps** section is the accurate account.

An inherited decision marked `proposed` rather than `active` is one no shipped code applies yet. Decisions 0012, 0013, 0017 and 0018 are in that state. Such a decision still binds the first work that reaches its ground.

| Decision | Current alignment for the sync service |
|---|---|
| **[0001 — .NET 10](adr/guidelines/0001-adopt-dotnet-10.md)** | Target framework of `Backlog.Modules.Sync.Api`. |
| **[0003 — .NET Aspire](adr/guidelines/0003-aspire-for-web-services.md)** | Followed: the service is an Aspire resource (`sync`) and calls `AddServiceDefaults()`. |
| **[0005 — Modular monolith structure](adr/guidelines/0005-modular-monolith-structure.md)** | Followed: the service is the `Sync` module's own `.Api` project under `src/Modules/Sync/`. |
| **[0006 — CQRS](adr/guidelines/0006-cqrs-for-api-projects.md)** | Followed: `Backlog.SharedKernel.Handlers` declares `ICommandHandler`/`IQueryHandler` once, with no mediator. |
| **[0007 — Minimal APIs](adr/guidelines/0007-minimal-apis-over-controllers.md)** | Followed: `MapGroup` plus `Results` helpers, thin lambdas over handlers, and two endpoint filters. |
| **[0010 — OpenTelemetry](adr/guidelines/0010-opentelemetry-observability.md)** | Wired through ServiceDefaults. Sync alone among the modules adds its own `ActivitySource` and counter. |
| **[0012 — External identity (OIDC)](adr/guidelines/0012-authentication-external-identity-providers.md)** | Relevant only for the GitHub OAuth callback and any future external identity flow, not for device-session auth. |
| **[0013 — Authorization & Zero Trust](adr/guidelines/0013-authorization-zero-trust.md)** | Applied to the MCP surface and to owner and device identity by local ADR 0058, built, and amended by local ADR 0059. |
| **[0014 — Persistence & repository boundaries](adr/guidelines/0014-persistence-and-repository-boundaries.md)** | Relevant for sync-state persistence and data ownership boundaries. |
| **[0015 — Resilience](adr/guidelines/0015-resilience-for-outbound-dependencies.md)** | Relevant for GitHub and push-delivery outbound calls. |
| **[0017 — Problem Details](adr/guidelines/0017-http-error-contract-and-problem-details.md)** | Implemented: every failure is RFC 7807 with a `code` extension, mapped in one file. |
| **[0018 — Configuration & options](adr/guidelines/0018-configuration-and-options-binding.md)** | Relevant for strongly typed settings and externalized secrets. |

- **0006 — CQRS:** Every sync route delegates to one of the module's ten feature slices.
- **0007 — Minimal APIs:** The service has no controllers. OpenAPI is served in
  Development only, and Scalar is not wired up.
- **0015 — Resilience:** Cosmos is the service's own outbound dependency and sits outside
  the standard HTTP pipeline by construction. Its timeout and retry caps are set on the
  client.
- **0017 — Problem Details:** Unhandled exceptions go through `UseExceptionHandler()`.
  The `proposed` marker on the record has not caught up.

## Beyond the sync service

```meta
related: [".devbook/arc42/adr/guidelines/README.md", ".devbook/arc42/05-building-block-view.md#container-view"]
```

| Decision | Where it lands |
|---|---|
| **[0002 — Central Package Management](adr/guidelines/0002-central-package-management.md)** | Adopted. `Directory.Packages.props` is the version catalog; transitive pinning is on, per org ADR 0001. |
| **[0004 — Result objects](adr/guidelines/0004-result-objects-for-expected-failures.md)** | `Backlog.SharedKernel` implements `Result`, `Result<T>`, and `Error`, and module handlers return them. |
| **[0009 — Feature slices](adr/guidelines/0009-feature-slices-module-structure.md)** | `Backlog.Modules.Work` uses the prescribed layout, once under `Tasks/` and once under `Plans/`. |
| **[0011 — Centralized styling variables](adr/guidelines/0011-centralized-frontend-styling-variables.md)** | Design tokens live in one file, `src/Core/Backlog.UI.Components/wwwroot/components.css`, and `DesignTokenTests` enforces it. |

- **0009 — Feature slices:** The prescribed layout is `DomainModels/`, `Features/`, the repository port at the module root, `Services/` and `Extensions/`.

## Local system decisions

```meta
related: [".devbook/arc42/04-solution-strategy.md"]
```

`.devbook/arc42/04-solution-strategy.md` frames these product choices, which no inherited decision covers:

- **Local-first storage**, with one canonical local store per corpus: a SQLite
  database for tasks (local ADR 0003), and markdown for a repository's knowledge
  folders with a generated layer over it (local ADR 0004).
- **Thin cloud, rich desktop** splits the responsibilities.
- **Conflict policy** follows the glossary's *Last-write-wins* (`.devbook/arc42/12-glossary.md#terms`).
- **Capture and Inbox** stay one pipeline, with a possible later split.

A choice that hardens into a governed decision becomes a record under `adr/` through `flow-spec` and is linked here.

## Local ADRs

```meta
related: [".devbook/arc42/adr/README.md", ".devbook/arc42/04-solution-strategy.md"]
```

[adr/README.md](adr/README.md) gives each record's standing choice and status.

- [ADR 0001 — Desktop channel uses .NET MAUI Blazor Hybrid, not plain WinUI 3](adr/0001-desktop-stack-maui-blazor-hybrid.md)
- [ADR 0002 — The Backlog module owns the entry text language](adr/0002-backlog-module-owns-the-entry-text-language.md)
- [ADR 0003 — SQLite is the canonical local task store; markdown is the content](adr/0003-sqlite-is-the-canonical-local-task-store.md)
- [ADR 0004 — One generated local database holds the derived knowledge layer; markdown stays canonical](adr/0004-knowledge-index-is-a-generated-local-database.md)
- [ADR 0005 — An Azure-hosted task replica carries multi-device sync; the local store stays canonical](adr/0005-azure-hosted-task-replica-for-multi-device-sync.md)
- [ADR 0006 — Additive, idempotent bootstrapping is the local store's migration mechanism](adr/0006-additive-schema-bootstrapping-is-the-local-migration-mechanism.md)
- [ADR 0007 — Import reuses the entry text grammar; a plan is multi-task entry text](adr/0007-import-reuses-the-entry-text-grammar.md)
- [ADR 0008 — The Devbook reads from a cached branch snapshot when there is no clone; only a clone is editable](adr/0008-knowledge-reads-from-a-branch-snapshot-when-there-is-no-clone.md)
- [ADR 0009 — Captures are a document kind on the replica; the desktop acknowledges by tombstone](adr/0009-captures-are-a-document-kind-on-the-replica.md)
- [ADR 0010 — A backup is the database committed to a GitHub repository, one way, on a schedule](adr/0010-backup-is-the-database-committed-to-a-repository.md)
- [ADR 0011 — Devbook annotations are the person's data, in a Backlog-owned store, replicated through a third container](adr/0011-devbook-annotations-are-a-third-replica-container.md)
- [ADR 0012 — Backlog is an MCP server hosted inside the running desktop application](adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md)
- [ADR 0013 — An imported plan is one Roadmap Item; a `plan` entry is the same grammar, and the importer places it](adr/0013-imported-plan-is-a-roadmap-item-laid-out-by-import.md)
- [ADR 0014 — Attachments travel through a blob store beside the replica; the sync service is the only door](adr/0014-attachments-travel-through-a-blob-store-beside-the-replica.md)
- [ADR 0015 — The devbook database lives in the app's storage, one per repository path, and the app builds it](adr/0015-devbook-database-lives-in-app-storage-and-the-app-builds-it.md)
- [ADR 0016 — The knowledge folders adopt the devbook convention under `.devbook/`; the derived layer stays a local build output](adr/0016-knowledge-folders-adopt-the-devbook-convention.md)
- [ADR 0017 — Inbox import is a capture source; its manifest is Markdown with front matter, not entry text](adr/0017-inbox-import-is-a-capture-source-with-a-markdown-manifest.md)
- [ADR 0018 — The roadmap plan and the planning pace ride the task feed as two whole documents](adr/0018-roadmap-plan-and-pace-ride-the-task-feed.md)
- [ADR 0019 — The roadmap counts the person's working week in hours, date by date, and the week travels with the pace](adr/0019-roadmap-counts-the-working-week.md)
- [ADR 0020 — Items from GitHub and spec-manager arrive as linked tasks, through one connector contract](adr/0020-external-items-arrive-as-linked-tasks.md)
- [ADR 0021 — The GitHub accounts and the repository registry ride the task feed as two whole documents](adr/0021-github-accounts-and-repository-registry-ride-the-task-feed.md)
- [ADR 0022 — The desktop shell shows one main view, picked by a view switch, and takeovers replace it](adr/0022-the-shell-shows-one-main-view-picked-by-a-view-switch.md)
- [ADR 0023 — Inbox items may be read by the Foundry model](adr/0023-inbox-items-may-be-read-by-the-foundry-model.md)
- [ADR 0024 — Claude Code's telemetry arrives as OTLP/HTTP logs on the in-app MCP listener](adr/0024-claude-code-telemetry-arrives-on-the-mcp-listener.md)
- [ADR 0025 — Notes ride the task feed as a second Inbox document kind, synced both ways](adr/0025-notes-ride-the-task-feed.md)
- [ADR 0026 — The Brain is a personal devbook, one folder per user outside any repository](adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md)
- [ADR 0027 — The Brain is a scope beside the repositories, the scope of everything filed against no repository](adr/0027-the-brain-is-a-scope-beside-the-repositories.md) (§6 amended by ADR 0053)
- [ADR 0028 — Progress is its own boundary, and Tasks knows no sprints](adr/0028-progress-is-its-own-boundary-and-tasks-knows-no-sprints.md) (sprint parts superseded by ADR 0035)
- [ADR 0030 — Every stored credential goes through the OS-protected envelope](adr/0030-stored-credentials-go-through-the-os-protected-envelope.md)
- [ADR 0031 — GitHub calls resolve their account per repository, and a token taken from the GitHub CLI is never stored](adr/0031-github-calls-resolve-their-account-per-repository-and-never-store-a-gh-token.md)
- [ADR 0032 — The My Day preferences ride the task feed as one whole document, and the phone folds it](adr/0032-my-day-preferences-ride-the-task-feed.md)
- [ADR 0033 — The Dashboard sends its figures to Foundry, whichever part was pressed](adr/0033-the-dashboard-sends-its-figures-to-foundry-whichever-part-was-pressed.md)
- [ADR 0034 — Archify renders are generated on demand into app storage, not committed](adr/0034-archify-renders-are-generated-on-demand-not-committed.md) (superseded by ADR 0057)
- [ADR 0035 — Goals and impediments replace sprints](adr/0035-goals-and-impediments-replace-sprints.md) (§2, §8 and §9 amended by ADR 0037; §7's GitHub edge amended by ADR 0042)
- [ADR 0037 — A session attaches to a goal as its own item](adr/0037-a-session-attaches-to-a-goal-as-its-own-item.md)
- [ADR 0038 — Backlog queues session requests and a Manager session dispatches them](adr/0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md)
- [ADR 0039 — Notifications are an owned document kind on their own replica container, and the realtime channel only nudges](adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md)
- [ADR 0042 — Repository Management owns pull-request state, and every reader goes through its one contract](adr/0042-repository-management-owns-pull-request-state.md)
- [ADR 0043 — A surface can open in its own window, and modules register the surfaces the shell shows](adr/0043-a-surface-can-open-in-its-own-window.md)
- [ADR 0044 — A devbook subject's workflow state lives in Backlog's own store, outside git, and replicates through its own container](adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md) (proposed)
- [ADR 0046 — C4 zoom navigation is the architecture surface, its links are read from devbook metadata, and its code from syntax trees](adr/0046-c4-zoom-navigation-is-a-second-tab-read-from-devbook-meta.md) (proposed)
- [ADR 0047 — The Domain view reads by unit](adr/0047-the-domain-view-reads-by-unit.md)
- [ADR 0050 — Events is its own bounded context](adr/0050-events-is-its-own-bounded-context.md) (proposed)
- [ADR 0051 — Scheduled runs and loop sessions report to Backlog over MCP](adr/0051-scheduled-runs-and-loop-sessions-report-to-backlog-over-mcp.md)
- [ADR 0052 — The app may write links into a Brain note and move a finished project note to the archive](adr/0052-the-app-may-write-links-into-a-brain-note-and-move-a-finished-project-note-to-the-archive.md) (proposed; amends ADR 0026 §3 and ADR 0040 §3 and §4)
- [ADR 0053 — A plan or a task may reference a Brain note](adr/0053-a-plan-or-a-task-may-reference-a-brain-note.md) (proposed; amends ADR 0027 §6)
- [ADR 0054 — Clarify outcomes follow GTD, and each item has one home](adr/0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md) (proposed; amends ADR 0026 §2 and §3)
- [ADR 0055 — Calendar is a surface of its own that reads layers](adr/0055-calendar-is-a-surface-of-its-own-that-reads-layers.md) (proposed, Tasks, Plans and Events layers built; superseded in part by ADR 0056)
- [ADR 0056 — The Calendar owns its grid, and Tasks is one layer](adr/0056-the-calendar-owns-its-grid-and-tasks-is-one-layer.md) (accepted, built; supersedes ADR 0055 §2, §3 and §6 in part, amends ADR 0022 §2)
- [ADR 0057 — Archify is retired, and Mermaid draws every chapter diagram](adr/0057-archify-is-retired-and-mermaid-draws-every-chapter-diagram.md) (accepted, built; supersedes ADR 0034)
- [ADR 0058 — Agents and devices authenticate by grant and key, the owner by GitHub sign-in](adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md) (accepted, built)
- [ADR 0059 — Tokenless MCP calls get the scopes the person opens to them](adr/0059-tokenless-mcp-calls-get-the-scopes-the-person-opens-to-them.md) (accepted, built)
- [ADR 0060 — A renamed repository takes its new name as its alias, and what is keyed by the alias follows it](adr/0060-a-renamed-repository-takes-its-new-name-as-its-alias-and-its-data-follows.md) (proposed)
- [ADR 0061 — The Events map uses online tiles and geocodes an address on save](adr/0061-the-events-map-uses-online-tiles-and-geocodes-an-address-on-save.md) (accepted)
- [ADR 0062 — Repository automation stays PowerShell and Node, not C# file-based apps](adr/0062-repository-automation-stays-powershell-and-node.md) (proposed; org ADR 0001)
- [ADR 0063 — The sync tier deploys from hand-written Bicep through `azd`, not `aspire publish` and `aspire deploy`](adr/0063-the-sync-tier-deploys-from-hand-written-bicep-through-azd.md) (proposed; org ADR 0002)
- [ADR 0064 — Data access stays in infrastructure adapters, on raw SQLite and the Cosmos SDK, with no EF Core and no event outbox](adr/0064-data-access-stays-in-infrastructure-adapters-without-ef-core-or-an-outbox.md) (proposed; org ADRs 0003 and 0006)
- [ADR 0065 — The sync clients share the service's contract assembly instead of a client generated from OpenAPI](adr/0065-sync-clients-share-the-contract-assembly-instead-of-a-generated-client.md) (proposed; org ADR 0004)
- [ADR 0066 — Sync identity stays GitHub sign-in and device keys, and every anonymous sync route gets a rate limit](adr/0066-sync-identity-stays-github-and-device-keys-and-every-anonymous-route-is-rate-limited.md) (proposed; org ADR 0008)
- [ADR 0067 — Each module ships its own UI project, and the apps under `src/App/` compose them](adr/0067-each-module-ships-its-own-ui-project-and-the-apps-compose-them.md) (proposed; org ADR 0009)
- [ADR 0068 — Tests keep hand-written doubles, in-memory replicas and C# Playwright](adr/0068-tests-keep-hand-written-doubles-in-memory-replicas-and-csharp-playwright.md) (proposed; org ADR 0010)
- [ADR 0069 — The `backlog` MCP server keeps grant tokens, and serves its own skill as a prompt and a resource](adr/0069-the-backlog-mcp-server-keeps-grants-and-serves-its-own-skill.md) (proposed; org ADR 0011)
- [ADR 0070 — Model calls stay on the Foundry adapter, not Agent Framework, and the prompts gain an evaluation set](adr/0070-model-calls-stay-on-the-foundry-adapter-and-gain-an-evaluation-set.md) (proposed; org ADR 0012)
- [ADR 0071 — Agent changes are restorable through a change journal beside the store](adr/0071-agent-changes-are-restorable-through-a-change-journal-beside-the-store.md) (proposed; amends ADR 0058 §4)
- [ADR 0072 — The Tasks pane groups by plan, and a plan is queued only as a whole](adr/0072-the-tasks-pane-groups-by-plan-and-a-plan-is-queued-as-a-whole.md) (proposed; built on `plan/plan-first-tasks`)
- [ADR 0073 — The bounded contexts are redrawn](adr/0073-the-bounded-contexts-are-redrawn.md) (proposed; built on `plan/boundary-redesign`)
- [ADR 0074 — Infrastructure is organised by technology, never by bounded context](adr/0074-infrastructure-is-organised-by-technology-never-by-context.md) (proposed; amends ADR 0064 §1)
- [ADR 0076 — The Brain gains a life lens, collections, a journal and books](adr/0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md) (accepted, built; extends ADR 0026 §3, ADR 0052 and ADR 0025)
- [ADR 0077 — Review folders are read-only areas beside the devbook sections](adr/0077-review-folders-are-read-only-areas-beside-the-devbook-sections.md) (proposed; amends ADR 0044 §1)
