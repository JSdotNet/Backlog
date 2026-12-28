# ADR 0083: Backlog calls no hosted model, and Azure Foundry leaves

```meta
date: 2026-12-15
related: [".devbook/arc42/adr/0004-knowledge-index-is-a-generated-local-database.md", ".devbook/arc42/adr/0014-attachments-travel-through-a-blob-store-beside-the-replica.md", ".devbook/arc42/adr/0023-inbox-items-may-be-read-by-the-foundry-model.md", ".devbook/arc42/adr/0030-stored-credentials-go-through-the-os-protected-envelope.md", ".devbook/arc42/adr/0033-the-dashboard-sends-its-figures-to-foundry-whichever-part-was-pressed.md", ".devbook/arc42/adr/0045-the-sync-service-relays-dictation-audio-to-foundry-and-keeps-none-of-it.md", ".devbook/arc42/adr/0048-meeting-audio-is-recorded-as-aac-in-an-adts-stream.md", ".devbook/arc42/adr/0049-the-desktop-transcribes-a-meeting-recording-through-foundry-then-removes-the-audio.md", ".devbook/arc42/adr/0063-the-sync-tier-deploys-from-hand-written-bicep-through-azd.md", ".devbook/arc42/adr/0070-model-calls-stay-on-the-foundry-adapter-and-gain-an-evaluation-set.md", ".devbook/architecture/02-constraints.md#technical-constraints", ".devbook/architecture/05-building-block-view.md#desktop-app", ".devbook/architecture/05-building-block-view.md#cloud-service", ".devbook/architecture/06-runtime-view.md#meeting-recording", ".devbook/architecture/07-deployment-view.md#cloud-deployment-azure", ".devbook/architecture/12-glossary.md#terms", ".devbook/domain/inbox/requirements.md#recordings-on-a-note", ".devbook/domain/capture/features.md#speech-to-text-capture", ".devbook/domain/insights/features.md#ai-providers-overview"]
c4: [backlog.desktop]
c4-touches: [backlog.cloud, backlog.mobile, backlog.desktop.shell, backlog.desktop.inbox, backlog.desktop.insights, backlog.desktop.devbook, backlog.desktop.brain]
```

Backlog calls no hosted model: Azure Foundry leaves the desktop, the phone, the sync
service and the repository, and every feature that needed it is removed, not shown
disabled. Meeting transcription alone stays, as a disabled seam with no service behind
it. This record supersedes ADRs 0023, 0033, 0045 and 0070, and amends ADRs 0004 and 0049.

## Status

```meta
```

Accepted, 2026-12-15, by the repository owner, who decided it and the scope below in
the flow-spec run that recorded it. Not yet built: a flow-code run removes the code,
the infrastructure and the workflow.

A **local** decision, numbered in the local sequence. Every bare ADR number below
means the local one.

## Context

```meta
```

**Foundry backed eight features.** One Azure Foundry account, `backlog-foundry` in
resource group `JS-AI`, served them through `Backlog.Infrastructure.AzureFoundry`:

| Feature | Record |
| --- | --- |
| Ask AI, in the shell header and on every Insights part | ADR 0033 |
| The Inbox's AI triage cards and **Let AI propose the rest** | ADR 0023 |
| Create plan from an item, the drafter's batch order, the Brain's Plan this project | ADR 0023 |
| Meeting transcription and summary on the desktop | ADR 0049 |
| Cloud dictation, relayed by the sync service | ADR 0045 |
| Devbook search by meaning, through embeddings | ADR 0004 |
| The Foundry spend provider in Insights, and its tile in Settings › AI providers | — |

**It costs more than it carries.** The account, its deployments, `infra/foundry`, the
`deploy-foundry` workflow, the sync tier's cross-group role grant and the Foundry test
service are a second deployment beside the sync tier, and an Azure bill of their own,
for one person's use. ADR 0070 also asked for an evaluation set for every prompt a
person acts on, which was never built.

**The product does not need it to do its four things.** Capture, knowledge, the
backlog and monitoring each work without a model; the coding agents a person runs
already bring their own.

## Decision

```meta
```

### 1. The model-backed features are removed

```meta
```

Ask AI, the AI triage cards, the triage pass, Create plan, the drafter's batch order
and the Brain's Plan this project leave the product, with their ports, adapters,
settings and tests. Nothing shows them disabled. The rule-based Inbox suggestions,
which never asked a model, stay.

### 2. Meeting recording stays; transcription is a disabled seam

```meta
```

The phone and the desktop record a meeting as before (ADR 0048), and the audio stays
on its note (ADR 0014). `IInboxRecordingTranscriber` and the write-back
stay, with no transcriber bound. Transcribe is a button on each recording row, shown
disabled with "No transcription service is set up"; a recording is no longer
transcribed on download. ADR 0049 keeps the rules a later transcriber
meets; its Foundry route is retired.

### 3. Dictation is on-device only

```meta
```

The phone's Cloud engine, the sync service's `POST /api/sync/transcriptions` route and
its Foundry client are removed. The sync service is coordination only again, as
`02-constraints.md#technical-constraints` and the glossary's *Thin cloud* said before
ADR 0045.

### 4. Devbook search is full-text

```meta
```

Nothing computes an embedding. The devbook database keeps its structural tier, and
search answers by words (FTS5) alone (ADR 0004).

### 5. Settings and Insights keep two providers

```meta
```

Settings › AI providers keeps Claude usage and GitHub Copilot usage; the Azure Foundry
card goes, with its DPAPI-sealed key (ADR 0030). Insights loses the Foundry spend
provider.

### 6. The infrastructure leaves the repository

```meta
```

`infra/foundry`, the `deploy-foundry` workflow, the sync tier's Foundry role grant and
settings, and the Foundry test service in the AppHost are deleted. The sync tier
deploys as ADR 0063 says, without them.

## Why

```meta
```

- **One deployment, not two.** The sync tier is the only Azure deployment left, so
  provisioning, roles and cost follow one template.
- **The Azure bill drops to the sync tier's.** A personal tool pays for no model
  account and no deployments it rarely calls.
- **Less leaves the machine.** No item, figure, note or dictation is sent to a model,
  so the records that justified each send are no longer needed.
- **Transcription is the one feature worth a later service.** The person still wants
  meeting text; keeping the seam means a later service binds one port rather than
  rebuilding the write-back.

## Rejected

```meta
```

- **Keep Foundry and cut only the sync coupling.** Removing the dictation relay alone
  keeps the account, its deployments and their cost for the desktop's features.
- **Keep Foundry and trim its deployments.** Fewer deployments still leave a second
  resource group, a workflow, a key and a test service to keep.
- **Swap to another model provider now.** It keeps every feature's upkeep for a
  provider nobody has chosen yet. A later provider is a new decision, and meeting
  transcription's seam is where it would start.

## Consequences

```meta
```

- **Features go.** A person loses Ask AI, AI triage, plan drafting and cloud dictation.
  The coding agents and the MCP server stay the way to put a model to work on the
  backlog.
- **Merge into a task is removed.** It was reachable only from the AI duplicate card
  and the triage pass.
- **The Brain writes no Roadmap Tag into a note.** Plan this project was its only
  writer; ADR 0052's link writer appends task ids alone.
- **Recordings are not transcribed on download.** Transcription becomes a person's
  press on the recording row's Transcribe button, disabled with "No transcription
  service is set up" until a service is bound (ADR 0049).
- **Meeting audio stays on the note.** Nothing removes it, so it uses blob storage and
  phone space until a person removes the file or a transcriber is bound.
- **Search by meaning is gone.** A query must share words with a chapter to find it.
- **Superseded records stay as history.** ADRs 0023, 0033, 0045 and 0070 describe code
  that leaves; ADRs 0004 and 0049 keep what still holds, and ADR 0052 drops its Roadmap Tag write.
- **Settings files keep a dead key.** An `azure-foundry.json` left in app data is no
  longer read.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-15 | Accepted: Backlog calls no hosted model; Foundry and every model-backed feature leave, meeting transcription stays as a disabled seam. Supersedes ADRs 0023, 0033, 0045 and 0070; amends ADRs 0004 and 0049. | The repository owner removed Foundry to simplify deployment and cut Azure cost. |
