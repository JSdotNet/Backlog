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
related: [.devbook/domain/notifications/requirements.md#publishing-a-notification, .devbook/domain/notifications/scenarios.md#answer-an-agents-question]
```

A source on a desktop tells the person something with an alert, or asks them
something with a question. The desktop that publishes it becomes the
notification's [owner instance](domain.md#owner-instance).

A Claude session is the first such source. It gets its question's id back at once,
checks for the answer later, or withdraws the question once it no longer needs it.
A session's own hooks ask the same way, and the Sessions
[Question Relay](../sessions/domain.md#question-relay) decides when those reach
the person.

## Attaching images from an agent

```meta
type: feature
related: [.devbook/domain/notifications/requirements.md#attaching-images-from-an-agent, .devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md#8-an-agent-attaches-images-by-path-and-only-registered-checkouts-are-read]
```

An agent shows the person a picture with its message: a screenshot with an alert, or two
layouts with the question which one to take. It names up to six images on the desktop
by path. The images open the body, as a Personal Validation question's screenshots do,
and reach the phone the same way. A diagram needs no image: the body draws Mermaid.

The desktop [reads an image only from a registered checkout](requirements.md#requirement-only-a-file-in-a-registered-checkout-is-read),
so an agent sends none of the person's other files. A screenshot kept elsewhere is
copied into the checkout first. [One bad image stops the whole message](requirements.md#requirement-one-refused-image-refuses-the-call).

## Answering on the owner desktop

```meta
type: feature
related: [.devbook/domain/notifications/requirements.md#answering-on-the-owner-desktop, .devbook/domain/notifications/context.md#owner-screens, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md, .devbook/design/interaction-guidelines.md#focus-and-selection, .devbook/domain/notifications/scenarios.md#answer-an-agents-question]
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
related: [.devbook/domain/notifications/requirements.md#answering-from-another-device, .devbook/architecture/06-runtime-view.md#notification-reply, .devbook/domain/notifications/context.md#owner-screens, .devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md, .devbook/architecture/adr/history/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md, .devbook/domain/notifications/scenarios.md#answer-an-agents-question, .devbook/domain/notifications/scenarios.md#approve-a-run-from-the-phone]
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
replies there. Every viewer shows which desktop owns the notification and whether
it is online, because
[an answer counts once that desktop accepts it](requirements.md#requirement-a-viewers-reply-becomes-the-answer-only-when-the-owner-accepts-it).

On the phone, the Notifications screen pages through what waits, one card at a
time. A card takes a typed or dictated answer, and an offline reply
goes once it is online. Dismiss
[acknowledges an alert through its owner](requirements.md#requirement-a-viewer-acknowledges-an-alert-through-its-owner).
An abandoned card is
[stale](requirements.md#requirement-the-phone-marks-a-notification-its-owner-stopped-refreshing-as-stale).
[Two filters narrow the pager](requirements.md#requirement-the-phone-filters-its-notifications-by-system-and-repository).
A question can be [hidden](requirements.md#requirement-a-question-is-hidden-on-the-phone-alone), and
[Clear all](requirements.md#requirement-clear-all-settles-alerts-and-hides-questions) empties the pager.
A push brings each new or changed notification to the tray, where a short question
is [answered in place](requirements.md#requirement-a-reply-from-the-tray-is-queued-like-one-made-in-the-app). See [Owner screens](context.md#owner-screens).

## Asking from the contexts

```meta
type: feature
related: [.devbook/domain/notifications/requirements.md#asking-from-the-contexts, .devbook/domain/work/features.task.md#filing-a-follow-up-after-an-entry, .devbook/architecture/adr/0094-agent-sessions-requests-dispatch-questions-loops-and-limits.md, .devbook/architecture/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md, .devbook/domain/sessions/features.md#schedules-and-their-runs, .devbook/domain/sessions/features.md#loop-sessions, .devbook/domain/notifications/scenarios.md#approve-a-run-from-the-phone]
```

The other contexts reach the person through notifications, so the person
answers them all in one place and from the phone.

- A delivery run at Personal Validation
  [asks to be approved](requirements.md#requirement-a-run-at-personal-validation-asks-to-be-approved),
  with its handoff and screenshots as the body, so the person reviews the run away
  from the desk.
- A device that redeems a pairing code is
  [asked about on the desktop that showed the code](requirements.md#requirement-a-redeemed-pairing-code-is-confirmed-on-the-desktop-that-showed-it).
- A [remark left on a Devbook chapter on another device](requirements.md#requirement-a-remark-left-elsewhere-raises-an-alert)
  raises an alert, as does
  [a schedule or loop session that needs the person](requirements.md#requirement-a-schedule-or-loop-session-that-needs-the-person-raises-one-alert).
- A desktop signed in to spec-manager
  [asks its questions](requirements.md#requirement-a-spec-manager-question-reaches-the-person-as-a-question)
  and [brings in its other notifications](requirements.md#requirement-a-spec-manager-notification-arrives-as-an-alert-and-is-read-in-both-places).

## Closing a notification

```meta
type: feature
related: [.devbook/domain/notifications/requirements.md#closing-a-notification, .devbook/domain/notifications/scenarios.md#answer-an-agents-question]
```

A notification stops asking for attention when the publisher closes it, when
the thing it is about ends, or when the person clears old ones. Nobody answers a
question about work that is already gone.

To clear old ones, the person asks an agent and confirms with Windows Hello at the
desk. It dismisses every alert older than a week, or the cutoff the person names,
and closes old questions only when the person asks for those too,
[leaving any a session or a run's gate waits on](requirements.md#requirement-the-person-clears-older-notifications-through-an-agent).
The answer lists what was cleared and what was left, with why.
