# Sessions

```meta
index: root
type: context
c4: [backlog.desktop.sessions]
related: [.devbook/arc42/05-building-block-view.md#desktop-app, .devbook/arc42/adr/0042-repository-management-owns-pull-request-state.md]
```

The Sessions context owns the record of what the AI coding agents have been doing. It
says which sessions an environment has run and which agent ran each one. It also says
where each worked, when it was last active, and whether it is still going. It owns no
work item, machine or repository. Each of those belongs to a supplier context, and this one holds only the
identifier it was given.

```mermaid
flowchart LR
    Session[Agent Session] -->|leaves| Records[Agents' records]
    Records --> Log[Session Log]
    Replica[Another machine's records] -->|replication| Log
    Updates[Collections MCP updates] -.->|optional enrichment| Log
    Person -->|click| Request[Session Request]
    Request --> Dispatcher
    Dispatcher -->|starts| Session
```

It is a **read model over evidence somebody else wrote.** The agents leave records
on the environments they run on; this context reads them and says what they mean. It
never starts, stops or names a session. That is why nothing here is a command. The
[Session Log](domain.md#session-log) aggregate has no invariant about state
transitions, because a session's state is derived on every reading, not advanced.

One record here is not evidence: a [Session Request](domain.md#session-request) asks
for a session that does not exist yet. A person creates it with a click, and a
dispatcher outside this context starts the session (local
[ADR 0038](../../arc42/adr/0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md)).
The request is the context's one command, and it still never starts a session itself.

Two more records are sent by sessions about themselves (local
[ADR 0051](../../arc42/adr/0051-scheduled-runs-and-loop-sessions-report-to-backlog-over-mcp.md)).
A scheduled run reports its start and finish to the
[Schedule Register](domain.md#schedule-register). A loop session checks in with the
[Loop Register](domain.md#loop-register), whose answer carries the pause, resume or stop the
person set. The loop obeys it, so this context still never stops a session. Both are read with
the agents' records, never instead of them.

An optional Collections MCP can add a second kind of evidence: sanitized activity
updates that a configured session reports as it moves. Those updates are an
**enrichment layer**, not a second authority. They say more about what a known
session was doing; they do not decide that a session existed in the first place.

Records can also **travel between the person's own machines**, so the environment
that ran a session need not be the one they are sitting at. That is replication, not
a third kind of evidence; the [Session Log](domain.md#session-log) says what does and
does not change when records replicate.

"Which agent, in which repository, for how long" is this context's question. "How is
this PC configured" is [Dev PC Management](../dev-pc-management/domain.md#machine-registry)'s,
and that context models no sessions.

Pull requests are outside it too. A session or a delivery run often opens one, but
whether it is ready, the stack it sits in and the commands that merge it are
[Repositories](../repositories/context.md)'s. That includes the
[pull requests pane](../repositories/features.md#pull-request-readiness)
and its merge and re-run acts.

A session's detail panel shows, on each pull request the session produced, the
[readiness verdict](../repositories/domain.md#readiness-verdict) that
context publishes. The desktop shell composes that card, so this context holds only
the pull request's number and references nothing of Repositories. Local
[ADR 0042](../../arc42/adr/0042-repository-management-owns-pull-request-state.md#6-the-pull-requests-pane-and-the-session-card-read-the-contract)
decides it. The shell composes the pane, which reads Repositories'
contract, and its flag is declared as `RepositoriesFeatures.PullRequests`.

## Sessions area

```meta
type: feature-flag
key: sessions
default: on
related: [".devbook/domain/sessions/features.md#turn-the-area-off"]
```

Turning it on shows the Sessions segment and its list in the Home shell. Switching it
off withdraws the area everywhere else too:

- the `list_sessions` and `list_run_usage` tools and the eight delivery-surface operations
  leave the MCP endpoint;
- the scheduled-run report tools and `check_in` leave it too, and the Schedules page, the
  Agents section and their alerts go (local
  [ADR 0051](../../arc42/adr/0051-scheduled-runs-and-loop-sessions-report-to-backlog-over-mcp.md));
- the dashboard's hours worked and the roadmap's actual hours stop reading agent
  activity.

It is on by default and marked `DEV`, the settings screen's mark for a feature still
under construction
([Feature Enablement](../../arc42/08-crosscutting-concepts.md#feature-enablement)).
The key is `SessionFeatures.Sessions` in the Sessions module. Its string is the one
`DevPcFeatures` used, so a choice a person already stored still applies. The settings
screen lists it from the feature catalog in `AppFeatures.cs`, and a person's choice is
kept in `features.json` beside the app's other per-device choices. It is retired when
the Sessions area leaves `DEV`.

## Session requests

```meta
type: feature-flag
key: session-requests
default: off
related: [".devbook/domain/sessions/features.md#start-a-session-from-an-entry", ".devbook/arc42/adr/0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md"]
```

Turning it on offers a queue icon on an entry and on a plan's roadmap item, marks each
plan chip on the Tasks filter bar whose plan waits for a session, and shows the filter
bar's session queue. It maps `GET /session-requests/wait` on the MCP listener and
records each dispatcher's wait there as contact, and adds the tools a dispatcher claims
and reports with. Off, the action, the marks and the queue are not shown, the route
answers `404` and records nothing, and the tools leave the endpoint.

It is off by default while the dispatchers are built
([Feature Enablement](../../arc42/08-crosscutting-concepts.md#feature-enablement)).
The repository owner decides when it turns on. It is retired once the Manager skill
has shipped and the feature leaves `DEV`.

## Over MCP

Agents reach this context through the [MCP channel](../../arc42/05-building-block-view.md#mcp-channel), `Backlog.Infrastructure.Mcp` (local ADRs 0012, 0073 §6).

- `SessionTools`: `list_sessions`.
- `SurfaceTools`: the delivery surface, `start_run`, `update_stage`, `set_run_context`, `record_prompt`, `get_run`, `list_runs`, `finish_run` and `open_dashboard`.
- `UsageTools`: `list_run_usage`. [Insights](../insights/context.md#over-mcp) reads run usage; Sessions owns it.
- `ScheduleTools`: `report_schedule_run` (local ADR 0051).
- `LoopTools`: `check_in`.
- `SessionRequestTools`: `claim_session_request`, `mark_session_request`, `list_session_requests`, `claim_delivery`, `mark_delivery` and `list_deliveries`, behind the [`session-requests`](#session-requests) flag (local ADRs 0038, 0041).

Every group but `SessionRequestTools` is behind the [`sessions`](#sessions-area) flag. `TrackerTools`, a [Work](../work/context.md#over-mcp) group, composes the two contexts: its `link_session` tells this context's request queue that a session picked an entry up.
