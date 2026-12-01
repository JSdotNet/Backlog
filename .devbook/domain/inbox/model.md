# Inbox

```meta
type: model
```

> Structural view of the domain model for this bounded context: aggregates,
> entities, value objects, and their relationships. Keep this in sync with
> `domain.md`, which describes responsibilities, and `domain.invariants.md`,
> which holds the rules. This file shows structure and relationships.

## Model diagram

```mermaid
classDiagram
    class InboxItem {
        <<aggregate root>>
        +Id id
        +String title
        +String body_md
        +String source_url
        +Timestamp captured_at
        +Timestamp received_at
        +InboxStatus status
        +Date deferred_until
        +ContentKind kind
        +String[] repo_ids
        +Id list_id
    }
    class InboxList {
        <<aggregate root>>
        +Id id
        +String name
        +Id group_id
        +Integer order
    }
    class InboxGroup {
        <<aggregate root>>
        +Id id
        +String name
        +Integer order
    }
    class ContentKind {
        <<enumeration>>
        text
        article
        link
        youtube
        image
        document
        email
        code
        voice
        claude_artifact
        note
    }
    class Source {
        <<value object>>
        +CaptureSource channel
        +String person
    }
    class InboxStatus {
        <<enumeration>>
        unprocessed
        triaged
        deferred
        archived
    }
    class CaptureSource {
        <<enumeration>>
        mobile
        youtube
        website
        email
        web_clipper
        ide
        manual
        import
    }
    class RoutingTarget {
        <<value object>>
        +String domain
        +String[] repo_ids
        +Id[] task_ids
        +Timestamp routed_at
    }
    class Tag {
        <<value object>>
        +String name
        +Boolean auto_generated
    }
    class Attachment {
        <<value object>>
        +Id id
        +String name
        +String content_type
        +Long size_bytes
        +String sha256
        +String local_path
        +Timestamp downloaded_at
        +String last_error
    }

    InboxItem --> InboxStatus : has status
    InboxItem --> ContentKind : is a
    InboxItem "1" *-- "1" Source : came from
    Source --> CaptureSource : arrived through
    InboxItem "1" *-- "0..*" Tag : tagged with
    InboxItem "1" *-- "0..1" RoutingTarget : routed to
    InboxItem "1" *-- "0..*" Attachment : arrived with
    InboxItem "0..*" --> "0..1" InboxList : filed in (by id)
    InboxList "0..*" --> "0..1" InboxGroup : grouped under (by id)
```

## Relationship notes

- Capture sets `captured_at` and the Inbox preserves it. The Inbox sets
  `received_at` on intake, and the two are kept distinct on purpose.
- The store keeps two sync flags beside the item: whether it is
  [replica-backed](domain.md#replica-backed-item), and whether its
  acknowledgement to the replica is still pending. They are bookkeeping for the
  intake and outbox adapters and are left out of the model on purpose.
