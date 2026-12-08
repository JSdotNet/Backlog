# Notifications

```meta
c4: [backlog.desktop.notifications]
code: [src/Modules/Notifications]
related: [".devbook/arc42/05-building-block-view.md#desktop-app", ".devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/domain/notifications/context.md"]
```

The Notifications component holds the notifications raised on any device, and lets a
person read, answer and dismiss them. Notifications are an owned document kind per
local ADR 0039, and what one means is the
[Notifications context](../../domain/notifications/context.md)'s. Carrying a
notification between devices is Sync's. The mobile app runs the same module.

## Interfaces

```meta
```

- **The notification centre:** `NotificationCentrePane` and `NotificationsSurface` in
  `Backlog.Modules.Notifications.UI`, with the waiting badge and the settings.
- **The ports:** `INotifications`, which every context raises a notification through,
  `INotificationAnswerHandler` and the other interfaces in
  `Backlog.Modules.Notifications.Abstractions`.
- **The MCP tool groups** in `Backlog.Modules.Notifications.Adapters/Mcp`, declared by
  `NotificationsMcpTools`: `NotificationTools`, `NeedsYouTools`, `ClearTools`
  (`clear_notifications`, under `work:admin`) and the change journal's `ChangeTools`.

## Structure

```meta
```

| Project | Holds |
| --- | --- |
| `Backlog.Modules.Notifications.Abstractions` | The ports, which reference only the shared kernel |
| `Backlog.Modules.Notifications` | The notification model, its services and the toasts |
| `Backlog.Modules.Notifications.UI` | The centre, the surface and the settings |

The module holds one aggregate, a notification:

![Code — Notifications](c4:backlog-desktop-notifications-code)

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
| Shell, `Backlog.Desktop.UI` | Offers the centre |
| `Backlog.Desktop.Composition`, `Backlog.Mobile` | Register the module |
| `Infrastructure.Sqlite` | Stores notifications |
| `Backlog.Modules.Sync.Adapters` | Replicates notifications and replies |
| Devbook, Sessions, Spec Manager and MCP adapters | Raise notifications through `INotifications` |
