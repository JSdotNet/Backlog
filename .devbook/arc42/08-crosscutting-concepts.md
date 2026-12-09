# 08. Cross-cutting Concepts

```meta
```

## Storage and Sync

```meta
related: [".devbook/arc42/02-constraints.md#technical-constraints", ".devbook/arc42/06-runtime-view.md#state-sync-and-webhook-forwarding", ".devbook/arc42/06-runtime-view.md#copilot-app-session-capture", ".devbook/domain/sync/context.md", ".devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md", ".devbook/arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md", ".devbook/arc42/adr/0011-devbook-annotations-are-a-third-replica-container.md", ".devbook/arc42/adr/0018-roadmap-plan-and-pace-ride-the-task-feed.md", ".devbook/arc42/adr/0019-roadmap-counts-the-working-week.md", ".devbook/arc42/adr/0021-github-accounts-and-repository-registry-ride-the-task-feed.md", ".devbook/arc42/adr/0025-notes-ride-the-task-feed.md", ".devbook/arc42/adr/0032-my-day-preferences-ride-the-task-feed.md", ".devbook/domain/capture/domain.md#source-adapter", ".devbook/domain/sessions/domain.session-log.md#session-log", ".devbook/domain/work/features.goals.md#syncing-goals-and-impediments", ".devbook/arc42/adr/0035-goals-and-impediments-replace-sprints.md", ".devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/arc42/adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md", ".devbook/arc42/adr/0050-events-is-its-own-bounded-context.md", ".devbook/arc42/06-runtime-view.md#talk-note-attach"]
```

- **Local-first, one canonical local store.** The desktop's own store is the single
  source of truth. Tasks live in one SQLite database, `backlog.db`, under the
  workspace root, with a task's content held as markdown text. Markdown is the
  content of a task, not the storage format. The roadmap plan is one document row
  in the same database. JSON files hold the workspace settings and feature flags,
  which are per-device.

  See `.devbook/arc42/adr/0003-sqlite-is-the-canonical-local-task-store.md`. Three owners share the file and not the schema: Work (`tasks` and `work_plan`, which was `roadmap_plan` before local ADR 0073 §10) and the Inbox (`inbox_items`, `inbox_lists`, `inbox_groups`).
- **The Devbook is the other way round.** A repository's devbook folders stay markdown-canonical, and only the layer derived from them is a database. The app owns a task; the repository owns a devbook chapter, edited outside the app. See
  `.devbook/arc42/08-crosscutting-concepts.md#devbook-database`.
- **Repository paths are configurable.** A repo registry in `config/repos.json` holds them.

Optional cloud sync carries this state between a person's devices. Every kind rides the `tasks` container and reconciles by last-write-wins, unless its row says otherwise:

| State | Travels as | Reconciled by | Decision |
|---|---|---|---|
| Task aggregate | a task document in the `tasks` container | [last-write-wins](12-glossary.md#terms), whole document ([Task Sync](#task-sync)) | local ADR 0005 |
| Phone capture | kind `capture` in `tasks` | the desktop takes it into the Inbox and acknowledges it by tombstone; a tombstone beats a live copy whatever the stamps | local ADR 0009 |
| Note | kind `note` in `tasks` | the later edit wins, in both directions | local ADR 0025 |
| Roadmap plan | kind `roadmap-plan` in `tasks`; `work-plan`, its name since local ADR 0073 §10, is read too and written once no paired device lacks that read | last-write-wins on `work_plan.updated_at` | local ADRs 0018 and 0073 |
| Planning pace and working week | kind `planning-pace` in `tasks`, with a `workingWeek` key | last-write-wins | local ADRs 0018 and 0019 |
| Repository registry | kind `repository-registry` in `tasks` | last-write-wins | local ADR 0021 |
| GitHub accounts | kind `github-accounts` in `tasks`, never a token | last-write-wins | local ADR 0021 |
| My Day preferences | kind `my-day-preferences` in `tasks`, written by a desktop and folded read-only by the phone | last-write-wins | local ADR 0032 |
| Goal | kind `goal` in `tasks`, one document per goal under its own id | last-write-wins per goal on its `updated_at` | local ADR 0018's arrangement, local ADR 0035 |
| Impediment | kind `impediment` in `tasks`, one document per impediment under its own id | last-write-wins per impediment on its `updated_at` | local ADR 0018's arrangement, local ADR 0035 |
| Session records | a record in the `sessions` container | not reconciled: one machine writes each ([Session Record Sync](#session-record-sync)) | local ADR 0005 |
| Remarks on devbook chapters | a remark in the `annotations` container | the task container's last-write-wins and tombstone terms | local ADR 0011 |
| Devbook subject state | one document per subject in the `devbookSubjects` container, under an id every device derives alike | the later `updatedAt` wins whole, a tie changes nothing, and nothing is deleted | local ADR 0044 |
| Factory configuration and autonomy record | one document per repository and kind in the `factoryConfigurations` container, under an id every device derives alike: kind `configuration` its valid versions, never a draft; kind `autonomy` one version, the record as JSON | the later `updatedAt` wins whole, a tie changes nothing, and nothing is deleted; the desktop applies a pulled autonomy level only when it is lower and a person set it later, and shows a higher one as another device's | local ADR 0081 |
| Knowledge event, event series and the `events` switch | a document in the `knowledgeEvents` container, kind `knowledge-event`, `event-series` or `events-area` (one per owner) | the later `updatedAt` wins whole, a tie changes nothing, and nothing is deleted | local ADR 0050 |
| Event attachment request | kind `event-attachment-request` in `tasks`, written by the phone | a desktop with Events on applies it, then tombstones it; others hold it | local ADR 0050, on ADR 0035 §8's terms |
| Notifications and replies | a notification in the `notifications` container, a reply in `notificationReplies` | not reconciled; see [Notifications](#notifications) | local ADR 0039 |

- **The phone's impediment edits go through the device outbox.**
- **A capture is a task-shaped document with its own kind token.** On the desktop
  it is handed to the Inbox's intake before the task merge. It becomes an inbox
  item with the capture's own id, never a task row. The desktop acknowledges it by
  pushing a tombstone of that document from an outbox.
- **A [remark](../domain/devbook/domain.md#remark) is Devbook's own record.** It is
  kept as one JSON file per repository in `devbook-annotations/` under the storage
  folder, and moves with the backlog. It is never in the generated devbook
  database and never a table in `backlog.db`. A remark carries the branch it was
  left on, none for the default branch. It also carries a kind: `comment`, `question`,
  `suggestion` or `flag`. Both travel as optional members of its payload.
- **A devbook subject's workflow state is Devbook's own record too.** The state of
  a change proposal, a decision record or a debt record is kept as one JSON file
  per repository in `devbook-subjects/` under the storage folder. It travels on a
  remark's terms. It is never written into the chapter, so setting it commits nothing and
  works on a branch snapshot. See
  `.devbook/arc42/adr/0044-devbook-subject-state-lives-in-backlogs-own-store.md`.
- **A repository's devbook is imported once per device.** The states and open
  `annotation` fences its default branch still holds arrive as subject states and
  remarks, and never over one the store holds. `devbook-imports/` under the
  storage folder records which repositories are done. Each device imports for
  itself, and every device derives the same ids, so two imports are one document.
  An imported state or remark keeps its authored time, which sits behind the push
  watermark of a device that has synced. See local ADR 0044 §8.
- **The pace is a second document.** The pace is `planning-velocity.json`: the
  typed pace, the chosen source and the per-repository pairs. It travels apart
  from the plan, so a pace change and a plan edit never overwrite each other. Placement
  counts the person's working hours, so the working week travels inside the pace
  document. Each device keeps `working-hours.json` as its copy, and a document
  without the key reads that copy. A device that never saved a plan or a pace
  sends none.
- **Session records do not reconcile at all.** Only the machine that ran a session
  writes records for it. There is never a second version to discard, so the
  lost-edit failure mode does not reach them.

This state deliberately stays on the machine:

| State | Why it stays | Where |
|---|---|---|
| Agent transcripts | They are the [sanitization boundary](12-glossary.md#terms) that lets session records travel at all | the agents' own folders on this machine |
| Workspace settings | They describe one machine's disk | per-device JSON files |
| Feature flags | Per-device by design: an experiment on one machine is not a change on both | per-device JSON files |
| Devbook import ledger | Each device imports a repository's devbook for itself; the ledger moves with the storage folder | `devbook-imports/` under the storage folder |
| Inbox lists and groups | The lists and groups the Inbox organises items into are this machine's | `backlog.db` |
| Derived knowledge layer | Regenerated on the second machine, not shipped to it | app storage ([Devbook Database](#devbook-database)) |
| Branch snapshot cache | The index of a named commit plus the files read so far; refetched, and safe to delete | the devbook cache folder |
| [Settled-fact caches](12-glossary.md#terms) of the dashboard | A copy of a provider's answer about something that cannot change again; refetched, and safe to delete | `activity-cache`, `spend-cache` and `session-activity-cache`, beside the per-user settings |

The three dashboard caches hold different answers. `activity-cache` holds the
merged pull requests, closed issues and per-pull-request detail a listing walk
found. `spend-cache` holds Claude Code days and Copilot months that are over.
`session-activity-cache` holds what a pass over this machine's own transcripts
established. Each is keyed per author, login, actor or file, so a second identity
never reads the first's. None may sit under the workspace root: a per-machine cache carried by a file-sync product is the hazard `.devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md` removes.

The per-device JSON files sit in one of two folders under `%LOCALAPPDATA%`, which `AppDataPaths` in `Backlog.SharedKernel` names. `Backlog` is shared by every build, so a Debug head reads the same settings as the installed app. `Backlog.Debug` in a Debug build, and `Backlog` in a Release one, holds the files a Debug head must never share, such as the workspace pointer, the device identity, the feature flags and the logs. A store whose file sits at one fixed path and is written synchronously reads and writes it through `JsonFileStore<T>`. A missing, locked or corrupt file reads as the store's default. A refused write keeps the change for the session and returns the store's own message. An empty document deletes the file. `ShellNavigationStore` and `ShellWindowStore` read through it and write through their queue. Other stores keep their own code, with the reason in a comment beside the class. The reasons include a write through a temporary file and a move, a value sealed with DPAPI, a root that can move, a copy kept as raw text (`StampedJsonFile`), and a project without a shared-kernel reference.

- **Twelve containers in the cloud.** Eight are replicas, all partitioned on `/ownerId`:
  - `tasks`
  - `sessions`
  - `annotations`
  - `devbookSubjects`
  - `factoryConfigurations`
  - `knowledgeEvents`
  - `notifications`
  - `notificationReplies`

  They are separate because each wants its own change feed, indexing policy and retention, and serverless billing has no per-container charge. Four are not replicas, since no change feed is read from them, and all four are partitioned on `/id`:
  - `devices` and `pairingCodes` hold the device registry. The read on every token mint has only the device id in hand.
  - `connectorCredentials` holds the remote connector's client and refresh tokens (local ADR 0058 §8).
  - `assertionReplays` holds the spent device assertions (local ADR 0058 §2).
- **Retention is a store setting, not code.** Cosmos TTL expires task and
  annotation tombstones after 180 days, stamped on each tombstone. It expires
  whole session records after 12 months, set on the `sessions` container. It
  expires a notification 30 days after it settled, and an unprocessed reply after
  30 days, both stamped per document. The `devbookSubjects` container has no TTL,
  because a subject's state is never deleted. Nor has `factoryConfigurations`, because
  a factory record is never deleted, nor `knowledgeEvents`, because an event is never
  deleted on the feed. Nothing reaps, so no scheduled job can fail silently.
- **The sync service, not the store, keeps a device inside its own data.** The
  service holds an account-scoped managed identity and can see every partition of
  every container. Service code confines a device: it reads the `ownerId` out of
  that device's JWT and refuses to issue a query outside the partition it names.
  The isolation is one check in one service, not a property of the storage layer.
- **Never file-sync the local store.** The workspace root is a local folder, and multi-device use goes through the sync service, because a file-sync product corrupts the database ([local ADR 0005](adr/0005-azure-hosted-task-replica-for-multi-device-sync.md)).
- **Desktop works fully standalone.** The cloud connection is purely additive. The one qualification is a repository configured to read its knowledge from a branch rather than a clone. It needs the network to list the branch and the first time each area is opened, and reads offline afterwards. A repository with a clone is unaffected, and is what an install with no stored preference reads. See
  `.devbook/arc42/adr/0008-knowledge-reads-from-a-branch-snapshot-when-there-is-no-clone.md`.
- **Local credential handling includes Copilot sessions** — desktop workers and
  GitHub Copilot App session adapters both run on the same machine. They pass local
  context (`session_id`, `worktree_path`, `branch`) without routing credentials
  through the optional Cloud Service.
- **Copilot capture vs. the session record** — capture creates Inbox, Tasks or Devbook items from session context; the session record (`.devbook/domain/sessions/domain.session-log.md#session-log`) is a separate monitoring concern.

## Change Notices

```meta
related: [".devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md", ".devbook/domain/events/features.md#events-pane", ".devbook/domain/inbox/features.md#work-the-queue-over-mcp", ".devbook/domain/sessions/features.md#re-read-on-request"]
```

An open page shows a write made elsewhere because the module that owns the data
raises a singleton notice on every save, whoever saves. The module's published port
holds its `Changed` on that notice. An MCP call runs in a desktop scope of its own,
and each window has its own scopes, so a scoped event would reach neither.

- **A page ignores its own writes.** The Tasks and Events panes mark their own saves
  and skip the notice they cause, so a reload never reads over a field being typed.
- **Every MCP write tool names its notice.** Each context's tool set, in its
  `.Adapters/Mcp`, maps each tool not marked read-only to the notice that refreshes its
  pages, or the reason none does; the channel's catalog gathers them.
  `BacklogMcpToolsTests` fails for a write tool missing from it.
- **The exceptions are named in the sets.** The session request queue is polled every
  five seconds. The window tools change no data. The surface run tools do not refresh
  the Sessions pane, which reads its runs on request.

## Feature Enablement

```meta
related: [".devbook/arc42/04-solution-strategy.md", ".devbook/domain/devbook/features.md#repository-devbook-areas", ".devbook/domain/dev-pc-management/features.md#copilot-tool-catalog"]
```

- **Optional capabilities are switchable per installation.** Each of these can be turned
  on:
  - the individual knowledge areas;
  - system tools;
  - GitHub integration;
  - Copilot CLI;
  - AI assistance.

- **A finished capability is permanent, not a switch.** Core backlog editing, the
  Devbook, the Inbox, the roadmap, the dashboard, additional repositories, feedback
  reporting and copying an entry have no switch. A flag is retired once its feature is
  finished: its key, its catalog row and every check of it go together.
- **A key is a persisted value and is never renamed.** The store reads no former
  keys. A key the catalog no longer defines is ignored on load and left out of the
  next save, so a retired flag disappears from a settings file on its own.
- **Disabled is the default.** The stored setting records only what has been switched
  *on*, so a capability added later stays out of the way until it is deliberately
  chosen.
- **A disabled capability leaves no surface behind.** Its entry points are absent
  rather than present-but-inert, and dependent settings disappear with it.
- **The switch is local to the installation**, kept with the other machine-local
  settings rather than inside the backlog folder, so it never travels with synced
  content.
- **Unreadable or unknown settings fall back to "everything disabled"** rather than
  failing startup, leaving only the always-available core.

Each feature also carries a status, `AppFeatureStatus` in `Backlog.SharedKernel`.
It says how far along the feature is, which is a separate question from whether it
is switched on:

| Status | Means | Mark in the UI |
|---|---|---|
| `Released` | Finished. The default for a feature nobody has classified. | none |
| `Beta` | Built and reachable, but not yet proven: worth trying, not yet worth trusting. | `BETA` |
| `Dev` | Under construction and not usable yet. | `DEV` |

The scale is not a chapter's `draft`/`proposed`/`active`/`deprecated` ladder. That
ladder says how settled a written model is; this one says whether the thing on
screen can be relied on.

> Not yet implemented: the current build defaults every optional capability to
> enabled and stores only the disabled ones. This section records the intended
> reversal, so treat it as the target state rather than a description of today's
> behavior.

## Tagging and Organization

```meta
related: [".devbook/domain/work/domain.md#roadmap-item-gathering"]
```

Items carry several `#tags` embedded inside markdown. Project tags, cross-cutting tags and PARA-inspired grouping (Projects, Areas, Resources, Archive) all use them, and a tag index enables search across all domains.

Tags are not drawn from a single vocabulary. Alongside freely authored tags, every
roadmap item contributes its own slug as an available tag in both the backlog and the
knowledge base. That is how a roadmap item gathers contributing work without
referencing each piece. A roadmap slug is derived from the item's title when it is
created, and stays editable. It is deliberately **not** rewritten when the title is
later renamed, because tags already written elsewhere would silently stop matching.
Because a devbook chapter's `roadmap:` entries are tag slugs rather than chapter
references, they stay node attributes and produce no edges in the knowledge graph.

## Authentication and Authorization

```meta
related: [".devbook/arc42/09-architecture-decisions.md", ".devbook/arc42/adr/0030-stored-credentials-go-through-the-os-protected-envelope.md", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md", ".devbook/arc42/adr/0059-tokenless-mcp-calls-get-the-scopes-the-person-opens-to-them.md", ".devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md"]
```

Local ADR 0058 decides how each principal proves itself. It is built, and the table
says how each principal is proven today.

| Principal | Proven by | Today |
| --- | --- | --- |
| The owner | GitHub sign-in, matched by numeric user id, at first-device enrolment and recovery only | Built: a sign-in whose id is not the owner's gets no code. A deployed service with no pinned `Owner:OwnerId` refuses enrolment while another owner's devices exist |
| A device | A non-exportable key (TPM through CNG, Android Keystore), exchanged by `private_key_jwt` | Built on Windows and Android; a device paired on a stored credential moves onto its key at its next sync |
| A local agent | A grant; a named-pipe token broker mints 15-minute JWTs with scopes | Built |
| A remote agent | OAuth 2.1 on the sync service, one static client for the claude.ai connector | Built and running on the deployed sync service: the authorization server and `/mcp`, serving `capture_to_inbox` |

- **No account is required** for personal use in standalone mode. The desktop app
  has no sign-in: the Windows session is the person's identity there.
- **GitHub integration uses OAuth 2.0** for issue sync and webhook registration.
- **The cloud connection authenticates the device, and the owner only at enrolment.**
  The owner signs in with GitHub, matched by numeric user id, to enrol the first
  device and to recover (local ADR 0058 §1). Every sync call after that carries a
  30-minute device JWT. The device gets it by signing a `private_key_jwt` assertion
  with its non-exportable key (§2). `Backlog.Modules.Sync.Api` implements it:
  - every sync request is bearer-only;
  - the service validates the JWT's issuer, audience and lifetime, plus its signature and algorithm;
  - a fallback-deny policy covers any endpoint not explicitly opened;
  - an owner-scoping filter reads the owner out of the token and refuses to serve a
    query outside it.

  [Task Sync](#task-sync) has the pairing flow that issues the token.
- **The MCP listener checks scopes, not one token.** Each tool group requires a scope
  under fallback-deny, behind the loopback `Origin` check, and every call is audited.
  This is built: every tool and route requires a scope by a named policy, and the audit
  names the grant. The listener takes grant tokens: a named pipe for the person's SID
  mints a grant's 15-minute JWT, and the listener refuses one older than its grant's version.
  A call with no token gets the scopes of the Agents card's Unauthenticated row, which are
  none by default (local ADR 0059). The shared, question-hook and telemetry tokens are
  retired, and `settings.json` holds only grant ids. A debug setting can let the listener
  accept `BACKLOG_MCP_TOKEN`. It is off by default, and that caller holds neither
  `telemetry:write` nor `agents:grant`. `request_access` needs a scope beyond
  `telemetry:write` and `notify:ask`.
  The audit is built already: one record per tool call the listener admits, in a per-installation
  `mcp-audit.db`, kept 30 days, the latest 200 on the MCP server Settings page.
  A limit on failed bearer attempts is built too: ten within 60 seconds answer every bearer
  request 429 for 60 seconds, and the trip is audited.
- **An agent may grant others only within what it holds.** The person switches
  `agents:grant` on for an orchestrator. It then grants, trims and revokes other agents,
  one level deep, without `devbook:decide`, `agents:grant` or `work:admin`. Its grants
  expire after 7 days unless renewed, and each mint cuts them to its scopes. Local ADR 0058 §5
  has the rules.
- **Windows Hello confirms what is hard to undo:** a `work:admin` tool, revoking a
  device, refusing a pairing, minting a pairing code, allowing an agent's grant,
  switching `agents:grant` on, and widening the Unauthenticated row (local ADR 0059).
  The Refuse prompt expires after 2 minutes, and an unconfirmed Refuse keeps the device
  and raises an alert. A transition to Done asks for none.
- **Devbook decisions are human-only.** Approve and accept are not served over MCP,
  and `devbook_set_state` over MCP accepts `draft` only.
- **The Aspire web harness keeps no auth**, because it is not the installed app.
- **One personal user.** The current architecture assumes a single personal user and has no team-oriented authorization roles.
- **Credentials at rest are sealed by the OS.** Every third-party key or token the
  app stores is sealed under the signed-in Windows user with DPAPI, or in the
  platform secure store on Android. The settings files seal only the secret value
  and stay legible otherwise. No MCP credential is stored in plaintext since local
  ADR 0058 retired the loopback token. Local ADR 0030 has the threat model.

For the cloud service specifically, three inherited decisions apply:

- identity: `.devbook/arc42/adr/guidelines/0012-authentication-external-identity-providers.md`;
- authorization: `0013-authorization-zero-trust.md`;
- the error contract: `0017-http-error-contract-and-problem-details.md`.

## Configuration

```meta
related: [".devbook/arc42/adr/guidelines/0018-configuration-and-options-binding.md", ".devbook/arc42/adr/guidelines/0003-aspire-for-web-services.md", ".devbook/arc42/07-deployment-view.md#cloud-deployment-azure", ".devbook/arc42/07-deployment-view.md#provisioning-and-delivery", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md"]
```

Org ADR 0002 sets the rules: settings bind to validated options, Aspire parameters are the
source of settings and secrets, and a managed identity replaces a secret wherever the target
takes one.

- **Every options class is validated at start.** A class bound from configuration with
  `Bind` or `BindConfiguration` also chains `Validate` or `ValidateDataAnnotations`, and
  `ValidateOnStart()`. A bad setting stops the service as it starts, never on the first
  request that reads it. `OptionsValidationTests` scans `src/` and fails on a binding without
  both. It also refuses `Configure<T>(IConfiguration)`, which binds with no way to validate.
- **A few settings are still read raw.** The Notification Hubs, Web PubSub and Cosmos
  registrations read their keys from `IConfiguration` to decide whether to register at all.
  No options class carries them, so the scan cannot see them.
- **Some rules hold outside Development only.** A deployed sync service refuses to start
  without the owner's GitHub user id, both halves of the GitHub OAuth App, the Key Vault URI,
  and the connector's issuer and resource. A Development run defaults or mints each one.
- **The deployed sync service's settings are AppHost parameters.** `SyncDeployment.cs` in the
  AppHost declares them, in publish mode only:

  | Parameter | Sets | Kind |
  | --- | --- | --- |
  | `sync-owner-github-user-id` | `Owner__GitHubUserId` | required |
  | `sync-github-oauth-client-id` | `GitHub__ClientId` | required |
  | `sync-key-vault-uri` | `Modules__Sync__Tokens__KeyVaultUri` | required |
  | `sync-public-origin` | `Modules__Sync__Connector__Issuer`, and `…Resource` with `/mcp` | required |
  | `sync-owner-id` | `Owner__OwnerId` | optional, empty derives the owner |
  | `sync-notification-hubs-hub` | `Sync__NotificationHubs__Hub` | optional, `backlog` |
  | `sync-notification-hubs-send-connection-string` | `Sync__NotificationHubs__SendConnectionString` | required secret |
  | `sync-notification-hubs-manage-connection-string` | `Sync__NotificationHubs__ManageConnectionString` | required secret |
  | `sync-alert-email` | the exception alert's action group | required |

  A required parameter has no default, so a publish fails without it. Each environment sets the
  values under `Parameters:<name>` in the AppHost's configuration, and the secrets with
  `aspire secret set --environment`. `AppHostDeploymentModelTests` keeps the list level with the
  settings `infra/sync/main.bicep` gives the container.
- **Run mode declares none of them.** A run-mode parameter with no value holds its resource
  until someone answers the dashboard, which would stop every unattended `aspire start`. The
  Development run keeps its defaults, and `Program.cs` points the connector's issuer at the
  service's own endpoint.
- **Key Vault secrets are not parameters.** The token signing key and the GitHub OAuth client
  secret stay in Key Vault, read with the service's managed identity (local ADR 0058). The
  Notification Hubs connection strings are the only secret parameters, because that service
  takes no managed identity.
- **Nothing secret is committed.** The service's `appsettings.json` holds only defaults and
  explanations. A Development signing key lives in user-secrets.

## Testing

```meta
related: [".devbook/tech/testing.md#playwright", ".devbook/tech/tooling.md#aspire-cli", ".devbook/ai/03-test.md#browser-end-to-end-suite"]
```

Every test lives under `tests/`, following org ADR 0010 (`JSdotNet/app-defaults`,
`defaults/arc42/adr/0010-testing.md`). Unit, architecture and integration tests run without
Aspire. The browser suite, `tests/Backlog.EndToEndTests`, is the only one that runs through it.

| Step | The suite's global setup (`E2EAppHost`, an xUnit assembly fixture) |
| --- | --- |
| Before the first test | `aspire start --isolated`, detached, then `aspire wait` until `cosmos`, `storage`, `sync` and the three frontends are healthy, then until `sync` answers from Cosmos rather than 503 |
| Each test | reads a frontend's URL from `aspire describe`; no port is written down |
| After the last test | fails on any `aspire otel logs --severity Error` entry of any resource, and on any error line in `aspire logs <frontend>-browser-logs` of the three frontends, that no test declared, then `aspire stop` |

- **Isolated:** Aspire picks the ports and keeps the user secrets apart, so two worktrees
  can run the suite at once.
- **Declared errors:** a test that causes an error on purpose declares it by resource,
  log-id window and message. ConferenceDay stops `sync` while the phone still calls it,
  so the phone's resilience timeouts in that window are expected. The setup declares the
  harnesses' retries on the 503 `sync` answers before Cosmos is ready.
- **Gated:** nothing starts without `BACKLOG_E2E=1`. With `BACKLOG_E2E_ATTACH=1` the suite
  uses this worktree's running AppHost, counts only new errors, and leaves it running.
- **Not yet:** only the tracked browser that a `-browser-logs` child opens writes to its
  stream, and the suite drives its own Chromium, so the browser-log check reads empty
  streams. The suite is C# `Microsoft.Playwright` under xUnit, not `@playwright/test`.

## Observability

```meta
related: [".devbook/arc42/09-architecture-decisions.md"]
```

An application layer on the dashboard, reading errors and latency per project from
Application Insights, is not built (`.devbook/domain/insights/features.md#personal-productivity-dashboard`). Telemetry follows
`.devbook/arc42/adr/guidelines/0010-opentelemetry-observability.md`, wired once in
`Backlog.Aspire.ServiceDefaults` for services and MAUI hosts alike.

**Logging.** Every product log line is a `[LoggerMessage]` method on the type that logs it,
with a constant message template, as org ADR 0007 asks. A template keeps its values as named fields the dashboard can
query, and the generated method allocates nothing when the level is off.

```csharp
[LoggerMessage(Level = LogLevel.Warning, Message = "The MCP token broker refused grant {GrantId}: {Refusal}.")]
private static partial void LogGrantRefused(ILogger logger, Guid grantId, McpGrantRefusal refusal);
```

- **Enforced twice:** CA1848 (an `ILogger` extension call) and CA2254 (a template that is not a
  constant) are warnings under `src/`, so every build fails on them. `LoggerMessageRuleTests`
  scans the same sources, including the two MAUI heads the pull request build does not compile
  and the Razor components the analyzers cannot see. Tests may still call the extension
  methods.
- **Razor components** declare their methods in a `.razor.cs` code-behind, because the logging
  generator cannot see code the Razor generator wrote.
- **A level chosen at run time** is a `LogLevel level` parameter on a method whose attribute
  names no level.
- **Exception:** `Backlog.Modules.Sync.Api` and the two web harnesses use
  `LoggerMessage.Define`, also a constant template. The sync service sees two copies of the
  logging generator, and each would implement a `[LoggerMessage]` partial; the harnesses follow
  it.

## Results and Errors

```meta
related: [".devbook/arc42/adr/guidelines/0004-result-objects-for-expected-failures.md", ".devbook/arc42/adr/guidelines/0017-http-error-contract-and-problem-details.md", ".devbook/arc42/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md"]
```

An operation that can fail for a reason its caller must handle returns a `Result`, a
C# 15 union in `JSdotNet.Domain.Results`, from `src/Libraries/JSdotNet.Domain`
([local ADR 0079](adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md)). A fault nobody can anticipate stays an
exception.

```csharp
public union Result(Ok, Error);
public union Result<TValue>(Ok<TValue>, Error);

return await handler.Handle(command, ct) switch
{
    Ok<EntryDto>(var entry) => Show(entry),
    Error error => Explain(error),
};
```

- **Cases:** `Ok` for a success with nothing to hand back, `Ok<TValue>` for one with a
  value, and `Error` with its `Code`, `Message` and `ErrorType` for a failure.
- **Creating:** `Result.Success(...)` and `Result.Failure(...)`, or a plain
  `return value;` or `return error;`, which convert implicitly. `Failure` refuses
  `Error.None`.
- **Reading:** an exhaustive `switch` expression over the cases, with no `_` arm.
  **Why:** CS8509 is a build error here, so a new case breaks every switch that does
  not handle it.
- **Guarding:** a multi-step method switches on each step and goes on from the `Ok` arm
  in a local function:
  `return step switch { Ok<T>(var value) => await RestAsync(value), Error error => error };`.
  Inside a loop, the `Ok` arm's local function answers `null` and the loop returns the
  `Error?` the switch gave, when there is one. A union's own `Value` is the case it holds,
  typed `object?`, so it is never cast to a case. `ResultPayloadCastTests` fails on a cast
  such as `(Error)step.Value!` anywhere in `src/`.
- **Mapping to HTTP:** `ErrorType` picks the status of the Problem Details answer that
  guideline ADR 0017 defines. See **Errors at the sync edge** below.

- **Asserting:** a test reads the case with `Assert.IsType<Ok<T>>(result.Value).Value`
  or `Assert.IsType<Error>(result.Value)`.

- **Several statements per arm:** a switch expression over a local function per arm,
  never a `switch` statement with `case Ok<T>:` labels. **Why:** a statement compiles
  without the CS8509 check, so a new case would pass it unnoticed.
  `ResultSwitchStatementTests` fails on such a label anywhere in `src/`.

  ```csharp
  LastError = result switch
  {
      Ok<TaskSyncSummary>(var summary) => Completed(summary),
      Error error => Failed(error),
  };
  ```

Every project reads results this way. The class-based members `IsSuccess`, `Error`,
`Unwrap()` and `TryGetValue` are gone, and so are the `switch` statements the sync workers
and the MCP connector settings page used to branch with.

**Errors at the sync edge.** Every failure the sync service answers under `/api/sync` is an
RFC 9457 Problem Details body, as org ADR 0004 asks. The body carries
`type`, `title`, `status`, `traceId`, and for a handler's error also `detail` and the `code` a
client branches on.

| Failure | Answered by | Status |
| --- | --- | --- |
| A body missing a field its request record marks `[Required]` | built-in minimal-API validation (`AddValidation()`) | 400, with an `errors` extension |
| A body that is not JSON | the framework, through the exception handler | 400 |
| No valid device token | the bearer handler's challenge | 401 |
| A handler's `Error` | `SyncResults`, one switch over its code, then its `ErrorType` | 400, 404 or 409 by type; 401, 403, 413, 415, 429, 502 or 503 for named codes |
| An exception nobody expected | the exception handler | 500, without internals |

- **Validation stays at the edge:** the attributes say only that a field is present. What a
  value means, such as a device name the model accepts, stays with the handler and the model,
  which answer with their own code.
- **Proved per route:** `SyncProblemDetailsCoverageTests` reads every route the service maps
  and probes each one without a token, with an empty object and with a body that is not JSON.
  `SyncResultsProblemTests` renders every code in `SyncErrorCodes` under every `ErrorType`.
- **Routes with a contract of their own:** the OAuth authorization server answers RFC 6749
  error bodies and browser pages (local ADR 0058 §8). The GitHub callback is a browser
  redirect, `/mcp` answers JSON-RPC, and `/` describes the service. The coverage test pins
  this list, so a new root route must be placed on one side.
- **API reference:** in Development the service maps its OpenAPI document and renders it with
  Scalar at `/scalar`. A deployed service maps neither.

## Shared Data Types

```meta
related: [".devbook/arc42/12-glossary.md", ".devbook/domain/inbox/domain.md#inbox-item", ".devbook/domain/work/domain.task.md#task", ".devbook/domain/brain/domain.md#knowledge-note", ".devbook/domain/dev-pc-management/domain.md#machine-registry", ".devbook/domain/sessions/domain.session-log.md#session-log", ".devbook/domain/repositories/domain.md#repository-registry", ".devbook/domain/work/domain.md#roadmap-item-gathering"]
```

Each bounded context in `.devbook/domain` owns the shape, invariants, and lifecycle
of the types it exchanges. This chapter only names the types that cross container
boundaries, which makes them an architectural concern:

| Type | Owning aggregate |
|---|---|
| **InboxItem** | `.devbook/domain/inbox/domain.md#inbox-item` |
| **TaskItem** (ubiquitous term: Task) | `.devbook/domain/work/domain.task.md#task` |
| **KnowledgeNote** | `.devbook/domain/brain/domain.md#knowledge-note` |
| **RoutingRule** | Not yet modeled in `.devbook/domain` — tracked in `.devbook/arc42/11-risks-and-technical-debt.md` |
| **MachineRegistration** | `.devbook/domain/dev-pc-management/domain.md#machine-registry` |
| **SessionLog** | `.devbook/domain/sessions/domain.session-log.md#session-log` |
| **RepositoryRegistration** | `.devbook/domain/repositories/domain.md#repository-registry` |

**Effort** (`.devbook/domain/work/domain.md#effort`) is the one shared *scalar*
rather than a shared type. It appears in three places:

- on tasks;
- on devbook chapters, as the `effort` field of a `meta` block, emitted into the
  knowledge graph as a number;
- as the arithmetic rollup a roadmap item reports over what it gathers.

It is architectural only because the same unit has to mean the same thing in all
three places.

The cloud service persists only sync-oriented state derived from these types, as
the glossary's *Thin cloud* says (`.devbook/arc42/12-glossary.md#terms`).
[Storage and Sync](#storage-and-sync) lists its Cosmos containers, and capture
files sit beside them in the `attachments` blob container (local ADR 0014).

## Published languages

```meta
related: [.devbook/arc42/05-building-block-view.md]
```

| Contract owner | Published language / contract | Used by |
|---|---|---|
| Capture | `.devbook/domain/capture/domain.md#itemcaptured` | Inbox |
| Inbox | `.devbook/domain/inbox/domain.md#itemtriaged` | Work, Brain |
| Work | `.devbook/domain/work/domain.md#statuschanged`, `.devbook/domain/work/domain.md#taskprojected`, `.devbook/domain/work/domain.md#taskcompleted`, `.devbook/domain/work/domain.md#roadmapitemscheduled` | Insights (not built) |
| Work | `.devbook/domain/work/domain.md#aiworklogged` | Insights |
| Work | `.devbook/domain/work/domain.plan.md#roadmap-tag` | Devbook |
| Devbook | The devbook convention (local ADR 0016) and the [planning fields](../domain/devbook/domain.md#shared-value-objects) a chapter carries | Brain, Work |
| Devbook | The devbook database of each registered repository, read through Devbook's reader (local ADR 0015) | Brain, read-only, for the [Lobes atlas](../domain/brain/features.md#lobes-atlas); Repositories, read-only, for [portfolio technology adoption](../domain/repositories/features.md#portfolio-technology-adoption) (not built) |
| Dev PC Management | `Machine`, `MachineId` and `IMachineRegistry` in `Backlog.Modules.DevPc.Abstractions`, under `.devbook/domain/dev-pc-management/domain.md#machine` (local ADR 0073 §7) | Insights, for its machine filter |
| Dev PC Management | `.devbook/domain/dev-pc-management/domain.md#machinestatuschanged`, `.devbook/domain/dev-pc-management/domain.md#complianceupdated` | Insights (not built) |
| Repositories | The pull request contract (`.devbook/domain/repositories/domain.md#pull-request-status`, `.devbook/domain/repositories/domain.md#readiness-verdict`, `.devbook/domain/repositories/domain.md#merge-command`), through `IPullRequests` in `Backlog.Modules.Repositories.Abstractions` (local ADR 0042) | Work through adapters, Sessions through the shell |
| Work | `ITaskLookup` in `Backlog.Modules.Work.Abstractions` (local ADR 0042 §9), from a session id or a pull request to its task | The desktop shell, for Repositories' and Sessions' screens |
| Notifications | `INotifications`, `INotificationAnswerHandler` and `NotificationDraft` in `Backlog.Modules.Notifications.Abstractions`, under `.devbook/domain/notifications/domain.md#notification` | Sessions, Sync, Devbook, Work |
| Work | `ITaskItems`, `ITaskStore` and `ITaskChangeSignal` in `Backlog.Modules.Work.Abstractions` (local ADR 0056 §2) | The Calendar, through an adapter, for its Tasks layer |
| Events | The events read contract: `IKnowledgeEventReader` in `Backlog.Modules.Events.Abstractions`, which answers the decided events and their key dates, under `.devbook/domain/events/domain.md#knowledge-event` (local ADR 0050) | The Calendar, through an adapter, for its Events layer |
| Events | `IKnowledgeEventReplication` and `IEventAttachmentRequests` in `Backlog.Modules.Events.Abstractions`, under `.devbook/domain/events/domain.md#knowledge-event` and `.devbook/domain/events/domain.md#attachment-request` (local ADR 0050) | Sync, through `Backlog.Modules.Sync.Adapters` |
| Sync | The replica protocol: the routes and DTOs in `Backlog.Modules.Sync.Abstractions` (`SyncRoutes`, `DataTransferObjects`), under `.devbook/domain/sync/domain.md#change-precedence` | Work, Sessions, Devbook, Inbox, Events |

## Strategic rules

```meta
related: [.devbook/arc42/05-building-block-view.md]
```

- Only the owning context defines a published language. Consumers conform to it and never reach into the supplier's aggregate shape.
- `Work` splits the word *priority* on purpose, as an invariant between its two
  aggregates (local ADR 0073 §1). A task owns its **status and execution
  priority**. A plan owns **planning priority and sequence**. Neither writes or
  derives the other's value. A roadmap item may name the task that executes it. A
  plan also holds work with no task yet, so the plan is stored rather than projected.
- `Inbox` publishes `ItemTriaged` and `Work` conforms to it, in-process
  rather than by an asynchronous event. The payload is a DTO in the Inbox's
  Abstractions, handed over the `IInboxBacklogTarget` port. The Inbox's own
  adapter answers that port over Work's `ITaskItems`, and the Inbox module's
  `InboxEntryText` is the only place an inbox item becomes entry text, written in
  Work's published grammar. Neither module references the other's implementation.
- A capture reaches the Inbox in one of two ways:
  - **From another device**, as a `capture`-kind document on the sync replica
    (`.devbook/arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md`).
  - **From a source monitor on the desktop** (a YouTube channel, a website),
    in-process and without the replica. It delivers through the same
    `IInboxIntake` port the sync path hands `capture`-kind documents to.

  Both use the same deterministic per-entry id, so idempotency belongs to the port.
- `Work` and `Brain` are a deliberate `Partnership`: both
  keep only foreign ids, and the [Cross-Linking](../domain/brain/domain.md#cross-linking) service coordinates the links.
- `Brain` is downstream of `Devbook` as a Customer/Supplier, not a Shared Kernel
  (local ADR 0040). It conforms to the devbook convention and reads, indexes and
  renders its notes through Devbook's machinery. A need of its own enters through
  a hook Devbook offers, and Devbook knows no PARA, area or capture. Its repo links
  run one way, into a repository chapter, and its backlinks are read from the
  owner's Brain, never written into the repository. Its [Lobes atlas](../domain/brain/features.md#lobes-atlas) reads the
  devbook of every registered repository through Devbook's reader: a read, never a write.
- A plan in `Work` **totals** what it does not **own**. Story-point `effort` is
  registered on tasks and on devbook chapters. A
  [roadmap tag](../domain/work/domain.plan.md#roadmap-tag) is the vocabulary a task's picker
  offers and a devbook chapter names in its `roadmap` list. A plan gathers
  tasks and chapters by tag and by direct reference and adds up their effort. It registers no effort.
- No context owns a technology baseline (local ADR 0073 §5). A repository's
  technologies, their ratings and approved versions are its devbook `tech/` folder;
  `Repositories` reads them across the portfolio through Devbook's reader,
  and the tools a machine must have are `Dev PC Management`'s tool catalog.
- `Insights` is an observer context. It measures personal and AI-assisted work from
  what the other contexts publish and hold, and writes into none of them: it never
  changes backlog status, plans, agent sessions (`Sessions`), or repository state.
- `Repositories` holds each registered repository's named
  [environments](../domain/repositories/domain.md#environment), each with a launch link, and a
  [no-repository group](../domain/repositories/domain.md#no-repository-group) for a destination
  that belongs to none. It stores no credential, only where one is kept.
- `Sessions` is the single owner of the agent-session record. No other context
  models agent sessions.
- `Sessions` publishes no domain event and owns no row of the
  published-language table (it only uses Sync's replica protocol). Its
  Dev PC Management and stalled-alert edges stay dashed. Two infrastructure adapters read it directly, as Customer/Supplier
  reads rather than published contracts:
  - for `Insights`, the
    [Session Log](../domain/sessions/domain.session-log.md#session-log);
  - for `Work`, the [session state](../domain/sessions/domain.session-log.md#session-state) a task's
    work badge shows.

  That is why those two edges draw solid without a table row. When the stalled alert
  is built, or Sessions publishes an event, the event goes
  into `.devbook/domain/sessions/domain.md` and that table in the same change.
  The pull requests its sessions open are Repositories'.
- `Repositories` is the single owner of pull request state
  (`.devbook/arc42/adr/0042-repository-management-owns-pull-request-state.md`).
  It owns each pull request's
  [status](../domain/repositories/domain.md#pull-request-status), its
  [readiness verdict](../domain/repositories/domain.md#readiness-verdict), its stack,
  the [merge commands](../domain/repositories/domain.md#merge-command) and the one
  cache. It is the one place an archived repository's pull requests are skipped.
  Every reader goes through its contract:
  - `Work`, for a task and for a goal, through an adapter that answers its own
    port, so it never references Repositories;
  - the pull requests pane, the session card and a task's side panel through the
    desktop shell, which composes them.

  No module screen reads pull request state from the GitHub adapter or sends a
  merge command there. The reverse question, which task a session or a pull request
  belongs to, is `Work`'s lookup. The shell asks it, so no two contexts
  form a cycle. The pull request activity history that the dashboard
  and `Insights` read is a different question and stays outside this rule.
- A `Sessions` [Environment](../domain/sessions/domain.md#environment) is not an
  [`Repositories` Environment](../domain/repositories/domain.md#environment), and not a
  `Dev PC Management` [Machine](../domain/dev-pc-management/domain.md#machine). The two words
  collide across three contexts and the concepts do not. Each context defines its
  own under `## Ubiquitous Language` in its `domain.md`, and no aggregate holds
  another context's identity for it. The Sessions Environment's `EnvironmentId` is
  the product-wide device identity issued by the shared kernel
  (`.devbook/domain/work/domain.md#device`). No bounded context owns that identity.
  `Dev PC Management` owns the Machine and builds it over the same identity (local
  ADR 0073 §7), so an `EnvironmentId` names a Machine's `MachineId`, while Sessions
  holds no Machine.
- `Work`'s goals read each thing they name from its owner on every reading,
  Work's own task and plan included. A goal names them by these identities:
  - a task by its id;
  - a plan by its [plan tag](../domain/work/domain.plan.md#roadmap-tag);
  - a pull request by its repository and number;
  - a session by its agent and session id.

  An impediment holds back tasks, pull requests and plans by the same
  identities. The task and the plan know no goal or impediment: no task or plan
  field, tag, status or entry-text token names one, and attaching work to a goal
  changes nothing on it. A task's blocked mark is the task's alone and raises no
  impediment, and no task stores an impediment id
  (`.devbook/arc42/adr/0075-goals-merge-into-work-and-the-roadmap-draws-them.md`,
  which keeps the boundary of
  `.devbook/arc42/adr/0035-goals-and-impediments-replace-sprints.md` inside Work).

  A goal publishes no event; its edges out of Work are Customer/Supplier reads of
  Repositories and Sessions. The Sessions edge is local ADR 0037's.
- `Sync` carries other contexts' documents without interpreting them.
  It stores each one whole under its [Owner](../domain/sync/domain.md#owner), orders
  pushed copies by stamp and tombstone
  ([Change Precedence](../domain/sync/domain.md#change-precedence)), and hands them back.
  It reads no payload field. The merge into a device's store stays with the
  document's owner: Work, Sessions, Devbook, or the Inbox for a `capture`-kind
  document.

  A context that wants its documents on every device conforms to the
  replica protocol through an adapter in `Backlog.Modules.Sync.Adapters`. It never
  reaches into another context's documents on the replica.
- `Notifications` is downstream of `Sync` and upstream of every context that
  publishes (local ADR 0039). It conforms to the replica protocol for its
  `notifications` container, as Work, Sessions and Devbook do for theirs. The
  contexts that publish depend on `Backlog.Modules.Notifications.Abstractions`, the
  way they depend on `Tasks.Abstractions`, and never on its module. Notifications
  reads no publisher's data: the context that owns a subject reports the end
  through `CloseForSubjectAsync`, and answers a probe at startup. The pairing
  question makes `Sync` both its supplier and a publisher. The two edges run
  through different parts: the desktop sync client carries the documents, and the
  pairing flow publishes the question.
- `Sessions` and `Work` supply each other through different parts, so the two
  edges make no cycle of modules. Sessions supplies the session
  state a task's work badge shows. Work supplies
  [filing a follow-up after an entry](../domain/work/features.task.md#filing-a-follow-up-after-an-entry),
  which the Sessions answer handler calls when the person approves a run with a
  follow-up.

  Sessions records the answer on the run; Work decides
  what the follow-up is born with. Both use infrastructure adapters, and
  neither module references the other. The follow-up is a task, never a session
  request (local ADR 0038 §1).
- `Events` keeps knowledge events only, attended to learn something
  (`.devbook/arc42/adr/0050-events-is-its-own-bounded-context.md`). It names
  what it links by these identities:
  - a task by its id;
  - a Brain note by its path from the Brain's root;
  - a Talk note by its Inbox note id, until the event is harvested. The harvest
    writes it into the Brain's inbox, links it there by path and archives it in
    the Inbox (local ADR 0073 §8), so a Talk note has one home.

  The links run one way. `Work` and `Brain` know no event, and no task or note
  field, tag or link names one. Its documents ride `Sync` as Notifications' do,
  on a replica container of their own that Sync never reads. The Calendar's Events
  layer reads Events' read contract through a port the Calendar owns. Events publishes no
  domain event.
- The Calendar is a composition, not a context (local ADR 0073 §6). It owns its grid, reads layers and owns no data
  (`.devbook/arc42/adr/0055-calendar-is-a-surface-of-its-own-that-reads-layers.md` and
  `.devbook/arc42/adr/0056-the-calendar-owns-its-grid-and-tasks-is-one-layer.md`).
  `Work` answers two layer ports of the [Calendar](../domain/calendar/context.md), the Tasks
  and the Plans layer, and `Events` one, each through an adapter. All three ports
  are built.

  Its writes go back through the source. The Calendar references no source and no
  source references it, so the edges make no cycle. The map draws one line from
  each source to the Calendar; the ports and adapters behind each are its
  [dependency table](../domain/calendar/context.md#dependencies).
