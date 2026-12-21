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
| `guidelines/` | Decisions **Backlog inherited** from the organization, imported on 2026-08-27 and authoritative here since. | The organization's, from 0001. |

Both sequences start at 0001, so **always say which set you mean**: inherited ADR
0003 is Aspire, local ADR 0003 is SQLite as the canonical store.

A local ADR may deliberately override an inherited one. When it does it says so —
see `0002-backlog-module-owns-the-entry-text-language.md`, which takes a position
between inherited ADRs 0005 and 0009.

## Local decisions

```meta
```

- **[0001 — Desktop channel uses .NET MAUI Blazor Hybrid, not plain WinUI 3](0001-desktop-stack-maui-blazor-hybrid.md)**
- **[0002 — The Backlog module owns the entry text language](0002-backlog-module-owns-the-entry-text-language.md)**
- **[0003 — SQLite is the canonical local task store; markdown is the content](0003-sqlite-is-the-canonical-local-task-store.md)**
- **[0004 — One generated local database holds the derived knowledge layer; markdown stays canonical](0004-knowledge-index-is-a-generated-local-database.md)** *(proposed; semantic tier dropped by 0083, search is full-text alone)*
- **[0005 — An Azure-hosted task replica carries multi-device sync; the local store stays canonical](0005-azure-hosted-task-replica-for-multi-device-sync.md)** *(accepted)*
- **[0006 — Additive, idempotent bootstrapping is the local store's migration mechanism](0006-additive-schema-bootstrapping-is-the-local-migration-mechanism.md)** *(proposed)*
- **[0007 — Import reuses the entry text grammar; a plan is multi-task entry text](0007-import-reuses-the-entry-text-grammar.md)** *(accepted)*
- **[0008 — The Devbook reads from a cached branch snapshot when there is no clone; only a clone is editable](0008-knowledge-reads-from-a-branch-snapshot-when-there-is-no-clone.md)** *(proposed)*
- **[0009 — Captures are a document kind on the replica; the desktop acknowledges by tombstone](0009-captures-are-a-document-kind-on-the-replica.md)** *(accepted)*
- **[0010 — A backup is the database committed to a GitHub repository, one way, on a schedule](0010-backup-is-the-database-committed-to-a-repository.md)** *(accepted)*
- **[0011 — Devbook annotations are the person's data, in a Backlog-owned store, replicated through a third container](0011-devbook-annotations-are-a-third-replica-container.md)** *(accepted)*
- **[0012 — Backlog is an MCP server hosted inside the running desktop application](0012-backlog-is-an-mcp-server-inside-the-desktop-app.md)** *(accepted, partly built; §1's token amended by 0058)*
- **[0013 — An imported plan is one Roadmap Item; a `plan` entry is the same grammar, and the importer places it](0013-imported-plan-is-a-roadmap-item-laid-out-by-import.md)** *(accepted)*
- **[0014 — Attachments travel through a blob store beside the replica; the sync service is the only door](0014-attachments-travel-through-a-blob-store-beside-the-replica.md)** *(accepted, built)*
- **[0015 — The devbook database lives in the app's storage, one per repository path, and the app builds it](0015-devbook-database-lives-in-app-storage-and-the-app-builds-it.md)** *(accepted; supersedes parts of 0004)*
- **[0016 — The knowledge folders adopt the devbook convention under `.devbook/`; the derived layer stays a local build output](0016-knowledge-folders-adopt-the-devbook-convention.md)** *(no longer a decision; chapter 2 carries the layout)*
- **[0017 — Inbox import is a capture source; its manifest is Markdown with front matter, not entry text](0017-inbox-import-is-a-capture-source-with-a-markdown-manifest.md)** *(accepted, not yet built)*
- **[0018 — The roadmap plan and the planning pace ride the task feed as two whole documents](0018-roadmap-plan-and-pace-ride-the-task-feed.md)** *(answers an open question in 0005, amends 0013)*
- **[0019 — The roadmap counts the person's working week in hours, and the week travels with the pace](0019-roadmap-counts-the-working-week.md)** *(proposed; amends 0013 and 0018)*
- **[0020 — Items from GitHub and spec-manager arrive as linked tasks, through one connector contract](0020-external-items-arrive-as-linked-tasks.md)**
- **[0021 — The GitHub accounts and the repository registry ride the task feed as two whole documents](0021-github-accounts-and-repository-registry-ride-the-task-feed.md)** *(accepted, built; amends 0005)*
- **[0022 — The desktop shell shows one main view, picked by a view switch, and takeovers replace it](0022-the-shell-shows-one-main-view-picked-by-a-view-switch.md)** *(accepted, built; §2's In progress view superseded by 0035; §1's Calendar as a Tasks layout superseded by 0055; §2's Calendar option moved to its own tab by 0056)*
- **[0023 — Inbox items may be read by the Foundry model](0023-inbox-items-may-be-read-by-the-foundry-model.md)** *(superseded by 0083; no model reads an Inbox item)*
- **[0024 — Claude Code's telemetry arrives as OTLP/HTTP logs on the in-app MCP listener](0024-claude-code-telemetry-arrives-on-the-mcp-listener.md)** *(accepted; extends 0012)*
- **[0025 — Notes ride the task feed as a second Inbox document kind, synced both ways](0025-notes-ride-the-task-feed.md)** *(proposed, built; extends 0009)*
- **[0026 — The Brain is a personal devbook, one folder per user outside any repository](0026-the-brain-is-a-personal-devbook-outside-any-repository.md)** *(proposed, not yet built; builds on 0004, 0015 and 0016; §3 amended by 0052; §2 and §3 amended by 0054)*
- **[0027 — The Brain is a scope beside the repositories, the scope of everything filed against no repository](0027-the-brain-is-a-scope-beside-the-repositories.md)** *(proposed, not yet built; builds on 0026, amends 0022; §6 amended by 0053)*
- **[0028 — Progress is its own boundary, and Tasks knows no sprints](0028-progress-is-its-own-boundary-and-tasks-knows-no-sprints.md)** *(proposed, not yet built; sprint parts superseded by 0035)*
- **[0029 — An archived repository stays in the registry, and every consumer reads the flag](0029-an-archived-repository-stays-in-the-registry.md)** *(built, proposed; amends 0008, 0020, 0021 and 0027)*
- **[0030 — Every stored credential goes through the OS-protected envelope](0030-stored-credentials-go-through-the-os-protected-envelope.md)** *(proposed, built; the MCP token exception of §6 retired by 0058)*
- **[0031 — GitHub calls resolve their account per repository, and a token taken from the GitHub CLI is never stored](0031-github-calls-resolve-their-account-per-repository-and-never-store-a-gh-token.md)** *(proposed, built in PR #493; ADR 0021 syncs the accounts it resolves)*
- **[0032 — The My Day preferences ride the task feed as one whole document, and the phone folds it](0032-my-day-preferences-ride-the-task-feed.md)** *(accepted, not yet built; follows 0018 and 0021)*
- **[0033 — The Dashboard sends its figures to Foundry, whichever part was pressed](0033-the-dashboard-sends-its-figures-to-foundry-whichever-part-was-pressed.md)** *(superseded by 0083; Ask AI is removed)*
- **[0034 — Archify renders are generated on demand into app storage, not committed](0034-archify-renders-are-generated-on-demand-not-committed.md)** *(proposed, built; amends 0004 and 0008, changes the remediation of TDR 0001; superseded by 0057)*
- **[0035 — Goals and impediments replace sprints](0035-goals-and-impediments-replace-sprints.md)** *(accepted, built in PR #1389; supersedes the sprint parts of 0022 §2 and 0028; §2, §8 and §9 amended by 0037; §7's GitHub edge amended by 0042; amended in place on 2026-10-29: an impediment holds back tasks, pull requests and plans and reads as ready to resolve, and a blocked task raises none)*
- **[0036 — The iteration settings ride the task feed as one whole document](0036-the-iteration-settings-ride-the-task-feed.md)** *(accepted, built; refines 0035 §3, follows 0032)*
- **[0037 — A session attaches to a goal as its own item](0037-a-session-attaches-to-a-goal-as-its-own-item.md)** *(proposed, not yet built; amends 0035 §2, §8 and §9)*
- **[0038 — Backlog queues session requests and a Manager session dispatches them](0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md)** *(accepted, built in PR #1491; adds a route and a tool group to 0012's listener, beside 0024; wait route and capacity amended by 0041; §3 amended in place on 2026-11-02: the holder's late report still counts until another dispatcher claims the request; §4 amended on 2026-11-18: the person orders the Requested requests and dispatchers take them in that order; §4 and §6 amended on 2026-11-26, proposed: the dispatcher acts through a harness-neutral session-host port of five operations; §7 added on 2026-11-26: the Manager starts the cross-repository hand-off a plan session it started reports; §3 amended on 2026-11-26: a Claimed request can be cancelled too; §4 amended by 0080, proposed: Backlog's limits bind every dispatcher; §1 and §2 amended by 0081, built: the app queues a resume request and a ship request a run's click already covers; §6 amended on 2026-12-15, built in `backlog-herdr`'s orchestrator: an `update-pr-branch` fixer for each pull request a merge left behind, in the project manager's merge order; its cap decided on 2026-12-20: two per pull request for each head of the default branch)*
- **[0039 — Notifications are an owned document kind on their own replica container, and the realtime channel only nudges](0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md)** *(accepted, built and deployed; extends 0005, follows 0011; MCP `ask`, `get_answer` and `close` amended by 0041; §2 amended in place on 2026-11-04, not yet built: a viewer acknowledges an alert through a reply the owner takes)*
- **[0040 — The Brain is its own bounded context](0040-the-brain-is-its-own-bounded-context.md)** *(proposed, specification only; supersedes 0026 in part; §3 and §4 amended by 0052)*
- **[0041 — Agent questions reach Backlog by presence and come back through the hook or the Manager](0041-agent-questions-reach-backlog-by-presence-and-come-back-through-the-hook-or-the-manager.md)** *(accepted, built in PR #1566; amends 0038 and 0039; hook token and answer identity amended by 0058; §3 amended on 2026-11-26, proposed: an answer goes back through the session-host port's deliver, retried while refused; §1 amended by 0080, proposed: a project manager hears a question first; §1–§3 amended on 2026-12-07: the relay is additive, the dialog always opens and the first answer wins; §4 amended by 0103, built: Backlog writes its hooks and `backlog` registration from its own Settings)*
- **[0042 — Repository Management owns pull-request state, and every reader goes through its one contract](0042-repository-management-owns-pull-request-state.md)** *(accepted, built in PR #1617; amends 0035 §7's GitHub edge)*
- **[0043 — A surface can open in its own window, and modules register the surfaces the shell shows](0043-a-surface-can-open-in-its-own-window.md)** *(accepted, built; keeps 0022's one view per window and replaces its surface enums, adds routes and a tool to 0012's listener; §7 amended by 0058)*
- **[0044 — A devbook subject's workflow state lives in Backlog's own store, outside git, and replicates through its own container](0044-devbook-subject-state-lives-in-backlogs-own-store.md)** *(proposed, built; amends 0004, 0008, 0011, 0012 and 0029; §6 amended by 0058)*
- **[0045 — The sync service relays a phone dictation to Foundry for transcription and keeps none of it](0045-the-sync-service-relays-dictation-audio-to-foundry-and-keeps-none-of-it.md)** *(superseded by 0083; phone dictation is on-device only)*
- **[0046 — C4 zoom navigation is the architecture surface, its links are read from devbook metadata, and its code from syntax trees](0046-c4-zoom-navigation-is-a-second-tab-read-from-devbook-meta.md)** *(proposed, built; replaced the C4 tab on 2026-11-18; builds on 0004, 0015 and 0016)*
- **[0047 — The Domain view reads by unit](0047-the-domain-view-reads-by-unit.md)** *(proposed, built behind the `devbook-domain-view` switch)*
- **[0048 — Meeting audio is recorded as AAC in an ADTS stream](0048-meeting-audio-is-recorded-as-aac-in-an-adts-stream.md)** *(accepted, built in PRs #1713, #1743 and #1796; beside 0014 and 0045)*
- **[0049 — The desktop transcribes a meeting recording through Foundry, appends the transcript to the note, then removes the audio](0049-the-desktop-transcribes-a-meeting-recording-through-foundry-then-removes-the-audio.md)** *(accepted, built in PR #1806; amended by 0083: the Foundry route is retired, the audio stays on the note and Transcribe is shown disabled)*
- **[0050 — Events is its own bounded context](0050-events-is-its-own-bounded-context.md)** *(proposed, specification only; §7's events layer moves to the Calendar by 0055)*
- **[0051 — Scheduled runs and loop sessions report to Backlog over MCP](0051-scheduled-runs-and-loop-sessions-report-to-backlog-over-mcp.md)** *(accepted, built on the `plan/schedules-and-loops` branch; adds tools to 0012's listener, amends 0038 §4's capacity, alerts through 0039)*
- **[0052 — The app may write links into a Brain note and move a finished project note to the archive](0052-the-app-may-write-links-into-a-brain-note-and-move-a-finished-project-note-to-the-archive.md)** *(proposed, built; amends 0026 §3 and 0040 §3 and §4, leaves 0027 §6)*
- **[0053 — A plan or a task may reference a Brain note](0053-a-plan-or-a-task-may-reference-a-brain-note.md)** *(proposed, built; amends 0027 §6, builds on 0052)*
- **[0054 — Clarify outcomes follow GTD, and each item has one home](0054-clarify-outcomes-follow-gtd-and-each-item-has-one-home.md)** *(proposed, built; amends 0026 §2 and §3, adds a tool to 0012's Inbox group)*
- **[0055 — Calendar is a surface of its own that reads layers](0055-calendar-is-a-surface-of-its-own-that-reads-layers.md)** *(proposed, all three layers built; supersedes 0022 §1 for the Calendar; §2, §3, §6 and one Rejected bullet superseded by 0056, §4 amended by it)*
- **[0056 — The Calendar owns its grid, and Tasks is one layer](0056-the-calendar-owns-its-grid-and-tasks-is-one-layer.md)** *(accepted, built; supersedes 0055 §2, §3, §6 in part, amends 0055 §4 and 0022 §2)*
- **[0057 — Archify is retired, and Mermaid draws every chapter diagram](0057-archify-is-retired-and-mermaid-draws-every-chapter-diagram.md)** *(accepted, built by pull request #1913; supersedes 0034, resolves TDR 0001)*
- **[0058 — Agents and devices authenticate by grant and key, the owner by GitHub sign-in](0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md)** *(accepted, built; amended by 0059; amends 0012 §1, 0043 §7 and 0044 §6, retires 0030 §6's exception, applies guideline 0013 to the MCP surface)*
- **[0059 — Tokenless MCP calls get the scopes the person opens to them](0059-tokenless-mcp-calls-get-the-scopes-the-person-opens-to-them.md)** *(accepted, built; amends 0058 §3, §4 and §6)*
- **[0060 — A renamed repository takes its new name as its alias, and what is keyed by the alias follows it](0060-a-renamed-repository-takes-its-new-name-as-its-alias-and-its-data-follows.md)** *(proposed, not yet built)*
- **[0061 — The Events map uses online tiles and geocodes an address on save](0061-the-events-map-uses-online-tiles-and-geocodes-an-address-on-save.md)** *(accepted, not yet built; Azure Maps on the EU endpoint, beside 0023 and 0045)*
- **[0062 — Repository automation stays PowerShell and Node, not C# file-based apps](0062-repository-automation-stays-powershell-and-node.md)** *(proposed; keeps a difference from org ADR 0001)*
- **[0063 — The sync tier deploys from hand-written Bicep through `azd`, not `aspire publish` and `aspire deploy`](0063-the-sync-tier-deploys-from-hand-written-bicep-through-azd.md)** *(proposed; keeps a difference from org ADR 0002)*
- **[0064 — Data access stays in infrastructure adapters, on raw SQLite and the Cosmos SDK, with no EF Core and no event outbox](0064-data-access-stays-in-infrastructure-adapters-without-ef-core-or-an-outbox.md)** *(proposed; keeps differences from org ADRs 0003 and 0006)*
- **[0065 — The sync clients share the service's contract assembly instead of a client generated from OpenAPI](0065-sync-clients-share-the-contract-assembly-instead-of-a-generated-client.md)** *(proposed; keeps a difference from org ADR 0004)*
- **[0066 — Sync identity stays GitHub sign-in and device keys, and every anonymous sync route gets a rate limit](0066-sync-identity-stays-github-and-device-keys-and-every-anonymous-route-is-rate-limited.md)** *(proposed, rate limits not yet built; keeps one difference from org ADR 0008 and moves to its rate-limit rule)*
- **[0067 — Each module ships its own UI project, and the apps under `src/App/` compose them](0067-each-module-ships-its-own-ui-project-and-the-apps-compose-them.md)** *(proposed; keeps a difference from org ADR 0009)*
- **[0068 — Tests keep hand-written doubles, in-memory replicas and C# Playwright](0068-tests-keep-hand-written-doubles-in-memory-replicas-and-csharp-playwright.md)** *(proposed; keeps differences from org ADR 0010)*
- **[0069 — The `backlog` MCP server keeps grant tokens, and serves its own skill as a prompt and a resource](0069-the-backlog-mcp-server-keeps-grants-and-serves-its-own-skill.md)** *(proposed, skill not yet built; keeps one difference from org ADR 0011 and moves to its skill rule)*
- **[0070 — Model calls stay on the Foundry adapter, not Agent Framework, and the prompts gain an evaluation set](0070-model-calls-stay-on-the-foundry-adapter-and-gain-an-evaluation-set.md)** *(superseded by 0083 before acceptance; there is no model call to adapt or evaluate)*
- **[0071 — Agent changes are restorable through a change journal beside the store](0071-agent-changes-are-restorable-through-a-change-journal-beside-the-store.md)** *(proposed, built in PR #2011 and validated, keeping a deleted inbox item's attachments not yet built; adds to 0003, amends 0058 §4)*
- **[0072 — The Tasks pane groups by plan, and a plan is queued only as a whole](0072-the-tasks-pane-groups-by-plan-and-a-plan-is-queued-as-a-whole.md)** *(accepted, built in PR #2018; changes 0038's queue popover into a docked column, extends 0032's My Day rule to plans)*
- **[0073 — The bounded contexts are redrawn](0073-the-bounded-contexts-are-redrawn.md)** *(proposed, not yet built; Work, Insights, Repositories and Goals, Technology Stack dissolved; amends 0050 and 0072; §7 amended by 0103, built: Sessions owns the Machine)*
- **[0074 — Infrastructure is organised by technology, never by bounded context](0074-infrastructure-is-organised-by-technology-never-by-context.md)** *(accepted, built by plan `infra-by-technology`; one `.Adapters` project per context; amends 0064 §1)*
- **[0075 — Goals merge into Work, and the Roadmap draws them](0075-goals-merge-into-work-and-the-roadmap-draws-them.md)** *(accepted, built by plan `goals-into-work` through pull request #2219; Goal and Impediment become Work aggregates, the Roadmap gains a Goals band; reverses 0073 §4)*
- **[0076 — The Brain gains a life lens, collections, a journal and books](0076-the-brain-gains-a-life-lens-collections-a-journal-and-books.md)** *(accepted, built by plan `brain-lens-journal-books` through pull request #2155; work/personal lens, collection tabs, File from the inbox area, book and journal notes; extends 0025, 0026 §3 and 0052)*
- **[0077 — Review folders are read-only areas beside the devbook sections](0077-review-folders-are-read-only-areas-beside-the-devbook-sections.md)** *(accepted, built in PR #2317; a shared registry field, remarks, and record state inside `adr/` and `tdr/`; amends 0044 §1)*
- **[0078 — Sync participant ports carry the owner's decisions, and the wire stays in Sync](0078-sync-participant-ports-carry-the-owners-decisions.md)** *(accepted, not yet built; one port per owning context, phone-read payloads in `Sync.Abstractions`; settles what 0074 §2 left open)*
- **[0079 — Domain rules are named, return Result and are proved by knockout tests](0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md)** *(accepted, built in PR #2300; a `JSdotNet.Domain` package family, `Result` coded by rule id, knockout proofs in `dotnet test`; §1 amended in place on 2026-12-15: the validation packages are `JSdotNet.Validation` and `JSdotNet.Validation.Blazor`; §1 and §2 amended in place on 2026-12-17: `Result` lives in its own package, `JSdotNet.Results`, whose analyzers `JSRES001` and `JSRES002` hold how a result is read, and the markers `IAggregateRoot`, `IEntity` and `IDomainEvent` live in `JSdotNet.Domain` alone; §1 and Consequences amended in place on 2026-12-19, built in PR #2711: Backlog takes the five packages from nuget.org, published from `JSdotNet/app-defaults`, and holds no copy)*
- **[0080 — An orchestrator and one project manager per repository run the agents, inside Backlog's limits](0080-an-orchestrator-and-one-project-manager-per-repository-run-the-agents-inside-backlogs-limits.md)** *(proposed; every section built, not yet proved live; only the person queues; the orchestrator starts what was queued, routes, resumes and reports across projects; a project manager, under a grant bound to its repository, gets questions and gates first, watches, steers, reviews pull requests, closes merged entries, releases what finished sessions used and approves a step's gate inside work the person queued when every check passes, after which auto-merge may land that pull request without the person (§3, amended 2026-12-20); a daily budget, a per-item cap, `sessions` and `plans` limits, a three-failure pause and one kill switch; amends 0038 §4 and 0041 §1)*
- **[0081 — Backlog keeps each repository's factory configuration and answers the delivery sequencer](0081-backlog-keeps-each-repositorys-factory-configuration-and-answers-the-sequencer.md)** *(proposed, partly built; the repository commits `.devbook/factory.json`, and Backlog reads and checks it, proposes edits as pull requests and keeps the autonomy record and the person's level, raised only by a click with Windows Hello; amended 2026-12-16 (JSdotNet/devbook#489), built in PR #2617; the `factory:sequence` scope, gates on the question, waiting question and pull-request state, the Dark merge queue; amends 0038 §1 and §2; §5 amended on 2026-12-15, proposed: the project manager is the stand-in for work the person queued; §8 added on 2026-12-16, proposed and built, bound by this repository since 2026-12-20: a herdr session reaches it through `backlog-herdr:sequencer` while the project manager is checked in, else walks `.devbook/factory.json`)*
- **[0082 — Observability is wired once, and every log line is a `[LoggerMessage]`](0082-observability-is-wired-once-and-every-log-line-is-a-loggermessage.md)** *(accepted, built; OpenTelemetry through `Backlog.Aspire.ServiceDefaults`, constant templates enforced by CA1848, CA2254 and `LoggerMessageRuleTests`; applies inherited 0010)*
- **[0083 — Backlog calls no hosted model, and Azure Foundry leaves](0083-backlog-calls-no-hosted-model-and-foundry-leaves.md)** *(accepted, not yet built; removes every model-backed feature, on-device dictation only, full-text devbook search, meeting transcription kept as a disabled seam; supersedes 0023, 0033, 0045 and 0070, amends 0004 and 0049)*
- **[0103 — Dev PCs is a second app in this repository](0103-dev-pcs-is-a-second-app-in-this-repository.md)** *(proposed; its ties to Backlog are cut, the app is not yet built; its own MAUI Blazor head, package `JSdotNet.DevPcs`, one tool list under `.tools/`, a setup run with order, administrator steps and restart, its own MCP server, released with Backlog; amends 0073 §7 and 0041 §4)*

## Inherited decisions

```meta
```

Indexed in **[guidelines/README.md](guidelines/README.md)**, which also records
what was deliberately *not* imported and why. Each document there ends with a
**Deviations and gaps** section stating where Backlog actually stands against the
rule — read that before planning work in its area.
