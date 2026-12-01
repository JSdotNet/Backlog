# Insights

```meta
type: dependencies
related: [.devbook/arc42/05-building-block-view.md#desktop-app]
```

> Dependencies this bounded context has on other bounded contexts or modules, and
> known dependents. Use explicit DDD relationship semantics, integration
> mechanism details, and contract references.

## Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| [Work](../work/domain.task.md#task) | OHS + Published Language (Work = supplier) | Published event | `.devbook/domain/work/domain.md#aiworklogged` | AI-assisted activity evidence linked to a task. |
| [Sessions](../sessions/domain.md#session-log) | Customer/Supplier (Sessions = supplier) | Infrastructure adapter and port | `.devbook/domain/sessions/domain.md#session-log`; for Hours worked, each session's [human turns](../sessions/domain.md#human-turn) and its runs | What the agents did, and how long the person worked. |
| [Work](../work/domain.md#day-override) | Shared Kernel (`WorkingHours` in `Backlog.SharedKernel`) | Shared kernel read | `.devbook/arc42/adr/0019-roadmap-counts-the-working-week.md` | The day overrides that give each date its [office hours](domain.md#office-hours); not built. |
| [Work](../work/context.md#working-week), the working week | Shared Kernel (`WorkingHours` in `Backlog.SharedKernel`) | Shared kernel read | `.devbook/domain/work/context.md#working-week` | Seven independent days, each worked or not with its own start and end. |
| [Work](../work/domain.plan.md#roadmap-item) | Customer/Supplier (Work = supplier) | Infrastructure adapter | `.devbook/domain/work/domain.plan.md#roadmap-item` | Each plan's done and planned effort and the pace in use. |
| [Devbook](../devbook/domain.md#sync-verdict) | Customer/Supplier (Devbook = supplier) | Infrastructure adapter | `.devbook/domain/devbook/domain.md#sync-verdict` | The sync units that drifted. |
| [Repositories](../repositories/domain.md#repository-registry) | Customer/Supplier (Repositories = supplier) | Infrastructure adapter ([Desktop App](../../arc42/05-building-block-view.md#desktop-app)) | `.devbook/domain/repositories/domain.md#repository-registry` | The registered repositories, archived ones skipped. |
| [Dev PC Management](../dev-pc-management/domain.md#machine) | Customer/Supplier (Dev PC Management = supplier) | In-process read of a published port; not built | `.devbook/domain/dev-pc-management/domain.md#machine` | The machine a figure came from. |
| Anthropic Claude (external) | Conformist (Insights accepts Anthropic's report shape) | Vendor report read | `.devbook/domain/insights/features.md#ai-vendor-usage-import` | Measured token and cost evidence. |
| GitHub Copilot (external) | Conformist (Insights accepts GitHub's report shape) | Vendor report read | `.devbook/domain/insights/features.md#ai-vendor-usage-import` | Copilot activity evidence. |

- **Sessions, the integration:** `AgentSessionAssistantSessionSource` maps `IAgentSessionSource` onto this context's `IAssistantSessionSource`. For Hours worked, an `Infrastructure.FileSystem` adapter over Sessions' agent-activity source answers a port in `Backlog.Modules.Insights.Abstractions`.
- **Sessions, the Sessions part:** To show what the agents have been doing, the part reads session facts synchronously instead of subscribing to an event. It reads since a horizon, not as the capped list, so a count is never the session limit. It needs machine id and name, assistant, started-at and last activity, the sources it could not read, and whether the read reached the horizon.
- **Sessions, the Hours worked part:** The part reads the person's [working stretches](../work/domain.md#working-stretch) from each session's human turns and runs, on this machine and the paired ones. It splits the [actual hours](../work/domain.md#actual-hours) by [office hours](domain.md#office-hours). It counts stretches as Roadmap Planning defines them, so the dashboard and the roadmap axis agree. Proposed, not built yet.
- **Work, the day overrides:** The roadmap sets the overrides and carries them in its synced `planning-pace` document. A blocked date has no office hours, and an unblocked date has its weekday's stored times. The hour grids do not read the overrides.
- **Work, the working week:** The hour grids outline the hours the week claims, read
  from the device's `working-hours.json` (local ADR 0073 §1).
- **Work, the plans and Devbook, the sync verdicts:** `RoadmapPlanProgressSource`
  answers `IPlanProgressSource`, and `SyncVerdictDriftUnitSource` answers
  `IDriftSources`, both for the Tasks or Devbook tab and Needs you.
- **Repositories:** `SettingsRepositoryDirectory` answers `IRepositoryDirectory`, for
  the dashboard's scope.
- **Dev PC Management:** Not built. The machine filter reads machines off the session
  records until Dev PCs owns the Machine (local ADR 0073 §7).
- **Anthropic Claude and GitHub Copilot:** Anthropic's reports are read with an
  organization's Admin API key, and GitHub's only by an organization's owner. The reports are organization-scoped. Anthropic does not offer them to individual accounts, and GitHub publishes no endpoint for an individual subscriber's usage.

## Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| [Work](../work/domain.task.md#task) | Customer/Supplier (Insights = supplier) | Read-side query | `.devbook/domain/insights/domain.md#productivity-analysis` | AI-assisted progress trends by subject or period. |


## Notes

- Insights treats AI usage as personal insight, not surveillance or team performance scoring.
- Tasks owns work status; Insights records contribution evidence and derived metrics only.
- Both vendor dependencies are organization-scoped by the vendors' own design. Without an organization there is no usage history to read, which `.devbook/domain/insights/features.md#local-usage-accumulation` exists to answer.
- The working stretch and actual hours are Work's terms. Insights keeps no second definition, so a change to the 30-minute gap changes both views together.