# ADR 0012: Backlog is an MCP server hosted inside the running desktop application

```meta
date: 2026-11-24
related: [".devbook/arc42/03-context-and-scope.md#access-channels-scope", ".devbook/arc42/05-building-block-view.md#desktop-app", ".devbook/arc42/07-deployment-view.md#local-deployment-desktop", ".devbook/arc42/08-crosscutting-concepts.md#feature-enablement", ".devbook/arc42/08-crosscutting-concepts.md#authentication-and-authorization", ".devbook/arc42/adr/0002-backlog-module-owns-the-entry-text-language.md", ".devbook/arc42/adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md", ".devbook/arc42/adr/0004-knowledge-index-is-a-generated-local-database.md", ".devbook/arc42/adr/0008-knowledge-reads-from-a-branch-snapshot-when-there-is-no-clone.md", ".devbook/arc42/adr/0011-devbook-annotations-are-a-third-replica-container.md", ".devbook/arc42/adr/guidelines/0007-http-api.md", ".devbook/domain/work/domain.task.md#task", ".devbook/domain/devbook/features.md#remarks-on-a-chapter", ".devbook/domain/dev-pc-management/features.md#configuration-and-tool-version-tracking", ".devbook/arc42/adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md"]
c4: [backlog.desktop.mcp]
c4-touches: [backlog.mobile, backlog.desktop.work, backlog.desktop.sessions]
```

## Status

Accepted on 2026-09-22, **written ahead of the code and now partly built**: this
record went in first so that the `backlog-mcp-server` plan's implementation items
had a decision to build against rather than one to reconstruct afterwards.
Decisions 1, 2, 3, 4 and 7 have since landed — the in-process host, its tool-group flags,
the `backlog` registration the Dev PC catalog now carries, and the caller-supplied
scope on every tool. With them, the server publishes the delivery engine's
`delivery.surface.lifecycle@1`, so a flow can report a run into the pane instead
of falling through to a dashboard. Each decision below names the code it stands
on; the **Deviations** section says, row by row, which are built and where the
rest still stops short.

A **local** decision, numbered in the local sequence. It is the MCP server
local ADR 0004 anticipated ("every channel — desktop, mobile, IDE, a future MCP
server — reads one schema") and the consumer local ADR 0011 left room for ("the
store sits behind a port an MCP tool or a review flow can serve from"). It
extends local ADR 0002 to a second client — an AI session — without opening a
second write path into an entry, and it leaves local ADRs 0086 §1, 0004 and 0011
intact: one canonical task store, a generated devbook index nothing in C#
writes, and a private remark that never becomes a repository artefact by the
app's hand.

## Context

**A session has nothing to ask Backlog with.** The `run-plan-item`
skill runs one item of a plan a person pasted out of the app, and says so in
its own text: "consulting Backlog for the plan's other items and reporting the
item's status back is planned, not built — do not attempt either." The item
arrives as text; whether it is still outstanding is worked out from git; its
status in Backlog "has to be set by hand until the feedback loop exists". The
same gap sits on the devbook side: a person leaves a remark on a chapter in the
arc42 or domain panel and it goes into the store local ADR 0011 built, where no
session can read it. The Model Context Protocol is the one tool surface both
Claude Code and GitHub Copilot sessions on this machine already speak, and the
product already manages MCP registrations for them — `DevToolService` in
`Backlog.Desktop` registers, re-registers and unregisters servers with the
Claude CLI at user scope and describes each one as a row in the Tools pane.

**The data is in one running process.** Local ADR 0086 §1 makes `backlog.db` the
canonical task store and the desktop app is its writer: `SaveFromTextAsync`
stamps and spawns recurrence successors inside one save, three sync loops
(`TaskSyncWorker` and its two siblings) hold per-device watermarks and push
what changed, and the panes refresh off `Changed` events raised in that
process. `DevbookAnnotationStore` keeps the remarks the same way. Anything that
wants to read or change either from outside the process has two options: join
the process, or open the files beside it.

**The desktop head has no generic host.** `TaskSyncWorker`'s own comment is the
record: "There is no hosted service anywhere in this repository because there
is nowhere for one to start: a `BackgroundService` would be started by the
generic host behind the browser harness and never by the MAUI desktop head."
Its answer — a singleton resolved once after `Build()` whose constructor starts
the timer, `_ = app.Services.GetRequiredService<TaskSyncWorker>()` in
`MauiProgram.cs` and again in the web harness's `Program.cs` — is the pattern
any long-running thing in the desktop head has to follow.

**The mobile head is fragile to framework references.** `Backlog.Mobile`
reaches `Backlog.Aspire.ServiceDefaults`, `Backlog.Infrastructure.Sync`,
`Backlog.Infrastructure.FileSystem`, `Backlog.Infrastructure.Sqlite` and
`Backlog.Modules.Tasks`. A `Microsoft.AspNetCore.App` framework reference in
any of them flows into `net10.0-android`, which cannot take it, and the
AspNetCore instrumentation package once broke that head through
`ServiceDefaults` in exactly this way. `Backlog.Desktop.csproj` references
`Microsoft.AspNetCore.Components.WebView.Maui` and nothing else of ASP.NET
Core today; `Backlog.Desktop.UI` is a Razor class library the harness and the
storybook also load.

**Status is a token, not a column.** Local ADR 0002 made the entry text the
language and the module the only thing that parses it. The status selector in
the Tasks pane does not call a status use case: `TasksDesktopState.ChangeStatusAsync`
rewrites the `!status` sigil with `EntryTextParser.WithStatus` and saves the
text through `RewriteMetadataAsync`, which is `ITaskItems.SaveFromTextAsync`.
`ITaskItems` has no status method. The lifecycle lives in `TaskItem`:
`AllowedTransitions` ("per `.devbook/domain/work/flow.md`"), `IsTransitionAllowed`,
`NextStatusesFrom` "so callers can explain a refusal rather than just swallow
it" (deleted on 2026-11-19; `EntryStatusFlow.NextFrom` lists them now), and
`ChangeStatus`, which throws on a jump. `SetStatus`, which the save
path calls, deliberately does not walk that graph, and its comment says why:
"Every caller is a person's edit or an import — `!done` typed on the metadata
line is the most consequential edit in the product."

**Two things are both called an annotation.** Backlog's `DevbookAnnotation`
(`RepositoryAlias`, `ChapterPath`, `BlockIndex`, `Body`, `Author`, `Resolved`,
`UpdatedAt`, `DeletedAt`) is a private reading note in a Backlog-owned store
behind `IDevbookAnnotationStore`, replicated between the person's desktops.
The devbook convention's `annotation` fence is a note written *into the
chapter* — a repository artefact with a schema (`author`, `date`, `body`,
`kind`, `status`, `quote`, `replies`), a position rule, a lifecycle in which
"resolving a note means deleting it", and one writer: "Every write goes
through `annotations.mjs` — `list`, `add`, `reply`, `resolve`. Nothing else
writes a fence with a regular expression of its own." Local ADR 0011 already
ruled that the two are different things with different owners.

**A repository has two names.** `TasksRepositoryRef` carries an `Alias` — "the
short name a person types in a `repo:` token" — and an `Id` computed as
`owner/name`, which is what an entry's `repo_ids` holds and what
`IRepositoryDirectory.Resolve` matches "without regard to case" when the name
contains a `/`. `DevbookAnnotation.RepositoryAlias` and the `repo:` token carry
the alias. A session, on the other hand, knows its git remote.

## Decision

**Backlog exposes its tools over MCP from inside the running desktop
application, and from nowhere else.** The seven decisions below are one
record because reversing any of them means reworking the same host.

### 1. The server lives in the desktop process, over Streamable HTTP on loopback

The MCP server is a **Streamable HTTP** endpoint the desktop application
listens on, bound to `127.0.0.1`, port **5757** by default and configurable in
Settings. It is protected twice: an **`Origin` check** that refuses any request
carrying an origin other than none or loopback, and a **bearer token**, since
2026-11-12 a grant's 15-minute token (below). The port and the grant ids live in the
workspace settings — the per-user
`settings.json` under `%LOCALAPPDATA%\Backlog` that `WorkspaceSettingsStore`
owns, which is machine-local by construction and never travels with synced
content (`08-crosscutting-concepts.md#feature-enablement` makes the same point
about the feature switches). A registration hands the token to the host as an
`Authorization` header.

**There is no standalone stdio host.** A stdio server is a process the client
launches per session; that process would have to open `backlog.db` and the
annotation files beside the running app — a second writer next to the one
whose save path stamps, spawns successors and moves sync watermarks — or
tunnel to the app anyway, at which point it is a proxy in front of the
endpoint above. Loopback is the reason a bearer token is enough and the
`Origin` check is necessary: a browser page cannot reach `127.0.0.1:5757`
without a cross-origin request, and DNS rebinding is what the `Origin` check
closes.

**A session started before Backlog is open runs with the tools absent, and
that is accepted.** The client registers an HTTP server; when nothing listens,
the client reports the server unavailable and the session continues without
its tools. The skills that call them are written for that already — the
pasted plan item "is the whole input for now" — and opening Backlog is the
whole of the repair. The listener runs as long as the process does, and closing the main
window hides it to the tray rather than ending the process (local ADR 0043 §5).

**Amended 2026-11-11 by local ADR 0058 §3 and §4, built by 2026-11-12.** The one
bearer token is gone. Each registration holds a grant of its own, and a token broker on
a named pipe mints it a 15-minute JWT with scopes. The listener keeps the `Origin` check
and then requires each tool group's scope under fallback-deny. `mcpServer.token` has
left `settings.json`, and every call is audited. A registration's `Authorization`
header carries that short-lived token, which the `headersHelper` asks the broker for.

**The audit log is built (2026-11-11, plan `zero-trust-auth` entry 5).** Both hosts write
one record per `tools/call` from the call filter `AddBacklogMcpServer` installs first:
time, caller, tool, target id, outcome and correlation id. The caller is the grant, by its
name and id, for a grant token; `shared token` for the `BACKLOG_MCP_TOKEN` escape hatch, and
`web harness, no token` in the harness. The records live in
`mcp-audit.db` in the installation's own app-data folder, never in `backlog.db`, and are
kept 30 days. The MCP server's Settings page shows the latest 200 on its **Activity** card.
A request the listener turns away before any tool is named — a foreign `Origin`, a missing
or wrong token — is a warning in the app's log, not an audit record; only the bearer lockout below is audited.

**The bearer limit is built (2026-11-11, plan `zero-trust-auth` entry 6).** The
**Bearer token** card had a **Rotate** that replaced `mcpServer.token`; on 2026-11-12
(entry 10) the **Agents** card took that card's place (ADR 0058 §3), and Rotate went
with the shared token. Ten failed bearer
attempts within 60 seconds lock the listener out: every bearer request answers 429 with
`Retry-After` for 60 seconds, the right token included. The trip writes one audit record,
caller `no valid token`, tool `bearer lockout`, outcome Refused. The limit is one for the
whole listener: every caller is on loopback, so no address tells a guesser from an agent.
A forged JWT always counts. A static bearer counts only while the escape hatch below is
on: otherwise there is no static secret to guess, and the sessions still sending the
retired token must not lock the person out.

**The token broker and grants are built (2026-11-11, plan `zero-trust-auth` entry 7),
beside the shared token.** The desktop app keeps grants in `mcp-grants.json` in its app-data folder, each with a
`dpapi:`-sealed secret (local ADR 0030). `McpTokenBroker` serves the named pipe
`backlog-mcp-broker-<user>` (`backlog-debug-…` for a Debug build), whose one access rule
is the person's SID, and also refuses a client whose SID differs. It answers a grant id
with a 15-minute HS256 JWT signed by a key held in memory. The listener accepts that token,
and refuses an expired one, one from another key, and one
whose `ver` is below the stored grant's version or whose grant is revoked.
`tools/mcp/backlog-mcp-headers.mjs --grant <id>` asks the pipe for the header. The
**Agents** card creates grants (entry 10). The web harness composes neither and keeps
no auth beyond the `Origin` check, because it is not the installed app (ADR 0058 §9).

**Scopes are enforced (2026-11-12, plan `zero-trust-auth` entry 8).** Every served tool
requires one scope of ADR 0058 §4 (`McpToolScopes`), and each scope is a named policy,
`mcp:<scope>`. A tool or route that names no scope meets `mcp:fallback-deny`, which admits
nobody. The listener puts a principal on every request it admits. A grant token brings its
own, and the escape hatch's token holds every grantable scope. The guard then asks the
route's policy: the logs route needs `telemetry:write`, `/telemetry` `runs:write`, the wait
route `sessions:dispatch`, and the hook script `notify:ask`. A refusal answers 403 with
`insufficient_scope`. The call filter, after the feature gates and before the argument
check, asks the tool's policy, so a switched-off tool stays unknown whatever the caller holds.
The tool list is not filtered by scope. No grant holds `devbook:decide`, and no token or
policy carries it. The harness puts a caller holding every grantable scope on its requests.

**The shared token is retired (2026-11-12, plan `zero-trust-auth`, ADR 0058 Phase 1).**
`settings.json` holds no MCP token, and the listener accepts no static one: the shared,
question-hook and telemetry tokens are read once only so the migration below can find
what still carries them. On every start `McpTokenRetirement` does three things:

- **Creates the app's own grants** while `mcpServer.grants` is unrecorded: **Backlog
  delivery** (the Delivery flow preset plus `devbook:write` and `ui:open`), **Question
  hook** (`notify:ask`), **Telemetry** (`telemetry:write`) and **Manager**
  (`sessions:dispatch`, `work:read` and `work:write`). It records their ids, which are
  labels and not secrets, as `mcpServer.grants.delivery`, `questionHook`, `telemetry` and
  `manager`. An install recorded before Manager existed gets it once. A revoked one is
  never recreated.
- **Rewrites what carries a retired token,** and only where the bearer is exactly that
  token. The `backlog` server in `~/.claude.json`, at user and project scope, gets a
  `headersHelper` running the installed helper with `--grant` for Backlog delivery. A
  telemetry header in `~/.claude/settings.json` becomes an `otelHeadersHelper` for the
  Telemetry grant (local ADR 0024 §5).
- **Drops the retired tokens** from `settings.json`. A file it cannot parse or write keeps
  them for the next start.

The app installs the headers helper to `<app data>\hooks\backlog-mcp-headers.mjs` on every
start, beside `ask-backlog.mjs`. Without `--grant` the helper uses `BACKLOG_MCP_TOKEN` when
set, else the `mcpServer.grants.delivery` grant, so this repository's `.mcp.json` names no
machine-specific id. The question hook takes its grant the same way (local ADR 0041 §4).

**The escape hatch is a hand-edited debug setting.** The listener accepts the app
process's `BACKLOG_MCP_TOKEN` only when `settings.json` has
`"mcpServer": { "acceptEnvironmentToken": true }`, which the app never writes. Its caller
holds every grantable scope except `telemetry:write` and `agents:grant`, and is audited as
`shared token`. The Dev PC catalog's
`${BACKLOG_MCP_TOKEN}` placeholder resolves only then; otherwise the row reports it
unresolved.

**Settled for `backlog-tools` (2026-11-24):** its `hooks/telemetry-forwarder.mjs` and
`skills/dispatch-sessions/assets/wait-logic.mjs` call through `hooks/backlog-grant.mjs`,
under the Telemetry and Manager grants. **Still open:** the external
`delivery-surface-backlog` plugin's `backlog-client.mjs` reads `mcpServer.token` and finds
none, so it calls with no token, under local ADR 0059's Unauthenticated row.

### 2. The host code: a framework reference in `Backlog.Desktop` only, started the way `TaskSyncWorker` is

- `<FrameworkReference Include="Microsoft.AspNetCore.App" />` goes into
  **`Backlog.Desktop.csproj` and nowhere else** — never `Backlog.Desktop.UI`,
  never a module, an infrastructure project or `ServiceDefaults`, because every
  one of those is on a path the mobile head compiles. The Kestrel listener, the
  MCP server registration and the tool classes live in `Backlog.Desktop`.
- The listener is **started after `Build()`** exactly as `TaskSyncWorker` is: a
  singleton resolved once in `MauiProgram.cs`, whose constructor binds the
  port and whose `Dispose` releases it. Not an `IHostedService`, for the reason
  `TaskSyncWorker` records — the MAUI head has nothing to start one.
- The **web harness maps the same endpoint with `MapMcp()`** on the Kestrel
  pipeline it already has, beside `MapRazorComponents`, rather than opening a
  second listener. That is what makes the server reachable under Aspire, where
  QA drives it, and what keeps the tools one implementation with two hosts —
  the same arrangement the sync loops have.
- The MCP host **resolves the MAUI container's instances** — `ITaskItems`,
  `IDevbookAnnotationStore`, `IRepositoryDirectory`, `IAppFeatureSettings` —
  and **never composes a second `ITaskItems` or opens a second SQLite
  connection.** A second composition would be a second `Changed` graph the
  panes do not listen to and a second connection the sync loops do not know,
  which is the file-syncing failure local ADR 0005 exists to rule out, inside
  one machine.

### 3. The server id is `backlog` in every registration

The server is registered under the name **`backlog`** wherever it is
registered — a project-scope `.mcp.json` and the user-scope Claude CLI
registration alike — so its tools are `mcp__backlog__*` in every host and a
skill can name one without knowing which registration is in force.
`DevToolService` is why the name has to be one: it finds a Claude registration
by name (`GetClaudeMcpServerAsync(cli, name, …)`), leaves a same-named
registration in another scope alone, and removes-and-re-adds by name when the
command drifts. One name is what lets one Tools-pane row say what state the
server is in on every host.

### 4. Scope is a `repository` argument, never the working directory

Every tool whose answer depends on a repository takes a **`repository`
argument in `owner/name` form**, read from the git remote by the calling
skill. The server maps it to the repository alias through
`IRepositoryDirectory.Resolve`, which already matches a name containing `/`
against `TasksRepositoryRef.Id` case-insensitively, and answers with the
alias's data — the `repo:` token on tasks, the `RepositoryAlias` on remarks.
An `owner/name` the directory does not know is a plain "not registered"
answer, not a registration: the server never calls `Register`, because a
session mentioning a repository is not a plan introducing one.

The server **never infers scope from a working directory.** It runs in the
desktop process, whose working directory is the app's, not the session's;
Streamable HTTP carries no directory; and several worktrees of one clone — the
normal state of this repository — share one `owner/name` while having as many
directories. The remote is the one identity every worktree agrees on, and the
skill is where the remote is.

### 5. A status change is a rewrite of the status token

The `transition` tool **rewrites the `!status` sigil in the entry text with
`EntryTextParser.WithStatus` and saves through `ITaskItems.SaveFromTextAsync`**
— the path the Tasks pane's own status selector takes. **No `SetStatus` use
case is added to `ITaskItems`**: local ADR 0002 put the whole use-case surface
behind one text grammar, and a second write path would be a second place where
"done" is decided, one that skips the recurrence spawn `UpdateAsync` performs
after a save reaches `Done`.

**The lifecycle in `TaskItem` keeps refusing jumps.** `AllowedTransitions` is
the graph; the tool asks `TaskItem.IsTransitionAllowed(current, target)`
before it rewrites anything and, on a refusal, answers with
`EntryStatusFlow.NextFrom(current)` so the session can say what would have been legal.
The save path itself applies status through `TaskItem.SetStatus`, which does
not walk the graph — because a person's typed `!done` is an edit, and that
stays true. The predicate is the module's; the tool consults it rather than
carrying a copy of the graph.

The moves a session makes are the two the lifecycle draws for work:
**starting work moves Ready → In progress**, and **opening the pull request
moves In progress → Done.** The pull request is the moment because it is the
one event in a delivery flow that is both observable and past the Personal
Validation gate; a commit or a push is neither. **An item whose session never
opens a pull request stays In progress** — parked, blocked, or abandoned looks
the same from the outside, and the person closes it, exactly as
`flow.md#task-lifecycle` gives `Done` to a completion and nothing else.

### 6. Two annotation kinds, one direction each

- **Backlog's private reading note is the inbox.** `DevbookAnnotation`, behind
  `IDevbookAnnotationStore`, is what a session reads over MCP: `List(alias,
  chapterPath)` and `Find(id)` serve it, drafts (`IsDraft`) and tombstones
  (`!IsLive`) excluded. It stays private on local ADR 0011's terms: the
  person's data, in Backlog's store, replicated between their desktops.
- **The answer is a devbook `annotation` fence, written by the session.** The
  session puts its reply into the chapter as a fence — beside the passage the
  remark's `BlockIndex` names, with that passage's own text as `quote`, and the
  remark's wording in the body — through the devbook convention's own
  `annotations.mjs`, in the session's checkout, independent of Backlog. The
  passage and the quote are one value, not two: `add` takes `--after` to find
  the block and renders it as the fence's `quote`, and its CLI offers no way to
  set them apart. Then it **resolves the private note over MCP**
  (`SetResolved(id, true)`), which is what tells the person, on every desktop,
  that the remark was answered and where.
- **The MCP server never writes a fence.** The fence is a repository artefact
  the devbook plugin governs — its rule names one writer, and the app is not
  it; a chapter read from a branch snapshot has no file to write into (local
  ADR 0008); and a second writer with its own regular expression is precisely
  what the rule forbids. Nothing promotes a `DevbookAnnotation` into a fence by
  Backlog's hand; a session does that, in its own commit, under the rule's own
  terms ("say so, offer the commit, never push").

**Amended 2026-11-02, plan entry 6 of `branch-true-devbook`.** The private note and
the fence are still two things, with one bridge in one direction:

- **`devbook_post_note` writes a remark, never a fence.** It is one of the three
  note operations of devbook's `devbook.decision@1` (local ADR 0044 §6), and the
  note it posts is a `DevbookAnnotation` with a `kind`.
- **Open fences are imported once into remarks.** Each open `annotation` fence on
  a repository's default branch becomes a remark of its kind, per local ADR 0011's
  amendment of this date. No remark is ever turned into a fence.
- **`list_annotations` lists one branch's remarks**: those of the branch the
  repository is configured to read, the default branch being the null one.

### 7. Exposure follows feature flags, one check per tool group

Tools are exposed in **groups, each behind one `IAppFeatureSettings` check** —
the task tools behind `TasksFeatures.Tasks`, the annotation tools behind
`DevbookFeatures.RepositoryDevbook` — and a group whose feature is off is
**absent from `tools/list`**, not present and refusing, which is what
`08-crosscutting-concepts.md#feature-enablement` asks of every switchable
capability ("its entry points are absent rather than present-but-inert").

**The listener itself has no flag: it is always on while the desktop app
runs.** It starts when `McpServerWorker` is constructed and rebinds only when
the configured port moves. The groups are the switchable part, so a person who
turns an area off still removes that area's tools from every session. The
server's own `mcp-server` flag was dropped on 2026-09-30. It had kept the
listener off until someone switched it on in Settings, and the server is part
of the product rather than an opt-in.

**One group has no flag either: `open_window`** (local ADR 0043 §7). It adds no
area to switch off, so its group names no key and is always listed; the surface it
opens is gated instead, since the catalog it reads leaves out a surface whose own
flag is off.

**The decision group shares the devbook key** (local ADR 0044 §6, 2026-10-30).
`DecisionTools.Group` holds `devbook_get_state`, `devbook_set_state`,
`devbook_approve` and `devbook_accept` behind `DevbookFeatures.RepositoryDevbook`.
It is a group of its own because it is another port and another contract, and it
shares the key because switching the devbook off switches off the records whose
state it sets. A caller of devbook's `devbook.decision@1` binds a server only when
it lists all seven `devbook_*` operations. These four bind nothing until the three
note operations land beside them.

*Amended 2026-11-02, plan entry 6.* `DecisionTools.Group` now holds all seven
operations: `devbook_list_notes`, `devbook_post_note` and `devbook_resolve_note`
joined the four, behind the same key. The group binds, so a devbook skill finds
Backlog as its host.

*Amended 2026-11-11 by local ADR 0058 §7.* `devbook_approve` and `devbook_accept`
left the group: the person approves and accepts in the app. The group holds five
operations, and `devbook_set_state` sets `draft` alone, so a devbook skill finds
Backlog's read and note half only.

## Consequences

Positive:

- **The feedback loop the skills are waiting for has a host.** Reading a
  plan's other items, moving an item's status, and reading and resolving
  remarks are tool calls into the process that owns the data — no second
  writer, no file format, no sync race.
- **One implementation, two hosts.** The harness maps the same tools, so QA
  drives them under Aspire and a change to a tool is tested where every other
  desktop behaviour is.
- **Nothing new to parse.** A status change is entry text through the same
  save the pane uses; the lifecycle's refusals come from the module's own
  predicate.
- **The private note and the public fence stay two things.** Backlog keeps
  the inbox; the repository keeps the record; the plugin keeps its one writer.
- **The mobile head is untouched.** The framework reference cannot reach it.
- **Hook telemetry has a door beside the tools.** The same listener serves
  `POST /telemetry`, behind the same `Origin` check and token, so the
  `backlog-tools` plugin's hook forwarder reports a session's tool calls and
  token usage to the run it is driving without a second port or credential
  (`.devbook/domain/sessions/domain.md#delivery-run-telemetry`).

Negative, and accepted:

- **No Backlog, no tools.** A session opened before the app runs without
  them and has to be told to open Backlog. Accepted
  over a stdio host that would have had to become a second writer.
- **Claude Desktop is not a registration target.** Its configuration file
  accepts stdio servers only (`DevToolClaudeDesktopServer`: "there is no
  transport to read"), so the Tools pane's Claude Desktop half has nothing to
  write for this server.
- **A fixed default port can collide.** 5757 is configurable for that reason;
  a collision at start is reported on the row, not retried on another port,
  because every registration names the port.
- **Bearer over loopback is as strong as the user account is.** Any process
  running as that user can ask the token broker for a grant's token; the guard
  is not a defence against such a process, and does not claim to be.
- **Resolution is a two-step the session performs.** Write the fence, then
  resolve over MCP; a session that does one and not the other leaves a remark
  answered in the chapter and open in Backlog, or the reverse. The order
  chosen — fence first, resolve second — makes the recoverable case the one
  that happens.
- **Status moves are coarse.** The server offers two moves for work and the
  person makes every other one; an item a session abandons is a person's
  cleanup.

## Deviations

Where the code stands against each decision, kept current as the
`backlog-mcp-server` plan's implementation items land rather than frozen at the
day this record was accepted. A row marked **Built** is one the plan has closed.

| Decision | Where the code is today |
|---|---|
| 1 — in-process HTTP host | **Built.** `McpServerWorker` holds the loopback listener, `McpLoopbackGuard` enforces the absent-or-loopback `Origin` and the bearer token, and `WorkspaceSettingsStore` carries `McpServerPort` (default 5757) and the app's grant ids; since 2026-11-12 it keeps no token. A port collision is reported on the row and never retried elsewhere, as this decision requires. |
| 2 — host code placement | **Built.** `Backlog.Desktop.csproj` carries the `Microsoft.AspNetCore.App` framework reference and nothing else does; `ModelContextProtocol.AspNetCore` is referenced by the two hosts alone, and since 2026-11-18 by the sync service for its own remote `/mcp` (ADR 0058 §8), which registers none of these tools. `AddBacklogMcpServer` in `Backlog.Desktop.UI` is the one registration both hosts call, and each adds its own transport — so the tools stay one implementation with two hosts. |
| 3 — `backlog` server id | **Built.** `.mcp.json` at the repository root declares the project-scope registration, its bearer token supplied by the `headersHelper` `tools/mcp/backlog-mcp-headers.mjs` — `BACKLOG_MCP_TOKEN`, else a broker token for the `mcpServer.grants.delivery` grant the app's `settings.json` names, fetched again by Claude Code after a 401 — rather than a static `${BACKLOG_MCP_TOKEN}` header, which left every session whose environment lacked the variable unauthorized. The Dev PC catalog carries a `backlog` row that `DevToolService` applies as `claude mcp add --transport http --scope user backlog <url> --header "Authorization: Bearer <token>"`. `DevToolMcpMechanism` gained `Http` beside `DotNetTool`, `Command` and `Manual`. The catalog holds `${BACKLOG_MCP_PORT}`/`${BACKLOG_MCP_TOKEN}` placeholders rather than literals — it is committed and resolves out of a synced folder — and the host expands them at apply time, from a closed vocabulary that never reads the environment. Since 2026-11-12 `${BACKLOG_MCP_TOKEN}` resolves only under the escape hatch of decision 1, and the app's start rewrites a registration that still carries the retired token to `headersHelper --grant`. |
| 4 — `repository` argument | **Built.** `IRepositoryDirectory.Resolve` does the mapping and `RepositoryScope.Resolve` is what every repository-scoped tool calls before it reads or writes, so an unregistered `owner/name` is a refusal rather than an empty answer. `run-plan-item` step 2 now reads `repository` off the git remote and carries it on every connector call — the half this row recorded as missing. The delivery surface's eight tools are the documented exception and take a **`worktree`** instead: a run belongs to a checkout rather than to a repository, two worktrees of one clone hold two independent runs, and `start_run` reattaches per skill *within* a worktree. That is the same rule, not a departure from it — the caller still names the scope and the server still infers nothing. The devbook tools carry a second exception: they also take `#brain`, the Brain (local ADR 0027), matched before `RepositoryScope.Resolve` asks the directory. The caller still names the scope; `#brain` cannot be an `owner/name`, so it shadows no repository, and an empty argument is still refused rather than read as the Brain. |
| 5 — status is a token | `EntryTextParser.WithStatus`, `SaveFromTextAsync` and `TaskItem.IsTransitionAllowed` all exist, and `EntryStatusFlow.NextFrom` lists the legal next statuses. `TaskItem.ChangeStatus`, the throwing form, has no caller in `src/`; the tool uses the predicate, not this method. Nothing today refuses a jump on the save path, so the refusal is the tool's to make. |
| 6 — two annotation kinds | `IDevbookAnnotationStore` has `List`, `Find` and `SetResolved`. `annotations.mjs` is not installed in this repository: the checked-in generator under `.github/tools/knowledge-meta/` predates it, and the installed copy arrives with the devbook contract v6 adoption (`devbook-sync`), a standing follow-up. Until then a session writes the fence with the plugin's own copy of the tool. Since 2026-11-02 (plan entry 6), `devbook_post_note` writes a remark and no fence, and a repository's open fences on its default branch are imported once into remarks (local ADR 0011). `list_annotations` lists the remarks of the branch the repository is configured to read. |
| 7 — feature flags | **Built.** Six groups now, the sixth being `Surface` — the delivery engine's `delivery.surface.lifecycle@1`, eight tools over `IDeliverySurfaceLifecycle`, which had been implemented and tested since the run store landed while nothing published it: a flow resolves a surface by matching those names against its live tool list, so the capability the engine's contract binds ahead of the dashboards resolved to "no surface bound" every time. It shares `SessionFeatures.Sessions` with the `Sessions` group, which is §7 as written rather than an exception to it — the rule is one check per group, each behind its own *context's* flag, and a run recorded into the Sessions pane is that context. The listener has no flag of its own: `AppFeatures.McpServer` and its catalog entry are gone, and the settings store drops a stored `mcp-server` choice when it normalises. `McpServerWorker` no longer reads `IAppFeatureSettings`. It starts the listener when it is constructed and rebinds only when `McpServerPort` moves. `IMcpEndpointSource` lost `Enabled`, so the Tools pane's "switched off" note and the refusal to register went with it. The web harness no longer answers 404 on `/mcp` and `/telemetry`; the loopback `Origin` check stays. The `backlog` row now names a reason for silence only when `IMcpEndpointSource.Unavailable` gives one, most often a port somebody else holds. The devbook group holds two writes, `resolve_annotation` and `capture_note`. The latter creates a new Brain note through `IBrainNoteWriter` and never opens an existing file, so decision 6's "never writes a fence" holds. The Brain has no flag of its own and rides `DevbookFeatures.RepositoryDevbook`. Two groups followed: `Impediments` behind the Tasks key (local ADR 0035), and `Notifications` behind `NotificationsFeatures.Notifications` (local ADR 0039) — `notify`, `ask`, `get_answer` and `close`, over `INotifications` and `INotificationStatuses`. `ask` answers the notification id at once and the session polls `get_answer`, so no tool call waits on a person. The `Windows` group, `open_window` (local ADR 0043 §7), is the one group behind no key: `McpToolGroup.FeatureKey` is null for it, and both filters list and pass it whatever the flags say. `DecisionTools.Group` followed on 2026-10-30 (local ADR 0044 §6): four tools behind `DevbookFeatures.RepositoryDevbook`, over `IDevbookSubjectStateStore`. They refuse the Brain with `brain.no_workflow_state` and an archived repository's writes with `repository.archived`. On 2026-11-02 (plan entry 6) `devbook_list_notes`, `devbook_post_note` and `devbook_resolve_note` joined them over `IDevbookAnnotationStore`, so the group lists all seven operations and a caller of `devbook.decision@1` binds it. A note's replies are folded into the remark's body by `DevbookNoteReplies`. An open `question` note under `openspec/changes/<name>/` makes approve and accept refuse `open-question`, and post and resolve refuse an archived repository with `repository.archived`. |

## Alternatives considered

- **A stdio host shipped as a .NET tool** (`DevToolMcpMechanism.DotNetTool`
  already installs one per row) — rejected: a process per session that opens
  `backlog.db` and the annotation files beside the running app, composing a
  second `ITaskItems` and a second `SqliteConnection`, with its own `Changed`
  graph the panes never hear. It would also have to re-read the feature
  switches from disk to honour them. The one thing it offers — tools without
  Backlog open — is the thing decision 1 accepts losing.
- **The sync service as the MCP host** — rejected: local ADR 0005 keeps each
  device's SQLite canonical and the replica a copy; a tool that wrote status
  through the cloud would be writing to the copy. It would also need the
  device JWT in every session, and would make an optional cloud a
  precondition for a local feature.
- **Inferring the repository from the session's working directory** —
  rejected: the server has no working directory of the session's, and a
  worktree's directory is not a repository's name. See decision 4.
- **A `SetStatus` use case on `ITaskItems`** — rejected: a second write path
  beside the text, skipping the recurrence spawn and the stamp the save
  performs, for a change the grammar already expresses. See decision 5.
- **Moving an item to Done on push, or on the run's Summary** — rejected: a
  push precedes the Personal Validation gate in every flow, and a Summary
  fires for a parked run too. The pull request is the only observable event
  that is both past the gate and a delivery.
- **The MCP server writing the `annotation` fence** — rejected: the devbook
  rule names one writer and the app is not it; a snapshot-read chapter has no
  file; and a Backlog-written fence would be a repository change made from a
  process that has no branch, no commit and no reviewer.
- **An unauthenticated loopback endpoint** — rejected: any page in any browser
  on the machine can send a cross-origin request to `127.0.0.1:5757`, and DNS
  rebinding lets it read the answer. The `Origin` check closes the browser;
  the token closes everything that is not the registered client.
- **One feature flag for all tools** — rejected: the task tools and the
  annotation tools belong to two switchable areas (`backlog`,
  `repository-devbook`) that a person turns on separately, and a tool for an
  area that is off would be a surface for a capability that has none.

## History

| Date | Change | Why |
| --- | --- | --- |
| 2026-11-24 | §1: the `BACKLOG_MCP_TOKEN` escape hatch no longer holds `telemetry:write` or `agents:grant`. The `backlog-tools` telemetry forwarder and dispatch-sessions call under the Telemetry and Manager grants, and the grant list names Manager. | Plan `zero-trust-auth` final check, PR #1971 (local ADR 0058 §3). |
| 2026-11-19 | Context, §5 and Deviations row 5 name `EntryStatusFlow.NextFrom` for the legal next statuses. `TaskItem.NextStatusesFrom`, which only tests used, was deleted in PR #1911. The decision is unchanged. | Plan `codebase-pruning` step 3 deleted the member, and step 17 brought this record level with the code. |
| 2026-11-18 | Built: the MCP listener outlives the main window. Closing the window hides it to the tray and the listener keeps answering; Quit, sign-out, shutdown and an MSIX update still stop it. | Plan `tray-keep-alive`, step 5 (`review-plan`), checked what landed. |
| 2026-11-12 | Retired §1's shared, question-hook and telemetry tokens and Rotate: the app creates its three grants, rewrites the registrations that carry a retired token to the headers helper, and drops the tokens. `BACKLOG_MCP_TOKEN` is accepted only under a hand-edited debug setting. | Plan `zero-trust-auth`, ADR 0058 Phase 1: no long-lived MCP secret sits in a file. |
| 2026-11-12 | Built §1's scope policies: every tool and route requires one ADR 0058 §4 scope by a named policy under fallback-deny, every admitted request carries a principal, and the audit names the grant. | Plan `zero-trust-auth` entry 8, ADR 0058 Phase 1. |
| 2026-11-11 | Built §1's token broker and grants beside the shared token: a named pipe for the person's SID alone mints 15-minute JWTs for grants in `mcp-grants.json`, and the listener refuses an expired token or one older than its grant's version. | Plan `zero-trust-auth` entry 7, ADR 0058 Phase 1. |
| 2026-11-11 | Built §1's Rotate on the **Bearer token** card and the limit on failed bearer attempts: ten within 60 seconds answer every bearer request 429 for 60 seconds, with one audit record. | Plan `zero-trust-auth` entry 6, ADR 0058 Phase 0. |
| 2026-11-11 | The decision group drops `devbook_approve` and `devbook_accept` (local ADR 0058 §7): five operations, `devbook_set_state` to `draft` alone. | Plan `zero-trust-auth`: an agent could approve its own change under the person's name. |
| 2026-11-11 | Built §1's audit log: one record per tool call, in a per-installation `mcp-audit.db`, kept 30 days and shown on the MCP server Settings page's **Activity** card. | Plan `zero-trust-auth` entry 5, ADR 0058 Phase 0. |
| 2026-11-11 | Amended §1 by local ADR 0058: the shared bearer token becomes a per-registration grant whose broker mints 15-minute scoped tokens, checked by scope policies behind the `Origin` check. Not built yet. | Plan `zero-trust-auth`: the one plaintext token never expired and opened every tool to every caller. |
| 2026-11-10 | The MCP listener now outlives the main window (local ADR 0043 §5). It stops only on Quit, sign-out, shutdown or an MSIX update. While **Keep running in the tray when closed** is on, closing the window no longer removes the tools from sessions. Not built yet. | Plan `tray-keep-alive`: closing the window was the most common reason a session ran without the `backlog` tools. |
| 2026-09-22 | Accepted: Backlog is an MCP server hosted in the running desktop app, over Streamable HTTP on loopback, written ahead of the code. | The `backlog-mcp-server` plan needed a decision to build against. |
