# Dependencies

```meta
type: dependencies
related: [.devbook/arc42/05-building-block-view.md, .devbook/arc42/adr/0035-goals-and-impediments-replace-sprints.md, .devbook/arc42/adr/0042-repository-management-owns-pull-request-state.md]
```

> Dependencies this bounded context has on other bounded contexts or modules, and
> known dependents. Note the DDD relationship pattern, integration mechanism, and
> published contract for each relationship.

Goals publishes no event, and is the customer in every Customer/Supplier row. Every relationship below is a read that writes nothing to the other side. Goals no longer reacts to a task's blocked mark: that policy is [retired](domain.md#blocked-task-policy).

## Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| [Work](../work/domain.task.md#task) | Customer/Supplier | In-process read by id and plan tag | `.devbook/domain/work/domain.task.md#task`, `.devbook/domain/work/domain.task.md#readiness`, `.devbook/domain/work/domain.task.md#projection-ref` | The status of each task a goal or impediment names. |
| [Work](../work/domain.plan.md#roadmap-tag) | Customer/Supplier | In-process read | `.devbook/domain/work/domain.plan.md#roadmap-tag`, `.devbook/domain/work/context.md#story-points-a-week`, `.devbook/domain/work/domain.md#working-week` | Plan tags, plan order and the person's pace. |
| [Repositories](../repositories/domain.md#repository-registry) | Customer/Supplier | Registry lookup by alias | `.devbook/domain/repositories/domain.md#repository-alias`, `.devbook/domain/repositories/domain.md#archived-repository` | The repository a pull request names. |
| [Repositories](../repositories/features.md#pull-request-status), for pull request state | Customer/Supplier | In-process read through an adapter | `.devbook/domain/repositories/domain.md#pull-request-status` | A pull request's [status](features.md#pull-request-status). |
| [Sessions](../sessions/domain.md#agent-session) | Customer/Supplier | In-process read by session identity | `.devbook/domain/sessions/domain.md#session-identity`, `.devbook/domain/sessions/domain.md#session-state`, `.devbook/domain/sessions/domain.md#working-location` | An attached session's state ([local ADR 0037](../../arc42/adr/0037-a-session-attaches-to-a-goal-as-its-own-item.md)). **Not built.** |

- **Tasks:** A goal decides whether a task is [done](domain.md#done), planned or blocked from its status, readiness, due date, `effort:`, completion day, blocked mark and `pull-request` Projection Refs.
- **Tasks, for an impediment:** An impediment reads the status of each task, and of every entry under a plan, it holds back to decide whether that item is [settled](domain.md#settled). A task no longer found is not settled. Goals keeps no copy and never writes a task.
- **Work, the plan:** The points tag scales the pace to a window, and an impediment's age counts working days. Goals relies on the tag never changing when a plan is renamed.
- **Repositories, registry:** No goal narrows to the header's repository scope. An archived repository's pull requests are not read.
- **Repositories, pull request state:** Goals asks for nothing but a pull request's repository and number, through Repositories' contract (local
  [ADR 0042 §5](../../arc42/adr/0042-repository-management-owns-pull-request-state.md#5-progresss-reader-goes-through-the-contract)).

  The same read covers every pull request an open impediment holds back, attached to a goal or not, so its state decides whether the item is [settled](domain.md#settled). Where no GitHub is configured, or GitHub does not answer, a pull request reads as unknown. A task is then done by its status alone, and a held-back pull request, like one in an archived repository, is not settled.
- **Sessions:** Goals reads a session's title, state, branch and resolved repository, to find the pull request on its branch and say whether it is doing. Its linked tasks come from Tasks, by the `session` Projection Refs. A session no record answers for reads as to do. With the Sessions area off, no session is read.

Goals and impediments travel to the person's other devices on the task feed, as [local ADR 0035 §9](../../arc42/adr/0035-goals-and-impediments-replace-sprints.md#9-goals-and-impediments-ride-the-task-feed) lays out ([Syncing goals and impediments](features.md#syncing-goals-and-impediments)). The phone reads a held-back pull request's state as a desktop last read it, so it never asks GitHub.

## Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| None | | | | Nothing ([local ADR 0035](../../arc42/adr/0035-goals-and-impediments-replace-sprints.md)). |
