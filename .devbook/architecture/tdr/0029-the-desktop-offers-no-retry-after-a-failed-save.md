# TDR 0029: The desktop offers no retry after a failed save

```meta
date: 2026-12-29
related: [".devbook/design/interaction-guidelines.md#save-state-indicator-vocabulary", ".devbook/design/accessibility.md#save-state-announcements", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: medium
```

## Status

**Identified** — 2026-12-29, found by comparing the design guidelines with the app.
No option below is chosen; the repository owner decides which one is taken.

## The debt

**Four of the six places that show the save indicator offer no retry when a save fails.**
`design/interaction-guidelines.md#save-state-indicator-vocabulary` promises a retry with
`Couldn't save`, and `design/accessibility.md#save-state-announcements` a focusable one.
The phone's Inbox sheet and note page keep that promise with "Try again".
The four desktop places do not:

| Place | What writes the failed text again |
|---|---|
| Devbook chapter editor | The next edit, blur, Done, opening another chapter, closing or quitting |
| Tasks, through the app footer | The next edit, or leaving the entry's text editor |
| Event editor | A new change to the same field |
| Factory map | The next edit, which writes the failed one too |

In the Devbook editor, a failed write leaves its text unsaved, so each of those acts tries it
again. When that try fails too, Done, opening another chapter, closing and quitting drop the
text. The area decides where a message then names the file and the reason:

| Area | Message |
|---|---|
| Design, AI, Technology, Instructions | In the panel, or in an error toast once the panel is gone |
| Architecture, Domain, Brain | In the panel only, until the folder is read again |

Two cases leave no message:

- Leaving Architecture, Domain or Brain. In Domain, opening another page is enough.
- Quitting, or closing a popped-out window, in any area.

The Domain page move was seen in the app. The other limits were read from the code, not
reproduced.

## Impact

A person who sees that a save failed has nothing to press. In the Devbook editor, the
text is lost only when the file still cannot be written as they press Done, open another
chapter, close or quit.

## Remediation options

### Option A — Each place offers "Try again" beside the indicator

- *Pro:* the phone already works this way, and the indicator itself stays no button.
- *Con:* each place has to keep the failed text as unsaved, so that a retry has something to write,
  as the Devbook editor does.

### Option B — The shared `SaveIndicator` draws the retry

- *Pro:* the retry looks and reads the same everywhere.
- *Con:* each place still has to supply the act, and the footer has to know which task failed.

## Measurable outcome

Resolved when a failed save in each of the four places shows a focusable retry that writes
the failed text.
