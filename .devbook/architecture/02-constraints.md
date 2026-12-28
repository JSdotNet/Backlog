# 02. Constraints

```meta
```

These constraints are stable design boundaries, not reopened per feature.

## Technical Constraints

```meta
related: [".devbook/architecture/08-crosscutting-concepts.md#storage-and-sync", ".devbook/architecture/adr/0095-model-calls-and-audio.md"]
```

| Constraint | Implication |
|---|---|
| **Local-first canonical storage** | The desktop's own local store is the single source of truth. |
| **The local store is never file-synced** | The workspace root is a local folder, and multi-device use goes through the sync service. |
| **A repository devbook stays markdown-canonical** | A repository's hand-edited devbook markdown remains the source of truth. |
| **Local-first, offline-capable** | All core workflows run without connectivity; the cloud is additive only. |
| **All capture runs locally** | Desktop workers poll YouTube, websites and email, so credentials stay on the machine. |
| **Cloud is a thin sync/coordination layer** | The cloud holds only sync state, webhook forwarding, push, and the machine registry. |
| **Scope-portable dot-folder contract** | `.inbox/` exists at workspace, repo, and project levels; the workspace-root `.tags/` holds shared tags and relationships. |
| **Cloud service targets the .NET stack** | It follows the organization's .NET guidance (`.devbook/architecture/09-architecture-decisions.md`); desktop and phone use their own stacks. |

- **All capture runs locally:** Dictation goes to the phone's own recogniser, and no capture is sent to a hosted model (`.devbook/architecture/adr/0095-model-calls-and-audio.md`).
- **Local-first canonical storage:** Tasks live in one SQLite database, and a task's content is markdown text inside it (`.devbook/architecture/adr/0086-local-persistence-sqlite-units-of-work-and-the-change-journal.md`). A second device's canonical copy reconciles through the cloud replica; neither the replica nor any other device becomes the system of record.
- **The local store is never file-synced:** A file-sync product such as OneDrive or Dropbox corrupts the SQLite database. The file is binary and unmergeable, and WAL sidecars sync out of step with it (`.devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md`). The same holds for every derived database: the Brain folder may live in a file-sync product, so nothing derived is written into it (`.devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md`).
- **A repository devbook stays markdown-canonical:** The graph, reading outline, retrieval and diagram indexes are generated and never authoritative. A reader falls back to the markdown when they are absent (`.devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md`).
- **Cloud is a thin sync/coordination layer:** This is the glossary's *Thin cloud* (`.devbook/architecture/12-glossary.md#terms`). It does no inbox fetching, domain CRUD or full-text search. A replica held only to reconcile devices counts as sync state: it enforces no invariant, answers no UI query and runs no domain logic (`.devbook/architecture/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md`).
- **Scope-portable dot-folder contract:** A repository's devbook folders sit under
  `.devbook/` ([Devbook Folders](#devbook-folders)).
  The Brain is one folder per user, outside every repository
  (`.devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md`).

## Devbook Folders

```meta
related: [".devbook/architecture/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md"]
```

The devbook folders, `architecture`, `domain`, `tech`, `design`, and `ai`, sit under `.devbook/` on the devbook convention, because the devbook checker supports only that layout; keeping the root-level dot-folders would have meant a fork of the generator. `components.devbook` in `.devbook/config.json` records the release and adopted folders, and `devbook:update` is its only writer. The derived layer stays a local build output (local ADR 0089 §1), so nothing under `_meta/` is committed. The product still reads a root-level `.<name>` as the legacy fallback. [Local ADR 0089 §2](adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md) says what the product reads from it.

## Organizational & Process Constraints

```meta
```

| Constraint | Implication |
|---|---|
| **No account required for personal use** | Standalone mode works without login; cloud connection uses device-based auth. |
| **GitHub as the external issue system** | Tasks sync to GitHub issues; the system integrates via `gh` CLI / GitHub API and webhooks. |
| **Personal, single-user only** | The documented scope is personal use; multi-user and collaborative workflows are outside the current architecture baseline. |
| **Governed guidance grounding** | Cloud-service decisions are grounded in the inherited organization ADRs under `.devbook/architecture/adr/guidelines/`. |

- **Governed guidance grounding:** those ADRs are checked in, and arc42 chapters link to a record rather than restating it.




