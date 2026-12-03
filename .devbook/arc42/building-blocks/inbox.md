# Inbox

```meta
c4: [backlog.desktop.inbox]
code: [src/Modules/Inbox]
related: [".devbook/arc42/05-building-block-view.md#desktop-app", ".devbook/domain/inbox/context.md"]
```

The Inbox component of the desktop app triages arriving items: it classifies, routes,
promotes or discards each one. What triage means is the
[Inbox context](../../domain/inbox/context.md)'s. Capturing an item is Capture's, and
where a routed item lands is answered by the target behind each routing port.

## Interfaces

```meta
```

- **The Inbox pane:** `InboxPane` in `Backlog.Modules.Inbox.UI`, which the shell offers.
- **The intake:** `IInboxIntake`, through which Capture and Sync hand over arriving items.
- **The routing ports:** `IInboxBacklogTarget`, `IInboxBrainTarget`, `IInboxEventTarget`
  and the other interfaces in `Backlog.Modules.Inbox.Abstractions`, which adapters
  outside the module implement.

## Structure

```meta
```

| Project | Holds |
| --- | --- |
| `Backlog.Modules.Inbox.Abstractions` | The intake and the routing, advice and attachment ports |
| `Backlog.Modules.Inbox` | The item, list and group models and their services |
| `Backlog.Modules.Inbox.UI` | The pane, its detail and routing panels, and its settings |

The module holds three aggregates, an item, a list and a group:

![Code — Inbox](c4:backlog-desktop-inbox-code)

## Dependencies

```meta
```

What the block depends on:

| Dependency | Mechanism |
| --- | --- |
| Shared kernel, UI Components | Project references |
| `Infrastructure.GitHub` | Project reference from the module UI |

What depends on the block:

| Dependent | Mechanism |
| --- | --- |
| Shell, `Backlog.Desktop.UI` | Offers the pane |
| `Backlog.Desktop`, `Backlog.Desktop.Composition` | Register the module |
| `Infrastructure.Sqlite` | Stores items |
| `Infrastructure.FileSystem`, `Infrastructure.Brain`, `Infrastructure.AzureFoundry` | Implement the routing, plan drafting and triage advice ports |
| `Infrastructure.Capture`, `Backlog.Modules.Sync.Adapters` | Hand items over through `IInboxIntake` |
| `Infrastructure.Mcp` | Reads through the Abstractions ports |
