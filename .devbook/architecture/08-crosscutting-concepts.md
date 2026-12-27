# 08. Cross-cutting Concepts

```meta
```

## Storage and Sync

```meta
related: [".devbook/architecture/02-constraints.md#technical-constraints", ".devbook/architecture/06-runtime-view.md#state-sync-and-webhook-forwarding", ".devbook/architecture/06-runtime-view.md#copilot-app-session-capture", ".devbook/domain/sync/context.md", ".devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md", ".devbook/architecture/adr/0088-what-rides-the-task-feed.md", ".devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md", ".devbook/domain/capture/domain.md#source-adapter", ".devbook/domain/sessions/domain.session-log.md#session-log", ".devbook/domain/work/features.goals.md#syncing-goals-and-impediments", ".devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md", ".devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md", ".devbook/architecture/adr/0101-events-its-own-context-and-its-map.md", ".devbook/architecture/06-runtime-view.md#talk-note-attach"]
```

- **Local-first, one canonical local store.** The desktop's own store is the single
  source of truth. Tasks live in one SQLite database, `backlog.db`, under the
  workspace root, with a task's content held as markdown text. Markdown is the
  content of a task, not the storage format. The roadmap plan is one document row
  in the same database. JSON files hold the workspace settings and feature flags,
  which are per-device.

  See `.devbook/architecture/adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md`. Three owners share the file and not the schema: Work (`tasks` and `work_plan`, which was `roadmap_plan` before local ADR 0085 §4) and the Inbox (`inbox_items`, `inbox_lists`, `inbox_groups`).
- **The Devbook is the other way round.** A repository's devbook folders stay markdown-canonical, and only the layer derived from them is a database. The app owns a task; the repository owns a devbook chapter, edited outside the app. See
  `.devbook/architecture/08-crosscutting-concepts.md#devbook-database`.
- **Repository paths are configurable.** A repo registry in `config/repos.json` holds them.

Optional cloud sync carries this state between a person's devices. Every kind rides the `tasks` container and reconciles by last-write-wins, unless its row says otherwise:

| State | Travels as | Reconciled by | Decision |
|---|---|---|---|
| Task aggregate | a task document in the `tasks` container | [last-write-wins](12-glossary.md#terms), whole document ([Task Sync](#task-sync)) | local ADR 0087 |
| Phone capture | kind `capture` in `tasks` | the desktop takes it into the Inbox and acknowledges it by tombstone; a tombstone beats a live copy whatever the stamps | local ADR 0087 §7 |
| Note | kind `note` in `tasks` | the later edit wins, in both directions | local ADR 0088 §8 |
| Roadmap plan | kind `work-plan` in `tasks`; `roadmap-plan`, its name before local ADR 0085 §4, is still read | last-write-wins on `work_plan.updated_at` | local ADRs 0088 §4 and 0085 §1 |
| Planning pace and working week | kind `planning-pace` in `tasks`, with a `workingWeek` key | last-write-wins | local ADRs 0088 §5 and 0096 |
| Repository registry | kind `repository-registry` in `tasks` | last-write-wins | local ADR 0088 §6 |
| GitHub accounts | kind `github-accounts` in `tasks`, never a token | last-write-wins | local ADR 0088 §7 |
| My Day preferences | kind `my-day-preferences` in `tasks`, written by a desktop and folded read-only by the phone | last-write-wins | local ADR 0088 §9 |
| Goal | kind `goal` in `tasks`, one document per goal under its own id | last-write-wins per goal on its `updated_at` | local ADR 0088's arrangement, local ADR 0097 |
| Impediment | kind `impediment` in `tasks`, one document per impediment under its own id | last-write-wins per impediment on its `updated_at` | local ADR 0088's arrangement, local ADR 0097 |
| Session records | a record in the `sessions` container | not reconciled: one machine writes each ([Session Record Sync](#session-record-sync)) | local ADR 0087 |
| Remarks on devbook chapters | a remark in the `annotations` container | the task container's last-write-wins and tombstone terms | local ADR 0087 §8 |
| Devbook subject state | one document per subject in the `devbookSubjects` container, under an id every device derives alike | the later `updatedAt` wins whole, a tie changes nothing, and nothing is deleted | local ADR 0089 §14 |
| Autonomy record | one document per repository of kind `autonomy` in the `factoryConfigurations` container, under an id every device derives alike, one version holding the record as JSON; the factory configuration is committed in the repository and does not replicate | the later `updatedAt` wins whole, a tie changes nothing, and nothing is deleted; the desktop applies a pulled autonomy level only when it is lower and a person set it later, and shows a higher one as another device's | local ADR 0094 §22 |
| Knowledge event, event series and the `events` switch | a document in the `knowledgeEvents` container, kind `knowledge-event`, `event-series` or `events-area` (one per owner) | the later `updatedAt` wins whole, a tie changes nothing, and nothing is deleted | local ADR 0101 |
| Event attachment request | kind `event-attachment-request` in `tasks`, written by the phone | a desktop with Events on applies it, then tombstones it; others hold it | local ADR 0101, on ADR 0097 §7's terms |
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
  left on, none for the default branch. It also carries a kind (`comment`, `question`,
  `suggestion` or `flag`) and a quote of the passage the reader selected, at most
  1,000 characters. All three travel as optional members of its payload; a tombstone
  carries no body and no quote.
- **A devbook subject's workflow state is Devbook's own record too.** The state of
  a change proposal, a decision record or a debt record is kept as one JSON file
  per repository in `devbook-subjects/` under the storage folder. It travels on a
  remark's terms. It is never written into the chapter, so setting it commits nothing and
  works on a branch snapshot. See
  `.devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md`.
- **A repository's devbook is imported once per device.** The states and open
  `annotation` fences its default branch still holds arrive as subject states and
  remarks, and never over one the store holds. `devbook-imports/` under the
  storage folder records which repositories are done. Each device imports for
  itself, and every device derives the same ids, so two imports are one document.
  An imported state or remark keeps its authored time, which sits behind the push
  watermark of a device that has synced. See local ADR 0089 §15.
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
never reads the first's. None may sit under the workspace root: a per-machine cache carried by a file-sync product is the hazard `.devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md` removes.

The per-device JSON files sit in one of two folders under `%LOCALAPPDATA%`, which `AppDataPaths` in `Backlog.SharedKernel` names. `Backlog` is shared by every build, so a Debug head reads the same settings as the installed app. `Backlog.Debug` in a Debug build, and `Backlog` in a Release one, holds the files a Debug head must never share, such as the workspace pointer, the device identity, the feature flags and the logs.

A store whose file sits at one fixed path and is written synchronously reads and writes it through `JsonFileStore<T>`. A missing, locked or corrupt file reads as the store's default. A refused write keeps the change for the session and returns the store's own message. An empty document deletes the file. `ShellNavigationStore` and `ShellWindowStore` read through it and write through their queue. Other stores keep their own code, with the reason in a comment beside the class. The reasons include a write through a temporary file and a move, a value sealed with DPAPI, a root that can move, a copy kept as raw text (`StampedJsonFile`), and a project without a shared-kernel reference.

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
  - `connectorCredentials` holds the remote connector's client and refresh tokens (local ADR 0093 §19).
  - `assertionReplays` holds the spent device assertions (local ADR 0093 §16).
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
- **Never file-sync the local store.** The workspace root is a local folder, and multi-device use goes through the sync service, because a file-sync product corrupts the database ([local ADR 0087](adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md)).
- **Desktop works fully standalone.** The cloud connection is purely additive. The one qualification is a repository configured to read its knowledge from a branch rather than a clone. It needs the network to list the branch and the first time each area is opened, and reads offline afterwards. A repository with a clone is unaffected, and is what an install with no stored preference reads. See
  `.devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md`.
- **Local credential handling includes Copilot sessions** — desktop workers and
  GitHub Copilot App session adapters both run on the same machine. They pass local
  context (`session_id`, `worktree_path`, `branch`) without routing credentials
  through the optional Cloud Service.
- **Copilot capture vs. the session record** — capture creates Inbox, Tasks or Devbook items from session context; the session record (`.devbook/domain/sessions/domain.session-log.md#session-log`) is a separate monitoring concern.

## Change Notices

```meta
related: [".devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md", ".devbook/domain/events/features.md#events-pane", ".devbook/domain/inbox/features.md#work-the-queue-over-mcp", ".devbook/domain/sessions/features.md#re-read-on-request"]
```

An open page shows a write made elsewhere because the module that owns the data
raises a singleton notice on every save, whoever saves. The module's published port
holds its `Changed` on that notice. An MCP call runs in a desktop scope of its own,
and each window has its own scopes, so a scoped event would reach neither.

- **A page ignores its own writes.** The Tasks and Events panes mark their own saves
  and skip the notice they cause, so a reload never reads over a field being typed.
- **Every MCP write tool names its notice.** Each context's tool set, in its
  module's `Mcp/`, maps each tool not marked read-only to the notice that refreshes its
  pages, or the reason none does; the channel's catalog gathers them.
  `BacklogMcpToolsTests` fails for a write tool missing from it.
- **The exceptions are named in the sets.** The session request queue is polled every
  five seconds. The window tools change no data. The surface run tools do not refresh
  the Sessions pane, which reads its runs on request.

## Feature Enablement

```meta
related: [".devbook/architecture/04-solution-strategy.md", ".devbook/domain/devbook/features.md#repository-devbook-areas", ".devbook/domain/dev-pc-management/features.md#copilot-tool-catalog"]
```

- **Optional capabilities are switchable per installation.** Each of these can be turned
  on:
  - the individual knowledge areas;
  - system tools;
  - GitHub integration;
  - Copilot CLI.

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
related: [".devbook/architecture/09-architecture-decisions.md", ".devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md", ".devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md"]
```

Local ADR 0093 decides how each principal proves itself. It is built, and the table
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
  device and to recover (local ADR 0093 §15). Every sync call after that carries a
  30-minute device JWT. The device gets it by signing a `private_key_jwt` assertion
  with its non-exportable key (§16). `Backlog.Sync.Api` implements it:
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
  none by default (local ADR 0093 §13). The shared, question-hook and telemetry tokens are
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
  expire after 7 days unless renewed, and each mint cuts them to its scopes. Local ADR 0093 §12
  has the rules.
- **Windows Hello confirms what is hard to undo:** a `work:admin` tool, revoking a
  device, refusing a pairing, minting a pairing code, allowing an agent's grant,
  switching `agents:grant` on, and widening the Unauthenticated row (local ADR 0093 §13).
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
  ADR 0093 §10 retired the loopback token. Local ADR 0102 §7 has the threat model.

For the cloud service specifically, two inherited decisions apply:

- identity and authorization: `.devbook/architecture/adr/guidelines/0011-security.md`;
- the error contract: `.devbook/architecture/adr/guidelines/0009-http-api.md`.

## Configuration

```meta
related: [".devbook/architecture/adr/guidelines/0003-aspire-configuration-and-infrastructure.md", ".devbook/architecture/07-deployment-view.md#cloud-deployment-azure", ".devbook/architecture/07-deployment-view.md#provisioning-and-delivery", ".devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md"]
```

Org ADR 0003 sets the rules: settings bind to validated options, Aspire parameters are the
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
  secret stay in Key Vault, read with the service's managed identity (local ADR 0093 §16). The
  Notification Hubs connection strings are the only secret parameters, because that service
  takes no managed identity.
- **Nothing secret is committed.** The service's `appsettings.json` holds only defaults and
  explanations. A Development signing key lives in user-secrets.

## Shared Data Types

```meta
related: [".devbook/architecture/12-glossary.md", ".devbook/domain/inbox/domain.md#inbox-item", ".devbook/domain/work/domain.task.md#task", ".devbook/domain/brain/domain.md#knowledge-note", ".devbook/domain/sessions/domain.md#machine", ".devbook/domain/sessions/domain.session-log.md#session-log", ".devbook/domain/repositories/domain.md#repository-registry", ".devbook/domain/work/domain.md#roadmap-item-gathering"]
```

Each bounded context in `.devbook/domain` owns the shape, invariants, and lifecycle
of the types it exchanges. This chapter only names the types that cross container
boundaries, which makes them an architectural concern:

| Type | Owning aggregate |
|---|---|
| **InboxItem** | `.devbook/domain/inbox/domain.md#inbox-item` |
| **TaskItem** (ubiquitous term: Task) | `.devbook/domain/work/domain.task.md#task` |
| **KnowledgeNote** | `.devbook/domain/brain/domain.md#knowledge-note` |
| **RoutingRule** | Not yet modeled in `.devbook/domain` — tracked in `.devbook/architecture/11-risks-and-technical-debt.md` |
| **MachineRegistration** (ubiquitous term: Machine) | `.devbook/domain/sessions/domain.md#machine` |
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
the glossary's *Thin cloud* says (`.devbook/architecture/12-glossary.md#terms`).
[Storage and Sync](#storage-and-sync) lists its Cosmos containers, and capture
files sit beside them in the `attachments` blob container (local ADR 0087 §9).

## Published languages

```meta
related: [.devbook/architecture/05-building-block-view.md]
```

| Contract owner | Published language / contract | Used by |
|---|---|---|
| Capture | `.devbook/domain/capture/domain.md#itemcaptured` | Inbox |
| Inbox | `.devbook/domain/inbox/domain.md#itemtriaged` | Work, Brain |
| Work | `.devbook/domain/work/domain.md#statuschanged`, `.devbook/domain/work/domain.md#taskprojected`, `.devbook/domain/work/domain.md#taskcompleted`, `.devbook/domain/work/domain.md#roadmapitemscheduled` | Insights (not built) |
| Work | `.devbook/domain/work/domain.md#aiworklogged` | Insights |
| Work | `.devbook/domain/work/domain.plan.md#roadmap-tag` | Devbook |
| Devbook | The devbook convention (local ADR 0089 §2) and the [planning fields](../domain/devbook/domain.md#shared-value-objects) a chapter carries | Brain, Work |
| Devbook | The devbook database of each registered repository, read through Devbook's reader (local ADR 0089 §6) | Brain, read-only, for the [Lobes atlas](../domain/brain/features.md#lobes-atlas); Repositories, read-only, for [portfolio technology adoption](../domain/repositories/features.md#portfolio-technology-adoption) (not built) |
| Sessions | `Machine`, `MachineId` and `IMachineRegistry` in `Backlog.Modules.Sessions.Contracts`, under `.devbook/domain/sessions/domain.md#machine` (local ADR 0085 §3) | Insights, for its machine filter; the desktop shell, for the key of Dev PC's per-PC folder |
| Sessions | `IAgentSessionSource` and `IDeliveryRunEvidence` in `Backlog.Modules.Sessions.Contracts` | Repositories, for the session and the evidence of a pull request in its pane (local ADR 0085 §5) |
| Dev PC Management | `.devbook/domain/dev-pc-management/domain.md#machinestatuschanged`, `.devbook/domain/dev-pc-management/domain.md#complianceupdated` | Insights (not built) |
| Repositories | The pull request contract (`.devbook/domain/repositories/domain.md#pull-request-status`, `.devbook/domain/repositories/domain.md#readiness-verdict`, `.devbook/domain/repositories/domain.md#merge-command`), through `IPullRequests` in `Backlog.Modules.Repositories.Contracts` (local ADR 0102) | Work through adapters, Sessions through the shell |
| Work | `ITaskLookup` in `Backlog.Modules.Work.Contracts` (local ADR 0102 §11), from a session id or a pull request to its task | The desktop shell, for Repositories' and Sessions' screens |
| Notifications | `PublishNotification`, `CloseNotificationsForSubject`, `INotificationAnswerHandler` and `NotificationDraft` in `Backlog.Modules.Notifications.Contracts`, under `.devbook/domain/notifications/domain.md#notification` | Sessions, Sync, Devbook, Work |
| Work | `ListTasks`, `GetTask`, `SetTaskDue`, `SetPlannedHours`, `TaskView`, `ITaskStore` and `ITaskChangeNotice` in `Backlog.Modules.Work.Contracts`: four use cases, their read record and the change notice (local ADR 0099 §2, local ADR 0085 §6) | The Calendar, through an adapter, for its Tasks layer |
| Events | The events read contract: `ListDecidedEvents` in `Backlog.Modules.Events.Contracts`, which answers the decided events and their key dates, under `.devbook/domain/events/domain.md#knowledge-event` (local ADR 0101) | The Calendar, through an adapter, for its Events layer |
| Events | `IKnowledgeEventReplication` in `Backlog.Modules.Events.Contracts`, which answers Sync's `IEventReplication` from the module's `Sync/` with the events and the phone's attachment requests, under `.devbook/domain/events/domain.md#knowledge-event` and `.devbook/domain/events/domain.md#attachment-request` (local ADR 0101) | Sync, through `Backlog.Modules.Sync.Adapters` |
| Sync | The replica protocol: the routes and DTOs in `Backlog.Modules.Sync.Contracts` (`SyncRoutes`, `DataTransferObjects`), under `.devbook/domain/sync/domain.md#change-precedence` | Work, Sessions, Devbook, Inbox, Events |

## Strategic rules

```meta
related: [.devbook/architecture/05-building-block-view.md]
```

- Only the owning context defines a published language. Consumers conform to it and never reach into the supplier's aggregate shape.
- `Work` splits the word *priority* on purpose, as an invariant between its two
  aggregates (local ADR 0085 §1). A task owns its **status and execution
  priority**. A plan owns **planning priority and sequence**. Neither writes or
  derives the other's value. A roadmap item may name the task that executes it. A
  plan also holds work with no task yet, so the plan is stored rather than projected.
- `Inbox` publishes `ItemTriaged` and `Work` conforms to it, in-process
  rather than by an asynchronous event. The payload is a DTO in the Inbox's
  Contracts, handed over the `IInboxBacklogTarget` port. The Inbox's own
  adapter answers that port over Work's Tasks handlers, and the Inbox module's
  `InboxEntryText` is the only place an inbox item becomes entry text, written in
  Work's published grammar. Neither module references the other's implementation.
- A capture reaches the Inbox in one of two ways:
  - **From another device**, as a `capture`-kind document on the sync replica
    (`.devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md`).
  - **From a source monitor on the desktop** (a YouTube channel, a website),
    in-process and without the replica. It delivers through the same
    `IInboxIntake` port the sync path hands `capture`-kind documents to.

  Both use the same deterministic per-entry id, so idempotency belongs to the port.
- `Work` and `Brain` are a deliberate `Partnership`: both
  keep only foreign ids, and the [Cross-Linking](../domain/brain/domain.md#cross-linking) service coordinates the links.
- `Brain` is downstream of `Devbook` as a Customer/Supplier, not a Shared Kernel
  (local ADR 0092 §8). It conforms to the devbook convention and reads, indexes and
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
- No context owns a technology baseline (local ADR 0085 §1). A repository's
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
- `Sessions` publishes no domain event. Its one row of the published-language
  table is the Machine and the machine list, which Insights reads in-process;
  its records travel over Sync's replica protocol. Its stalled-alert edge
  stays dashed. Two infrastructure adapters read it directly, as Customer/Supplier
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
  (`.devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md`).
  It owns each pull request's
  [status](../domain/repositories/domain.md#pull-request-status), its
  [readiness verdict](../domain/repositories/domain.md#readiness-verdict), its stack,
  the [merge commands](../domain/repositories/domain.md#merge-command) and the one
  cache. It is the one place an archived repository's pull requests are skipped.
  Every reader goes through its contract:
  - `Work`, for a task and for a goal, through an adapter that answers its own
    port, so it never references Repositories;
  - the pull requests pane, which is Repositories' own screen;
  - the session card and a task's side panel through the desktop shell, which
    composes them.

  No module screen reads pull request state from the GitHub adapter or sends a
  merge command there. The reverse question, which task a session or a pull request
  belongs to, is `Work`'s lookup. The shell asks it, so no two contexts
  form a cycle. The pull request activity history that the dashboard
  and `Insights` read is a different question and stays outside this rule.
- A `Sessions` [Environment](../domain/sessions/domain.md#environment) is not an
  [`Repositories` Environment](../domain/repositories/domain.md#environment), and not the
  [Machine](../domain/sessions/domain.md#machine) that Sessions also holds. The word
  Environment collides across two contexts and the concepts do not. Each context defines its
  own under `## Ubiquitous Language` in its `domain.md`, and no aggregate holds
  another context's identity for it. The Sessions Environment's `EnvironmentId` is
  the product-wide device identity issued by the shared kernel
  (`.devbook/domain/work/domain.md#device`). No bounded context owns that identity.
  `Sessions` owns the Machine and builds it over the same identity (local
  ADR 0085 §3), so an `EnvironmentId` names a Machine's `MachineId`.
  `Dev PC Management` holds no Machine: the host hands it a key for the PC's own folder.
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
  (`.devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md`,
  which keeps the boundary of
  `.devbook/architecture/adr/0097-goals-and-impediments-replace-sprints.md` inside Work).

  A goal publishes no event; its edges out of Work are Customer/Supplier reads of
  Repositories and Sessions. The Sessions edge is local ADR 0097's.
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
  contexts that publish depend on `Backlog.Modules.Notifications.Contracts`, the
  way they depend on `Work.Contracts`, and never on its module. Notifications
  reads no publisher's data: the context that owns a subject reports the end
  through `CloseNotificationsForSubject`, and answers a probe at startup. The pairing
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
  request (local ADR 0094 §1).
- `Events` keeps knowledge events only, attended to learn something
  (`.devbook/architecture/adr/0101-events-its-own-context-and-its-map.md`). It names
  what it links by these identities:
  - a task by its id;
  - a Brain note by its path from the Brain's root;
  - a Talk note by its Inbox note id, until the event is harvested. The harvest
    writes it into the Brain's inbox, links it there by path and archives it in
    the Inbox (local ADR 0085 §3), so a Talk note has one home.

  The links run one way. `Work` and `Brain` know no event, and no task or note
  field, tag or link names one. Its documents ride `Sync` as Notifications' do,
  on a replica container of their own that Sync never reads. The Calendar's Events
  layer reads Events' read contract through a port the Calendar owns. Events publishes no
  domain event.
- The Calendar is a composition, not a context (local ADR 0085 §2). It owns its grid, reads layers and owns no data
  (`.devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md` and
  `.devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md`).
  `Work` answers two layer ports of the [Calendar](../domain/calendar/context.md), the Tasks
  and the Plans layer, and `Events` one, each through an adapter. All three ports
  are built.

  Its writes go back through the source. The Calendar references no source and no
  source references it, so the edges make no cycle. The map draws one line from
  each source to the Calendar; the ports and adapters behind each are its
  [dependency table](../domain/calendar/context.md#dependencies).
