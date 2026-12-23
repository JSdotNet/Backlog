# ADR 0058: Agents and devices authenticate by grant and key, the owner by GitHub sign-in

```meta
date: 2026-12-21
related: [".devbook/arc42/08-crosscutting-concepts.md#authentication-and-authorization", ".devbook/arc42/adr/guidelines/0012-authentication-external-identity-providers.md", ".devbook/arc42/adr/guidelines/0013-authorization-zero-trust.md", ".devbook/arc42/adr/guidelines/0017-http-error-contract-and-problem-details.md", ".devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md", ".devbook/arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md", ".devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md", ".devbook/arc42/adr/0024-claude-code-telemetry-arrives-on-the-mcp-listener.md", ".devbook/arc42/adr/0030-stored-credentials-go-through-the-os-protected-envelope.md", ".devbook/arc42/adr/0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md", ".devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/arc42/adr/0041-agent-questions-reach-backlog-by-presence-and-come-back-through-the-hook-or-the-manager.md", ".devbook/arc42/adr/0043-a-surface-can-open-in-its-own-window.md", ".devbook/arc42/adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md", ".devbook/arc42/adr/0080-an-orchestrator-and-one-project-manager-per-repository-run-the-agents-inside-backlogs-limits.md", ".devbook/design/settings-pages.md"]
c4: [backlog.desktop, backlog.cloud]
c4-touches: [backlog.mobile, github, claude]
```

Backlog has one owner, and the owner never signs in to the local app: the Windows
session is the person's identity there. The owner signs in with GitHub only to enrol
the first device and to recover. Each device proves itself with a key that cannot
leave its hardware. Each agent gets a grant of its own, from which a token broker
mints 15-minute tokens with scopes. Windows Hello confirms the few actions that are
hard to undo, and approving or accepting a devbook decision stays a human action.

## Status

```meta
```

Accepted, 2026-11-11, when PR #1753 merged into `plan/zero-trust-auth`. The flow-spec
run `run-mwbv7gaz-4uj5ip` drafted it as entry 1 (`write-auth-adr`) of that plan.
**Built:** every phase, 0 to 3, went through flow-code, and the plan merged to main
as PR #1878 on 2026-11-19. PR #1971 closed the final check's gaps on 2026-11-24.
§8's remote endpoint runs on the deployed sync service. Local ADR 0059 amends §3,
§4 and §6.

A **local** decision, numbered in the local sequence. Every bare ADR number below
means the local one; an inherited one is named "guideline".

It records the target shape of the zero-trust authorization proposal (revised
2026-11-09) and the answers the owner gave to its three open questions. It applies
guideline ADR 0013 to the MCP surface, and amends four records, each by a dated
note in the section that changes:

- ADR 0012 §1: the one bearer token becomes a grant's short-lived token (§3).
- ADR 0030 §6: the MCP token exception is retired (§3).
- ADR 0043 §7: a link token is minted under the `ui:open` scope (§4).
- ADR 0044 §6: who may decide a devbook subject (§7).

## Context

```meta
```

**The sync service is already close to zero trust.** Every request is bearer-only.
The service validates a 30-minute device JWT's issuer, audience, lifetime and
algorithm. A fallback-deny policy and an owner-scope filter guard every endpoint.
Two gaps remain. Registering an owner is anonymous, so anyone can create one on
the owner's Azure bill. A device proves itself with a stored secret, so a copied
`%LOCALAPPDATA%\Backlog` folder passes as the device.

**Behind the loopback edge, every MCP caller looks the same.** ADR 0012 §1 guards
the listener with an `Origin` check and one bearer token. That token sits in
plaintext in `settings.json`, the one exception ADR 0030 §6 allows. It never
expires and opens every tool. The telemetry exporter (ADR 0024) and the
`ask-backlog` question hook (ADR 0041) hold the same token, so each can also call a
write tool.

**Four changes since then made that token worth more:**

- The listener is always on: ADR 0012 §7 removed its feature flag, so switching it
  off is no longer a mitigation.
- Agents can approve and accept a devbook change (ADR 0044 §6). The host stamps
  each decision with the person's local author name, so an agent can sign off its
  own proposal and the record says the person did.
- Any token holder can mint a pop-out link (ADR 0043 §7). A browser trades it for
  a cookie with full UI access for as long as the app runs.
- An answer from the phone now reaches a waiting agent as the person's reply
  (ADR 0041). Whoever can answer can steer an agent, so device identity matters more.

Backlog has four principals, and this record proves each one differently:

| Principal | Who | Proven by |
| --- | --- | --- |
| The owner | The one human | GitHub sign-in, at enrolment and recovery only |
| A device | Desktop, phone | A hardware-bound key |
| A local agent | Claude Code, Copilot, the hooks | A grant, through the token broker |
| A remote agent | The Claude mobile app, claude.ai | OAuth 2.1 through the sync service |

The OS session already authenticates the person on the desktop. So the app adds a
check only where an attacker running as the person's Windows user would gain
something new.

## Decision

```meta
```

**Every request to Backlog names a principal, carries the least privilege it needs,
and leaves an audit entry.** The nine decisions below are one record, because each
is a part of the same answer to guideline ADR 0013.

### 1. The owner is one GitHub account, matched by its numeric user id

```meta
```

The sync service accepts one owner: the `JSdotNet` GitHub account. It matches the
account by the numeric `id` GitHub's user API answers, never by the login name,
because a login can be renamed and then taken by someone else. The id is service
configuration, not a value a client sends.

The owner signs in through GitHub OAuth in two moments only:

- **Enrolling the first device.** Registering an owner requires a GitHub sign-in
  whose user id matches the configured one. Anonymous owner creation stops.
- **Recovery.** When every device is lost, a GitHub sign-in enrols a new device
  and revokes the rest.

Every other moment rests on a device key (§2) or the Windows session. The desktop
app has no sign-in screen.

*Owner pin built 2026-11-24 by PR #1971.* The owner id is the configured
`Owner:OwnerId` when one is set. Otherwise the service derives a name-based (v8)
GUID from the GitHub user id, so it is the same on every start. Only a Development
run with no owner configured mints one. A deployed service with no pin refuses a
signed-in enrolment or recovery with `409 enrolment.owner_unpinned` while any device
of another owner is on record. It refuses before the enrolment code is spent, adds
and revokes nothing, and warns at startup. The pin flows from the azd value
`SYNC_OWNER_ID` through the `ownerId` parameter to `Owner__OwnerId` (chapter 07).

### 2. A device proves itself with a non-exportable key

```meta
```

Each device generates a key pair whose private half cannot be exported. On Windows
it lives in the CNG Platform Crypto Provider, which keeps it in the TPM. On Android
it lives in the Android Keystore. The device signs a `private_key_jwt` assertion
(RFC 7523) with that key and exchanges it for its 30-minute device token. The
stored registration credential is retired, so a copied app folder on another
machine cannot sync. The VS Code extension is the one deferred exception, below.

A second device still pairs by a single-use code a paired device mints; minting it
asks for Windows Hello (§6). An answer to an agent's question carries the answering
device's identity, and the hook delivers only an answer from a paired device.

*Device keys built on the service, then on the Windows desktop by entry 17
(`windows-device-key`), and on the phone 2026-11-18 by entry 18
(`android-device-key`).* The phone's key is an EC P-256 key in Android Keystore, made
in StrongBox where the phone has one and in its trusted execution environment
otherwise. Keystore signs in DER, and the client turns that into the ES256 signature
the service checks. A device paired on a stored credential moves onto its key at its
next token fetch: it sends the credential, the public key and an assertion that key
signed, and then deletes the credential on the device as the service does. A key that
exists but will not open is reported as unavailable and never replaced. Since
2026-11-27 a device whose key store cannot open or make its key is not registered or
paired at all, rather than paired on a credential. Since PR #1995
on 2026-11-25, the phone shows that state as a warning callout with a **Pair again**
action.

*VS Code extension deferred 2026-11-25.* The extension still redeems a pairing code for
a registration credential and keeps it in VS Code's SecretStorage. It sends the device
id and that credential to `/api/sync/devices/token`. The person deferred moving it onto
a key (plan `zero-trust-auth` entry 29). Until then, a copied VS Code secret store still
syncs as that device.

*Shared replay store built 2026-11-24 by PR #1971.* The service records each spent
assertion id in the `assertionReplays` Cosmos container, so neither a restart nor a
second revision reopens a replay. It makes one create per hash of device and `jti`,
and a 409 answer means a replay. Each record lives until its assertion stops being
acceptable, plus 60 seconds. A store fault answers `503 sync.replica_unavailable`, or
`replica_busy` on a 429, and mints nothing. Development keeps the in-memory store.

*Unpaired replies rejected 2026-11-24 by PR #1971.* Before it accepts a reply, the
owner's notification exchange rejects one from a device that is not one of its paired
devices now, for every source (`reply.unpaired_device`). The notification stays Open
for a paired device to answer. A device whose standing cannot be read stops the
exchange before that reply is deleted, and the next cycle reads it again (ADR 0039
§2).

### 3. A local agent holds a grant, and a broker mints its tokens

```meta
```

A **grant** is one registration: Claude Code at user scope, this repository's
`.mcp.json`, Copilot, the telemetry exporter or the question hook. The desktop app
keeps the grants. A registration carries only the grant's id, never a secret, so a
registration copied to another machine grants nothing.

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

- **The broker is a named pipe whose ACL admits only the person's Windows SID.**
  The OS has authenticated the caller, so the person sees no prompt. The existing
  `headersHelper` asks it at connect and again after any 401.
- **A token is a JWT** with audience `backlog-mcp-local`, the grant id as subject,
  the grant's scopes and a 15-minute expiry. The app signs it with a key it holds
  in memory only.
- **The listener keeps its `Origin` check** (ADR 0012 §1). Each tool group then
  requires a scope, enforced by named policies under fallback-deny, as the sync
  service does.
- **Revoking a grant takes effect at once.** Each grant carries a version the
  listener checks, so a token minted before the revoke is refused.
- **Every call is audited:** grant, tool, target id, outcome and correlation id.
  Settings shows the log, with a Revoke button beside each grant.
- **No long-lived MCP secret stays in a file.** `mcpServer.token` leaves
  `settings.json`. `BACKLOG_MCP_TOKEN` stays only as a development and CI escape
  hatch, off by default. This retires the exception in ADR 0030 §6.

*Broker and grants built 2026-11-11 by entry 7 (`token-broker`), beside the shared
token.* ADR 0012 §1 records how. A process of another user that takes the pipe name
first keeps the broker down, and it then learns only the grant ids clients send it.

Grants are created, listed and revoked on the MCP server's own Settings page. The
**Agents** card replaces the **Bearer token** card there, by the rules of
`.devbook/design/settings-pages.md`. Nothing in the Dev PC catalog or the Tools
pane creates, changes or revokes a grant, and the catalog names none.

*Agents card built 2026-11-12 by entry 10 (`agents-card`).* A grant stores scopes,
not a role: the roles are presets that fill the switches. A scope switch raises the
grant's version as well as storing the scope, so a token minted under the old scopes
is refused and the headers helper fetches one under the new. The switches are §4's
scopes as `McpScopes` lists them, and a change of scopes is refused like a new grant
for any scope no grant may hold. `devbook:decide` is drawn locked. Switching
`agents:grant` on, in Edit scopes or Add agent, asks for Windows Hello first (§5, §6). The card's
registration names the repository's `tools/mcp/backlog-mcp-headers.mjs`. The page no
longer shows or rotates the shared token.

*Shared token retired 2026-11-12 by step `remove-settings-token`.* ADR 0012 §1 records
how. `settings.json` holds no MCP token, and the listener accepts none of the three
static ones. On each start the app creates its **Backlog delivery**, **Question hook**
and **Telemetry** grants once, records their ids in `settings.json`, and rewrites a
registration that still carries a retired token to the headers helper. The escape
hatch is the hand-edited debug setting `"mcpServer": { "acceptEnvironmentToken": true }`,
which the app never writes. Its caller holds every grantable scope except
`telemetry:write` and `agents:grant`, so it gets a 403 on `/v1/logs` and makes no grant.
`backlog-tools` reaches the app under its own grants through its headers helper: the
telemetry forwarder under Telemetry, and dispatch-sessions under Manager. It never reads
`mcpServer.token`, and it sends `BACKLOG_MCP_TOKEN` only where no grant is recorded. The
external `delivery-surface-backlog` client still reads `mcpServer.token`. `settings.json`
holds none, so that client calls with no token, under local ADR 0059's Unauthenticated
row.

*Delivery and Manager grants settled 2026-11-15 by entry 9b (`delivery-grant-scopes`).*
The **Backlog delivery** grant holds the Delivery flow preset and `devbook:write` and
`ui:open`, which the delivery flows call. A fourth grant, **Manager**, holds
`sessions:dispatch`, `work:read` and `work:write`. The app records it as
`mcpServer.grants.manager`, and only the dispatch-sessions Manager uses it. An install
migrated before then gets both changes once, on its next start. The delivery grant gains
its two scopes only while it still holds exactly the preset, and loses none. A revoked
grant is never made or changed again. Local ADR 0081 §4 adds `factory:sequence` to the
delivery grant the same way: a grant still holding the preset, or the preset with those two
scopes, gains it once.

*Project manager grants built 2026-12-15 by plan `orchestrator-pm-roles` entry 2
(`pm-grant-checkin`).* Each repository's project manager (local ADR 0080 §2) calls under a grant
of its own, **Project manager · owner/name**. The app makes one on start for each registered
repository and records it under `mcpServer.grants.projectManagers`. The grant names its
repository in the grant store, and the listener reads the name there, never from the token. §4
lists the tools it reaches. A repository registered later gets its grant on the next start, and
a revoked one is never made again.

Backlog's own registration at user scope, which Settings › MCP server writes, carries a
`headersHelper` and never a token: the installed helper and `--grant` with the delivery
grant's id. Without a delivery grant the page refuses to register, because every call would
get a 401. The tools pane reads nothing of a grant. The rewrite
of Claude Code's files reads each file again before an atomic replace, so a write Claude
Code makes in between is kept.

### 4. Scopes decide who may call a tool that is switched on

```meta
```

A tool group's feature flag still removes its tools entirely (ADR 0012 §7). A scope
decides which grant may call a tool that is listed. The names are a starting cut. The Work
scopes were `tasks:read`, `tasks:write` and `tasks:admin` until local ADR 0073 §10, and an
old name a grant, a token or a request still carries reads as its new one.

| Scope | Tools | Default grant |
| --- | --- | --- |
| `work:read` | `find_item`, `read_item`, `list_entries`, `get_plan_items`, `get_planned_work` (and `get_roadmap`, its alias since ADR 0073 §10), `list_goals`, `list_change_sets` | every agent |
| `work:write` | `create_item`, `comment`, `transition`, `set_blocked`, goal attach and detach, `capture_note`, `propose_restore` | coding agents |
| `work:admin` | `delete_goal`, `clear_notifications`, any bulk change | none |
| `devbook:read` | `devbook_read_chapter`, `list_annotations`, `devbook_get_state`, `devbook_list_notes`, `list_sync_directions` | every agent |
| `devbook:write` | `resolve_annotation`, `devbook_post_note`, `devbook_resolve_note`, `devbook_set_state` to `draft` | coding agents |
| `devbook:decide` | approve, accept, a decided or declined state | never an agent (§7) |
| `runs:write` | the delivery surface tools, `link_*`, `list_run_usage` | delivery flows |
| `factory:sequence` | `get_configuration`, `next_step`, `complete_step`, `wait_gate`, `decide_gate` (local ADR 0081 §4) | the Backlog delivery grant alone; never delegated, never on the Unauthenticated row. A project manager's grant reaches `decide_gate` by its own list, below |
| `notify:ask` | `notify`, `ask`, `get_answer`, `close`; a call with images also needs `runs:write` (ADR 0039 §8) | coding agents, the question hook |
| `ui:open` | `open_window` and its link tokens | coding agents |
| `sessions:dispatch` | the session-request and answer-delivery tools, the wait route (ADR 0038, 0041); for the app's own Manager grant alone, also `list_needs_you`, `list_sessions`, `start_session`, and `answer_question` on a session's own question | the Manager grant alone, never the delivery grant (§3) |
| `telemetry:write` | the OTLP logs route (ADR 0024) | the telemetry exporter |
| `inbox:capture` | `capture_to_inbox` | personal assistants, the remote connector (§8) |
| `agents:grant` | `list_agent_requests`, `grant_agent`, `edit_agent_scopes`, `revoke_agent` | none (§5) |
| `herdr:mods` | `list_needs_you`, `answer_question`, `start_session`, `set_dispatch_paused`, and the fixed list of other tools below | the Herdr mods grant; the app's own Manager grant reaches the first three |

*Built 2026-11-12 by entry 8 (`scope-policies`).* ADR 0012 §1 records how. The table is
per tool, not per group, because a flag's group can hold reads and writes. Tools the table
leaves out are placed so: `list_devbook_references` and `list_repositories` are `work:read`, and
`set_devbook_references`, `create_goal`, `update_goal` and the impediment tools are
`work:write`. `list_knowledge_contexts` is `devbook:read` and `list_sessions` is
`runs:write`. `inbox:capture` is `capture_to_inbox` alone, served on the desktop
listener and on §8's remote `/mcp`. Reading the Inbox stays `work:read` and archiving a
capture `work:write`, because `inbox:capture` is write-only. A grant that asks for a
scope outside the table is refused when it is created.

*Herdr mods built 2026-12-03 by plan `herdr-ide` entry 4 (`mod-listener-access`).* A herdr mod
calls the listener with `fetch` under one grant, **Herdr mods**, which the app makes on start like
its other four and records as `mcpServer.grants.herdrMods`. It holds `herdr:mods` alone, and that
scope is the one exception to one scope per tool: besides the four tools that require it, it admits
a fixed list of reads — entries, plans, goals, the session queue and its deliveries, sessions,
delivery runs, devbook chapters and notes, a decision's or debt's workflow state (`devbook_get_state`),
and Backlog's repositories — and `devbook_post_note`, and nothing else, no route but
`/mcp` and no `request_access`. It is never delegated, never opened to a call with no token, and
not held by the `BACKLOG_MCP_TOKEN` escape hatch. A diff-line annotation route a later entry adds
requires it too. Only the app gives the scope: the Agents card draws it locked, and an agent can
neither ask for it nor be granted it.

*Project manager tools built 2026-12-15 by plan `orchestrator-pm-roles` entries 2, 3 and 17.* A
project manager's grant reaches a fixed list in place of its scopes, which are `work:read` and
`devbook:read`. It holds no `start_session`: only the person queues work. A call is refused
unless what it reaches is the grant's own repository's:

| Tools | What must be the repository's own |
| --- | --- |
| `list_entries`, `devbook_list_chapters`, `devbook_read_chapter`, `list_needs_you`, `list_sessions`, `list_held_gates`, `record_digest`, `list_digest` | the `repository` named |
| `find_item` | the entry, or the repository named |
| `read_item`, `comment`, `transition` | the entry |
| `get_plan_items` | every entry of the plan |
| `answer_question` | the session that asked about itself |
| `decide_gate` | the run |
| `list_runs`, `get_run` | every run and session of the worktree |
| `notify` | the name its title opens with, and any session it names |
| `check_in` | the repository, as kind `project-manager` |
| `list_goals` | nothing: goals are the person's, across repositories |

**A pop-out link is minted under `ui:open`.** This amends ADR 0043 §7. The cookie a
link buys now expires after 8 idle hours, and the app logs every link
`open_window` mints.

### 5. An agent registers itself, and only the person allows it

```meta
```

The person approves an agent, not a session. Every session, sub-agent and restart
that uses a registration gets its tokens without asking again.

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

- **Registering.** `headersHelper --register "<name>"` creates a pending grant over
  the pipe and saves its id in the agent's own MCP configuration. A pending grant
  gets no token. Each name has one pending request at most, and five may be open at
  once. A declined name cannot ask again for a day.
- **The request window.** `--request`, or the `request_access` tool for an agent
  that wants more scopes, brings Backlog's request window forward. Opening it
  changes nothing. It shows the agent's name, executable, folder and the scopes it
  asked for. `agents:grant` always starts switched off there.
- **Never itself.** No pipe command and no MCP tool changes the caller's own grant.
  **Allow** sits only in the desktop window and asks for Windows Hello, which a
  script or UI automation cannot pass. A request for more scopes is a new request.

*Built 2026-11-12 by entry 11 (`agent-self-registration`).* Requests live in
`mcp-access-requests.json` beside the grants. A registration's grant holds no scope,
and the broker refuses it a token as `pending` while its request is open. The
request window is the `agent-request` surface, outside the header. Opening it again
for the same request brings that window forward. A waiting request also shows as a
card on the MCP server page, as "1 waiting" on its menu badge, and as an ADR 0039
alert, which the phone shows and cannot answer. `request_access` passes the
`mcp:requester` policy, not a scope policy, because an agent that lacks a scope is the
one that must ask. That policy needs a grantable scope beyond `telemetry:write` and
`notify:ask`, so a Telemetry or Question hook grant asks for nothing, and the tokenless
caller of local ADR 0059 never passes it. The refusal is in-band and audited, and it
names `headersHelper --request` as the way to ask. Allow asks `IUserConsent`: the desktop head answers it with
`UserConsentVerifier`, and the web harness answers "not available", which refuses
every Allow.

**An agent the person gives `agents:grant` may answer other agents' requests.**
Switching it on asks for Windows Hello. The broker holds such a granter to five
rules:

- **A subset of its own scopes.** `grant_agent` refuses a scope the granter lacks.
  Each token mint cuts a delegated grant's scopes to what its granter holds then.
- **Never the powerful scopes.** `devbook:decide`, `agents:grant` and `work:admin`
  are never delegated, so delegation is one level deep.
- **Never itself.** The target is another grant, not its own granter. Grants the
  person or another granter made are read-only to it.
- **Bounded in time.** A delegated grant expires after 7 days unless its granter
  renews it. Revoking the granter revokes every grant it made in the same moment.
- **Visible.** A delegated grant shows under its granter on the MCP server page,
  with a quiet notification and an audit entry naming both.

*Built 2026-11-13 by entry 12 (`agent-delegation`).* The four tools answer through the
access desk, under the lock the person's Allow takes, so one request is answered once.
A grant records `grantedBy` and `expiresAt`. `grant_agent` without scopes grants what was
asked less what the granter may not hand on. `edit_agent_scopes` renews for 7 days, and
calling it with the same scopes is the renewal. A grant that has already expired is not
renewed: it is revoked, and its agent registers again. A granter that was itself delegated
is refused, and the mint drops the non-delegable scopes from a delegated grant even if a
hand edit put them there. A change to the granter's scopes raises the version of every
grant it made, so their next token is cut again. A granter that loses `agents:grant`
leaves its grants minting nothing. `list_agent_requests` lists new agents' requests, the
requests of the grants the caller made, and those grants. Each grant raises an Info
alert that asks for nothing, and an audit record that names the granter as caller and
the grant as target. On the card a delegated row offers Revoke alone. The person's Allow
does not widen a delegated grant: the person revokes it and allows it, or trims its granter.

A grant id is a label, not a password. A process running as the person could ask
for any grant. A grant buys scoping, revocation and an audit trail, and no grant
can carry `devbook:decide`.

### 6. Windows Hello confirms what is hard to undo

```meta
```

The desktop app asks for Windows Hello through `UserConsentVerifier` before it:

- runs a `work:admin` tool, such as deleting a goal or a bulk change: the tool
  call waits for the desktop prompt;
- revokes a device;
- refuses a pairing;
- mints a pairing code;
- allows an agent's grant;
- switches `agents:grant` on for an agent.

**A transition to Done asks for no step-up.** A delivery flow makes it routinely,
and it can be undone.

*Built 2026-11-18 by entry 19 (`hello-step-up`).* `IUserConsent` lives in the shared
kernel, so the MCP listener and the sync client ask the same port. The listener's last
call filter asks it for every tool `work:admin` serves, after the scope and argument
checks. A cancelled or unavailable prompt refuses the call, the audit records the
refusal, and nothing changes. The sync client asks it before minting a pairing code
and before revoking a device, and sends neither unconfirmed. The desktop head alone
composes that step-up.

*Refuse and Revoke ask for Windows Hello since 2026-11-24, by PR #1971.* Refusing a
pairing, the "Pair it?" answer, asks too. That prompt expires after 2 minutes, so
the answers queued behind it are not held. If the person declines it, Hello is
unavailable, or it expires, nothing is deleted: the device stays paired, the pairing
ends, and a Warning alert worded by the cause asks the person to refuse it again from
Settings → Devices. That page lists the paired devices and offers Revoke, through
Windows Hello, on the rows this desktop paired.

*One confirmation holds for 5 minutes since 2026-11-25, for two acts since 2026-11-26.*
Minting a pairing code and revoking a device are answered from a confirmation given in
the last 5 minutes instead of asking again. Both go through `DeviceStepUp.ConfirmAsync`,
and `RememberedUserConsent` keeps that window around the desktop's `IUserConsent`.
Every other prompt asks every time through `VerifyEveryTimeAsync` and never opens the
window:

- Allow, switching `agents:grant` on, in Edit scopes or Add agent, and opening a scope
  on the Unauthenticated row (ADR 0059). §5 says a script or UI automation cannot pass
  them, which a remembered confirmation would break. PR #2053 made these ask every time.
- An agent's `work:admin` call, because the person did not start it.
- Every Refuse. Only the desktop that showed the pairing code answers it, never the
  phone. A Refuse can be replayed at the next start, when nobody may be at the desk.

So that a script cannot click through a prompt, a release build opens no WebView2
remote-debugging port; only a Debug build listens on 9222.

### 7. Devbook decisions are the person's

```meta
```

Approving and accepting a devbook change, and marking a subject decided or
declined, are human actions. This amends ADR 0044 §6:

- `devbook_approve` and `devbook_accept` are not served over MCP. The devbook view
  gains **Approve** and **Accept** buttons in their place.
- `devbook_set_state` over MCP accepts `draft` only and refuses every other state.
- Every other decision-group write over MCP, such as a note, is stamped
  **agent via MCP**, never with the person's author name.

Answering an agent's question stays a person's action too: the person answers,
in the app (ADR 0041). The one agent that may answer is a repository's project manager. Under its
own grant it answers its repository's sessions and decides their gates inside work the person
queued (ADR 0080 §3), never a devbook decision. A herdr mod's `answer_question` answers as this desktop, the person's own
screen in another window, under the Herdr mods grant, which no person or agent path can give
an agent (§4).

*Built 2026-11-11 by entry 2 (`human-only-decisions`).* ADR 0044 §6 records how.

### 8. A remote agent reaches Backlog through OAuth 2.1 on the sync service

```meta
```

The Claude mobile app reaches Backlog through a claude.ai custom connector. The sync
service gets a small **OAuth 2.1 authorization server** and a **`/mcp` resource
server** for it.

- **The authorization server signs the owner in through GitHub** (§1) and issues
  tokens only for that one subject. It uses PKCE.
- **One client is registered statically:** the claude.ai connector. The server
  offers no dynamic client registration, so no other client can appear.
- **The resource server follows the MCP authorization spec.** It publishes
  protected-resource metadata (RFC 9728), accepts only tokens bound to its own
  audience (RFC 8707), and never passes a token through.
- **It starts with `inbox:capture`.** Read scopes from §4 may follow; `work:admin`
  and `devbook:decide` never do.
- **It writes the replica, never the desktop.** A capture lands as a document on the
  replica (ADR 0009), and the desktop picks it up at its next sync.

The desktop listener stays bound to loopback. The person can revoke the connector's
access from Settings.

*Built 2026-11-18 by entries 21 (`authorization-server`) and 22 (`remote-mcp-endpoint`);
it runs on the deployed sync service and is in use.* The authorization server answers RFC 8414 metadata, an S256
authorization code grant for the one client `claude-connector`, the owner's GitHub
sign-in, a consent page, and 15-minute access tokens whose audience is the configured
`/mcp` resource. The resource server is `/mcp` on the sync service, stateless, behind a
bearer scheme of its own: it accepts a token only for that audience and issuer, under the
connector key, and from the client generation the store still holds, so revoking or
replacing the secret refuses a live token at once. A device token fails there, and a
connector token fails on the sync API. A 401 names
`/.well-known/oauth-protected-resource/mcp`, whose RFC 9728 document names the service as
the authorization server; a token without `inbox:capture` is a 403 `insufficient_scope`.
The one tool, `capture_to_inbox`, calls the handler behind `POST /api/sync/inbox` in
process under the token's owner, so the capture is a `capture`-kind document (ADR 0009)
filed under the channel `claude`, and the token goes no further.

**The authorization server's errors take OAuth's shape, not Problem Details.** Its
routes are protocol endpoints, so a failure answers RFC 6749's `{error,
error_description}` body (§5.2), or an error on the redirect (§4.1.2.1), as a
connector client reads them. This is a deliberate exception to guideline ADR 0017's
Problem Details contract, scoped to those routes; the sync API keeps guideline ADR
0017.

### 9. The Aspire web harness keeps no auth

```meta
```

The web harness under Aspire maps the same `/mcp` endpoint (ADR 0012 §2) and keeps
no grant, broker or step-up. It is not the installed app: it runs a development
workspace, and QA drives it. It keeps the loopback `Origin` check. Retiring the
shared token on 2026-11-12 left it unchanged: it never held one.

## Consequences

```meta
```

**It lands in four phases, each worth shipping alone:**

| Phase | Delivers | Done when |
| --- | --- | --- |
| 0, hygiene | §7; separate telemetry and hook tokens; §4's cookie expiry and link log; a Rotate button; the audit log; a rate limit on failed bearer attempts | an agent cannot approve its own change, and every tool call shows in the log |
| 1, grants | §3, §4 and §5 | no long-lived MCP secret sits in a file, and revoking a grant cuts off that client only |
| 2, device keys | §1, §2 and §6 | a copied app folder cannot sync, and nobody creates an owner without the owner's GitHub sign-in |
| 3, remote MCP | §8 | the Claude mobile app captures into the Inbox, and no other account can connect |

Phase 1 retired Phase 0's telemetry and hook tokens and its Rotate button on
2026-11-12, with the shared token they split from. Phase 3 needs only Phase 2's owner identity. Phase 2 also moves the sync service's
signing key into Key Vault under a managed identity, with a planned rotation.

- **Guideline ADR 0013 applies to the MCP surface**, besides the sync service: named
  policies over scopes, fallback-deny, short-lived tokens, and an audit of every call.
- **Malware running as the person can still ask the pipe for a token.** Windows
  cannot reliably tell which process calls. What it gains is a 15-minute, scoped,
  audited token, and no secret on disk for a backup, a sync folder or a stray
  `git add`.
- **A prompt-injected agent can still make a bad write** within its scopes. Scopes
  and Windows Hello keep the damage small and reversible, the audit log names the
  grant, and no agent can approve its own change.
- **A process running as the person can answer the person's questions.** The Herdr mods
  grant's id sits in `settings.json` like every grant's, so a local agent with a shell can mint
  its token and call `answer_question`, its own `ask` included. Grant ids are labels (§5); the
  audit log names the grant, and the answer is stamped as this desktop's.
- **There is still one user.** This keeps ADR 0005's single-owner model, with no
  roles and no sharing.
- **The phone cannot allow a grant.** A grant is a desktop decision, so a request
  notification on the phone only tells the person.

## Rejected

```meta
```

- **Microsoft Entra ID with a passkey as the owner's identity provider.** The
  proposal recommended it. The owner chose GitHub, the account every repository and
  the GitHub integration already use, so Backlog runs no second identity provider
  for one person. The cost is that a small authorization server must front GitHub
  for §8.
- **Matching the owner by GitHub login name.** A login can be renamed and then
  registered by someone else. The numeric id never changes.
- **Dynamic client registration for the connector.** It would let any client
  register itself against a service with one owner. One static client is all the
  connector needs.
- **Opening the desktop listener to the network for remote agents.** It would put
  every local tool one misconfiguration away from the internet. The replica is
  already the door between devices.
- **A sign-in to the local app.** The Windows session already authenticates the
  person, and a second prompt would protect nothing an attacker running as that
  user could not reach.
- **Agent approval of a devbook decision behind Windows Hello.** It may return once
  grants exist. Until then no MCP path can approve or accept at all.
- **Windows Hello on a transition to Done.** A delivery flow does it routinely, and
  the change can be undone.
- **Keeping one shared token and rotating it.** Rotation shortens a leak's life but
  still gives every caller every tool, and names no caller in the log.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-21 | §3: Settings › MCP server writes Backlog's user-scope registration, with the headers helper for the delivery grant, into this person's Claude folder and each herdr account folder it lists. It refuses without a delivery grant. The Dev PC tool list holds no `backlog` row and no `${BACKLOG_MCP_*}` placeholder is filled there. | Plan `dev-pcs-app`, entry `cut-ties` (local ADR 0103 §9): Backlog's registration stays in Backlog, and Dev PCs reads no grant. |
| 2026-12-20 | §4 names the devbook reads `devbook_read_chapter` and `devbook_list_chapters`, not `read_knowledge_chapter` and `list_knowledge_chapters`. The scopes and the project manager's repository check are unchanged, and each old name still answers as an alias. | Local ADR 0073 §10 renamed the tools, and the plan `orchestrator-pm-roles` fourth final check found this record still naming the old ones. |
| 2026-12-19 | §3, §4 and §7: each repository's project manager has a grant of its own, bound to that repository, with a fixed tool list and no `start_session`. It may answer its sessions' questions and decide their gates. The `sessions:dispatch` row no longer names the project manager. | Local ADR 0080 §2 gives it that grant, built in plan `orchestrator-pm-roles` entries 2, 3 and 17, and this record still had it calling under the Manager grant. The plan's final check found the gap. |
| 2026-12-14 | §4: reading a decision's or debt's workflow state, `devbook_get_state`, is on the Herdr mods grant's fixed list of reads. It stays `devbook:read` and reads only; setting a state is not on the list. | The herdr Devbook tab's ADR view draws a record's status track from its workflow state. PR #2466 added the tool to the grant without a row; plan `herdr-devbook-tab` entry 20 records it. |
| 2026-12-08 | §4: `clear_notifications`, which settles the owner desktop's open notifications older than a cutoff on the person's request, is placed under `work:admin` as a bulk change, so §6's Windows Hello asks on every call. No scope is added. | An agent could not clean up older notifications for the person. Flow-code run `run-mxf3m052-z86q7l`. |
| 2026-12-08 | §4: a read-only `list_repositories` tool answers each configured repository's owner/name, alias, local clone folder and whether it is archived, never a token or account. It is `work:read`, and on the Herdr mods grant's fixed list of reads. | The herdr IDE's New session view offers Backlog's repositories as its project select. Flow-code run `run-mxdzrfhv-7hqzcs`, PR #2347. |
| 2026-12-04 | §3 and §4: local ADR 0081 §4's `factory:sequence` row is built. The delivery grant gains it once on the next start; it is non-delegable and locked on the Unauthenticated row, since `decide_gate` records a person's answer. | Plan `factory-configuration`, item `sequencer-tools`. |
| 2026-12-04 | §4: the Manager grant the app makes on start — not a Manager-role grant a person or an agent makes, which `sessions:dispatch` alone would admit — also calls `list_needs_you`, `list_sessions` and `start_session`, and `answer_question` for an open question a Claude session asked about itself (source `sessions`, subject `sessions/session/<id>`), never a delivery run's gate, a pairing or another context's question. A grant token for an app-made grant carries its name as a claim. | Local ADR 0080 §2–§3's project manager queues and answers under the Manager grant until a grant can be bound to one repository. Plan `herdr-ide` entry 24. |
| 2026-12-03 | §4 and §7: the `herdr:mods` scope and the Herdr mods grant the app makes on start. The grant admits four tools of its own — the needs-you list, answering a question as this desktop, Start session and the dispatch pause — and a fixed list of reads and `devbook_post_note`, nothing wider. | herdr mods read and answer through the listener. Plan `herdr-ide` entry 4. |
| 2026-12-01 | §4: local ADR 0039 §8's second scope is built. The call filter asks `runs:write` of a `notify` or `ask` call that names images, in any case of the argument's name. | Flow-code run `run-mx3wgfus-z4ahro`. |
| 2026-11-30 | Amended by local ADR 0039 §8, accepted: §4, because a `notify` or `ask` call with images needs `runs:write` beside `notify:ask`. | An image is read off the person's disk and uploaded, which a grant that only asks must not do. |
| 2026-11-27 | §2: registering or pairing on a host whose key store cannot open or make the key is refused (`sync.device_key_unavailable`), with nothing sent, instead of falling back to a registration credential. | The fallback brought back, without a word, the credential §2 retires. The person chose refusal in the plan `zero-trust-auth` final check. |
| 2026-11-26 | §6: the 5-minute window answers only minting a pairing code and revoking a device. Allow, switching `agents:grant` on and opening a scope on the Unauthenticated row ask every time, beside an agent's `tasks:admin` call and every Refuse. A Refuse is answered only on the desktop that showed the pairing code, not from the phone as the 2026-11-25 row said. §2 records the VS Code extension's credential as a deferred exception, and that the phone now shows an unavailable key. | §5 holds those three prompts to one UI automation cannot pass, and a remembered confirmation broke that. PR #2053. The person deferred the extension in plan `zero-trust-auth` entry 29. |
| 2026-11-25 | §6: a Windows Hello confirmation holds for 5 minutes for the person's own acts at the desktop. An agent's `tasks:admin` call and a Refuse raised from the phone still ask every time. A release build opens no WebView2 remote-debugging port. | Switching several scopes on asked for the PIN at every switch. The person decided the window and its reach in a flow-code run. |
| 2026-11-25 | §8 records that the authorization server's routes answer RFC 6749 errors, an exception to guideline ADR 0017. | Entry 21 built it that way and no record said so. Plan `zero-trust-auth` entry 27. |
| 2026-11-24 | Amended by local ADR 0071, proposed: §4 places `list_change_sets` under `tasks:read` and `propose_restore` under `tasks:write`. | Agents can read the change journal and propose a restore the person confirms. |
| 2026-11-24 | §2's answer identity: the owner's notification exchange rejects a reply from a device not paired now before it accepts it, and the notification stays Open. | The question's notification stays answerable by a paired device; the relay's own check stays as defence in depth. Plan `zero-trust-auth` final check, PR #1971. |
| 2026-11-24 | §6: refusing a pairing asks for Windows Hello, its prompt expires after 2 minutes, and an unconfirmed Refuse keeps the device and raises a Warning alert worded by the cause. Settings → Devices lists paired devices with a Hello-gated Revoke on the rows this desktop paired. This reverses the 2026-11-18 choice to refuse without a prompt. | The person decided it in the final-check flow-code run. Plan `zero-trust-auth` final check, PR #1971. |
| 2026-11-24 | §4: `inbox:capture` serves `capture_to_inbox` on the desktop listener as well as on §8's `/mcp`. | A personal assistant on the desktop captures through the same tool as the remote connector. Plan `zero-trust-auth` final check, PR #1971. |
| 2026-11-24 | §3 and §5: the `BACKLOG_MCP_TOKEN` escape hatch no longer holds `telemetry:write` or `agents:grant`, and `request_access` passes `mcp:requester`, which needs a scope beyond `telemetry:write` and `notify:ask`. The `backlog-tools` scripts call under the Telemetry and Manager grants. | A leaked Telemetry block calls no tool, and only the Telemetry grant reaches `/v1/logs`. Plan `zero-trust-auth` final check, PR #1971. |
| 2026-11-24 | §2: spent assertion ids live in the `assertionReplays` Cosmos container, and a store fault mints nothing. | A restart or a second revision must not reopen a replay. Plan `zero-trust-auth` final check, PR #1971. |
| 2026-11-24 | §1: the owner id is the pinned `Owner:OwnerId`, else derived from the GitHub user id; a deployed service with no pin refuses enrolment while another owner's devices exist. | The owner id must be the same on every start and on every revision. Plan `zero-trust-auth` final check, PR #1971. |
| 2026-11-24 | Amended by local ADR 0059, accepted and built 2026-11-24: §3, because a local call with no grant token can be admitted under the scopes the person opens on the Agents card's Unauthenticated row; §4, because the fallback-deny scope policies gain the `unauthenticated` principal; and §6, because widening that row asks for Windows Hello. | Claude Code in the Claude desktop app skips the `headersHelper`, so no desktop-app session could reach Backlog. |
| 2026-11-19 | Renumbered from 0052 to 0058, with every citation of it. Main took 0052 for the Brain note links and 0053 to 0055 while plan `zero-trust-auth` ran; 0056 and 0057 are held by open branches. Merging main also mapped its new tools — `report_schedule_run` and `check_in` to `runs:write`, `read_iterations` to `tasks:read`, `list_brain_reviews` to `devbook:read`, `capture_to_inbox` to `inbox:capture`, `add_knowledge_event` to `tasks:write` — and its `/schedule-runs` route to `runs:write`. | Two decisions cannot share a number. |
| 2026-11-18 | Built §2's answer identity: an answer to an agent's question keeps the device the sync service stamped from the poster's token, and the question relay hands it to the hook or the Manager only while that device is in the owner's device list, or is this desktop. An answer from a revoked or unknown device is dropped and audited as a `dropped answer`. | Plan `zero-trust-auth` entry 20, Phase 2. |
| 2026-11-18 | Built §8's resource server: `/mcp` on the sync service accepts only connector tokens for its own audience and the current client generation, challenges with its RFC 9728 metadata, and serves `capture_to_inbox` under `inbox:capture` alone, writing a capture document to the replica. | Plan `zero-trust-auth` entry 22, Phase 3. |
| 2026-11-18 | Built §6's step-up: every `tasks:admin` tool, minting a pairing code and revoking a device ask for Windows Hello, and a cancelled or unavailable prompt refuses the act. Refusing a pairing revokes without a prompt. The tool call waits for the desktop prompt instead of using MCP elicitation, and the web harness and the phone ask nothing. | Plan `zero-trust-auth` entry 19, Phase 2. |
| 2026-11-18 | Built §2 on the phone: a non-exportable P-256 key in Android Keystore, StrongBox first, signs the same `private_key_jwt` assertion as the desktop. A phone paired on a credential moves onto the key at its next sync and deletes the credential. | Plan `zero-trust-auth` entry 18, Phase 2. |
| 2026-11-15 | Settled the migration's grants: Backlog delivery gains `devbook:write` and `ui:open`, a Manager grant holds `sessions:dispatch`, `tasks:read` and `tasks:write`, and an install migrated before gets both once. The Dev PC row registers through the headers helper, and the rewrite of Claude Code's files keeps a concurrent write. | Plan `zero-trust-auth` entry 9b; the person chose a Manager grant over giving the delivery grant `sessions:dispatch`. |
| 2026-11-13 | Built §5's granter agents: `list_agent_requests`, `grant_agent`, `edit_agent_scopes` and `revoke_agent` under `agents:grant`, held by the access desk to its five rules. Delegated grants expire after 7 days unless renewed, mint only within the granter's scopes, and are revoked in the granter's write. Switching `agents:grant` on asks for Windows Hello, and delegated rows sit under their granter. | Plan `zero-trust-auth` entry 12, Phase 1. |
| 2026-11-12 | Built §5's self-registration: `--register` makes a pending grant that mints no token, `--request` and `request_access` open or focus the request window, and the waiting request shows on the MCP server page, its badge and an alert. The limits are one per name, five open and a day after a decline. Allow asks for Windows Hello, and no pipe command or tool answers a request. | Plan `zero-trust-auth` entry 11, Phase 1. |
| 2026-11-12 | Retired the shared, question-hook and telemetry tokens: the app creates its three grants on start, rewrites the registrations that carry a retired token to the headers helper, and drops the tokens. `BACKLOG_MCP_TOKEN` is accepted only under a hand-edited debug setting. | Plan `zero-trust-auth` step `remove-settings-token`, Phase 1. |
| 2026-11-12 | Built §3's Agents card on the MCP server page in the Bearer token card's place: rows with role, source, last use and scopes, switches that store on change and raise the grant's version, Revoke confirmed in place, and Add agent with its registration. | Plan `zero-trust-auth` entry 10, Phase 1. |
| 2026-11-12 | Built §4's scopes: one named policy per scope under fallback-deny, per tool and per route, a principal on every admitted request, and an audit record naming the grant. `devbook:decide` is in no grant, token or policy. | Plan `zero-trust-auth` entry 8, Phase 1. |
| 2026-11-11 | Accepted, when PR #1753 merged into `plan/zero-trust-auth`. | The owner accepted the record as of that merge. |
| 2026-11-11 | Built §3's token broker and grants beside the shared token: a named pipe for the person's SID alone mints 15-minute JWTs, and the listener refuses one older than its grant's version. Scopes are not enforced yet. | Plan `zero-trust-auth` entry 7, Phase 1. |
| 2026-11-11 | Proposed: the owner is one GitHub account matched by numeric id, devices hold hardware-bound keys, agents hold grants with 15-minute scoped tokens, Windows Hello confirms what is hard to undo, devbook decisions are human-only, and remote MCP goes through OAuth 2.1 on the sync service. Amends ADR 0012 §1, 0043 §7 and 0044 §6, and retires ADR 0030 §6's exception. | The always-on listener's one plaintext token opened every tool, including approving an agent's own devbook change. |
