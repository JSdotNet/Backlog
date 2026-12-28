# Model

```meta
type: model
related: [.devbook/domain/factory/domain.md#factory-configuration, .devbook/domain/factory/domain.md#autonomy-record, .devbook/domain/factory/domain.md#sequencer-run, .devbook/domain/factory/domain.md#ship-watch, .devbook/domain/factory/domain.md#repository-pause]
```

> Structural view of the Factory's model: aggregates, the entities and value objects
> they own, and how they refer to one another. What each one means is in
> [`domain.md`](domain.md).

## Model diagram

```mermaid
classDiagram
    class FactoryConfigurationRead {
        <<aggregate root>>
        +string RepositoryAlias
        +FactoryConfigurationSource Source
        +string Configuration
        +string Commit
        +FactoryRefusal[] Refusals
        +FactoryConfigurationDraft Draft
        +FactoryPendingPullRequest Pending
        +FactoryExport Export
    }
    class FactoryLane {
        <<entity>>
        +string Id
        +string Flow
        +string[] Kinds
        +FactoryStep[] Steps
    }
    class FactoryStep {
        <<entity>>
        +string Id
        +string Phase
        +string GateKind
        +int Budget
        +string WithPrevious
    }
    class FactoryConfigurationDraft {
        <<entity>>
        +string Configuration
        +FactoryRefusal[] Refusals
    }
    class FactoryPendingPullRequest {
        <<entity>>
        +int Number
        +string Branch
        +FactoryPendingState State
    }
    class AutonomyRecord {
        <<aggregate root>>
        +string RepositoryAlias
        +AutonomyLevel Level
        +AutonomyLimits Limits
        +AutonomySwitches Switches
        +AutonomyReviewer Reviewer
        +bool AutoMerge
        +string[] ProtectedPaths
        +DateTimeOffset LevelSetAt
        +AutonomyLevel OtherDeviceLevel
    }
    class AutonomyPolicy {
        <<value object>>
        +AutonomyLimits Limits
        +AutonomySwitches Switches
        +AutonomyReviewer Reviewer
        +bool AutoMerge
    }
    class SequencerRun {
        <<aggregate root>>
        +string RunId
        +string Version
        +string Configuration
        +string Level
        +string Ceiling
        +string TargetBranch
        +string Lane
        +string Current
    }
    class GateDecision {
        <<value object>>
        +string Decision
        +string By
    }
    class ShipWatch {
        <<aggregate root>>
        +string RunId
        +int PullRequest
        +string ClearedHead
        +map Rounds
    }
    class QueuedMerge {
        <<aggregate root>>
        +string RunId
        +string Target
        +DateTimeOffset MergedAt
        +bool SpotCheck
    }
    class RepositoryPause {
        <<aggregate root>>
        +string Repository
        +PauseCause Cause
        +RepositoryPause Beneath
    }

    FactoryConfigurationRead "1" --> "many" FactoryLane : its configuration holds
    FactoryLane "1" --> "many" FactoryStep : holds
    FactoryConfigurationRead --> AutonomyPolicy : its configuration commits
    FactoryConfigurationRead "1" --> "0..1" FactoryConfigurationDraft : kept beside it
    FactoryConfigurationRead "1" --> "0..1" FactoryPendingPullRequest : edits wait in
    AutonomyPolicy ..> AutonomyRecord : applied to its flat fields
    SequencerRun ..> FactoryConfigurationRead : pins its text at a commit
    SequencerRun ..> AutonomyRecord : pins the effective level
    SequencerRun "1" --> "many" GateDecision : one per gate visit
    ShipWatch ..> SequencerRun : by RunId
    QueuedMerge ..> SequencerRun : by RunId
    RepositoryPause "1" --> "0..1" RepositoryPause : beneath
```

## Relationship notes

- The configuration, the autonomy record and the draft are keyed by the repository
  alias folded to lower case, so one repository has one of each per device.
- A sequencer run copies the configuration's text at its commit instead of referring
  to it, so a later merge never changes a run in flight.
- A run pins the effective level at start_run: the lowest of the repository's level, its
  committed ceiling and the level its brief holds it to, kept beside that ceiling. The sequencer reads the record again
  at each gate, so a lower level reaches the run there.
- The ship watch and each queued merge refer to their run by id only. The watch lives
  in a store of its own, because the run's own record is still being written while
  Report Back and Summary run.
- The autonomy record holds the policy's limits, switches, reviewer and auto-merge as
  flat fields, last read from the file, so a raise is checked against the committed
  daily budget. A run follows the policy its pinned text commits instead.
- A pause is kept per repository as `owner/name`. A red target's pause may sit
  beneath a failures pause, one level deep.
