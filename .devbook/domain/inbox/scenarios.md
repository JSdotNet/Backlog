# Scenarios

```meta
type: scenarios
```

The end-to-end journeys of the inbox context.

## Triage the inbox to zero

```meta
type: scenario
related: [.devbook/domain/inbox/features.md#add-by-hand, .devbook/domain/inbox/features.md#triage-mode, .devbook/domain/inbox/features.md#quick-triage-shortcuts, .devbook/domain/inbox/features.md#per-item-triage-actions, .devbook/domain/inbox/features.md#undo-a-decision, .devbook/domain/inbox/features.md#inbox-zero]
```

A person at the desk adds a thought, then works the Inbox from the keyboard until nothing
waits: archiving what needs no action, turning an item into a dated task and taking a decision
back. If this breaks, captures pile up with no way into the backlog.

### A thought typed at the desk lands in the queue

- **Given** the Inbox pane is open
- **And** the person types "Ask about the Cosmos emulator" in the capture field
- **When** they press Enter
- **Then** an item titled "Ask about the Cosmos emulator" lands in the queue with no notes
- **And** the field is empty

![The new item at the top of the queue](shot:thought-in-queue)

### Triage opens on the first item

- **Given** three unprocessed items with the first chosen
- **When** the person presses t
- **Then** triage mode shows the first item as 1 of 3

![Triage mode on the first of three items](shot:triage-opened)

### An archived item gives way to the next

- **Given** triage mode is on the first of three items
- **When** the person presses a
- **Then** the item is archived
- **And** triage mode shows the second item

![Triage mode on the second item after an archive](shot:archived-moves-on)

### An archive is taken back

- **Given** the person archived the first item a moment ago
- **When** they press u
- **Then** the first item is open again in the queue

![The archived item back in the queue](shot:archive-undone)

### An item becomes a task due on Friday

- **Given** triage mode is on the first item
- **And** the person picked Friday as its due date
- **When** they press r
- **Then** the item leaves the queue as routed
- **And** Tasks holds a task with its title, due on Friday

![The routed item's task in Tasks with its due date](shot:task-due-friday)

### The emptied Inbox reports the session

- **Given** the person archived every other waiting item but one
- **When** they archive the last one
- **Then** the pane shows the session's count per decision kind in place of the rows

![The Inbox zero summary with the session's counts](shot:inbox-zero)
