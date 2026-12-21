# Features

One folder per vertical slice — a single use case, with its request, its handler,
and anything that exists only to serve it, kept together:

```
Features/
└── RouteToBacklog/
    └── RouteToBacklogCommand.cs   the request record and its handler
```

Rules for a slice, until this module takes the one-file shape of local ADR 0085 §6
(`.devbook/arc42/adr/0085-solution-structure-modules-use-case-files-and-contracts.md`):

- It returns `Result` / `Result<T>` from `JSdotNet.Results`. Failures a
  caller can be expected to handle are values, not exceptions; the codes live in
  `Backlog.Modules.Inbox.Abstractions.InboxErrors`.
- It talks to the outside world only through ports: the two repository ports
  declared in this project (`IInboxItemRepository`, `IInboxOrganizerRepository`)
  and the outward ports declared in Abstractions (`IInboxBacklogTarget`, and the
  `IBacklogTagSource` and `IInboxRoutingRules` that Classification reads). Adapters live in `src/Infrastructure`.
- It does not call another slice. Shared behaviour moves down into
  `Domain/` or into `Services/`.
- It never composes entry text. What an inbox item looks like as a backlog entry
  is Tasks' grammar (local ADR 0096), and the adapter behind `IInboxBacklogTarget`
  is the one thing allowed to know it.
- Its tests live in `tests/Backlog.Modules.Inbox.UnitTests`, mirroring this folder.

Slices are registered with the host through `Extensions/InboxModuleRegistration.cs`
(`AddInboxModule()`).
