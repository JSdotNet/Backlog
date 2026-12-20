# Architecture Decision Records

```meta
index: root
related: [".devbook/arc42/09-architecture-decisions.md", ".devbook/arc42/adr/guidelines/README.md"]
```

`.devbook/arc42/09-architecture-decisions.md` says which one governs which part of the system; this folder holds the records
themselves.

They come from two authors, and are kept apart for that reason alone:

| Where | What | Numbering |
|---|---|---|
| `*.md` here | Decisions **Backlog took for itself** — specific to this product, taken by this repository. | Local, from 0001. |
| `guidelines/` | Decisions **Backlog inherited** from the organization, last imported on 2026-12-20 and authoritative here since. | The organization's, from 0001. |

Both sequences start at 0001, so **always say which set you mean**: inherited ADR
0002 is Aspire, configuration and infrastructure, local ADR 0002 is the entry text language.

A local ADR may deliberately override an inherited one. When it does it says so —
see `0002-backlog-module-owns-the-entry-text-language.md`, which keeps a
parser in a project that inherited ADR 0003 reserves for contracts.

## Local decisions

```meta
```

- **[0001 — Desktop channel uses .NET MAUI Blazor Hybrid, not plain WinUI 3](0001-desktop-stack-maui-blazor-hybrid.md)**
- **[0002 — The Backlog module owns the entry text language](0002-backlog-module-owns-the-entry-text-language.md)**
- **[0007 — Import reuses the entry text grammar; a plan is multi-task entry text](0007-import-reuses-the-entry-text-grammar.md)** *(accepted)*
- **[0013 — An imported plan is one Roadmap Item; a `plan` entry is the same grammar, and the importer places it](0013-imported-plan-is-a-roadmap-item-laid-out-by-import.md)** *(accepted)*
- **[0017 — Inbox import is a capture source; its manifest is Markdown with front matter, not entry text](0017-inbox-import-is-a-capture-source-with-a-markdown-manifest.md)** *(accepted, not yet built)*
- **[0019 — The roadmap counts the person's working week in hours, and the week travels with the pace](0019-roadmap-counts-the-working-week.md)** *(proposed; amends 0013 and 0088)*
- **[0020 — Items from GitHub and spec-manager arrive as linked tasks, through one connector contract](0020-external-items-arrive-as-linked-tasks.md)**
- **[0022 — The desktop shell shows one main view, picked by a view switch, and takeovers replace it](0022-the-shell-shows-one-main-view-picked-by-a-view-switch.md)** *(accepted, built; §2's In progress view superseded by 0035; §1's Calendar as a Tasks layout superseded by 0055; §2's Calendar option moved to its own tab by 0056)*
- **[0023 — Inbox items may be read by the Foundry model](0023-inbox-items-may-be-read-by-the-foundry-model.md)** *(superseded by 0083; no model reads an Inbox item)*
- **[0028 — Progress is its own boundary, and Tasks knows no sprints](0028-progress-is-its-own-boundary-and-tasks-knows-no-sprints.md)** *(proposed, not yet built; sprint parts superseded by 0035)*
- **[0029 — An archived repository stays in the registry, and every consumer reads the flag](0029-an-archived-repository-stays-in-the-registry.md)** *(built, proposed; amends 0089 §3, 0020, 0088 and 0092 §9)*
- **[0030 — Every stored credential goes through the OS-protected envelope](0030-stored-credentials-go-through-the-os-protected-envelope.md)** *(proposed, built; the MCP token exception of §6 retired by the grants of 0093 §10)*
- **[0031 — GitHub calls resolve their account per repository, and a token taken from the GitHub CLI is never stored](0031-github-calls-resolve-their-account-per-repository-and-never-store-a-gh-token.md)** *(proposed, built in PR #493; ADR 0088 §6 and §7 syncs the accounts it resolves)*
- **[0033 — The Dashboard sends its figures to Foundry, whichever part was pressed](0033-the-dashboard-sends-its-figures-to-foundry-whichever-part-was-pressed.md)** *(superseded by 0083; Ask AI is removed)*
- **[0035 — Goals and impediments replace sprints](0035-goals-and-impediments-replace-sprints.md)** *(accepted, built in PR #1389; supersedes the sprint parts of 0022 §2 and 0028; §2, §8 and §9 amended by 0037; §7's GitHub edge amended by 0042; amended in place on 2026-10-29: an impediment holds back tasks, pull requests and plans and reads as ready to resolve, and a blocked task raises none)*
- **[0037 — A session attaches to a goal as its own item](0037-a-session-attaches-to-a-goal-as-its-own-item.md)** *(proposed, not yet built; amends 0035 §2, §8 and §9)*
- **[0039 — Notifications are an owned document kind on their own replica container, and the realtime channel only nudges](0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md)** *(accepted, built and deployed; extends 0087; MCP `ask`, `get_answer` and `close` amended by 0094 §8; §2 amended in place on 2026-11-04, not yet built: a viewer acknowledges an alert through a reply the owner takes)*
- **[0042 — Repository Management owns pull-request state, and every reader goes through its one contract](0042-repository-management-owns-pull-request-state.md)** *(accepted, built in PR #1617; amends 0035 §7's GitHub edge)*
- **[0043 — A surface can open in its own window, and modules register the surfaces the shell shows](0043-a-surface-can-open-in-its-own-window.md)** *(accepted, built; keeps 0022's one view per window and replaces its surface enums, adds routes and a tool to 0093's listener; §7 amended by 0093 §11)*
- **[0045 — The sync service relays a phone dictation to Foundry for transcription and keeps none of it](0045-the-sync-service-relays-dictation-audio-to-foundry-and-keeps-none-of-it.md)** *(superseded by 0083; phone dictation is on-device only)*
- **[0048 — Meeting audio is recorded as AAC in an ADTS stream](0048-meeting-audio-is-recorded-as-aac-in-an-adts-stream.md)** *(accepted, built in PRs #1713, #1743 and #1796; beside 0087 and 0045)*
- **[0049 — The desktop transcribes a meeting recording through Foundry, appends the transcript to the note, then removes the audio](0049-the-desktop-transcribes-a-meeting-recording-through-foundry-then-removes-the-audio.md)** *(accepted, built in PR #1806; amended by 0083: the Foundry route is retired, the audio stays on the note and Transcribe is shown disabled)*
- **[0050 — Events is its own bounded context](0050-events-is-its-own-bounded-context.md)** *(proposed, specification only; §7's events layer moves to the Calendar by 0055)*
- **[0054 — Clarify outcomes follow GTD, and each item has one home](0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md)** *(proposed, built; amended the Brain record, now 0092 §2 and §3; adds a tool to the Inbox's MCP group)*
- **[0055 — Calendar is a surface of its own that reads layers](0055-calendar-is-a-surface-of-its-own-that-reads-layers.md)** *(proposed, all three layers built; supersedes 0022 §1 for the Calendar; §2, §3, §6 and one Rejected bullet superseded by 0056, §4 amended by it)*
- **[0056 — The Calendar owns its grid, and Tasks is one layer](0056-the-calendar-owns-its-grid-and-tasks-is-one-layer.md)** *(accepted, built; supersedes 0055 §2, §3, §6 in part, amends 0055 §4 and 0022 §2)*
- **[0060 — A renamed repository takes its new name as its alias, and what is keyed by the alias follows it](0060-a-renamed-repository-takes-its-new-name-as-its-alias-and-its-data-follows.md)** *(proposed, not yet built)*
- **[0061 — The Events map uses online tiles and geocodes an address on save](0061-the-events-map-uses-online-tiles-and-geocodes-an-address-on-save.md)** *(accepted, not yet built; Azure Maps on the EU endpoint, beside 0023 and 0045)*
- **[0062 — Repository automation stays PowerShell and Node, not C# file-based apps](0062-repository-automation-stays-powershell-and-node.md)** *(proposed; keeps a difference from inherited ADR 0001)*
- **[0068 — Tests keep hand-written doubles, in-memory replicas and C# Playwright](0068-tests-keep-hand-written-doubles-in-memory-replicas-and-csharp-playwright.md)** *(proposed; keeps differences from inherited ADR 0010)*
- **[0070 — Model calls stay on the Foundry adapter, not Agent Framework, and the prompts gain an evaluation set](0070-model-calls-stay-on-the-foundry-adapter-and-gain-an-evaluation-set.md)** *(superseded by 0083 before acceptance; there is no model call to adapt or evaluate)*
- **[0072 — The Tasks pane groups by plan, and a plan is queued only as a whole](0072-the-tasks-pane-groups-by-plan-and-a-plan-is-queued-as-a-whole.md)** *(accepted, built in PR #2018; changes the session queue's popover (0094 §4) into a docked column, extends 0088's My Day rule to plans)*
- **[0075 — Goals merge into Work, and the Roadmap draws them](0075-goals-merge-into-work-and-the-roadmap-draws-them.md)** *(accepted, built by plan `goals-into-work` through pull request #2219; Goal and Impediment become Work aggregates, the Roadmap gains a Goals band; reversed the merged 0073 §4, which kept Goals out of Work)*
- **[0079 — Domain rules are named, return Result and are proved by knockout tests](0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md)** *(accepted, built in PR #2300; a `JSdotNet.Domain` package family, `Result` coded by rule id, knockout proofs in `dotnet test`; §1 amended in place on 2026-12-15: the validation packages are `JSdotNet.Validation` and `JSdotNet.Validation.Blazor`; §1 and §2 amended in place on 2026-12-17: `Result` lives in its own package, `JSdotNet.Results`, whose analyzers `JSRES001` and `JSRES002` hold how a result is read, and the markers `IAggregateRoot`, `IEntity` and `IDomainEvent` live in `JSdotNet.Domain` alone; §1 amended in place on 2026-12-19, built in PR #2711: Backlog takes the five packages from nuget.org, published from `JSdotNet/app-defaults`, and holds no copy)*
- **[0082 — Observability is wired once, and every log line is a `[LoggerMessage]`](0082-observability-is-wired-once-and-every-log-line-is-a-loggermessage.md)** *(accepted, built; OpenTelemetry through `Backlog.Aspire.ServiceDefaults`, constant templates enforced by CA1848, CA2254 and `LoggerMessageRuleTests`; applies inherited 0004)*
- **[0083 — Backlog calls no hosted model, and Azure Foundry leaves](0083-backlog-calls-no-hosted-model-and-foundry-leaves.md)** *(accepted, not yet built; removes every model-backed feature, on-device dictation only, full-text devbook search, meeting transcription kept as a disabled seam; supersedes 0023, 0033, 0045 and 0070, amends 0089 §6 and 0049)*
- **[0084 — The nightly e2e tests and journeys run on a Linux runner with Docker](0084-the-nightly-e2e-tests-and-journeys-run-on-a-linux-runner-with-docker.md)** *(accepted, built; applies inherited 0010)*
- **[0085 — Solution structure: modules, use-case files and contracts](0085-solution-structure-modules-use-case-files-and-contracts.md)** *(accepted, partly built by plan `backlog-solution-refactor`; merges 0067, 0073, 0074 and 0078)*
- **[0086 — Local persistence: SQLite, units of work and the change journal](0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md)** *(accepted, partly built by plan `backlog-solution-refactor`; merges 0003, 0006, 0010, 0064 and 0071)*
- **[0087 — Multi-device sync: the replica, its documents and its identity](0087-multi-device-sync-the-replica-its-documents-and-its-identity.md)** *(accepted, built except the sparse rank key, the per-address rate limits and a generated VS Code client; merges 0005, 0009, 0011, 0014, 0063, 0065 and 0066)*
- **[0088 — What rides the task feed](0088-what-rides-the-task-feed.md)** *(accepted, built; merges 0018, 0021, 0025, 0032 and 0036)*
- **[0089 — Devbook knowledge: where it is read from, indexed and annotated](0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md)** *(accepted, built except that no screen sets a decision record's state; merges 0004, 0008, 0015, 0016, 0044 and 0077)*
- **[0090 — Devbook views: C4 zoom and the domain view](0090-devbook-views-c4-zoom-and-the-domain-view.md)** *(accepted, built; merges 0046 and 0047)*
- **[0091 — Chapter diagrams are Mermaid, drawn on demand](0091-chapter-diagrams-are-mermaid-drawn-on-demand.md)** *(accepted, built; merges 0034 and 0057, resolves TDR 0001)*
- **[0092 — The Brain: a personal devbook and its own context](0092-the-brain-a-personal-devbook-and-its-own-context.md)** *(accepted, built; merges 0026, 0027, 0040, 0052, 0053 and 0076)*
- **[0093 — Backlog's MCP server: hosting, telemetry, grants and scopes](0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md)** *(accepted, built except the server's own skill, which is proposed; merges 0012, 0024, 0058, 0059 and 0069)*
- **[0094 — Agent sessions: requests, dispatch, questions, loops and limits](0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md)** *(accepted, built except the stand-in reviewer on another provider and the work in the Factory's lanes, not yet proved live; merges 0038, 0041, 0051, 0080 and 0081)*

## Inherited decisions

```meta
```

Indexed in **[guidelines/README.md](guidelines/README.md)**, which also records
what was deliberately *not* imported and why. Each document there ends with a
**Deviations and gaps** section stating where Backlog actually stands against the
rule — read that before planning work in its area.
