# Model

```meta
type: model
```

> Structural view of the Brain's domain model: the aggregate, its value objects,
> and their relationships. `domain.md` holds the responsibilities in prose.

## Model diagram

```mermaid
classDiagram
    class KnowledgeNote {
        <<aggregate root>>
        +Id id
        +String title
        +String body_md
        +PARACategory category
        +NoteSource source
        +Integer effort
        +Timestamp created_at
        +Timestamp updated_at
    }
    class ProjectRef {
        <<value object>>
        +String repo_id
        +String project_name
    }
    class Tag {
        <<value object>>
        +String name
    }
    class RoadmapContribution {
        +String tag
    }
    class TaskLink {
        <<value object>>
        +String task_id
    }
    class PARACategory {
        <<value object>>
        +String folder
        +String name
        +Integer order
    }
    class NoteSource {
        <<enumeration>>
        inbox
        manual
        import
    }

    KnowledgeNote "1" *-- "1" PARACategory : organized under
    KnowledgeNote --> NoteSource : originated from
    KnowledgeNote "1" *-- "0..*" ProjectRef : scoped to
    KnowledgeNote "1" *-- "0..*" Tag : tagged with
    KnowledgeNote "1" *-- "0..*" RoadmapContribution : contributes to
    KnowledgeNote "1" *-- "0..*" TaskLink : linked to
```

## Relationship notes

- `RoadmapContribution` and `effort` are the
  [planning fields](../devbook/domain.md#shared-value-objects) every devbook chapter
  may carry: a note carries them, and Devbook defines them, so the diagram gives
  `RoadmapContribution` no stereotype of this context's.
- `Brain` is the folder the person picked, not a building block, so the diagram
  does not draw it: it holds the notes as Markdown files.
- `ProjectRef` is written as the note's `repos` field and `TaskLink` as its
  `tasks` field (local ADR 0092 §3). A `repo:` link to a repository chapter is not a
  `ProjectRef`: it addresses one chapter. The Brain's database keeps it as an
  edge that resolves only on a machine where that repository is configured.
- `TaskLink` references a Task by id only, never by object reference,
  so the two contexts stay decoupled.
- `effort` is the [Effort](../devbook/domain.md#effort) scalar on the root. It carries no relationship to another type. Roadmap
  Planning reads and totals it.
- Neither `Tag` nor `RoadmapContribution` is an edge in the knowledge graph; for
  the contribution, see
  [its invariant](../devbook/domain.invariants.md#invariant-a-roadmap-contribution-draws-no-graph-edge).

