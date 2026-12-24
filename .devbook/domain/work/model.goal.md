# Goal and Impediment

```meta
type: model
related: [.devbook/domain/work/domain.goal.md#goal, .devbook/domain/work/domain.impediment.md#impediment, .devbook/domain/work/domain.impediment.md#holds-back, .devbook/domain/work/domain.md#iteration]
```

> Structure and relationships of the Goal and Impediment aggregates and the
> Iteration. Keep it in sync with `domain.goal.md`, `domain.impediment.md` and
> `domain.md`.

## Model diagram

```mermaid
classDiagram
    class Goal {
        <<aggregate root>>
        +GoalId Id
        +string Title
        +string Outcome
        +DateOnly? DueDate
        +GoalAttachment[] Attachments
        +uint Version
    }

    class GoalAttachment {
        <<value object>>
        +AttachmentKind Kind
        +PlanTag Plan
        +TaskId Task
        +PullRequestRef PullRequest
        +SessionIdentity Session
        +DateOnly AttachedOn
    }

    class Impediment {
        <<aggregate root>>
        +ImpedimentId Id
        +string Title
        +ImpedimentState State
        +string ReportedTo
        +string HandledBy
        +DateOnly CheckAgain
        +string Note
        +StateChange[] History
        +HoldsBack[] HoldsBack
    }

    class StateChange {
        <<entity>>
        +ImpedimentState State
        +DateOnly On
        +string With
    }

    class HoldsBack {
        <<value object>>
        +HeldBackKind Kind
        +TaskId Task
        +PullRequestRef PullRequest
        +PlanTag Plan
    }

    class Iteration {
        <<value object>>
        +IterationLength Length
        +DateOnly FirstDay
        +DateOnly LastDay
    }

    class Task {
    }
    class RoadmapTag {
    }
    class PullRequest {
    }
    class AgentSession {
    }

    Goal "1" *-- "0..*" GoalAttachment
    Impediment "1" *-- "1..*" StateChange
    Impediment "1" *-- "0..*" HoldsBack
    GoalAttachment ..> RoadmapTag : plan by tag
    GoalAttachment ..> Task : task by id
    GoalAttachment ..> PullRequest : repository and number
    GoalAttachment ..> AgentSession : agent and session id
    HoldsBack ..> Task : task by id
    HoldsBack ..> PullRequest : repository and number
    HoldsBack ..> RoadmapTag : plan by tag
```

## Relationship notes

- A Goal owns its attachments, and an Impediment owns its history and its holds-back
  links. A Goal is immutable: a change makes a new version, and `Version` is the one it
  was read at, which its save is checked against. Neither aggregate refers to the other. An impediment reaches a goal only
  through an item the goal counts: a held-back task or pull request, or an entry of a
  held-back plan.
- Every arrow out of the Goal and the Impediment is a reference by identity, and no
  target carries a stereotype here: `Task` and `RoadmapTag` belong to Work's Task and
  Plan, `PullRequest` is GitHub's and `AgentSession` Sessions'. Task and Plan name no
  goal or impediment.
