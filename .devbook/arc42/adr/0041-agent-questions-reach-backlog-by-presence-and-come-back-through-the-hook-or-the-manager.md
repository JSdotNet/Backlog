# ADR 0041: Agent questions reach Backlog by presence and come back through the hook or the Manager

```meta
date: 2026-12-21
related: [".devbook/arc42/adr/0103-dev-pcs-is-a-second-app-in-this-repository.md", ".devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md", ".devbook/arc42/adr/0024-claude-code-telemetry-arrives-on-the-mcp-listener.md", ".devbook/arc42/adr/0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md", ".devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/domain/notifications/context.md", ".devbook/domain/sessions/domain.md#question-relay", ".devbook/domain/sessions/domain.md#waiting-question", ".devbook/domain/sessions/domain.md#presence", ".devbook/domain/sessions/domain.session-log.md#session-state", ".devbook/domain/sessions/domain.invariants.md#question-relay", ".devbook/domain/sessions/requirements.md#answer-a-sessions-question-from-elsewhere", ".devbook/domain/sessions/features.md#answer-a-sessions-question-from-elsewhere"]
```

A question a Claude session asks is registered with Backlog through MCP `ask`, as a
**waiting question** of the Sessions context. The question always shows in the session
as well: the relay adds a second place to answer it and never replaces the session's
own. Backlog decides from the person's **presence** whether it publishes the question
as a notification at once or only after a delay. Whichever answer comes first wins. An
answer given in Backlog is delivered to the session as a message, through the
session-host port of ADR 0038 §4, which first ends a dialog still open. The relay sits
behind the existing `notifications` flag.

## Status

```meta
```

Accepted, 2026-10-29, when PR #1566 merged the `plan/question-relay` branch into
main. An unattended `execute-plan` run of the `+question-relay` plan drafted it on
2026-10-27, as the plan's `record-decision` item, from the agreed design note
*Backlog Question Relay* (revised 21 October 2026).
**Built:** the same merge brought presence, the waiting question, `ask`,
`get_answer` and `close`, the Manager deliveries, the hook script and its install.
Follow-ups landed as PR #1632 on 2026-11-02. Local ADR 0058 amends the hook's token
and the device an answer carries ([History](#history)). The 2026-11-26 amendment of §3,
delivery through the session-host port, is proposed by the `agent-factory` plan and
not yet built. The 2026-12-07 amendment of §1 to §3 is proposed and built in the same
pull request: the dialog always opens, the hook no longer holds it, and every answer
from Backlog comes back as a delivery.

A **local** decision, numbered in the local sequence. Every bare ADR number below
means the local one. It amends ADR 0039's MCP tools and ADR 0038's wait route and
capacity rule, as [Amends](#amends) names them. The rest of both records stands.

## Context

```meta
```

**A session that waits on the person stops while they are away.** A Claude session
asks in one of two ways. It opens a question dialog (`AskUserQuestion`) mid-turn, and
the turn waits on it. Or it ends its turn with a question in prose, and the session
sits idle. Either way, nothing moves until the person is back at that desktop.

**Notifications already ask and wait.** ADR 0039 lets a desktop publish a question
and hear the answer from the phone or another desktop. The MCP server publishes
through it with `ask`, `get_answer` and `close`. What is missing is the decision of
*when* a session's question should leave the session, and a way to put the answer
back in.

**Asking elsewhere while the person is at the keyboard is noise.** A question the
person is about to answer in the session should not buzz their phone. Only the
desktop can tell whether they are at the keyboard.

**Asking elsewhere must add to the session, never replace it.** The person answers in
the session when they are at the desktop. Backlog is the alternative for when they are
not, so the question must still show in the session.

**Only a hook can answer a dialog, and only before it opens.** A `PreToolUse` hook
on `AskUserQuestion` may return the tool's answers in place of the dialog. Once the
dialog is open, no hook reaches it. A hook that waits for Backlog's answer must
therefore keep the dialog shut, which hides the question from the session. So an
answer from Backlog has to come back as a message. An idle session is woken only by a
new message.

**A dispatcher already reaches the sessions of its host.** ADR 0038's dispatcher
waits on a long poll on the MCP listener, and its session-host port can deliver a
message to any session the host runs.

## Decision

```meta
```

```mermaid
stateDiagram-v2
  direction LR
  [*] --> InSession: the session asks
  InSession --> Notified: escalate at passes
  InSession --> Answered: answered in the session or by a project manager
  Notified --> Answered: answered in the session or in Backlog
  InSession --> Closed: the session ends
  Notified --> Closed: the session ends
  note right of Notified: the question stays open in the session too
  Answered --> [*]
  Closed --> [*]
```

**Amended 2026-12-17: every question starts InSession.** The route sets only its
escalate at, at once while the person is away, so an away question passes through
InSession too. A project manager may answer it there while Backlog holds it (local
[ADR 0080 §3](0080-an-orchestrator-and-one-project-manager-per-repository-run-the-agents-inside-backlogs-limits.md#3-a-question-or-a-gate-goes-to-the-project-manager-first)).
The states are the [Waiting Question](../../domain/sessions/domain.md#waiting-question)'s.

### 1. A session's question is registered through MCP `ask` and Backlog picks the route

```meta
```

A question dialog, or a question in prose at the end of a turn, is registered with
Backlog through MCP `ask` with the session's id. The call creates a
[Waiting Question](../../domain/sessions/domain.md#waiting-question) in the Sessions
context and answers with its route:

- **Away.** The person is away when there has been no keyboard or mouse input for
  10 minutes, or while the screen is locked. A question asked then becomes a
  notification at once.
- **At the keyboard.** Otherwise the question stays in the session. Backlog keeps it
  quietly and publishes it only if it is still unanswered after 15 minutes.

**Amended 2026-12-07: the route picks when Backlog publishes, never whether the session
asks.** The `PreToolUse` hook registers a dialog's questions and returns at once with
no output, so the dialog opens on both routes. The hook never holds the dialog and
never answers it.

Backlog decides the route because only the desktop knows where the person is. The
caller passes the question and never a route. The away threshold and the notify delay
are desktop settings, with these defaults.

A dialog holds one to four questions. The relay publishes one notification per
question under the same session subject. In Backlog, the dialog is answered once all
of them are.

### 2. Coming back never takes a question back

```meta
```

A question that became a notification stays one when the person returns to the
keyboard, and stays answerable. Opening Backlog to answer it is input too, so such a
rule would close the question as the person reached for it. Answering in the session
closes it instead, and the notification then shows where it was answered.

### 3. The answer comes back through the hook or through a delivery

```meta
```

```mermaid
sequenceDiagram
  participant S as Claude session
  participant H as ask-backlog hook
  participant B as Backlog
  participant M as Dispatcher
  participant P as Session-host port
  S->>H: AskUserQuestion (pre)
  H->>B: ask(session, questions)
  B-->>H: route
  H-->>S: no output, so the dialog opens at once
  par the session asks
    Note over S: the dialog shows the questions
  and Backlog asks
    B->>B: notify, at once when away, after the delay otherwise
  end
  alt answered in the session
    S->>H: post
    H->>B: close(answered in the session)
    Note over B: withdraws a delivery not yet sent
  else answered in Backlog
    M->>B: GET /session-requests/wait
    B-->>M: delivery: session, question, answer
    M->>P: deliver(session, question and answer)
    P->>S: end the open dialog, as an interrupt does
    P->>S: message that starts a turn with the answer
  end
```

**Amended 2026-12-07: whichever answer comes first wins.**

- **Answered in the session.** The `PostToolUse` hook closes the question as answered
  in the session. When Backlog has already accepted an answer whose delivery no
  dispatcher has claimed yet, that close withdraws the delivery. The question stays
  Answered with Backlog's answers, and the stale answer never reaches the session. A
  claimed delivery is left to its dispatcher: it is being sent, and its own message
  reaches the hooks as a prompt that closes the same way. A delivery already sent is not
  undone. The session ending withdraws an unsent delivery, claimed or not.
- **Answered in Backlog.** Every answer Backlog accepts for a session's question, from
  a dialog or from prose, becomes a **delivery** for the session. A dispatcher claims
  it from the dispatch wait route and hands the answer to the port's **deliver**
  operation. No answer goes to a hook.

**Amended 2026-11-26: deliver must start a turn in an idle session.** An idle session
wakes only on a new message, so an adapter whose host can put a message in front of a
session without starting its turn does not meet the port. A delivery the port refuses,
or that fails, is never marked delivered: the dispatcher releases its claim, or lets its
lease run out, so the delivery stays pending, and the wait route hands it out again on a
later wait, to it or to any other dispatcher, until the port accepts it or the question
closes. How an adapter delivers is the adapter's, in its plugin, and not this record's.

**Amended 2026-12-07: deliver ends a dialog still open first.** No hook can fill a
dialog already showing. So deliver ends the open dialog the way the person's own
interrupt does. The dialog's tool call comes back rejected, and the message
`You asked: <question>. The answer from Backlog: <answer>` starts a turn that carries
the answer. A host that queues the message behind the dialog's turn has that turn
interrupted, so the message runs next; a delivery carries its question's kind, so only
a dialog's is ever an interrupt. How an adapter ends the dialog is the adapter's; this
record states only the requirement.

The dispatcher never answers a question itself and never writes its message from
anything but the stored question and the accepted answer. A session no dispatcher's
port can reach, such as a CLI session started outside any host, gets its answer only
in the session.

### 4. The desktop app ships the hook script and installs it beside the user-scope `backlog` server

```meta
```

The hook script is shipped and served by the Backlog desktop app, which writes it to
its own folder on every start, so it updates with the app. The hooks are installed
only at the user scope of the `backlog` MCP server registration of ADR 0012 §3, by
Backlog's own Settings › MCP server: in this person's Claude folder, and in each herdr
account folder the page lists ([ADR 0103](0103-dev-pcs-is-a-second-app-in-this-repository.md)
§9). Dev PC's tool list holds no `backlog` row. The hooks are written only once the
server entry is, and each names the script of the build that wrote it. A repository that registers the server in its
own `.mcp.json`, as this one does, lists no hooks in its project settings. User-scope
hooks already fire in every repository on the machine, so repository entries only
run each hook twice. They would also fire for every contributor, CI run and
sub-agent that checks the repository out, and fail with a hook error wherever no
release Backlog is installed. The `backlog-tools` plugin does not ship the script. A
person with no user-scope `backlog` registration gets no hooks; `ask` stays
idempotent per session and tool use, so hooks a person adds at a second scope do no
harm.

The hook holds the **Question hook** grant (ADR 0058 §3), whose id the app records in
its `settings.json`. On each call the hook asks the app's token broker for a 15-minute
token for that grant. The grant holds `notify:ask` alone, which reaches `notify`, `ask`,
`get_answer` and `close`, so a leaked token cannot call a write tool. The hook command
lines in Claude Code's settings stay as they were.

### 5. The relay sits behind the `notifications` flag

```meta
```

The relay adds no flag of its own. With `notifications` off, `ask` answers that
notifications are not available, as it does today. The dialog opens as always, and
the question stays in the session alone.

## Amends

```meta
```

This record amends, without rewriting them:

- **ADR 0039, the MCP tools** its Notifications context publishes through:
  - `ask` takes the session's id and a list of questions in the dialog's shape, or
    one free-text question. With a session, the call goes through the relay of §1
    and answers the route and the waiting question's id. Since 2026-12-07 it no
    longer answers a dialog wait. Without a session, it behaves as before.
  - `get_answer` holds the call for at most 55 seconds and answers the moment the
    owner accepts a reply. That keeps one call under Claude Code's two-minute
    background limit and five-minute idle limit for an MCP call. Since 2026-12-07 a
    call no longer marks a hook as waiting, and no answer is routed to a hook.
  - `close` also takes a waiting question's id, and gains three reasons:
    answered in the session, with the answers shown on every viewer; timed out;
    and session ended. Since 2026-12-07 the hook no longer sends timed out, which
    stays accepted for older callers. A close answered in the session, or for a
    session that ended, withdraws a delivery not yet sent.
- **ADR 0038, the dispatch wait route and its capacity:**
  - `GET /session-requests/wait` also hands out deliveries, as items of kind
    `delivery` with the session id, the question and the answer. A delivery comes
    before a new session request, because its session already holds a worktree. A
    delivery is claimed and marked through its own tools under the same two-minute
    lease, so the session request states stay as ADR 0038 records them.
  - A session waiting on a question counts as waiting, not working, so waiting
    sessions do not hold up the queue.

## Consequences

```meta
```

Positive:

- **A session no longer stops for good while the person is away.** Its question
  reaches the phone, and the answer gets back into the session.
- **The session always sees its own question.** The dialog opens on every route, and
  Backlog only adds a second place to answer it.
- **Nothing changes at the keyboard.** A question the person answers within the
  notify delay never leaves the session.
- **An idle session waits for free.** A prose question costs no model turn while it
  waits, because the dispatcher wakes the session only once an answer exists.
- **Any host can carry the answer back.** Deliver is one operation of the port, so a
  new host needs a new adapter, not a new decision.
- **The hook reaches every session with the server**, the plugin installed or not,
  and updates with the app.

Negative, and accepted:

- **Someone has to run a dispatcher.** Every answer from Backlog, a dialog's
  included, is a delivery. A delivery made while none runs waits in Backlog until one
  starts, or until the person answers in the session.
- **A delivery the host keeps refusing is retried until the question closes.** Each
  retry costs a wait and a claim, never a model turn in the session.
- **An answer from Backlog ends the open dialog.** The dialog's tool call comes back
  rejected, and the answer arrives as the next message instead.
- **The host may ask before an interrupt.** It may ask the person to approve
  interrupting a session the dispatcher did not start. The answer then waits for that
  approval, or until the person answers in the session.
- **A CLI session outside any host gets no answer from Backlog.** Its questions are
  notified, but the answer waits until the person answers in the session.

Neutral:

- **The Sessions context gains a waiting state.** An open waiting question makes a
  session read Waiting, which the context could not derive before.

## Rejected

```meta
```

- **Holding the dialog shut for an answer from Backlog**, the behaviour before
  2026-12-07. The question never showed in the session, and interrupting the wait made
  the tool call come back rejected.
- **An asynchronous hook that wakes the model with the answer.** It cannot fill a
  dialog already showing.
- **A question store of the relay's own.** Notifications already holds the question,
  its answer and its replay after a restart.
- **MCP channels to push the answer into the session.** They need a research-preview
  flag and a stateful MCP session. The port's deliver wakes an idle session without
  either.
- **Dropping a delivery the host refused.** The answer would be lost while the person
  believes it was given; a pending delivery is retried instead.
- **Holding the turn in a `Stop` hook.** A dispatcher answers a stopped session, so
  nothing needs to hold one.
- **Claude polling `get_answer` itself.** Each poll is a model turn. Ending the turn
  and being woken costs nothing while it waits.
- **Taking a question back when the person returns.** Opening Backlog to answer is
  input too, so the question would close as the person reached for it.
- **A flag of the relay's own.** The relay is part of asking through notifications,
  and a second switch would only add a combination nobody wants.
- **The hook in the `backlog-tools` plugin.** It would reach only sessions with the
  plugin installed, and would update with the plugin rather than with the app it
  talks to.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-21 | §4's amendment by ADR 0103 is built: Settings › MCP server writes the `backlog` registration and the hooks, in this person's Claude folder and each herdr account folder it lists. The Dev PC tool list holds no `backlog` row. | Plan `dev-pcs-app`, entry `cut-ties`: Dev PCs must run without Backlog, and a herdr account reads its own Claude folder. |
| 2026-12-20 | §4 amended by ADR 0103, proposed: Backlog writes its hooks and its `backlog` server registration from its own Settings, not from a Dev PC catalog row. | Dev PCs becomes an app of its own, and the hooks point at a script inside the installed Backlog app. |
| 2026-12-17 | The Decision diagram draws every question starting InSession, published once its escalate at passes, and answerable there by a project manager. The diagram drew an away question going straight to Notified, which the code never did. | Plan `code-comments-vs-devbook` entry 17, PR #2678: the Waiting Question's diagram was corrected to the code, and this record still drew the old flow. |
| 2026-12-07 | Proposed, §1 to §3 amended: the dialog always opens, because the `PreToolUse` hook registers the question and returns at once. Every answer from Backlog is a delivery, which ends a dialog still open first. An answer in the session, or the session ending, withdraws an unsent delivery. The dialog wait setting and its timeout are retired. | The person: the relay must be additive, never replace the in-session dialog. |
| 2026-11-26 | Proposed, §3 amended: an answer goes back through the deliver operation of ADR 0038's session-host port, which must start a turn in an idle session; a refused or failed delivery stays pending and is handed out again until one is accepted or the question closes. The record names no host. | Dispatch moves between hosts, and the answer path must not depend on one (plan `agent-factory`, item `adr-session-host-port`). |
| 2026-11-24 | The owner's notification exchange rejects an unpaired device's reply before it accepts it, so the question's notification stays answerable. The relay's own check (2026-11-18 row) stays as defence in depth, and both audit through the shared `DroppedAnswerAudit`. | Plan `zero-trust-auth` final check, PR #1971 (local ADR 0058 §2, ADR 0039 §2). |
| 2026-11-18 | An answer records the device it came from, and reaches the hook or a delivery only from a device paired now. An answer from a revoked or unknown device is dropped and recorded in the audit log. | Plan `zero-trust-auth` entry 20, ADR 0058 Phase 2: an answer steers an agent, so a revoked pairing must not give one. |
| 2026-11-12 | The question-hook token is retired: the hook asks the token broker for a token for the Question hook grant, which holds `notify:ask` alone. | Plan `zero-trust-auth`, ADR 0058 Phase 1: no long-lived MCP secret sits in a file. |
| 2026-11-11 | The hook presents a question-hook token that reaches only `notify`, `ask`, `get_answer` and `close`, never the MCP server's token. | ADR 0058 phase 0: whoever holds the hook's credential must not be able to call write tools. |
| 2026-10-29 | Accepted, when PR #1566 merged plan `question-relay` into main. | The owner accepted the record as of that merge. |
| 2026-10-29 | Built on main by PR #1566: presence, the waiting question, the three MCP tools, the Manager deliveries, the hook script and its install. Follow-ups landed as PR #1632 on 2026-11-02. | The plan's later items ran through flow-code. |
| 2026-10-27 | Proposed: a session's question is registered through MCP `ask`, routed by presence, and answered through the hook or a Manager delivery. Amends ADR 0039's MCP tools and ADR 0038's wait route and capacity rule. | A session that asks while the person is away stops until they come back, and Notifications and the Manager already carry the rest. |
