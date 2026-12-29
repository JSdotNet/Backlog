# Architecture Decision Records

```meta
index: root
related: [".devbook/architecture/09-architecture-decisions.md", ".devbook/architecture/adr/guidelines/README.md"]
```

`.devbook/architecture/09-architecture-decisions.md` says which one governs which part of the system; this folder holds the records
themselves.

They come from two authors, and are kept apart for that reason alone:

| Where | What | Numbering |
|---|---|---|
| `*.md` here | Decisions **Backlog took for itself** — specific to this product, taken by this repository. | Local, from 0001. |
| `guidelines/` | Decisions **Backlog inherited** from the organization, last imported on 2026-12-23 and authoritative here since. | The organization's, from 0001. |

Both sequences start at 0001, so **always say which set you mean**: *inherited ADR 0004* is the
solution structure, *local ADR 0085* is Backlog's own.

A local ADR may deliberately override an inherited one. When it does it says so —
see `0096-entry-text-import-and-the-roadmap.md`, which keeps a
parser in a project that inherited ADR 0004 reserves for contracts.

## Local decisions

```meta
```

- **[0039 — Notifications are an owned document kind on their own replica container, and the realtime channel only nudges](0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md)** *(accepted, built and deployed; extends 0087; MCP `ask`, `get_answer` and `close` amended by 0094 §8; §2 amended in place on 2026-11-04, not yet built: a viewer acknowledges an alert through a reply the owner takes)*
- **[0062 — Repository automation stays PowerShell and Node, not C# file-based apps](0062-repository-automation-stays-powershell-and-node.md)** *(accepted; keeps a difference from inherited ADR 0015)*
- **[0068 — Tests keep hand-written doubles, in-memory replicas and C# Playwright](0068-tests-keep-hand-written-doubles-in-memory-replicas-and-csharp-playwright.md)** *(proposed; keeps differences from inherited ADR 0014)*
- **[0079 — Domain rules are named, return Result and are proved by knockout tests](0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md)** *(accepted, built in PR #2300; a `JSdotNet.Domain` package family, `Result` coded by rule id, knockout proofs in `dotnet test`; §1 amended in place on 2026-12-15: the validation packages are `JSdotNet.Validation` and `JSdotNet.Validation.Blazor`; §1 and §2 amended in place on 2026-12-17: `Result` lives in its own package, `JSdotNet.Results`, whose analyzers `JSRES001` and `JSRES002` hold how a result is read, and the markers `IAggregateRoot`, `IEntity` and `IDomainEvent` live in `JSdotNet.Domain` alone; §1 and Consequences amended in place on 2026-12-19, built in PR #2711: Backlog takes the five packages from nuget.org, published from `JSdotNet/app-defaults`, and holds no copy)*
- **[0082 — Observability is wired once, and every log line is a `[LoggerMessage]`](0082-observability-is-wired-once-and-every-log-line-is-a-loggermessage.md)** *(accepted, built; OpenTelemetry through `Backlog.Aspire.ServiceDefaults`, constant templates enforced by CA1848, CA2254 and `LoggerMessageRuleTests`; applies inherited 0012)*
- **[0084 — The nightly e2e tests and journeys run on a Linux runner with Docker](0084-the-nightly-e2e-tests-and-journeys-run-on-a-linux-runner-with-docker.md)** *(accepted, built; applies inherited 0014)*
- **[0085 — Solution structure: modules, use-case files and contracts](0085-solution-structure-modules-use-case-files-and-contracts.md)** *(accepted, built by plan `backlog-solution-refactor` except what its Status names; merges 0067, 0073, 0074 and 0078; §3 and §6 amended by 0103: Sessions owns the Machine, and Dev PCs' tools join Backlog's server, not yet built)*
- **[0086 — Local persistence: SQLite, units of work and the change journal](0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md)** *(accepted, partly built by plan `backlog-solution-refactor`; merges 0003, 0006, 0010, 0064 and 0071)*
- **[0087 — Multi-device sync: the replica, its documents and its identity](0087-multi-device-sync-the-replica-its-documents-and-its-identity.md)** *(accepted, built except the sparse rank key and the per-address rate limits; merges 0005, 0009, 0011, 0014, 0063, 0065 and 0066)*
- **[0088 — What rides the task feed](0088-what-rides-the-task-feed.md)** *(accepted, built; merges 0018, 0021, 0025, 0032 and 0036)*
- **[0089 — Devbook knowledge: where it is read from, indexed and annotated](0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md)** *(accepted, built except that no screen sets a decision record's state; merges 0004, 0008, 0015, 0016, 0044 and 0077)*
- **[0090 — Devbook views: C4 zoom and the domain view](0090-devbook-views-c4-zoom-and-the-domain-view.md)** *(accepted, built; merges 0046 and 0047)*
- **[0091 — Chapter diagrams are Mermaid, drawn on demand](0091-chapter-diagrams-are-mermaid-drawn-on-demand.md)** *(accepted, built; merges 0034 and 0057, resolves TDR 0001)*
- **[0092 — The Brain: a personal devbook and its own context](0092-the-brain-a-personal-devbook-and-its-own-context.md)** *(accepted, built; merges 0026, 0027, 0040, 0052, 0053 and 0076)*
- **[0093 — Backlog's MCP server: hosting, telemetry, grants and scopes](0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md)** *(accepted, built except the Dev PCs tool group and its scopes, from 0103, and the server's own skill, which is proposed; §3's registration from Settings is from 0103; merges 0012, 0024, 0058, 0059 and 0069)*
- **[0094 — Agent sessions: requests, dispatch, questions, loops and limits](0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md)** *(accepted in part: §15 to §29 and parts of §1, §6, §8 and §12 are still proposed; built except the stand-in reviewer on another provider (§26) and the work in the Factory's lanes (§23), not yet proved live; merges 0038, 0041, 0051, 0080 and 0081; §10 amended by 0103: Backlog writes its hooks and `backlog` registration from its own Settings)*
- **[0095 — Model calls and audio](0095-model-calls-and-audio.md)** *(accepted, built; no hosted model is called, dictation uses the phone's recogniser, meeting audio is AAC in ADTS, transcription is a disabled seam; merges 0023, 0033, 0045, 0048, 0049, 0070 and 0083)*
- **[0096 — Entry text, import and the roadmap](0096-entry-text-import-and-the-roadmap.md)** *(accepted, built; Work owns the entry text, devbook owns the plan format that Backlog implements and extends, a plan imports as entry text and lays out as one Roadmap Item placed at the person's pace and working week, external items arrive as linked tasks; merges 0002, 0007, 0013, 0019 and 0020)*
- **[0097 — Goals and impediments replace sprints](0097-goals-and-impediments-replace-sprints.md)** *(accepted, built except session attachments; Goal and Impediment are Work aggregates, the Roadmap draws a Goals band, a plan is queued as a whole; merges 0028, 0035, 0037, 0072 and 0075)*
- **[0098 — The desktop shell: stack, view switch and windows](0098-the-desktop-shell-stack-view-switch-and-windows.md)** *(accepted, built except Events, the Calendar, Insights and Dev PCs each only in one window of its own; MAUI Blazor Hybrid heads, one main view per window picked by the view switch, surfaces registered in one catalog and popped out as windows or served as web pages; merges 0001, 0022 and 0043)*
- **[0099 — The calendar reads layers on its own grid](0099-the-calendar-reads-layers-on-its-own-grid.md)** *(accepted, built except its one window; a composition that owns no data, draws its own grid from the Tasks, Plans and Events layer ports and opens only in one window of its own; merges 0055 and 0056)*
- **[0100 — Inbox capture and clarify](0100-inbox-capture-and-clarify.md)** *(accepted, built; import is a capture source with a Markdown manifest, each item has one home, and the weekly review walks the three homes; the app's Weekly review takeover stays behind its switch; merges 0017 and 0054)*
- **[0101 — Events: its own context and its map](0101-events-its-own-context-and-its-map.md)** *(accepted, built behind the `events` switch except the pane's one window; knowledge events on their own replica container, a pane that opens only in one window of its own, an Azure Maps map on the EU endpoint geocoding an address on save; merges 0050 and 0061)*
- **[0102 — The repository registry: accounts, credentials, archive, renames and pull requests](0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md)** *(accepted, built; an archived repository stays in the registry, a rename moves its alias and what it keys, GitHub accounts resolve per repository, every stored credential is OS-sealed, and Repositories owns pull-request state; merges 0029, 0030, 0031, 0042 and 0060)*
- **[0103 — Dev PCs is one window in Backlog](0103-dev-pcs-is-a-second-app-in-this-repository.md)** *(accepted, not yet built: today a second app, `JSdotNet.DevPcs`; one window that is never served on the web, one tool list under `.tools/`, a setup run with order, administrator steps and restart, and six tools on Backlog's MCP server; amends 0085, 0093, 0094 and 0098)*
- **[0104 — The herdr IDE moves to its own repository](0104-the-herdr-ide-moves-to-its-own-repository.md)** *(accepted, built; the plugin `herdr-ide` is in JSdotNet/herdr-ide and installs from `jsdotnet-herdr`, `backlog-herdr` and the Sessions module's herdr readers stay here, and a weekly contract check there covers both directions in part)*

## Inherited decisions

```meta
```

Indexed in **[guidelines/README.md](guidelines/README.md)**, which also records
what was deliberately *not* imported and why. Each document there ends with a
**Deviations and gaps** section stating where Backlog actually stands against the
rule — read that before planning work in its area.
