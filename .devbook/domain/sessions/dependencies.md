# Sessions

```meta
type: dependencies
related: [.devbook/architecture/05-building-block-view.md, .devbook/domain/sessions/domain.session-log.md#agent-session, .devbook/domain/sessions/domain.md#machine-registry, .devbook/domain/sync/context.md, .devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md, .devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md, .devbook/architecture/adr/0096-entry-text-import-and-the-roadmap.md, .devbook/architecture/tdr/0004-the-side-panel-reads-sessions-outside-ilinkedsessionstates.md]
```

> Dependencies this bounded context has on other bounded contexts or modules, and
> known dependents. Use explicit DDD relationship semantics, integration mechanism
> details, and contract references.

## Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| Claude desktop app (session store) | Conformist (Sessions = downstream, read-only) | File read, read-only | None published. The format is the desktop app's private, undocumented one. | The open sessions and their sidebar names. **Built.** |
| Claude Code (status line reading) | Conformist (Sessions = downstream, read-only) | File read, read-only | None published. The file is in [ADR 0094 §13](../../architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md#13-the-app-measures-capacity). | An account's weekly percentage and reset time, for the [Capacity Reading](domain.md#capacity-reading). **Built.** |
| Collections MCP | ACL (Sessions = customer) | MCP call, optional | `.devbook/domain/sessions/domain.session-log.md#session-activity-stream`, `.devbook/domain/sessions/domain.md#session-activity-publishing` | Reported milestone activity over the local record. **Planned.** |
| Shared kernel device identity | Shared Kernel | Shared kernel type | `.devbook/domain/work/domain.md#device` | The device identity a [Machine](domain.md#machine) is built over. **Built.** |
| Repositories | Conformist | None for the recorded string; an in-process lookup for the clone | `.devbook/domain/repositories/domain.md#repository-registry` | The repository's form of a `Working Location`. |
| [Repositories](../repositories/domain.md#readiness-verdict), for pull request state | Customer/Supplier (Sessions = customer) | Composed by the desktop shell | `.devbook/domain/repositories/domain.md#readiness-verdict`, `.devbook/domain/repositories/domain.md#pull-request-status` | Each produced pull request's verdict. |
| [Sync](../sync/context.md) | OHS + Published Language (Sync = supplier) | Replication through the sync service | `SessionRecord` and `SessionRecordEntry` in `Backlog.Modules.Sync.Contracts`; `.devbook/domain/sync/domain.md#session-record-key`; local ADR 0087 §6 | The session records of the person's other machines. |
| [Work](../work/features.task.md#filing-a-follow-up-after-an-entry) | Customer/Supplier (Sessions = customer) | In-process port call | `.devbook/domain/work/features.task.md#filing-a-follow-up-after-an-entry`, `.devbook/domain/work/requirements.task.md#filing-a-follow-up-after-an-entry` | Filing the follow-up an Approve + follow-up answer asks for. **Built.** |

- **Claude desktop app, the read:** The read keeps a session's ids, whether it is archived, its scheduled task, its last activity and its sidebar title, and nothing else. It never reads where the title came from, because the sidebar shows the title whichever source gave it. The file it reads and the properties it keeps are [Sessions adapters](../../architecture/05-building-block-view.md#sessions-adapters).
- **Claude desktop app, the need:** The store alone says which sessions the desktop app holds open, which the Open view lists ([Session View](domain.md#session-view)), and what its sidebar calls each one. A session row takes that name, and the pane reads its purpose, plan tag and plan state from it ([Session Title Reading](domain.session-log.md#session-title-reading)). Without it the transcript's title is read, which seldom carries a prefix, so most rows read Other.
- **Claude desktop app, the failures:** A missing store is ordinary: another OS, or no desktop app. An absent property reads as null, never as a default, so a record with no archived flag is never open. A format change costs the Open view, the scheduled section and the sidebar names, which fall back to the transcript's titles, but not the rest of the reading. Some running sessions, such as side sessions, have no record and are never open. The archived flag, scheduled task and sidebar title never travel: local ADR 0087's whitelist is unchanged.
- **Collections MCP:** The activity layers over the locally read session record without making the collection authoritative for whether a session exists. Sessions owns the meaning of the stream and translates to and from the MCP's stored shape. Missing configuration is ordinary. Reporting that is configured but unreachable reads as degraded rather than failed.
- **Sync, the machine names:** The name on a replicated record is the sending machine's reading of itself when it last reported. A renamed machine reads under its old name until it reports again, and a machine that never reported has no name here. A section is keyed on the machine id, so a stale label misnames a section and never splits or merges one.
- **Repositories, the recorded string:** It is the `owner/name` an agent wrote, held verbatim. The row is conformist and inert for this string: it is displayed, never resolved, so an unknown repository still reads correctly.
- **Repositories, the resolved repository:** The one question asked of that context is which registered clone contains this folder. The port can only answer, never register.
- **Repositories, pull request state:** A session's detail panel shows on each pull request it produced the same verdict the pull requests pane shows (local [ADR 0102 §11](../../architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md#11-every-reader-goes-through-a-port-of-its-own)). A task's side panel reads its linked pull requests through the same contract and cache. Sessions holds only the pull request's number and references nothing of Repositories, so the two form no cycle. The task card beside it comes from Tasks' lookup, which the shell asks too.
- **Sync:** This machine's session records go to the sync service, and the other machines' come back into the replicated session store ([Session Record Sync](../sync/context.md)). Sync keys a record by the machine that wrote it, so no machine overwrites another's, and carries only the whitelisted metadata. It never reads what a record says.
- **Tasks, the call:** The Personal Validation answer handler ([Sync and Notifications adapters](../../architecture/05-building-block-view.md#sync-and-notifications-adapters)) answers the call. It hands Tasks the gated entry (by id, or by plan and item), the person's words and the notification id. Tasks publishes `ITaskFollowUps` in `Backlog.Modules.Work.Contracts`, and neither module references the other.
- **Tasks, the answer:** An Approve + follow-up answer to the Personal Validation question files one follow-up entry after the gated entry, even when no orchestrator is running. Sessions interprets the answer and records it on the run; Tasks decides what the follow-up is born with. The follow-up is a task and never a session request (local ADR 0094 §1). When the gated entry is gone, the run records the approval with the person's words and no follow-up.

## Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| Insights | Customer/Supplier (Sessions = supplier) | In-process read through adapters | `.devbook/domain/sessions/domain.session-log.md#session-log` | Which agent worked where, and for how long. **Built.** |
| Work, the plan | Customer/Supplier (Sessions = supplier) | In-process read through adapters | `.devbook/domain/sessions/domain.session-log.md#activity-window`; for actual hours, `.devbook/domain/sessions/domain.md#human-turn` | A roadmap item's actual stretch and each day's actual hours. **Built.** |
| Tasks | Customer/Supplier (Sessions = supplier) | In-process read through an adapter | `.devbook/domain/sessions/domain.session-log.md#session-state` | The state of the sessions linked to a task. **Built.** |
| [Work, for its goals](../work/domain.goal.md#goal-attachment) | Customer/Supplier (Sessions = supplier) | In-process read | `.devbook/domain/sessions/domain.session-log.md#session-identity`, `.devbook/domain/sessions/domain.session-log.md#session-state`, `.devbook/domain/sessions/domain.session-log.md#working-location` | A session to attach to a goal. **Not built.** |
| [Insights](../insights/dependencies.md), the machine list | Customer/Supplier (Sessions = supplier) | In-process read of a published port ([Published languages](../../architecture/08-crosscutting-concepts.md#published-languages)) | `.devbook/domain/sessions/domain.md#machine-registry` | The machines its machine filter offers. **Built.** |
| [Repositories](../repositories/dependencies.md), the pull requests pane | Customer/Supplier (Sessions = supplier) | Project reference from `Backlog.Modules.Repositories.UI` ([ADR 0085 §5](../../architecture/adr/0085-solution-structure-modules-use-case-files-and-contracts.md#5-a-modules-projects)) | `IAgentSessionSource`, `IDeliveryRunEvidence` | The session a pull request came from, and its branch's published evidence. **Built.** |
| Insights | Customer/Supplier (Sessions = supplier) | In-process read | `.devbook/domain/sessions/domain.session-log.md#session-state` | What `stalled` means. **Not built.** |

- **Insights, the adapters:** Two adapters map this context's session and activity sources onto Insights' own ports, named in [Brain, Inbox, Insights and Dev PC adapters](../../architecture/05-building-block-view.md#brain-inbox-insights-and-dev-pc-adapters). The read is synchronous, of session facts since a horizon ([Session History](domain.md#session-history)), not a published event. It never uses the list's capped reading, because a count over that showed the session limit as every machine's total. The session adapter supplies machine id and name, assistant, started at and last activity, the sources it could not read, and whether the read fell short of its horizon.
- **Insights, replicated records:** Since records replicate, both ports also answer with sessions from the person's other machines, with no change on the consumer's side. A machine dimension keys on the machine id, and its name is the one that travelled on the record. The figures therefore widen when sync is switched on elsewhere. A record carries the runs and waits its gathering environment folded, so per-machine active and waiting time is measured for other machines too. What a session's spawned agents did stays local, so concurrency figures remain about this machine.
- **Insights, hours worked:** Insights' [Hours worked](../insights/features.md#hours-worked) part reads the same activity source through `IHoursWorkedSource` in `Backlog.Modules.Insights.Contracts`, answered by `AgentActivityHoursWorkedSource` in the module's `FileSystem/` folder. It draws the person's [working stretches](../work/domain.md#working-stretch) from each session's [human turns](domain.md#human-turn) and runs, as Work's plan side does. It relies on the instant of every human turn, carried on a replicated record too (local ADR 0096).
- **Work, the actual stretch:** A roadmap item's actual stretch falls back on the sessions linked to a task that recorded no start or no completion. `RoadmapItemRollupService` reads `IAgentSessionSource` since a horizon at the timestamps [reading depth](domain.md#reading-depth), so no transcript is opened, and joins on the session ids a task's projections carry. It relies on `started_at` and `last_activity_at` keeping their meaning, and on a session id being the same string the task was linked with. The horizon is the Session History retention, widened to the oldest such task's creation. A session no source still holds leaves the task's dates as Tasks recorded them.
- **Work, actual hours:** The roadmap axis reads the [actual hours](../work/domain.md#actual-hours) of each day from each session's [human turns](domain.md#human-turn) and runs, through the adapter local [ADR 0096 §11](../../architecture/adr/0096-entry-text-import-and-the-roadmap.md#11-the-axis-shows-the-hours-and-actual-hours-come-from-the-persons-turns) places. It relies on a run marking a stretch in which an agent was producing, and on the activity record carrying the instant of every human turn, as a replicated record does. A session whose agent does not record who made a turn carries none, and Roadmap counts nothing for it.
- **Tasks, the reading:** The adapter ([TDR 0004](../../architecture/tdr/0004-the-side-panel-reads-sessions-outside-ilinkedsessionstates.md)) maps the newest-per-agent reading onto Tasks' port. It reads at the timestamps [reading depth](domain.md#reading-depth) and joins on the session ids a task's projections carry. It relies on `running`, `stalled` and `finished` keeping their meaning, and on a session id being the string the task was linked with.
- **Tasks, the badge:** `stalled` means quiet past the threshold, which the badge words as "Quiet 30 min". A finished session old enough to have left the newest-per-agent reading is absent, unless the Claude desktop app still holds it open, and its badge then draws without a state. A record replicated from another machine reads `finished` once quiet and never `stalled`, so only this machine's sessions are ever highlighted.
- **Work, for its goals:** It reads by session identity, live and replicated records alike (local ADR 0097). It relies on `agent` plus `session_id` naming one session, and on the session id being the string a task was linked with. It also relies on the branch and resolved repository to find the pull request on the session's branch. It reads the state only to say whether the item is doing, never whether it is done.
- **Insights, the stalled alert:** Insights already reads this context for the dashboard; an alert on `stalled` is not built. A record from another machine carries no liveness marker, so it reads `finished` once quiet and never `stalled`. An alert on `stalled` would therefore fire only for sessions on the alerting machine; a consumer wanting more needs evidence for a machine it is not on.

## Notes

- **This context publishes no bounded-context domain event.** The planned Collections MCP integration is a
  module-level reporting path, not a published language into another bounded context.
  The consumers above read the Session Log through infrastructure adapters instead of
  subscribing to an event. When the stalled alert is wired up or Sessions begins publishing
  an event, it belongs in `domain.md` as a chapter and in the published languages of `.devbook/architecture/08-crosscutting-concepts.md#published-languages`.

- **`Environment` here is not the Environment context's Environment.** The two terms
  collide and the concepts do not; see [Environment](domain.md#environment).

- **Dev PC Management is neither a supplier nor a dependent.** Sessions models
  every agent session and owns the [Machine](domain.md#machine). Dev PC Management
  models how a PC is configured, and neither module references the other.

- **No dependency here crosses a boundary without a published language or an
  anti-corruption layer.** The planned Collections MCP path is an ACL, so the storage
  module never becomes the authority for session meaning. The first Repository
  Management row stays conformist because the string is held verbatim. The second
  reads Repositories' published pull request contract, through the shell.
  The first Insights row is a direct Customer/Supplier read of the Session Log's own published shape
  ([Session Log](domain.session-log.md#session-log)), so it needs no ACL.

- **Replicating session records is the one Sync row above.** Local ADR 0087 carries a
  record this context already wrote to another of the person's machines, where this
  context reads it again. [Sync](../sync/context.md) supplies that replica
  and its protocol, and nothing else: it is asked for no fact about a session and
  learns none of this context's language. Replication is not the Collections MCP;
  the [Session Log](domain.session-log.md#session-log) says why.
