# ADR 0082: Observability is wired once, and every log line is a `[LoggerMessage]` History

```meta
related: [".devbook/architecture/adr/0082-observability-is-wired-once-and-every-log-line-is-a-loggermessage.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | Status says the pipeline traces every handler, and cites inherited ADR 0012, 0004 until then. | Plan `backlog-solution-refactor`, entry `reimport-renumbered-guidelines`: the pipeline is built, and app-defaults renumbered its records. |
| 2026-12-23 | The `LoggerMessage.Define` exception names the sync service's host by its new name, `Backlog.Sync.Api`, and the two web harnesses by theirs. | Plan `backlog-solution-refactor`, entry `adr-0085-status-current`: the host moved to `src/App` (ADR 0085 §11), and Dev PCs added a third harness, which the exception does not cover. |
| 2026-12-20 | Status cites inherited ADR 0012 (then 0004) as imported again and names what Backlog does not cover yet. | Plan `backlog-solution-refactor`, entry `adr-architecture`, after the app defaults were imported again. |
| 2026-12-10 | Recorded: the wiring and logging rules move here from chapter 8's **Observability**, which goes. | Devbook contract 46 keeps chapter 8 to concepts applied alike across contexts, and the owner placed observability in a decision record. |
