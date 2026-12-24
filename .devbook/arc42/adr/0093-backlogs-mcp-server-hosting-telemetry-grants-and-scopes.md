# ADR 0093: Backlog's MCP server: hosting, telemetry, grants and scopes

```meta
date: 2026-12-24
related: [".devbook/arc42/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md", ".devbook/arc42/03-context-and-scope.md#access-channels-scope", ".devbook/arc42/05-building-block-view.md#desktop-app", ".devbook/arc42/07-deployment-view.md#local-deployment-desktop", ".devbook/arc42/08-crosscutting-concepts.md#authentication-and-authorization", ".devbook/arc42/08-crosscutting-concepts.md#feature-enablement", ".devbook/arc42/09-architecture-decisions.md", ".devbook/arc42/adr/0096-entry-text-import-and-the-roadmap.md", ".devbook/arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md", ".devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/arc42/adr/0098-the-desktop-shell-stack-view-switch-and-windows.md", ".devbook/arc42/adr/0085-solution-structure-modules-use-case-files-and-contracts.md", ".devbook/arc42/adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md", ".devbook/arc42/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md", ".devbook/arc42/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md", ".devbook/arc42/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md", ".devbook/arc42/adr/guidelines/0012-observability.md", ".devbook/arc42/adr/guidelines/0009-http-api.md", ".devbook/arc42/adr/guidelines/0011-security.md", ".devbook/arc42/adr/guidelines/0016-setting-up-mcp.md", ".devbook/design/settings-pages.md", ".devbook/domain/dev-pc-management/features.md#configuration-and-tool-version-tracking", ".devbook/domain/devbook/features.md#remarks-on-a-chapter", ".devbook/domain/sessions/domain.md#claude-api-request-log", ".devbook/domain/sessions/features.md#cost-as-claude-code-reports-it", ".devbook/domain/work/domain.task.md#task"]
c4: [backlog.desktop, backlog.desktop.mcp, backlog.cloud]
c4-touches: [backlog.mobile, backlog.taskStore, backlog.desktop.work, backlog.desktop.sessions, claude, codingAgents, github]
```

Backlog serves its tools over MCP from inside the running desktop app, on loopback, and receives
Claude Code's telemetry on the same listener. Each local agent holds a grant, from which a broker
mints 15-minute tokens with scopes. A device proves itself with a key that cannot leave its
hardware, and the owner signs in with GitHub only to enrol the first device and to recover. A
remote agent reaches Backlog through OAuth 2.1 on the sync service.

## Proposed

```meta
```

**The request log stays out of the backup.** The candidate choice in
[ADR 0086, Proposed](0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md#proposed)
empties `claude_api_requests` (§9) in the backup copy. The rows would then stay on this machine,
and a restored backup would start the table empty and fill it from the next batch.

**The server ships its own skill.** It would say which tool to call for which job, in what order,
and what to avoid. It would live in `plugins/backlog-tools`, and the listener would serve the same
text as an MCP prompt and a read-only resource, so a client without the plugin can read it. A test
would hold the served text to the plugin's file. Org ADR 0016 asks for such a skill. It is not
built: the server serves no prompt and no resource.

## Status

```meta
```

Accepted, 2026-12-20, in plan `backlog-solution-refactor`, and built, except what
[Proposed](#proposed) names.

Two exceptions stand:

- **The VS Code extension has no device key yet** (§16).
- **The `delivery-surface-backlog` plugin is not ours.** Its client still reads the retired
  shared token, finds none, and calls with no token (§13).

A **local** decision. Every bare ADR number below means the local one.

## Context

```meta
```

This record merges ADR 0012 (the MCP server in the desktop app), 0024 (telemetry on its listener),
0058 (grants, device keys and the owner's sign-in), 0059 (tokenless calls) and 0069 (grants kept,
and the server's own skill).

**The data is in one running process.** The desktop app writes `backlog.db` (ADR 0086 §1), runs the
sync loops and raises the change signals the panes follow. Anything outside must join that process
or open its files beside it.

**The desktop head has no generic host.** Nothing starts a `BackgroundService` there, so a
long-running part is a singleton resolved once after `Build()`.

**The mobile head cannot take ASP.NET Core.** A `Microsoft.AspNetCore.App` reference in any project
it compiles breaks `net10.0-android`.

**Claude Code exports its cost figures and reports them nowhere else.** They leave through its
OpenTelemetry exporter, which needs an OTLP server to send to.

**One shared token once opened everything.** It sat in plaintext in `settings.json`, never expired,
and named no caller. An agent could approve its own devbook change under the person's name.

**Claude Code in the Claude desktop app skips `headersHelper`.** It sends no token, reads a `401` as
an OAuth server, and then fails every session.

Backlog has four principals, and each is proved differently:

| Principal | Who | Proven by |
| --- | --- | --- |
| The owner | The one human | GitHub sign-in, at enrolment and recovery only (§15) |
| A device | Desktop, phone | A hardware-bound key (§16) |
| A local agent | Claude Code, Copilot, the hooks | A grant, through the token broker (§10) |
| A remote agent | The Claude mobile app, claude.ai | OAuth 2.1 through the sync service (§19) |

The Windows session already authenticates the person at the desktop. The app adds a check only where
an attacker running as that user would gain something new.

## Decision

```meta
```

### 1. The server lives in the desktop process, on loopback

```meta
```

The server is a **Streamable HTTP** endpoint bound to `127.0.0.1` and `::1`, on port **5757** by
default. The port and the grant ids live in the machine-local `settings.json`. An **`Origin` check**
refuses any request with an origin other than none or loopback, which stops a web page and DNS
rebinding. Behind it, a caller needs a grant's token (§10) or the scopes opened to a call without
one (§13).

- **There is no stdio host.** It would be a process per session that opens `backlog.db` beside the
  app, as a second writer, or a proxy in front of this endpoint.
- **It runs as long as the app does.** Closing the main window hides it to the tray (ADR 0098 §8).
  Quit, sign-out, shutdown and an MSIX update stop it.
- **A session started before Backlog runs without the tools,** and that is accepted. Opening Backlog
  is the repair.
- **A port collision is reported,** never retried on another port, because every registration names
  the port.
- **Other routes share the listener and its guard:** `/telemetry` for the plugin's session hooks,
  `/v1/logs` (§8), and the session routes of ADR 0094 §4 and §11.

### 2. The host code is in the two hosts only

```meta
```

- **The `Microsoft.AspNetCore.App` framework reference** goes into `Backlog.Desktop.csproj` alone,
  never into a project the mobile head compiles.
- **`McpServerWorker` is a singleton resolved once** in `MauiProgram`. It starts the listener, and
  it rebinds only when the port moves.
- **The web harness maps the same endpoint** on the Kestrel pipeline it already has, so the tools
  are one implementation with two hosts and QA can drive them under Aspire.
- **The server resolves the app's own service instances.** It never composes a second task service
  or opens a second store, whose changes the panes and the sync loops would not see.

Both hosts reference `Backlog.Channel.Mcp`, which lists every tool set once and registers the server; where a tool group's code ships is ADR 0085 §8's.

### 3. The server id is `backlog` in every registration

```meta
```

A project's `.mcp.json` and the user-scope registration use the same name, so the tools are
`mcp__backlog__*` in every host and a skill can name one.

**Backlog writes its own user-scope registration** (ADR 0103 §9). Settings › MCP server writes
`mcpServers.backlog` into this person's Claude folder and into each herdr account folder the page
lists, with the endpoint and a `headersHelper` for the delivery grant, never a token. Without a
delivery grant it refuses, because every call would get a `401`. It finds the entry by name, replaces
it when its address or helper drifted, and leaves a project's own `backlog` alone. The Dev PC tool
list holds no `backlog` row.

### 4. Scope is a `repository` argument, never the working directory

```meta
```

Every tool whose answer depends on a repository takes `repository` as `owner/name`, which the caller
reads from the git remote. `RepositoryScope.Resolve` maps it to the repository's alias without
regard to case. An unknown one is refused and never registered. The server infers nothing: it has no
working directory of the session's, and the worktrees of one clone share a remote.

Two exceptions, and in both the caller still names the scope:

- **The delivery surface tools take `worktree`,** because a run belongs to a checkout.
- **The devbook tools also take `#brain`** (ADR 0092 §9), which can be no `owner/name`.

### 5. An agent's status change goes through the task

```meta
```

`transition` sends the module's status command, and the task moves itself along the lifecycle. The
tool holds no lifecycle check of its own. On a refusal it changes nothing and answers the status
kept, the moves that were legal and the refusing rule's id, `work.task.status-lifecycle`. The
entry's text, sub-items included, is not rewritten.

A person's own typed `!done` is an edit, saved through the text (ADR 0096), and may jump.

### 6. The private note is the inbox, and the server never writes a fence

```meta
```

A session reads and answers the person's [remarks](../../domain/devbook/features.md#remarks-on-a-chapter),
which live in Backlog's store and travel between the person's devices (ADR 0087 §8). The tools post,
answer and resolve remarks. They never write an `annotation` fence into a chapter. The fence is a
repository artefact, and the app has no branch, commit or reviewer for it.

Open fences on a repository's default branch are imported once into remarks. No remark becomes a
fence. `list_annotations` lists the remarks of the branch the repository is read from.

### 7. Tool groups follow feature flags

```meta
```

Each tool group names the feature key of its area, and a group whose feature is off is absent from
`tools/list` rather than present and refusing
([Feature Enablement](../08-crosscutting-concepts.md#feature-enablement)). The listener itself has
no flag. A group that adds no area names no key and is always listed, as `open_window` (ADR 0098 §10)
and the devbook decision tools (ADR 0089 §13) are.

### 8. Claude Code's telemetry arrives at `/v1/logs`

```meta
```

`/v1/logs` is the path OTLP/HTTP fixes for logs. The endpoint reads `application/json` and
`application/x-protobuf`, with or without `gzip`, and answers in the encoding it was sent.

| Case | Answer |
| --- | --- |
| Stored | `200` |
| A body it cannot read | `400` |
| An encoding it does not take | `415` |
| A body over 8 MiB | `413` |
| The database could not take the batch | `503` with `Retry-After`, which an exporter retries |

It takes no metrics, traces or gRPC: the events are logs. The reader is written by hand
(`ClaudeCodeOtlpLogs`), because the .NET SDK only exports. It skips a field it does not know, so a
newer exporter does not break it.

The **Claude Code** page in Settings shows the `env` block to paste. It names the logs signal's own
variables, so no other exporter moves. Its `otelHeadersHelper` fetches a token for the **Telemetry**
grant (§10), and the block sets the helper's interval to ten minutes, because the default of 29
outlives the token.

### 9. Only `claude_code.api_request` is kept, once per request

```meta
```

Every other event is dropped on arrival: prompts, tool results, hook runs and errors. A kept event
stores the session, time, model, effort, cost, token counts, duration, query source, agent, skill,
prompt id and request id. The account, organization and e-mail attributes are not stored, and
neither is anything a prompt or a tool said. Cost is whole micro-dollars, so a sum is exact.

Each event is one row of `claude_api_requests` in `backlog.db`
([Claude API request log](../../domain/sessions/domain.md#claude-api-request-log)). `request_id` is
the key and a duplicate is ignored, because an exporter repeats a batch it saw no answer to. An
event without one is dropped. Nothing replicates the table, and nothing prunes it.

### 10. A local agent holds a grant, and a broker mints its tokens

```meta
```

```mermaid
sequenceDiagram
  participant H as headersHelper
  participant B as Token broker (named pipe)
  participant L as MCP listener
  H->>B: token for grant g_9xq1
  B-->>H: 15-minute JWT with the grant's scopes
  H->>L: Bearer JWT over loopback
  L->>L: Origin check, signature, grant version, scope policy
  L-->>H: tool result, audit entry written
```

A **grant** is one registration. The app keeps grants in `mcp-grants.json`, each with a sealed
secret (ADR 0102 §7). A registration carries only the grant's id, which is a label and not a password,
so one copied to another machine grants nothing.

- **The broker is a named pipe that admits only the person's Windows SID.** The OS has authenticated
  the caller, so there is no prompt. `headersHelper` asks it at connect and after any `401`.
- **A token is a JWT** with audience `backlog-mcp-local`, the grant as subject, its scopes and 15
  minutes to live, signed with a key held in memory only.
- **Revoking takes effect at once.** A grant has a version, and the listener refuses a token minted
  under an older one. Changing scopes raises the version too.
- **No long-lived MCP secret stays in a file.** On start the app rewrites a registration that still
  carries a retired token to the headers helper, then drops that token.

The app makes its own grants on start, each once, and never makes a revoked one again:

| Grant | Holds | Used by |
| --- | --- | --- |
| Backlog delivery | The Delivery flow preset, `devbook:write`, `ui:open`, `factory:sequence` | The delivery flows; the default registration |
| Question hook | `notify:ask` | The question hook (ADR 0094 §10) |
| Telemetry | `telemetry:write` | Claude Code's exporter and the plugin's forwarder |
| Manager | `sessions:dispatch`, `work:read`, `work:write` | The dispatcher (ADR 0094 §4) |
| Herdr mods | `herdr:mods` | herdr mods, the person's own screen beside the sessions |
| Project manager · owner/name | `work:read`, `devbook:read`, and the fixed list of §11 | That repository's project manager (ADR 0094 §16) |

The person creates, edits and revokes grants on the **Agents** card of the MCP server's Settings
page, by `.devbook/design/settings-pages.md`. The Tools pane reads nothing of a
grant.

**The escape hatch is for development and CI.** The listener accepts the app process's
`BACKLOG_MCP_TOKEN` only under the hand-edited setting
`"mcpServer": { "acceptEnvironmentToken": true }`, which the app never writes. Its caller holds every
grantable scope except `telemetry:write`, `agents:grant` and `herdr:mods`.

**The local listener is no OAuth server.** That is a deliberate
difference from org ADR 0016: there is no identity provider to exchange a token with, and the pipe already proves which user calls.

### 11. Scopes decide who may call a tool that is switched on

```meta
```

Each tool and route requires one scope, checked by a named policy. One that names no scope is
refused to everybody. The table gives the shape; each module's tool set is the full list.

| Scope | Reaches | Default holder |
| --- | --- | --- |
| `work:read` | Entries, plans, goals, iterations, the Inbox, change sets, repositories | Every agent |
| `work:write` | Creating and changing entries, goals and impediments, notes, events, `propose_restore` | Coding agents |
| `work:admin` | `delete_goal`, `clear_notifications`, any bulk change | None |
| `devbook:read` | Chapters, remarks, a subject's state, sync directions, Brain reviews | Every agent |
| `devbook:write` | Posting and resolving remarks; `devbook_set_state` to `draft` | Coding agents |
| `devbook:decide` | Approve, accept, decide, decline | Never an agent (§18) |
| `runs:write` | The delivery surface, `link_*`, usage, `list_sessions`, `check_in`, schedule reports | Delivery flows |
| `factory:sequence` | The sequencer's tools (ADR 0094 §25) | The delivery grant alone |
| `notify:ask` | `notify`, `ask`, `get_answer`, `close` | Coding agents, the question hook |
| `ui:open` | `open_window` and its link tokens | Coding agents |
| `sessions:dispatch` | Session requests, answer deliveries, the wait route, the digest | The Manager grant |
| `telemetry:write` | `/v1/logs`, `/telemetry` | The Telemetry grant |
| `inbox:capture` | `capture_to_inbox`, and nothing that reads | Personal assistants, the remote connector |
| `agents:grant` | Answering other agents' requests (§12) | None |
| `herdr:mods` | Its own list, below | The Herdr mods grant |

- **The retired names still resolve.** `tasks:read`, `tasks:write` and `tasks:admin` read as `work:*`.
- **An argument may need a second scope.** A `notify` or `ask` call with images also needs
  `runs:write` (ADR 0039 §8), because an image is read off the person's disk.
- **The app's own Manager grant reaches more:** `list_needs_you`, `list_sessions`, `start_session`,
  and `answer_question` for a question a session asked about itself. A Manager-role grant that a
  person or an agent makes does not.
- **Herdr mods is the exception to one scope per tool.** It admits its own tools: the needs-you
  list, `answer_question`, `start_session`, the dispatch pause, the kill switch, resuming a
  repository and the agent limits. It also admits a fixed list of reads, `devbook_post_note` and the
  route for a note on a changed line. Only the app gives this scope.
- **A project manager's grant reaches a fixed list in place of its scopes,** and a call is refused
  unless what it reaches is its own repository's. The listener reads the repository from the grant
  store, never from the token. The grant has no `start_session`.

| A project manager's tools | What must be the repository's own |
| --- | --- |
| `list_entries`, `devbook_list_chapters`, `devbook_read_chapter`, `list_needs_you`, `list_sessions`, `list_held_gates`, `record_digest`, `list_digest` | The `repository` named |
| `find_item`, `read_item`, `comment`, `transition` | The entry, or for `find_item` the repository named |
| `get_plan_items` | Every entry of the plan |
| `answer_question` | The session that asked about itself |
| `decide_gate` | The run |
| `list_runs`, `get_run` | Every run and session of the worktree, else its clone (below) |
| `notify` | The name its title opens with, and any session it names |
| `check_in` | The repository, as kind `project-manager` |
| `list_goals` | Nothing: goals span repositories |

**Git places a worktree the records say nothing of.** With no run recorded there and no session
naming a repository, `list_runs` and `get_run` read it only when it belongs to the repository's
registered clone. That clone must record the worktree back, since anyone can write a link to it.
The call is refused while a run there names no repository, or a run or session source cannot be read.

A pop-out link (ADR 0098 §10) is minted under `ui:open`. Its cookie expires after 8 idle hours, and
the app logs each link.

### 12. An agent registers itself, and only the person allows it

```meta
```

```mermaid
stateDiagram-v2
  [*] --> Pending: helper --register
  Pending --> Active: the person allows, with Windows Hello
  Pending --> Declined: the person declines
  Active --> Active: scopes edited, applied at the next token
  Active --> Revoked: the person or its granter revokes
  Active --> Expired: a delegated grant reaches 7 days
  Declined --> [*]
  Revoked --> [*]
  Expired --> [*]
```

The person approves an agent, not a session: every session of a registration gets its tokens without
asking again.

- **`--register` makes a pending grant,** which gets no token. A name has one open request at most,
  five may be open at once, and a declined name waits a day.
- **`--request`, or the `request_access` tool, asks for more scopes** and opens the request window.
  It changes nothing. The tool needs a scope beyond `telemetry:write`, `notify:ask` and `herdr:mods`, and a
  tokenless caller never reaches it.
- **Never itself.** No pipe command and no tool changes the caller's own grant. **Allow** sits only
  in the desktop window, behind Windows Hello.
- **The phone only tells.** It shows a waiting request and cannot answer it.

**An agent the person gives `agents:grant` may answer other agents' requests,** within five rules:

- **A subset of its own scopes,** cut again at each token.
- **Never `devbook:decide`, `agents:grant`, `work:admin`, `factory:sequence` or `herdr:mods`,** so
  delegation is one level deep.
- **Never itself,** its own granter, or a grant someone else made.
- **Bounded in time.** A delegated grant ends after 7 days unless its granter renews it. Revoking
  the granter revokes every grant it made.
- **Visible.** It shows under its granter, with a quiet notification and an audit entry.

### 13. A call with no token gets the scopes the person opens to it

```meta
```

The Agents card has a built-in **Unauthenticated** row. Its scopes are what a call to the local
listener with no token gets. It starts with none, and it has no Revoke: switching every scope off
closes it.

| The request carries | The row | The listener |
| --- | --- | --- |
| No `Authorization` header | Holds scopes | Admits it as `unauthenticated` with those scopes |
| No `Authorization` header | Holds none | A bare `401` |
| An invalid, expired or outdated token | Either | `401`, so `headersHelper` mints again |
| A valid grant token | Either | That grant's scopes only, with nothing added |

- **It sees only what its scopes reach.** `tools/list` leaves out every other tool. A refused call is
  an in-band error on `/mcp` or a `403` on a route, never a `401`, so the client does not turn to
  OAuth.
- **Some scopes are never offered:** `work:admin`, `agents:grant`, `sessions:dispatch`,
  `devbook:decide`, `telemetry:write`, `ui:open`, `factory:sequence` and `herdr:mods`. The listener
  refuses them even after a hand edit of the settings.
- **The row lives in the workspace settings,** not among the grants, so the broker mints no token
  for it.
- **The sync service has no such row.** Its `/mcp` always requires a token (§19).

### 14. Every call is audited, and failed tokens lock the listener

```meta
```

- **One record per tool call:** time, caller, tool, target id, outcome and correlation id. The
  records live in `mcp-audit.db`, in the installation's own folder, for 30 days. The **Activity**
  card shows the latest 200.
- **Ten failed bearer attempts within 60 seconds lock every caller out for 60 seconds,** the right
  token included, and the lockout writes one record. Every caller is on loopback, so no address
  tells a guesser from an agent. A retired static token does not count while the escape hatch is
  off, so an old session cannot lock the person out.
- **A request refused before a tool is named** is a warning in the app's log, not an audit record.

### 15. The owner is one GitHub account, matched by its numeric user id

```meta
```

The sync service accepts one owner. It matches the account by the numeric `id` GitHub answers, which
is service configuration, because a login can be renamed and then taken by someone else. The owner
signs in at two moments only: to enrol the first device, and to recover when every device is lost,
which revokes the rest. The desktop app has no sign-in screen.

The owner id is the configured `Owner:OwnerId`, else a GUID derived from the GitHub user id, so it
is the same on every start. A deployed service without the pin refuses an enrolment with
`409 enrolment.owner_unpinned` while another owner's device is on record.

### 16. A device proves itself with a non-exportable key

```meta
```

On Windows the private key lives in the CNG Platform Crypto Provider, which keeps it in the TPM. On
Android it lives in the Android Keystore. The device signs a `private_key_jwt` assertion (RFC 7523)
and exchanges it for a 30-minute token, so a copied app folder cannot sync.

- **A device whose key store cannot open or make the key is refused,** never given a stored
  credential instead. The phone then offers **Pair again**.
- **A second device pairs by a single-use code** that a paired device mints (§17).
- **A spent assertion is recorded in the `assertionReplays` container,** so neither a restart nor a
  second revision reopens a replay. A store fault mints nothing.
- **The service's own secrets stay in Key Vault,** read with its managed identity: the token signing
  key, rotated on a plan with the previous key accepted meanwhile, and the GitHub OAuth secret.
- **An answer counts only from a device paired now.** The notification exchange rejects any other
  reply before it accepts it, and the question stays open (ADR 0039 §2).

**The VS Code extension still uses a stored credential,** in VS Code's SecretStorage. The person
deferred its key, so until then a copied secret store syncs as that device.

### 17. Windows Hello confirms what is hard to undo

```meta
```

The desktop app asks for Windows Hello before it:

- runs a `work:admin` tool, which waits for the prompt;
- mints a pairing code, revokes a device or refuses a pairing;
- allows an agent's grant, or switches `agents:grant` on;
- opens a scope on the Unauthenticated row (§13);
- raises a repository's autonomy level (ADR 0094 §24).

A cancelled or unavailable prompt changes nothing.

- **One confirmation holds for 5 minutes for two acts:** minting a pairing code and revoking a
  device. Every other prompt asks every time, because a remembered answer is one a script could use.
- **A Refuse is answered at the desktop that showed the pairing code.** Its prompt expires after 2
  minutes. Unconfirmed, the device stays paired and a warning asks the person to refuse it again.
- **A move to Done asks for nothing.** A flow makes it routinely, and it can be undone.
- **A release build opens no WebView2 debugging port,** so no script clicks through a prompt.

### 18. Devbook decisions are the person's

```meta
```

Approving and accepting a devbook change, and marking a subject decided or declined, are human
actions (ADR 0089 §13). The tools for approve and accept are not served, the devbook view has the
buttons, and `devbook_set_state` takes `draft` alone. Any other decision write over MCP is stamped
**agent via MCP**, never with the person's name.

Answering an agent's question is the person's too. The one agent that may answer is a repository's
project manager, for its own sessions (ADR 0094 §17), and never a devbook decision.

### 19. A remote agent comes through OAuth 2.1 on the sync service

```meta
```

The claude.ai connector, which the Claude mobile app uses, reaches a small authorization server and
a `/mcp` resource server on the sync service.

- **The owner signs in through GitHub** (§15), and tokens are issued for that one subject, with PKCE.
- **One client is registered,** `claude-connector`. There is no dynamic registration and no client
  metadata document.
- **The resource server follows the MCP authorization specification.** It publishes RFC 9728
  metadata, accepts only tokens for its own audience and the current client generation, and passes no
  token on.
- **It serves `capture_to_inbox` alone,** under `inbox:capture`. The capture lands on the replica
  (ADR 0087 §7), never on the desktop. Read scopes may follow; `work:admin` and `devbook:decide`
  never do.
- **Its errors take OAuth's shape** (RFC 6749), an exception to guideline ADR 0009's Problem Details
  for those routes alone.

The person can revoke the connector from Settings.

### 20. The Aspire web harness keeps no auth

```meta
```

The harness is not the installed app. It keeps the `Origin` check and no grant, broker, step-up or
Unauthenticated row. The scope policies still run, against a caller that holds every grantable
scope.

## Why

```meta
```

- **One process owns the data,** so a tool call makes no second writer and needs no sync.
- **Guideline ADR 0011 applies to the MCP surface too:** named policies, refusal by default,
  short-lived tokens and an audit of every call.
- **A grant buys scoping, revocation and an audit trail.** It does not stop a process that runs as
  the person, and it does not claim to.
- **The app never downgrades a bad token.** The client must see the `401` to mint a new one.

## Rejected

```meta
```

- **A stdio host.** It would compose a second store beside the app's and honour no live flag.
- **The sync service as the local MCP host.** The replica is a copy, and an optional cloud would
  become a precondition for a local feature.
- **Opening the desktop listener to the network.** Every local tool would be one mistake from the
  internet.
- **Inferring the repository from a working directory.** The server has none of the session's.
- **A status use case beside the text.** It is a second write path that skips the recurrence.
- **The server writing an `annotation` fence.** It would change a repository from a process with no
  commit and no reviewer.
- **One flag for all tools.** The areas are switched on separately.
- **A second port for telemetry, or a collector in front of the app.** Both add a part to run for
  one kind of event from the same caller.
- **Reading cost from the transcripts.** They carry tokens, not Claude Code's price.
- **Keeping every telemetry event.** The store would hold what a session said.
- **One shared token, rotated.** It still gives every caller every tool and names no caller.
- **OAuth 2.1 with client metadata documents and token exchange on the local listener**
  (§10). It needs an
  identity provider that Backlog does not have, and proves only what the pipe already proves. An
  OAuth server on loopback would also put refresh tokens on disk.
- **Opening tools to tokenless calls one by one, or all at once.** The first is a second
  authorization model, and the second is the shared token without the token.
- **Microsoft Entra ID as the owner's identity provider.** The owner chose GitHub, which every
  repository already uses.
- **Matching the owner by login name.** It can be taken by someone else.
- **Dynamic client registration for the connector.** Any client could register against a service with
  one owner.
- **A sign-in to the desktop app.** The Windows session already authenticates the person.
- **An agent's approval of a devbook decision behind Windows Hello.** No MCP path approves at all.

## Consequences

```meta
```

- **No Backlog, no tools.** Telemetry sent while the app is closed is lost too.
- **Claude Desktop's own configuration cannot register the server,** because its file takes stdio
  servers only.
- **Malware running as the person can ask the pipe for a token.** It gains a 15-minute, scoped,
  audited one, and finds no secret on disk.
- **Such a process can also answer the person's questions** under the Herdr mods grant, whose id sits
  in `settings.json`. The audit names the grant.
- **A prompt-injected agent can still make a bad write** within its scopes. Windows Hello and the
  scopes keep it small, and no agent approves its own change.
- **Any process on the machine can use the scopes opened to tokenless calls,** another Windows
  user's included, because loopback admits every local user. The audit names it only as
  `unauthenticated`.
- **The request log grows by about 1.93 MiB a day** and travels into the backup, until Proposed is
  decided.
- **There is one user.** There are no roles and no sharing.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-24 | §11: git places a worktree with no run recorded and no session naming a repository, for `list_runs` and `get_run`. | [PR #2918](https://github.com/JSdotNet/Backlog/pull/2918): a herdr worktree lies outside the registered clone, so a project manager was refused its own quiet worktrees. |
| 2026-12-23 | A person accepted that the local listener keeps grants rather than becoming an OAuth 2.1 server (§10), and, with ADR 0103, that Backlog writes its own registration (§3). Proposed keeps the request log and the server's skill. | The person, on [PR #2806](https://github.com/JSdotNet/Backlog/pull/2806): there is no identity provider to exchange a token with, and the pipe already proves which user calls. |
| 2026-12-23 | Status no longer takes over as built that the local listener keeps grants over OAuth. Proposed names it, and §10 marks it. No decision changes. | Plan `backlog-solution-refactor`, entry `adr-0085-status-current`: ADR 0069 was still proposed when this record merged it. Being built is not being accepted. |
| 2026-12-23 | Carried from ADRs 0012 and 0058 as amended on `main` (`8586805df`, PR #2787, landed by `2ea88ff9e`). §3: Backlog writes its user-scope `backlog` registration from Settings › MCP server, as a `headersHelper` entry in each Claude folder, and refuses without a delivery grant. The Dev PC tool list holds no `backlog` row, and its `${BACKLOG_MCP_*}` placeholders are gone. §10: a registration copied to another machine grants nothing, and the Tools pane reads nothing of a grant. ADR 0103, which decides §3's part, is still proposed, so §3 is marked proposed. | Plan `dev-pcs-app`, entry `cut-ties` (ADR 0103 §9): Dev PCs must run without Backlog. |
| 2026-12-22 | §2: both hosts reference the channel project `Backlog.Channel.Mcp`, which holds the one tool list, rather than `Backlog.Desktop.UI` (ADR 0085 §8). | Plan `backlog-solution-refactor`, entry `r18a-adr-0085-amend`: the shell stops referencing every module. |
| 2026-12-20 | §5: `transition` moves the task through its own status change, and a refusal carries the rule's id. It no longer rewrites the status token or asks the lifecycle graph itself. | Plan step `r5-status-through-aggregate`: the tool, not the task, applied the lifecycle rule. |
| 2026-12-20 | The project manager's list names `devbook_list_chapters` and `devbook_read_chapter`; the old names still answer as aliases (ADR 0085 §4). | The tools were renamed for the devbook. |
| 2026-12-20 | One record for the MCP server, merging ADRs 0012, 0024, 0058, 0059 and 0069. | Plan `backlog-solution-refactor`. |
| 2026-12-19 | Each repository's project manager has a grant of its own, bound to that repository. | It called under the Manager grant, which reaches every repository. |
| 2026-12-04 | `factory:sequence` joins the delivery grant. | The sequencer's tools record a person's answer. |
| 2026-12-03 | The `herdr:mods` scope and its grant. | herdr mods read and answer through the listener. |
| 2026-11-27 | A device without a working key store is refused. | The fallback quietly brought back the stored credential. |
| 2026-11-25 | Proposed: grants stay, and the server ships its own skill (was ADR 0069). | The difference from org ADR 0016 (then 0011) had no local decision. |
| 2026-11-24 | Tokenless calls get the scopes the person opens (was ADR 0059). | No session in the Claude desktop app could reach Backlog. |
| 2026-11-18 | Device keys, the remote connector and Windows Hello are built. | Plan `zero-trust-auth`. |
| 2026-11-11 | Grants, device keys and the owner's GitHub sign-in replace the shared token (was ADR 0058). | One plaintext token opened every tool to every caller. |
| 2026-10-08 | Claude Code's telemetry arrives on the listener (was ADR 0024). | A run's cost is Claude Code's own figure. |
| 2026-09-30 | The listener loses its feature flag. | The server is part of the product. |
| 2026-09-22 | Backlog is an MCP server inside the desktop app (was ADR 0012). | A session had nothing to ask Backlog with. |
