# Domain

```meta
type: domain
```

## Notification

```meta
type: aggregate
related: [.devbook/domain/notifications/domain.invariants.md#notification, .devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md]
aliases: [NotificationDraft, NotificationId]
```

One message a [Source](#source) raises on an [Owner instance](#owner-instance).
It may be about a [Subject](#subject). It has:

- a [kind](#notification-kind) and a [severity](#severity);
- a title and a short summary;
- a Markdown body;
- a [lifecycle](#notification-state);
- for an alert, up to three [actions](#alert-action).

The notification is the consistency boundary for its answer. Only the owner
instance writes it, so only the owner decides which [Reply](#reply) becomes the
[Answer](#answer). A viewer that wants to answer writes a reply instead.

Its content is shown on every channel:

- The title and the summary [stay within their bounds](domain.invariants.md#invariant-title-and-summary-stay-within-their-bounds).
  Only they leave the replica in an OS notification
  or a push payload. A push also names the notification's id and kind, its severity
  and state, and its [origin](#origin) as "System · Place".
- The body is Markdown, with Mermaid diagrams and images. Images travel as
  attachments through the blob store
  (`.devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md`):
  the owner uploads them, the notification lists them, and the body names each as
  `backlog-attachment:<id>`
  (`.devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md`, §7).
- A source can mark a notification private. Outside the app its summary then
  reads "Backlog has a question for you".
- A notification may carry a deep link that opens the item that raised it.

[A notification has no deadline and no default answer](domain.invariants.md#invariant-no-deadline-and-no-default-answer):
a question stays open until the owner accepts an answer, the publisher closes it, or its subject ends.

A source that asks about something with an identity of its own may name the
notification's id, derived from that thing. Publishing an id the owner already
holds changes nothing, whatever state it reached, so a source can publish on every
pull. When two desktops derive the same id, the replica keeps the
first pushed. The other closes its own copy as "Owned by another
desktop" and stays a viewer.

The rules it holds are `### Invariant:` chapters in
[`domain.invariants.md`](domain.invariants.md#notification).

### Source

```meta
type: value-object
aliases: [NotificationSource]
```

The boundary that raised the notification, and the key inside it, such as
`sessions` / `run-58`. The owner hands the accepted answer back to the handler
registered for the source's boundary; an alert-only source registers none.
The source routes and is never shown. A person reads the
[Origin](#origin).

### Origin

```meta
type: value-object
aliases: [NotificationOrigin]
related: [.devbook/domain/notifications/domain.invariants.md#invariant-an-origin-stays-within-its-bounds]
```

Where the notification came from, in words a person reads. Optional: a
notification without one is drawn by its source.

| Part | Holds |
|---|---|
| System | The system that raised it: "Claude Code", "Backlog", "spec-manager". Required. |
| Place | Where in that system: a repository and run title, a product and item, a chapter. |
| Asked by | The person who asked, when known. |
| Via | How it was asked: "Agent session", "MCP ask", "MCP notify". |
| Open link | An `http` or `https` link that opens it at its origin, or none. |

Each part [stays within its bounds](domain.invariants.md#invariant-an-origin-stays-within-its-bounds). The origin holds no content, so it
travels wherever the title does, a private push included.
"System · Place" is the attribution line of a Windows notification, the
subtitle of the phone's tray entry, and the push's `origin`, cut to 60
characters there. The card draws the system as a badge with the place above
the title, and who asked and how under it. It adds "Open in &lt;System&gt;" when there is
a link.

Who asked, as a kind, is read from the origin, not stored, keyed on the
words Backlog's own sources write (`NotificationOrigins`):

| Asker kind | When |
|---|---|
| AI agent | Via starts with "Agent session", or is "MCP ask" or "MCP notify" |
| Person | Via is "typed in spec-manager" |
| Backlog | Anything else: pairing, the settings test |

- **AI agent.** A notification with no origin also counts when its source is the
  Sessions context.
- **Person.** A notification with no Via but an Asked by also counts, as a Devbook
  remark names its author.

The card's asker badge draws the kind.

The sources inside Backlog fill it:

| Source | System | Place | Via |
|---|---|---|---|
| A run's Personal Validation | Claude Code | The repository and the run's title | Agent session |
| A session question the relay raises (`QuestionRelay`) | Claude Code | | Agent session |
| Pairing a device | Backlog | Pairing | |
| A Devbook remark | Backlog | The chapter, the remark's author as asked by | |
| A schedule's or a loop session's alert (`SessionAlertPublisher`) | Backlog | The schedule's repository and "Schedules", or "Sessions" for a loop | |
| MCP `ask` and `notify` | The MCP client's own name; Claude Code for a call that names a Claude session; else "MCP client" | | MCP ask for `ask`, MCP notify for `notify` |
| A spec-manager question | spec-manager, with the host for an installation other than the one that ships | The product and `#<number> <title>`, or the product and the OpenSpec change | "Agent session", or "typed in spec-manager" |
| Another spec-manager notification | spec-manager, with the host as above | The product, when the notification is about one | The category in words: "Mention", "Reply", "Change proposal", "Input", "Review work", "Administration" |

For a spec-manager question, "Agent session" adds the session's title when the
item's linked task names exactly one session, and the asker fills Asked by.

A schedule's alert puts its repository first, so the centre files it under that
repository. A schedule that reported none reads "Schedules" alone and files
under the Brain.

### Alert Action

```meta
type: value-object
aliases: [NotificationAction]
related: [.devbook/domain/notifications/domain.invariants.md#invariant-only-an-alert-carries-actions-each-a-backlog-window-link, .devbook/architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md]
```

A button an alert offers beside Acknowledge, such as Open run or Open
Schedules. It has a label and a `backlog://window/…` link, which opens a surface
of the owner's app in the window it was pressed in. Pressing one only changes
where the person looks: the alert stays Open, and Acknowledge stays its own
control. A question offers none, because its answers are its controls.

[Only the owner keeps an alert's actions](requirements.md#requirement-an-alerts-actions-stay-on-its-owner),
and the replica carries none. A link opens a window of the owner's desktop, so it
means nothing on another device; elsewhere the alert offers its
[Acknowledgement](#acknowledgement).
Equality is by label and link.

### Subject

```meta
type: value-object
aliases: [NotificationSubject]
```

The entity the notification is about, named by its boundary, type and
id, such as `sessions` / `session` / `sess-91`. The boundary that owns the
entity says when it ends, and [every open notification about it then closes](requirements.md#requirement-a-notification-closes-when-its-subject-ends). A
subject that comes back, such as a reopened task, does not reopen them. Two notifications are equal in subject when all three parts are
equal.

The subjects a notification can be about, and when each ends:

| Subject | Owning context | Ends when | Closed with |
| --- | --- | --- | --- |
| `sessions` / `session` / session id | Sessions | archived or deleted in the Claude desktop app | "Session archived" |
| `sessions` / `run` / run id | Sessions | the delivery run finishes on any status, no run file holds it any more, or it ends while still in progress | "Run finished", or "Pull request merged" or "Pull request closed" |
| `sessions` / `pull-request` / `owner/name#number` | Sessions | merged, or closed without merging | "Pull request merged", or "Pull request closed" |
| `work` / `task` / task id | Work | marked Done or Archived, or deleted | "Task done" |
| `devbook` / `remark` / remark id | Devbook | resolved or deleted | "Remark resolved" |
| `sync` / `pairing` / pairing id | Sync | its pairing code expires unredeemed, or the question about the device that redeemed it is answered | "Pairing finished" |
| `spec-manager` / `question` / question id | The spec-manager adapter, for a question whose item is no linked task | answered, deleted or reassigned away in spec-manager | "Answered in spec-manager by &lt;name&gt;: &lt;answer&gt;", or "Withdrawn in spec-manager" |

- **`work` / `task`.** A notification stored before local ADR 0085 §4 names the task
  under `tasks` / `task`, and reads as `work` / `task`.
- **`sync` / `pairing`.** A pairing from an earlier run stays live.
- **`sessions` / `run`.** A run still in progress ends when every pull request it
  linked on a stage merged or closed, or when every session it names is archived.
  Its pull requests ending closes it as "Pull request merged" when any one of them
  merged, else as "Pull request closed"; its sessions ending closes it as "Run
  finished". A session that is only stalled, reaped by the desktop app, or known to
  no source keeps the run live: time alone never ends it.
- **`spec-manager` / `question`.** One that reaches the person again is a new
  notification.

A spec-manager question whose item is a linked task is about that task instead,
`work` / `task` / the task's id, and closes when the item is finished or archived.

The owning context reports the end where it notices it, and answers a probe
about each subject at startup for the ends it missed. A run's pull request ends
outside the app, so Sessions also asks its probe every five minutes about each run
an open validation question is about. The probe may name
why a subject ended, and its notifications close with that reason, as the table gives; without one they close as "Subject ended". An end made on
another device reaches the owner instance as that context's own change, and
closes there the same way.

### Answer Spec

```meta
type: value-object
aliases: [AnswerSpec, AnswerChoice, OpenAnswer]
```

What makes a question a question: the answers the owner will accept. It takes
one of four shapes:

| Shape | What a reply may hold |
|---|---|
| Single choice | Exactly one of two to eight set choices. |
| Multiple choice | Any subset of the set choices, within an optional minimum and maximum. |
| Open | Plain text, with an optional placeholder and length limit. Markdown is not allowed in an answer. |
| Choices with open | One of the set choices, or an open answer instead. |

Each set choice has an id, a label, and an optional style: primary or destructive.

A set choice of a single-choice question may also be **quiet**: a quiet choice is
drawn as a small text action apart from the buttons, so it takes little room, as
Dismiss does on the Personal Validation question. A quiet choice takes no text, and
a multiple-choice question has none. A reader that predates the mark draws it as an
ordinary button.

A set choice of a single-choice question may also take text, with or without an
open answer beside it. A reply that picks it carries the person's words as
plain text. The open answer's length limit holds them, or 2,000 characters when the
question has no open answer, and [a reply that picks it comes with text](domain.invariants.md#invariant-a-choice-that-takes-text-comes-with-text). A
multiple-choice question has no choice that takes text, because a reply carries
one text and two picked choices could not each bring their words.

This is how one
question offers two answers that each need words, such as Revise and Approve +
follow-up on the Personal Validation question. The open answer stays separate: it
is text instead of a choice, where a choice that takes text is text with one.

Any shape may also take a **note**: plain text with an optional placeholder and
length limit, which a reply may fill beside its choice or open answer. A note
never answers on its own, and a question without one takes no note. A note is not
the words of a choice that takes text: those travel as the reply's text, the note
beside them.

An answer spec may also say `answerOn: owner`, and then
[takes only the owner's reply](domain.invariants.md#invariant-an-owner-only-question-takes-only-the-owners-reply).

### Notification Kind

```meta
type: enum
aliases: [NotificationKind]
```

- **Alert** informs. It can be acknowledged, but nothing waits on it.
- **Question** waits for an answer, and carries an [Answer Spec](#answer-spec).

### Severity

```meta
type: enum
aliases: [NotificationSeverity]
```

How urgent the notification is: **info**, **warning** or **critical**. Severity
is independent of kind, so a question can be critical and an alert only
informational. Severity never limits who may answer.

### Notification State

```meta
type: enum
related: [.devbook/domain/notifications/context.md]
```

```mermaid
stateDiagram-v2
  [*] --> Open : owner publishes
  Open --> Acknowledged : alert acknowledged
  Open --> Answered : owner accepts a reply
  Open --> Closed : publisher closes
  Open --> Closed : subject ends
  Acknowledged --> [*]
  Answered --> [*]
  Closed --> [*]
```

- **Open**: published, and not yet settled.
- **Acknowledged**: an alert that a person acknowledged on any instance. On the
  owner they acknowledge it directly; on a viewer they send an
  [Acknowledgement](#acknowledgement), which the owner takes. The owner records
  the device it came from.
- **Answered**: a question whose owner accepted a reply as its answer.
- **Closed**: the publisher closed it, or its subject ended. A closed question
  needs no answer, and [a reply sent after it is rejected](domain.invariants.md#invariant-a-reply-to-a-closed-question-is-rejected).

A publisher closes its own notification once what raised it no longer holds.
Sessions closes a schedule's or a loop session's alert when its cause clears:

- the run's session is archived;
- a missed schedule's run starts;
- the loop checks in again;
- for a Failed alert, a later run of the same schedule finishes Review ready.

Local [ADR 0094 §14](../../architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md#14-alerts-use-the-notification-centre-and-the-screens-sit-in-sessions) decides it.

[Only the owner makes these transitions](domain.invariants.md#invariant-only-the-owner-instance-changes-a-notification). Read marks are per device and not
part of the state. A source may act on a transition outside Backlog. Acknowledging an alert
raised for a spec-manager notification marks it read in
spec-manager, and the publisher closes one read there.

## Reply

```meta
type: aggregate
related: [.devbook/domain/notifications/domain.invariants.md#reply, .devbook/architecture/06-runtime-view.md#notification-reply]
aliases: [ReplyOutboxKind]
```

What a person submits to answer a question, from any instance, or to acknowledge
an alert from a viewer. A reply is a proposal until the owner takes it. A viewer
writes it once and never changes it; the phone writes it through its device
outbox, so a reply made offline is kept.

A reply addressed to an alert is an [Acknowledgement](#acknowledgement), which
[settles only an open alert](domain.invariants.md#invariant-an-acknowledgement-settles-only-an-open-alert). The rest of this section is about a reply to a
question.

The owner reads each reply, checks it against the question's
[Answer Spec](#answer-spec), and accepts or rejects it. It rejects a reply with a
reason:

- [the question is already answered](domain.invariants.md#invariant-a-question-has-at-most-one-answer);
- [it is closed](domain.invariants.md#invariant-a-reply-to-a-closed-question-is-rejected);
- [the reply came from a viewer when the question says `answerOn: owner`](domain.invariants.md#invariant-an-owner-only-question-takes-only-the-owners-reply);
- [the reply does not fit the answer spec](domain.invariants.md#invariant-a-reply-fits-the-answer-spec).

The viewer can reply again. The owner deletes a reply once it
has processed it.

A reply names:

- the notification and its owner instance;
- the device it came from;
- the chosen choice ids;
- the open text, which also carries the words of a choice that takes text;
- the note, which stays apart from those words.

## Answer

```meta
type: value-object
aliases: [NotificationAnswer]
```

The reply the owner accepted. [A question has at most one answer](domain.invariants.md#invariant-a-question-has-at-most-one-answer). The owner stores
it, hands it to the source's handler, and replays it to a handler that was not
running when it arrived. A handler therefore receives an answer at least
once and treats a second delivery for the same notification as the same answer.

## Ubiquitous Language

```meta
type: ubiquitous-language
```

### Owner instance

```meta
type: term
aliases: [ownerInstanceId]
related: [.devbook/domain/work/domain.md#device]
```

The desktop app instance that published a notification, named by its device
identity. It is [the only writer of that notification](domain.invariants.md#invariant-only-the-owner-instance-changes-a-notification) and the only instance that
decides its answer. A desktop is the owner of its own notifications and a viewer
of every other desktop's. An unpaired owner keeps its notifications: no
other instance takes them over, and they expire.

### Viewer instance

```meta
type: term
related: [.devbook/domain/notifications/domain.md#reply]
```

Any other paired device: the Android phone or another desktop. It shows
notifications, answers questions and acknowledges alerts by submitting replies,
and never changes a notification.

### Acknowledgement

```meta
type: term
related: [.devbook/domain/notifications/domain.md#reply, .devbook/domain/notifications/domain.invariants.md#invariant-an-acknowledgement-settles-only-an-open-alert, .devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md]
```

A [Reply](#reply) a viewer sends to an open alert, asking its owner to move it to
Acknowledged. It names the alert, its owner instance and the device it came from,
and nothing else. The phone's pager labels the action Dismiss. A swipe that clears
the alert from the Android tray only clears the tray, and sends none.
