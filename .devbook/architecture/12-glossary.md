# 12. Glossary

```meta
related: [".devbook/architecture/08-crosscutting-concepts.md#shared-data-types", ".devbook/architecture/05-building-block-view.md", ".devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md"]
```

`.devbook/domain` owns domain vocabulary (context names, aggregates, events): see the tagged context elements in the C4 workspace for the landscape and the `## Ubiquitous Language` section of a context's `.devbook/domain/<context>/domain.md`. This glossary lists only system-wide architecture terms.

## Terms

```meta
related: [".devbook/domain/inbox/domain.md#note", ".devbook/domain/inbox/domain.md#meeting", ".devbook/architecture/06-runtime-view.md#meeting-recording", ".devbook/domain/capture/features.md#talk-note", ".devbook/domain/brain/domain.md#brain", ".devbook/domain/sync/context.md", ".devbook/architecture/adr/0088-what-rides-the-task-feed.md", ".devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md", ".devbook/architecture/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md", ".devbook/domain/events/domain.md", ".devbook/architecture/adr/0101-events-its-own-context-and-its-map.md", ".devbook/domain/calendar/domain.md#calendar-layer", ".devbook/architecture/adr/0099-the-calendar-reads-layers-on-its-own-grid.md"]
```

| Term | Definition |
|---|---|
| **Local-first** | The desktop app owns canonical data and works fully offline; the cloud is additive, never required. |
| **Standalone mode** | Desktop running without any cloud connection; all data local, GitHub sync direct via `gh` CLI. |
| **Connected mode** | Desktop additionally syncing state to the cloud for phone access and webhook forwarding. |
| **Dot-folder contract** | Scope-portable `.inbox/` folders present at workspace, repo, and project levels. |
| **Fetch worker** | A local desktop background job that polls an external source (YouTube, website, email, GitHub). |
| **Thin cloud** | Coordinates sync, forwards webhooks, pushes notifications, hosts the PC registry; holds no domain data and fetches nothing. |
| **Last-write-wins** | Conflict policy where the most recent edit prevails; new items always create rather than overwrite. |
| **WoL relay** | Wake-on-LAN relay in the cloud PC registry that can wake a registered sleeping/offline machine. |
| **Sanitization boundary** | The line between what a session record may carry off the machine and what stays. |
| **Settled-fact cache** | A per-machine copy of a provider's answer about something that cannot change again. |
| **Talk note** | A [note](../domain/inbox/domain.md#note) taken on the phone during a conference talk, written in the phone's note editor. |

- **Dot-folder contract:** a repository's devbook folders sit under `.devbook/` (`.devbook/architecture/02-constraints.md#devbook-folders`); the [Brain](../domain/brain/domain.md#brain) is one folder per user outside every repository (`.devbook/architecture/adr/0092-the-brain-a-personal-devbook-and-its-own-context.md`).
- **Sanitization boundary:** the record is a whitelist of fields. The transcript, prompts, tool output and file contents never cross. Local ADR 0087 decides each field; `.devbook/architecture/08-crosscutting-concepts.md#session-record-sync` lists them.
- **Settled-fact cache:** for example a merged pull request or a finished month's spend. It is refetched rather than synced, safe to delete, and never kept under the workspace root. See `.devbook/architecture/08-crosscutting-concepts.md#storage-and-sync`.
- **Talk note:** outbox kind `talk-note` sends a talk-note entry still waiting in the phone's outbox as a capture. It is never called a *session note*, because *session* already names a bounded context (Sessions, the record of an AI coding session). See `.devbook/domain/capture/features.md#talk-note`.

A bounded context's ubiquitous language defines these terms, and this glossary links to them rather than restating them: [Brain](../domain/brain/domain.md#brain), [Note](../domain/inbox/domain.md#note), [Meeting](../domain/inbox/domain.md#meeting), [Readiness verdict](../domain/repositories/domain.md#readiness-verdict), [Knowledge Event](../domain/events/domain.md#knowledge-event), [Event Series](../domain/events/domain.md#event-series), [Talk](../domain/events/domain.md#talk), [Talk picks](../domain/events/domain.md#talk-picks), and [Calendar Layer](../domain/calendar/domain.md#calendar-layer).

## Shared Data Types

```meta
related: [".devbook/architecture/08-crosscutting-concepts.md#shared-data-types"]
```

`.devbook/architecture/08-crosscutting-concepts.md#shared-data-types` lists cross-container data types and links each to its owning chapter in `.devbook/domain`.
