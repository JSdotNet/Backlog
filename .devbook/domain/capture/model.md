# Capture

```meta
type: model
```

> Structural view of the domain model for this bounded context: aggregates,
> entities, value objects, and their relationships. Keep this in sync with
> `domain.md` (which describes responsibilities/invariants in prose) — this
> file focuses on structure and relationships.

## Model diagram

```mermaid
classDiagram
    class Capture {
        <<aggregate root>>
        +Id id
        +CaptureSource source
        +String device_id
        +String title
        +String body_md
        +String source_url
        +Timestamp captured_at
        +Boolean synced
    }
    class SourceMetadata {
        <<value object>>
        +Map context
    }
    class Tag {
        <<value object>>
        +String name
        +Boolean auto_generated
    }
    class CaptureAttachment {
        <<value object>>
        +String id
        +String name
        +String contentType
        +Long sizeBytes
        +String sha256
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

    Capture --> CaptureSource : originated from
    Capture "1" *-- "0..1" SourceMetadata : has
    Capture "1" *-- "0..*" Tag : tagged with
    Capture "1" *-- "0..*" CaptureAttachment : brings
```

## Relationship notes

- Capture holds no reference to the resulting Inbox Item. Delivery is a one-way
  handoff via the `ItemCaptured` event; the Inbox owns the item's identity and
  lifecycle from that point on (see `dependencies.md`).
