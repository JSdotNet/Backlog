# 12. Glossary

```meta
related: [".devbook/arc42/08-crosscutting-concepts.md#shared-data-types", ".devbook/arc42/05-building-block-view.md", ".devbook/arc42/adr/0027-the-brain-is-a-scope-beside-the-repositories.md"]
```

`.devbook/domain` owns domain vocabulary (context names, aggregates, events): see the tagged context elements in the C4 workspace for the landscape and the `## Ubiquitous Language` section of a context's `.devbook/domain/<context>/domain.md`. This glossary lists only system-wide architecture terms.

## Terms

```meta
related: [".devbook/domain/inbox/domain.md#note", ".devbook/domain/inbox/domain.md#meeting", ".devbook/arc42/06-runtime-view.md#meeting-recording", ".devbook/domain/capture/features.md#talk-note", ".devbook/domain/brain/domain.md#brain", ".devbook/arc42/08-crosscutting-concepts.md#session-record-sync", ".devbook/arc42/adr/0025-notes-ride-the-task-feed.md", ".devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md", ".devbook/arc42/adr/0042-repository-management-owns-pull-request-state.md", ".devbook/arc42/adr/0045-the-sync-service-relays-dictation-audio-to-foundry-and-keeps-none-of-it.md", ".devbook/domain/events/domain.md", ".devbook/arc42/adr/0050-events-is-its-own-bounded-context.md", ".devbook/domain/calendar/domain.md#calendar-layer", ".devbook/arc42/adr/0055-calendar-is-a-surface-of-its-own-that-reads-layers.md", ".devbook/arc42/adr/0056-the-calendar-owns-its-grid-and-tasks-is-one-layer.md"]
```

| Term | Definition |
|---|---|
| **Local-first** | The desktop app owns canonical data and works fully offline; the cloud is additive, never required. |
| **Standalone mode** | Desktop running without any cloud connection; all data local, GitHub sync direct via `gh` CLI. |
| **Connected mode** | Desktop additionally syncing state to the cloud for phone access and webhook forwarding. |
| **Dot-folder contract** | Scope-portable `.inbox/` folders present at workspace, repo, and project levels. |
| **Fetch worker** | A local desktop background job that polls an external source (YouTube, website, email, GitHub). |
| **Thin cloud** | Coordinates sync, forwards webhooks, pushes notifications, hosts the PC registry and relays dictation statelessly ([ADR 0045](adr/0045-the-sync-service-relays-dictation-audio-to-foundry-and-keeps-none-of-it.md)); holds no domain data and fetches nothing. |
| **Last-write-wins** | Conflict policy where the most recent edit prevails; new items always create rather than overwrite. |
| **WoL relay** | Wake-on-LAN relay in the cloud PC registry that can wake a registered sleeping/offline machine. |
| **Sanitization boundary** | The line between what a session record may carry off the machine and what stays. |
| **Settled-fact cache** | A per-machine copy of a provider's answer about something that cannot change again. |
| **Talk note** | A [note](../domain/inbox/domain.md#note) taken on the phone during a conference talk, written in the phone's note editor. |

- **Dot-folder contract:** a repository's devbook folders sit under `.devbook/` (`.devbook/arc42/02-constraints.md#devbook-folders`); the [Brain](../domain/brain/domain.md#brain) is one folder per user outside every repository (`.devbook/arc42/adr/0026-the-brain-is-a-personal-devbook-outside-any-repository.md`).
- **Sanitization boundary:** the record is a whitelist of fields. The transcript, prompts, tool output and file contents never cross. Local ADR 0005 decides each field; `.devbook/arc42/08-crosscutting-concepts.md#session-record-sync` lists them.
- **Settled-fact cache:** for example a merged pull request or a finished month's spend. It is refetched rather than synced, safe to delete, and never kept under the workspace root. See `.devbook/arc42/08-crosscutting-concepts.md#storage-and-sync`.
- **Talk note:** outbox kind `talk-note` sends a talk-note entry still waiting in the phone's outbox as a capture. It is never called a *session note*, because *session* already names a bounded context (Sessions, the record of an AI coding session). See `.devbook/domain/capture/features.md#talk-note`.

A bounded context's ubiquitous language defines these terms, and this glossary links to them rather than restating them: [Brain](../domain/brain/domain.md#brain), [Note](../domain/inbox/domain.md#note), [Meeting](../domain/inbox/domain.md#meeting), [Readiness verdict](../domain/repositories/domain.md#readiness-verdict), [Knowledge Event](../domain/events/domain.md#knowledge-event), [Event Series](../domain/events/domain.md#event-series), [Talk](../domain/events/domain.md#talk), [Talk picks](../domain/events/domain.md#talk-picks), and [Calendar Layer](../domain/calendar/domain.md#calendar-layer).

## Shared Data Types

```meta
related: [".devbook/arc42/08-crosscutting-concepts.md#shared-data-types"]
```

`.devbook/arc42/08-crosscutting-concepts.md#shared-data-types` lists cross-container data types and links each to its owning chapter in `.devbook/domain`.
