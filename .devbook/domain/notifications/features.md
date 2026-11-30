# Features

```meta
type: features
```

> What Notifications lets the person and the other contexts do, in the context's
> own language. What each feature guarantees is in
> [`requirements.md`](requirements.md).

## Publishing a notification

```meta
type: feature
related: [.devbook/domain/notifications/requirements.md#publishing-a-notification]
```

A source on a desktop tells the person something with an alert, or asks them
something with a question, through one port. The desktop that publishes becomes
the notification's owner instance.

A Claude session asking through the MCP `ask` tool is the first case. The tool
returns the notification's id at once. The agent polls `get_answer` for the answer,
or withdraws its question with `close`. The MCP `notify`
tool tells the person something the same way, with nothing to wait for. A session's own hooks ask through the same
tools with its questions in the dialog's shape, and the Sessions
[Question Relay](../sessions/domain.md#question-relay) decides when those reach
the person.

## Attaching images from an agent

```meta
type: feature
related: [.devbook/domain/notifications/requirements.md#attaching-images-from-an-agent, .devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md#8-an-agent-attaches-images-by-path-and-only-registered-checkouts-are-read]
```

An agent shows the person a picture with its message: a screenshot with an alert, or two
layouts with the question which one to take. It passes `notify` or `ask` the full paths of up
to six images on the desktop. The images open the body, the same way as a Personal Validation
question's screenshots do, and reach the phone the same way. A diagram needs no image: the
body draws Mermaid.

The desktop reads an image only from a registered repository's clone or one of its
worktrees, so no MCP client can send the person's other files. A screenshot kept elsewhere
is first copied into the checkout. Where one image is refused, nothing is published, and the
agent learns which image and which rule. An image that becomes unreadable after that is left
out, and the message still reaches the person.

A question that a session's hook relays carries no images.

## Answering on the owner desktop

```meta
type: feature
related: [.devbook/domain/notifications/requirements.md#answering-on-the-owner-desktop, .devbook/domain/notifications/context.md#owner-screens, .devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md, .devbook/design/interaction-guidelines.md#focus-and-selection]
```

```mermaid
stateDiagram-v2
    state "Listed" as Listed
    state "Kept in view" as Kept
    state "Settled, hidden" as Hidden
    state "Settled, listed" as Shown
    [*] --> Listed : published
    Listed --> Kept : answered or acknowledged here
    Listed --> Hidden : answered, acknowledged or closed elsewhere
    Kept --> Hidden : another is picked
    Hidden --> Shown : Show settled, or a jump to it
    Shown --> Hidden : Show settled off
```

The person works through what waits on the desktop that owns it, in the
notification centre. The centre lists what is still open, so the list is the
work left to do. What is settled stays a press away, for the answer it got.

The diagram follows one notification while **Show settled** is off. With it on, a
settled notification stays listed. A jump comes from **Open in Backlog** on a
Windows notification, and lasts for that visit.

The centre narrows its list by the header's repository scope and by three filters:
From, Asked by and Kind. It groups the list by **Group by**. The screens themselves
are described under [Owner screens](context.md#owner-screens).

## Answering from another device

```meta
type: feature
related: [.devbook/domain/notifications/requirements.md#answering-from-another-device, .devbook/arc42/06-runtime-view.md#notification-reply, .devbook/domain/notifications/context.md#owner-screens, .devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md]
```

```mermaid
sequenceDiagram
    participant V as Viewer instance
    participant O as Owner instance
    V->>O: Reply
    O->>O: check it against the Answer Spec
    alt accepted
        O-->>V: the Answer
    else rejected
        O-->>V: the reason
    end
```

The person sees a notification on the Android phone or on another desktop and
replies there. Every viewer shows which desktop owns the notification
and whether it is online, because an answer counts only once that desktop accepts
it.

On the phone this is the Notifications screen in `Backlog.Mobile.UI`, opened from
the Notifications tab. It pulls the
feed when it opens and when the app comes back to the front. It also pulls every 30 seconds
while a reply made there waits for its owner. Those pulls are its refresh, so the
screen has no refresh button.

The screen is a pager: one item waiting on the person per screen, oldest first, with
"n / total" and a dot per item. A card's title opens its detail, which shows any
notification, a settled one included. Each card shows:

- the kind, the severity and the age;
- the owner desktop's name;
- whether it is online, an owner offline reading "delivers on wake".

The card draws the Markdown body, Mermaid included. A question takes choice
buttons, checkboxes for multiple choice, or a plain-text answer. The reply leaves
through the device outbox as a `notification-reply` entry, so a reply made offline
is kept. A question that says `answerOn: owner` is read-only there.

Once the owner's verdict syncs back the card reads:

- "Answered from this phone";
- "Answered elsewhere", with the answer that won;
- or the owner's reason for rejecting it, with the controls back.

Each box that takes words (the open answer, a choice's own words, the note) can be dictated into instead of typed. What was heard is added to that box for
the person to read, and nothing is sent until they press Send. One box listens at
a time, and listening stops when the reply is sent or the person moves to another
notification. Words past the box's length limit are left out, and the phone says
so. A phone with no speech recogniser shows the dictation control unavailable,
and the box still takes typing.

An open alert on the phone offers Dismiss, which sends an
[Acknowledgement](domain.md#acknowledgement) to the owner desktop through the same
outbox, as a `notification-reply` entry. Another desktop sends one from its
centre's Acknowledge. The alert leaves the stack of the device that dismissed it at
once, and every other device's stack once the owner takes it. It stays settled
for as long as answered and closed notifications stay: in a desktop centre's list,
and on the phone in its detail. There it reads "Acknowledged on this phone" or
"Acknowledged elsewhere".

Until the owner takes it, the phone's detail reads "Sending" while it is in the
outbox, and "delivers on wake" while the owner is offline. When the alert closes first, it
reads Closed with its reason. When cloud sync refuses the acknowledgement, the
alert comes back into the stack with the reason.

The phone reads presence off the owner's own pushes. An owner desktop pushes each
open question again every 10 minutes, and a phone that has seen no push from it
for 15 minutes reads it as offline.

Two filters narrow the pager. They sit behind a filter button at the start of the
pager's row, the only row above the card:

- **From:** the system a notification came from, by the rule the desktop
  centre's From filter keeps: [Origin](domain.md#origin)'s system, else the
  source's label.
- **Repository:** the repository the owner desktop published with the
  notification ([Owner screens](context.md#owner-screens)), and **Brain** for
  those about no repository. A notification whose repository is not known stays
  under every choice, as it does on the desktop.

Each starts at All. Each option counts what waits among what it would keep under
the other filter, so a settled notification adds nothing and an option may read 0.
A filter with fewer than two options is not shown. The phone remembers both on the
device, and **Clear filters** sets both back to All. A filter that leaves nothing
shows an empty state with **Clear filters**, not "No notifications".

What waits is the kind of item the pager's stack holds: every open question
without a reply on its way, and every open alert. The filters change only what the
screen shows. While one narrows the screen, the filter button shows and says that filters
are on, and wears the number of waiting items they leave out. So a filter never
hides what waits unseen. The Android push is sent whatever the filters hold.

The phone also hears of a notification without being opened, through an Android
push. When a notification is published or changes state, the phone gets an
Android notification with its title and summary. The presence re-push sends
none. What the tray offers depends on the question:

| The question | The tray offers |
| --- | --- |
| Single choice, up to three choices | one action per choice |
| Open answer only | an inline reply |
| Choices with an open answer, up to two choices | the choices, then the inline reply |
| Anything else | no actions |

Anything else covers:

- multiple choice;
- more choices than fit;
- a choice that takes text;
- `answerOn: owner`;
- an alert;
- a reply already on its way.

The Personal Validation question offers Approve, Approve + follow-up
and Revise. The tray shows it with no actions, and the person taps through to
the app.

An action or an inline reply leaves through the same `notification-reply` outbox
entry as a reply made in the app. A tap opens the notification in the app. A
notification that is answered, acknowledged or closed leaves the tray. Swiping an
alert out of the tray only clears the tray, and acknowledges nothing. The phone
registers for the push once it is paired, and again when Firebase hands it a new
token.

On the owner desktop, the push row of **Settings › Notifications** stays *not
reported*. The push carries no delivery receipt, so the desktop cannot tell
whether a phone showed it.

## Asking from the contexts

```meta
type: feature
related: [.devbook/domain/notifications/requirements.md#asking-from-the-contexts, .devbook/domain/work/features.md#filing-a-follow-up-after-an-entry, .devbook/arc42/adr/0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md, .devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md, .devbook/arc42/adr/0051-scheduled-runs-and-loop-sessions-report-to-backlog-over-mcp.md, .devbook/domain/sessions/features.md#schedules-and-their-runs, .devbook/domain/sessions/features.md#loop-sessions]
```

Four contexts reach the person through notifications. A delivery run that
reaches Personal Validation asks to be approved, and the answer is recorded on the
run. The desktop session then opens the pull request, or marks ready for review the
draft one it already opened. A device that redeems a
pairing code is asked about on the desktop that showed the code, and only there:
Allow keeps it. Refuse revokes it once Windows Hello confirms; an unconfirmed Refuse keeps
it and raises an alert. A remark left on a Devbook chapter on another
device raises an alert that links to the chapter. Sessions raises an alert when a
schedule or a loop session needs the person.

Sessions publishes its alerts like any other source, so they reach the centre, the
Windows notification and the phone as every alert does. Local
[ADR 0051](../../arc42/adr/0051-scheduled-runs-and-loop-sessions-report-to-backlog-over-mcp.md)
decides it. An alert that turning the `sessions` flag off closed is raised again when the flag
comes back on, as long as its cause still holds.

| Source line | Raised when | Actions |
| --- | --- | --- |
| Backlog · &lt;repository&gt; · Schedules | a schedule reads Needs you, Held, Failed or Missed | Open run, Open Schedules |
| Backlog · Sessions | a loop session reads Stalled, or Not running while work waits | Open Sessions, Acknowledge |

A schedule's alert names its repository, so the centre groups it with that
repository's other notifications. The actions open the Sessions takeover on this
desktop only, and the phone offers Dismiss alone.

Each cause raises one alert, and Sessions closes it when the cause clears: the run's
session is archived, a missed schedule's run starts, or the loop checks in again. A
Failed alert also closes once a later run of the same schedule finishes Review ready. A
held schedule's later skipped runs raise nothing more. A schedule that reads Review
ready shows it on its row and raises no alert
([Schedules and their runs](../sessions/requirements.md#requirement-a-schedule-that-needs-the-person-raises-one-alert-per-cause)).

The Personal Validation question carries the gate's handoff as its body, so the
person can review the run from the phone. The handoff is what the stage reports
for the person: its review links, what to check, the acceptance criteria and the
paths of the evidence. The run's pull request comes first, whether the gate links it
or an earlier stage did, and the other review links follow. A link only the desktop
can open — the running app on `localhost`, a `file:` path — is left out, since the
phone cannot follow it; the run's own panel lists it. The body names neither the
repository, which the origin shows, nor what each answer does, which the summary
and the choices say.

The question is asked on the first report of the stage that carries links or
handoff text. A gate that has only gone in progress has nothing to show yet. A run
whose pull request already merged or closed is asked nothing, because the answer
would change nothing. A question already asked closes itself once the pull request
merges or closes, or once every session of the run is archived.

The run's screenshots come with it. The body opens with up to six of them, taken
from every stage's scenario evidence, newest report first: each a `png`, `jpeg`
or `webp` file of at most 5 MB, sent as the run captured it. The handoff text
follows, so cutting a long body to fit never drops an image. Any other evidence
stays in the run's panel at the desktop. The desktop uploads the images after the
stage reports and pushes the question once they are up, so the run never waits
on them. The phone fetches each image it shows and checks it against the hash the question
lists; one it cannot fetch, one whose bytes do not match, one the question does not
list, or one more than 30 days old, shows its file name instead. Two images with the
same bytes are shown once. The desktop that asked draws the images from its own files,
above the handoff, and any other desktop shows each image's file name in its place.

| Answer | Recorded on the run | What follows |
| --- | --- | --- |
| Approve | an approval | The flow goes on to the pull request. |
| Approve + follow-up, with text | an approval, with the person's words as its note and the id of the follow-up entry | Tasks files one [follow-up entry](../work/features.md#filing-a-follow-up-after-an-entry) after the gated entry, in the same plan. |
| Revise, with text | a rejection in the person's words | The flow starts a [revise round](../sessions/domain.md#revise-round). |
| Dismiss | nothing | The question is withdrawn on every device, and the gate waits for a decision at the desktop. The next attempt at the gate asks again. |
| Reject, on a question an earlier build asked | a rejection with a fixed note and none of the person's words | `execute-plan` blocks the entry instead of revising it. |

The question no longer offers Reject: a run that should end is ended at the desktop.
The body carries the handoff alone. The origin names the repository and the buttons
name the answers, so the body repeats neither.

Dismiss is for a question that went stale. It is drawn as a small text action
after the buttons, not as a button of its own.

The run's approval also records which choice answered it, and for Approve +
follow-up the id of the follow-up entry. `get_run` returns both, so an
orchestrator tells Reject from Revise by the choice. A decision taken at the
desktop records no choice. An answer to a question an older build asked, open
text with no choice, records as Revise. When the gated entry is gone by the time
the answer arrives, the run records the approval with the person's words and no
follow-up entry.

Approve + follow-up is offered only when the run names the entry it works, by its
id or by its plan and item. The follow-up is a task, never a session request:
[only a click in the app requests a session](../sessions/requirements.md#requirement-only-a-click-in-the-app-requests-a-session),
as §1 of local
[ADR 0038](../../arc42/adr/0038-backlog-queues-session-requests-and-a-manager-session-dispatches-them.md)
decides. An attended `execute-plan` reads the decision from the run, and runs the follow-up
as a ready entry once the gated entry lands.

spec-manager reaches the person the same way. While a desktop is signed in to an
installation, the questions on its connected products that are assigned to the
person, and the unassigned ones they may answer, arrive as questions. Each option
is a choice, "Other" is the open answer, and a note may sit beside either. A
product's "Only questions assigned to me" leaves the unassigned ones out.

spec-manager also pushes each question to a phone subscribed to it, so that phone
gets both pushes. The product's card says to switch off "Backlog question" in
spec-manager's notification preferences on that phone to keep only Backlog's.

The desktop follows spec-manager's notification stream and pulls on each change,
every five minutes besides, and every two minutes while the stream is down. The
answer goes back to spec-manager. If the product does not take answers from a
connected app, or someone answered first, an alert says so. While the desktop is
signed out, the answer waits, and the sign-in line asks the person to sign in.

A question answered, deleted or reassigned away in spec-manager closes here. One
answered while the app was closed closes at the next start with who answered and
what. One that reaches the person again, reassigned back or let in again by turning
"Only questions assigned to me" off, arrives as a new question. The desktop that
held it asks it again, under an id every desktop that held the same earlier rounds
derives alike. One answered never comes back.

The person's other spec-manager notifications arrive as alerts on the same pulls:

- a mention;
- a reply;
- a change proposal's or an input item's fate;
- review work;
- administration.

Only the unread ones come in, and only those created after the
person first signed in to that installation from this desktop. Older ones stay in
spec-manager. A mention is a warning, the rest are info, and each opens where
spec-manager points. Acknowledging the alert here, on any device, marks it read in
spec-manager. One read in spec-manager closes here as "Read in spec-manager".

## Closing a notification

```meta
type: feature
related: [.devbook/domain/notifications/requirements.md#closing-a-notification]
```

A notification stops asking for attention when the publisher closes it or when
the thing it is about ends. Nobody answers a question about work that is already
gone.
