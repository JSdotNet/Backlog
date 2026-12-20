# ADR 0095: Model calls and audio

```meta
date: 2026-12-20
related: [".devbook/arc42/02-constraints.md#technical-constraints", ".devbook/arc42/05-building-block-view.md#cloud-service", ".devbook/arc42/05-building-block-view.md#desktop-app", ".devbook/arc42/05-building-block-view.md#mobile-app", ".devbook/arc42/06-runtime-view.md#meeting-recording", ".devbook/arc42/06-runtime-view.md#talk-note-upload", ".devbook/arc42/07-deployment-view.md#cloud-deployment-azure", ".devbook/arc42/09-architecture-decisions.md", ".devbook/arc42/12-glossary.md#terms", ".devbook/arc42/adr/0102-the-repository-registry-accounts-credentials-archive-renames-and-pull-requests.md", ".devbook/arc42/adr/0087-multi-device-sync-the-replica-its-documents-and-its-identity.md", ".devbook/arc42/adr/0088-what-rides-the-task-feed.md", ".devbook/arc42/adr/0089-devbook-knowledge-where-it-is-read-from-indexed-and-annotated.md", ".devbook/arc42/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md", ".devbook/arc42/adr/guidelines/0012-agents-in-applications.md", ".devbook/domain/capture/features.md#meeting-recording", ".devbook/domain/capture/features.md#speech-to-text-capture", ".devbook/domain/inbox/features.md#classification-and-enrichment", ".devbook/domain/inbox/requirements.md#recordings-on-a-note", ".devbook/domain/insights/features.md#ai-providers-overview", ".devbook/tech/mobile.md#android-mediarecorder"]
c4: [backlog.desktop]
c4-touches: [backlog.cloud, backlog.mobile, backlog.desktop.shell, backlog.desktop.inbox, backlog.desktop.insights, backlog.desktop.devbook, backlog.desktop.brain]
```

Backlog calls no hosted model. Dictation goes to the phone's own recogniser. A meeting is recorded as
AAC in an ADTS stream and stays on its note as audio. Transcribing it is a disabled step with no
service behind it.

## Status

```meta
```

Accepted, 2026-12-20, in plan `backlog-solution-refactor`, and built. No transcriber is bound (§6).

A **local** decision. Every bare ADR number below means the local one.

## Context

```meta
```

This record merges ADR 0023 (the model reading Inbox items), 0033 (the Dashboard's figures sent to
the model), 0045 (cloud dictation), 0048 (the recording format), 0049 (meeting transcription), 0070
(the model adapter) and 0083 (Azure Foundry removed). 0083 retired the model calls the others had
decided, so only its choice, the format and the transcription rules carry over.

**The hosted models cost more than they carried.** They needed a second Azure deployment beside the
sync tier, with its own bill, for one person's use.

**The product does its work without them.** Capture, knowledge, the backlog and monitoring each work
with no model. The coding agents a person runs bring their own.

**A meeting cannot be recorded twice.** The person records an hour, often with the screen off.
Android or a battery saver may end the app, and nothing then closes the file properly. What is in the
file at that moment is all the person has.

**The phone sets two limits.** A recording is a note file, so it rides the upload of ADR 0087 §9 with
its cap of 25 MiB per file. The app runs from Android API 24, so a newer encoder cannot be the only one.

## Decision

```meta
```

| What | Today | Section |
| --- | --- | --- |
| Inbox items and Dashboard figures | No model reads them | [§2](#2-no-model-reads-the-inbox-or-the-dashboard) |
| Dictation | The phone's own recogniser | [§3](#3-dictation-uses-the-phones-own-recogniser) |
| Meeting audio | AAC in ADTS, kept on the note | [§4](#4-a-meeting-is-recorded-as-aac-in-an-adts-stream), [§5](#5-a-recording-stays-on-its-note) |
| Transcription | A disabled button over a kept port | [§6](#6-transcription-is-a-disabled-seam) |
| Devbook search | By words alone | ADR 0089 §6 |

### 1. No hosted model is called

```meta
```

No host of Backlog calls a hosted model: not the desktop, the phone or the sync service. The
repository holds no model adapter, no model deployment and no stand-in for one, and the sync service
is coordination only.

- **Nothing is shown disabled in their place,** except Transcribe (§6).
- **A model reaches the backlog from outside.** The person's coding agents use the MCP server
  (ADR 0093).
- **A model call is a new decision.** It reopens this record and says what is sent, when, and what
  happens without the service. A model with tools and a loop also follows
  [guideline 0012](guidelines/0012-agents-in-applications.md).

### 2. No model reads the Inbox or the Dashboard

```meta
```

- **Inbox suggestions come from rules.** They read the item's own text and the person's routing rules,
  on the machine
  ([Classification and enrichment](../../domain/inbox/features.md#classification-and-enrichment)).
- **The Dashboard's figures go to no assistant.** Its parts carry no Ask AI.
- **Two usage providers remain.** Settings › AI providers and Insights read Claude's and GitHub
  Copilot's usage. Reading usage is not a model call.

### 3. Dictation uses the phone's own recogniser

```meta
```

On Android that is the platform's `SpeechRecognizer`, behind `ISpeechTranscriber`. There is no engine
to choose, only a Dictation language. The sync service has no transcription route, and Backlog sends
dictation audio nowhere.

### 4. A meeting is recorded as AAC in an ADTS stream

```meta
```

- **The container is ADTS** (`.aac`, `audio/aac`). Every frame carries its own header, so no index is
  written at the end. A file cut off mid-write plays up to its last whole frame.
- **16 kHz mono at 32 kbps** is enough for speech. An hour is about 15 MB.
- **Parts close at 24 MiB.** The recording goes on in "Recording · part 2" with no gap, so no part
  meets the upload cap.
- **Android's `MediaRecorder` writes it,** inside a foreground service of type microphone. It writes
  into a pipe, and the app cuts the stream into parts between frames as it reads
  ([Android MediaRecorder](../../tech/mobile.md#android-mediarecorder)).
- **A note also accepts `audio/mp4` and `audio/x-m4a`,** for a file the person picks and for the
  browser harness, which records AAC in MP4. The sync service and the phone read one default list of
  allowed types, and a setting on the service can replace it there.

### 5. A recording stays on its note

```meta
```

It travels as any note file does (ADR 0087 §9, ADR 0088 §8). The desktop downloads it, plays it in
its row and sends it nowhere. It goes when the person removes the file or the note.

### 6. Transcription is a disabled seam

```meta
```

Each downloaded audio file on a desktop item has a Transcribe button in its row, shown disabled with
"No transcription service is set up". A download transcribes nothing.

The port `IInboxRecordingTranscriber`, the records of what was transcribed and the write-back stay in
the Inbox module, and nothing calls them. A transcriber bound later runs on that press, and keeps §7
and §8. Binding one sends meeting audio off the device, so it is a new decision under §1.

### 7. What a transcriber may be sent

```meta
```

- **Only recordings the app made.** The app knows one by the recorder's name, "Recording (interrupted)"
  or a name starting "Recording · ", and a type §4 allows. An audio file the person picked is neither
  sent nor removed, so a bound transcriber also has to take the button off its row.
- **Once per file.** The desktop keeps the sha256 of each transcribed file with the sections it wrote.
  A file with a kept sha256 is never sent again.
- **At most three failed attempts per file.** After the third, the file waits until the person asks for a
  retry, which clears its failure record. No screen offers that yet. A transcriber that is not
  available counts no attempt.
- **One file at a time, in the note's order.** A file that cannot be written yet holds back the files
  after it.
- **The audio is never re-encoded.** A service that does not take ADTS gets the same frames wrapped
  into M4A.

### 8. The write-back appends, then removes the audio

```meta
```

- **The note is read again** after the transcription returns, so an edit made meanwhile is kept.
- **`## Transcript` and `## Summary` are appended,** never written over the body. A later recording's
  sections are numbered, as in `## Transcript (part 2)`.
- **The same save removes the recording from the note.** The sync service then releases its blob
  (ADR 0087 §9), and the desktop deletes its own copy.
- **A failure changes nothing on the note.** The recording stays and still plays.
- **A phone edit that undoes it is repaired.** A note that names a transcribed file again gets the
  kept sections back where they are missing, and the file is removed again.

## Why

```meta
```

- **One Azure deployment, not two,** so provisioning, roles and cost follow one template.
- **Less leaves the machine.** No item, figure, note or dictation is sent to a model.
- **A killed recording stays playable** with no repair step.
- **Transcription is the one feature worth a later service.** The kept seam means that service binds
  one port rather than rebuilding the write-back.

## Rejected

```meta
```

| Alternative | Why not |
| --- | --- |
| Keep the hosted models with fewer deployments | That still leaves a second resource group, a workflow, a key and a stand-in to keep. |
| Move to another model provider now | It keeps every feature's upkeep for a provider nobody has chosen. |
| Relay dictation through the sync service | Audio leaves the phone, and the service does more than coordinate. |
| The phone calls a model itself | The phone would hold the model's key. |
| Record AAC in MP4 | MP4 writes its index when the recording stops, so a killed one is unplayable. |
| Record Opus in Ogg | `MediaRecorder` encodes it only from Android 10. |
| Record WAV or PCM | An hour is about 115 MB, which is several files and far more upload. |
| Transcribe every audio file on a note | A file the person picked would be sent, then removed from the note they put it on. |
| Transcribe meetings in the sync service | It would hold an hour of audio, beyond coordination. |
| Transcribe meetings on the phone | Its recogniser handles a dictation turn, not an hour of audio. |
| Mark recordings with a flag in the sync contract | It changes three contracts to say what the recorder's name says. |
| Keep the audio after its transcript, for good or until the phone has the text | Sensitive audio would stay in the blob store with no reader. The desktop cannot see what the phone holds, and the kept sections repair it (§8). |
| Retry a failing file without limit, or stop at the first failure | One repeats a refused call for ever. The other needs a press after every dropped connection. |

## Consequences

```meta
```

- **There is no Ask AI, no AI triage and no plan drafting.** The person's coding agents do that work
  over MCP. Merge into a task went too, because only the AI triage offered it.
- **Meeting audio uses storage** in the blob store and on the desktop until the person removes it.
- **A meeting is not searchable text.** The person listens back to it.
- **The phone's recogniser is Android's.** Backlog does not ask it to work offline, so what it does
  with the audio follows the phone's own settings.
- **The name decides what a transcriber takes.** A picked file named like a recording would be
  transcribed and removed, and a renamed recording would not.
- **The audio is gone after a transcript,** so a later transcriber's mistakes cannot be checked against
  the recording.
- **Only the desktop that wrote a transcript can repair it.** Until its next pull, the phone may show a
  note without its sections that names a file already gone.
- **The sync service must allow the audio types before a phone build that records ships.** Otherwise
  it refuses every recording with a 415.
- **Old local data is ignored.** An `azure-foundry.json` left in app data is not read, and a saved
  Foundry budget or usage read is dropped.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-20 | One record for model calls and audio, merging ADRs 0023, 0033, 0045, 0048, 0049, 0070 and 0083. | Plan `backlog-solution-refactor`. |
| 2026-12-15 | No hosted model is called, and transcription stays as a disabled seam (was ADR 0083). | One deployment fewer, and a lower Azure bill. |
| 2026-11-25 | Proposed, never accepted: keep the model adapter and add an evaluation set (was ADR 0070). | Nothing measured the prompts' answers. |
| 2026-11-18 | Only recordings the app made are transcribed, with three attempts at most (amended ADR 0049). | Picked audio was sent and removed, and failures were retried without limit. |
| 2026-11-17 | Meetings are recorded as AAC in ADTS, transcribed on the desktop, and the audio removed (were ADRs 0048 and 0049). | A killed recording must stay playable, and the person wanted text. |
| 2026-11-05 | The sync service relays a dictation to the model (was ADR 0045). | The phone had one dictation engine. |
| 2026-10-16 | The Dashboard sends its figures with a question (was ADR 0033). | Most charts could not be asked about. |
| 2026-10-12 | The model may read an Inbox item the person triages (was ADR 0023). | Rules cannot judge duplicates or plans. |
