# Events

```meta
c4: [backlog.desktop.events]
code: [src/Modules/Events]
related: [".devbook/arc42/05-building-block-view.md#desktop-app", ".devbook/arc42/adr/0050-events-is-its-own-bounded-context.md", ".devbook/domain/events/context.md"]
```

The Events component of the desktop app owns knowledge events and their series, the
prep and harvest tasks they file, and the Talk notes attached from the phone. It is a
context of its own per local ADR 0050, and what an event means is the
[Events context](../../domain/events/context.md)'s. The tasks it files live in Work, and
the notes it links live in the Brain.

## Interfaces

```meta
```

- **The Events surface:** `EventsSurface` in `Backlog.Modules.Events.UI`, with the list,
  the editor and the map.
- **The ports:** `IKnowledgeEvents`, `IKnowledgeEventReader` and the other interfaces in
  `Backlog.Modules.Events.Abstractions`. `IEventTaskTarget`, `IEventBrainNotes` and
  `IEventMapTiles` are answered by adapters outside the module.

## Structure

```meta
```

| Project | Holds |
| --- | --- |
| `Backlog.Modules.Events.Abstractions` | The ports, which reference only the shared kernel |
| `Backlog.Modules.Events` | The event, series and attachment request models and their services |
| `Backlog.Modules.Events.UI` | The surface, its list, editor and map |

The module holds three aggregates, a knowledge event, an event series and an
attachment request:

![Code — Events](c4:backlog-desktop-events-code)

## Dependencies

```meta
```

What the block depends on:

| Dependency | Mechanism |
| --- | --- |
| Shared kernel, UI Components | Project references |

What depends on the block:

| Dependent | Mechanism |
| --- | --- |
| Shell, `Backlog.Desktop.UI` | Offers the surface |
| `Backlog.Desktop.Composition` | Registers the module |
| `Infrastructure.Sqlite` | Stores events and series |
| `Infrastructure.FileSystem`, `Infrastructure.Brain`, `Infrastructure.AzureMaps` | Implement the task, note and map ports |
| `Infrastructure.Capture`, `Backlog.Modules.Sync.Adapters`, `Infrastructure.Mcp` | Hand over, replicate and add events through the Abstractions ports |
