# Goals

```meta
index: root
type: context
c4: [backlog.desktop.goals]
related: [.devbook/arc42/05-building-block-view.md#desktop-app, .devbook/arc42/adr/0035-goals-and-impediments-replace-sprints.md, .devbook/arc42/adr/0028-progress-is-its-own-boundary-and-tasks-knows-no-sprints.md, .devbook/arc42/08-crosscutting-concepts.md#feature-enablement]
```

Goals owns the goals a person's work is attached to, the impediments that hold it back, and the stand-up that reads both over an iteration.

Inside the boundary:

- each [Goal](domain.md#goal), with its title, outcome line and due date, and the
  work attached to it: plans, tasks, pull requests and sessions;
- how far a goal has come, counted per item, and whether it is
  [At risk or On track](domain.md#goal-forecast);
- each [Impediment](domain.md#impediment), its state and history, the tasks, pull
  requests and plans it holds back, and whether it is
  [ready to resolve](domain.md#ready-to-resolve);
- the [Iteration](domain.md#iteration) a person reads their work in, and the
  [stand-up](domain.md#stand-up) that reads goals, finished work, planned work and
  impediments over it.

Outside it: the task itself. [Work](../work/domain.task.md#task) owns a task's status,
due date, effort, blocked mark and linked pull requests. It knows nothing of goals or
impediments.

```mermaid
flowchart LR
    Reading["Stand-up Reading, over an Iteration"] --> Goal
    Reading --> Impediment
    Goal -->|attaches| Plan
    Goal -->|attaches| Task
    Goal -->|attaches| PR[Pull request]
    Goal -->|attaches| Session
    Impediment -->|holds back| Plan
    Impediment -->|holds back| Task
    Impediment -->|holds back| PR
```

Goals reads each piece of work from its owner on every reading and keeps no copy ([local ADR 0028 §2](../../arc42/adr/0028-progress-is-its-own-boundary-and-tasks-knows-no-sprints.md#2-references-are-ids-and-tags-read-on-every-reading)). It names a task, a plan and a pull request as [local ADR 0035 §2](../../arc42/adr/0035-goals-and-impediments-replace-sprints.md#2-a-goal-gathers-work-toward-a-due-date) does, and a session by its agent and session id.

An impediment names the work it holds back the same way, sessions excepted. A session is [Sessions](../sessions/context.md)'s, and attaching one writes nothing there.

A task's blocked mark raises nothing in Goals, and Tasks knows no goal or impediment ([local ADR 0035 §6](../../arc42/adr/0035-goals-and-impediments-replace-sprints.md#6-tasks-knows-no-goals-or-impediments)). The pace a stand-up plans against is
[Work](../work/context.md#story-points-a-week)'s. The
relationships are in [dependencies.md](dependencies.md).

Goals, impediments and the stand-up are always on (local [ADR 0035 §10](../../arc42/adr/0035-goals-and-impediments-replace-sprints.md#10-the-view-is-goals-always-on)), which also retires the sprints. The [weekly review](features.md#the-weekly-review) is the one Goals feature still behind a flag, [Weekly review](#weekly-review).

## Weekly review

```meta
type: feature-flag
key: weekly-review
default: off
related: [".devbook/domain/goals/features.md#the-weekly-review", ".devbook/domain/inbox/context.md#inbox-pane", ".devbook/arc42/adr/0022-the-shell-shows-one-main-view-picked-by-a-view-switch.md"]
```

Turning it on shows the Weekly review option in the Home shell's header, right after the Inbox's. It gives the [weekly review](features.md#the-weekly-review) the whole screen in place of the main view, as the Inbox does. Pressed again, or Escape, returns to that view.

It ships off and marked `DEV` while the review is new. The key is Goals' own; how a switch is listed and kept is [Feature Enablement](../../arc42/08-crosscutting-concepts.md#feature-enablement).

## Iteration length

```meta
type: setting
key: goals.iteration-length
scope: user
default: week
related: [.devbook/domain/goals/features.md#choosing-the-iteration, .devbook/domain/goals/domain.md#iteration]
```

How long the window is that a person reads their goals and stand-up in: `day`, `week`, `two-weeks` or `month`. [Iteration](domain.md#iteration) says which days each covers. The choice travels with the person to every device. It also sets the length whose last four iterations a [forecast](domain.md#goal-forecast) reads the done rate from.

## Two-week start

```meta
type: setting
key: goals.iteration-anchor
scope: user
related: [.devbook/domain/goals/features.md#choosing-the-iteration, .devbook/domain/goals/domain.md#iteration]
```

The date two-week iterations are counted from; each window starts on it or a whole number of fourteen days from it. It has no value until the person first chooses `two-weeks`, which asks for it and offers the Monday of the current week. Changing it moves every two-week window and changes no goal or impediment.

## Over MCP

Agents reach this context through the [MCP channel](../../arc42/05-building-block-view.md#mcp-channel) (local ADRs 0012, 0073 §6). Both groups are always listed.

- `GoalTools`: `list_goals`, `read_iterations`, `create_goal`, `update_goal`, `attach_to_goal`, `detach_from_goal` and `delete_goal`.
- `ImpedimentTools`: `raise_impediment`, `set_impediment_state`, `link_to_impediment` and `unlink_from_impediment`.

They name tasks by id and plans by tag, as the context does, and read neither aggregate.
