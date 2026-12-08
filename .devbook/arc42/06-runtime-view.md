# 06. Runtime View

```meta
related: [".devbook/arc42/05-building-block-view.md"]
```

## Task to GitHub Issue

```meta
related: [".devbook/arc42/05-building-block-view.md#desktop-app"]
```

Creating a task writes its SQLite row locally first (local ADR 0003), then asynchronously creates
one GitHub issue per targeted repo.

![Capturing an item and pushing it to GitHub](c4:capture-to-issue)

The UI calls the Backlog service with `createTask(title, body, repo_ids, tags)`. The service upserts the row, returns the task id, then sends `POST /repos/{repo}/issues` per `repo_id`. GitHub answers `201 Created` with `issue_number` and `html_url`, which the service stores as `github_issue_ids`. The UI shows the links once they exist.

## State Sync and Webhook Forwarding

```meta
related: [".devbook/arc42/05-building-block-view.md#cloud-service"]
```

In connected mode the desktop pushes its task changes to the sync service, and the
phone pulls them from the task feed. `.devbook/arc42/08-crosscutting-concepts.md#task-sync`
has the reconciliation.

> Webhook forwarding is not built: no route receives GitHub webhooks.

![Syncing task state between devices](c4:state-sync)

The desktop sends `POST /api/sync/tasks` with what changed since its watermark; the service upserts into the `tasks` container and answers 200. The phone sends `GET /api/sync/tasks?since=cursor` and gets 200 with the documents and the next cursor.

On the unbuilt webhook path, the service validates the HMAC signature and stores a `WebhookEvent` with a TTL of 24 hours. It answers 202 and forwards `github.event` to the desktop over SSE.

## Mobile Capture and Sync

```meta
related: [".devbook/arc42/05-building-block-view.md#mobile-app", ".devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md"]
```

A capture is written to the phone's SQLite outbox before the network is touched, then sent in order. The phone shows the item at once, marked waiting, and delivers it when the service answers.

```mermaid
sequenceDiagram
    actor ME
    participant App as Phone App
    participant Outbox as SQLite Outbox
    participant Sync as Sync Service

    ME->>App: Capture (title)
    App->>Outbox: INSERT outbox (id v7, kind=capture, attempts=0)
    App-->>ME: Row shown at once, marked waiting

    loop Oldest entry first
        alt Service reports a newer version than the app
            Outbox->>Outbox: 426 from the app itself, nothing sent: held in place, attempts kept, stop the flush, retry in 10 min
        else
            Outbox->>+Sync: POST /api/sync/inbox (same id every attempt)
            alt 201 Created, or 200 for an id it already holds
                Sync-->>-Outbox: Capture
                Outbox->>Outbox: DELETE entry
                App->>Sync: GET /api/sync/inbox (refresh, cache the list)
            else No network, timeout, 5xx or 401
                Outbox->>Outbox: attempts+1, last_error, wait 2s·2^(n-1), stop the flush
            else Any other 4xx
                Outbox->>Outbox: set aside as refused, continue with the next entry
            end
        end
    end

    Note over App,Outbox: Five failures park the head entry and hold the queue behind it, resume, network back or a tap tries again
```

- **One outbox, many kinds.** Each row is `id, kind, payload, attempts, last_error, created_at`. Every kind shares one queue and order:

  | Kind | What it carries |
  | --- | --- |
  | `capture` | A capture. |
  | `task` | A task, sent to its own endpoint. |
  | `note` | A note the phone creates or edits (**Mobile Note Sync**). |
  | `talk-note` | An entry an earlier build left queued, which it drains (**Talk Note Upload**). |
  | `capture-edit` | A capture's new title and body, sent as `PUT /api/sync/inbox/{id}`. |
  | `capture-withdraw` | A capture the phone deleted, sent as `POST /api/sync/inbox/{id}/ack`. |

  Kind tokens are stored values and never change.
- **Oldest first, head of line.** A transient failure stops the flush. No network, a timeout and a 5xx count, as does a 401 from a service that restarted with a new signing key. Retries come after 2s, 4s, 8s, 16s; the fifth failure parks the entry as *waiting — tap to retry*, still first in line. A refusal (any other 4xx but 426) is set aside at once and holds nothing up.
- **Held while the service is newer.** A 426 is the phone's own answer when the service reports a version above the app's (local ADR 0005 §Version compatibility). Nothing was sent. The head entry keeps its place and attempts, and the flush stops. It is tried again ten minutes on, so a rolled-back service takes the queue without a tap.
- **Same id on every attempt.** The id is minted (`Guid.CreateVersion7()`) when queued. The service answers a repeat with 200 and the capture it holds, so a lost 201 delivers once.
- **Flush triggers.** A flush starts on:
  - queuing an entry;
  - the backoff timer;
  - the app returning to the foreground;
  - the network coming back;
  - a tap on a parked entry.

  The last three skip the pending wait and give a parked entry its attempts back.
- **The list outlives the service.** Every successful pull is kept in the same file with its time. A failed pull, including 503 `sync.replica_unavailable` while the Cosmos emulator warms up, shows that list with one line saying why it is not newer.
- **The phone's own captures, plus its notes and meetings.** The Inbox tab lists captures from the phone channel (`mobile`) until the desktop decides each, beside the synced notes and meetings, which stay. The phone sends no decision: triage stays on the desktop (`.devbook/domain/inbox/features.md#triage-stays-on-the-desktop`).
- **Edit and delete until decided.** A capture still waiting, and not being sent, is rewritten or removed in its outbox entry, so a deleted one never reaches the service. Any other capture queues a `capture-edit` or a `capture-withdraw` entry (`.devbook/domain/inbox/features.md#edit-and-delete-a-capture-on-the-phone`). The service stamps an edit on its own clock, or one tick after the held stamp.

  | Answer | Result |
  | --- | --- |
  | 404 `inbox.item_not_found` | The desktop already decided it: delivered, with one calm line saying so. |
  | 400 `inbox.capture_invalid` | A blank or overlong title or body: refused. |
  | Bare 404 or 405 on the edit route | An older service: set aside with "The cloud service cannot change a capture yet." |
  | Bare 404 or 405 on the acknowledgement route | A request gone astray, since every service has the route: held and tried again, never delivered. |

  A capture tombstone wins over a live capture whatever their stamps, so a decision racing an edit still ends tombstoned.
- **Notes and meetings come back.** Notes and meetings are the Inbox kinds the phone also pulls, on the task feed (**Mobile Note Sync**).

## Capture Attachments

```meta
related: [".devbook/arc42/adr/0014-attachments-travel-through-a-blob-store-beside-the-replica.md", ".devbook/arc42/05-building-block-view.md#cloud-service", ".devbook/domain/capture/domain.md#capture"]
```

A capture's files travel beside it (local ADR 0014). The phone uploads each file first, under an id it mints, then posts the capture naming them; the capture document carries only metadata. A note's files take this path too (**Mobile Note Sync**).

- **Upload, then capture.** `PUT /api/sync/attachments/{id}` carries the bytes, their `Content-Type` and their SHA-256 in `X-Attachment-Sha256`. The service stages files at `{ownerId}/{id}`. Before storing anything it refuses a type off the allowlist (415), a body over the cap (413) or a malformed digest (400). It commits only on a digest match; a mismatch is 400. The same bytes under the same id are a 200 that writes nothing; different bytes are a 409. Success is 201 `StoredAttachment`.
- **A capture names only what is there.** `POST /api/sync/inbox` with `attachments` is refused (400 `inbox.capture_attachment_missing`, naming the ids) unless every file is stored under this owner with the claimed size and digest. Otherwise it upserts the metadata and answers 201 `InboxItem`.
- **The desktop fetches** each file with `GET /api/sync/attachments/{id}`, served as a download with `nosniff`; another owner's id is a 404. The Inbox intake:
  1. records the files in `inbox_item_attachments` and saves the item first;
  2. downloads each file, checks its SHA-256 and writes it into the item's folder.

  A failed file keeps its reason and waits for Retry; the item is received either way (`.devbook/domain/inbox/requirements.md#capture-attachments`).
- **Acknowledgement releases.** The tombstone arrives as the phone's `POST /api/sync/inbox/{id}/ack` or the desktop's `POST /api/sync/tasks` tombstone, answered 200. Once stored, the service deletes the held capture's files. A failed delete is logged and left to the container's 30-day lifecycle rule; the acknowledgement never fails on it.

![A capture's files travelling beside it](c4:capture-attachments)

## Talk Note Upload

```meta
related: [".devbook/domain/capture/features.md#talk-note", ".devbook/arc42/06-runtime-view.md#capture-attachments", ".devbook/arc42/06-runtime-view.md#mobile-capture-and-sync"]
```

The note replaced the talk note (`.devbook/arc42/12-glossary.md#terms`). Outbox kind `talk-note` now only drains entries an earlier build left queued, and its staged uploads are the path a note's files take (**Mobile Note Sync**). The payload is the capture with attachment metadata and the ids of files already uploaded; the bytes wait in `talk-notes/outbox/`, since an outbox row holds JSON.

```mermaid
sequenceDiagram
    actor ME
    participant App as Phone App
    participant Outbox as SQLite Outbox
    participant Files as talk-notes/outbox
    participant Sync as Sync Service

    Note over App,Files: Queued by an earlier build: pictures downscaled, size + sha256 taken
    App->>Outbox: Entry (id v7, kind=talk-note, capture + uploaded=[])
    App-->>ME: Inbox row marked waiting

    loop Each file not yet uploaded
        Outbox->>+Sync: PUT /api/sync/attachments/{id} (X-Attachment-Sha256)
        alt 201, or 200 for the same bytes
            Sync-->>Outbox: StoredAttachment
            Outbox->>Outbox: Checkpoint: uploaded += id, attempts = 0
        else No network, timeout, 5xx or 401
            Sync-->>Outbox: Transient — attempts+1, back off, stop the flush
        else 409, 413 or 415
            Sync-->>-Outbox: Refused — set aside, naming the file
        end
    end

    Note over App,Outbox: A service newer than the app is sent no upload and no post: the app's own 426 holds the entry as it is

    Outbox->>+Sync: POST /api/sync/inbox (same id, attachments: metadata)
    Sync-->>-Outbox: 201 InboxItem
    Outbox->>Outbox: DELETE entry
    Outbox->>Files: Delete the note's files
    App-->>ME: "synced"
```

- **Prepared once, when queued.** Pictures were downscaled (1600 px longest edge, JPEG, EXIF reduced to orientation) unless the note kept originals. Size and SHA-256 come from the bytes that will go.
- **Uploads, checkpointed.** An attempt uploads each file not yet listed, then posts the capture. Each landed upload is written back into the entry (`IStagedOutboxKind`) and restores its attempts. A retry therefore resumes at the first file still to go with a fresh backoff budget.
- **One refusal refuses the note.** A 409, 413 or 415 on a file sets the entry aside naming the file; the capture is never posted without it.
- **Held while the service is newer.** A 426 on any request is the phone's own answer (**Mobile Capture and Sync**). The entry keeps its place, attempts and uploaded files until the verdict is next due.
- **Released on delivery.** The phone deletes the files once the capture is taken (201, or 200 for a known id).
- **Status from the outbox.** *synced* once the entry is gone, *uploading i of n* during an attempt, *waiting* otherwise, *waiting — tap to retry* once parked.

## Meeting Recording

```meta
related: [".devbook/domain/capture/features.md#meeting-recording", ".devbook/domain/inbox/domain.md#meeting", ".devbook/domain/inbox/requirements.md#recordings-on-a-note", ".devbook/arc42/06-runtime-view.md#talk-note-upload", ".devbook/arc42/06-runtime-view.md#mobile-note-sync", ".devbook/arc42/adr/0048-meeting-audio-is-recorded-as-aac-in-an-adts-stream.md", ".devbook/arc42/adr/0014-attachments-travel-through-a-blob-store-beside-the-replica.md", ".devbook/arc42/adr/0049-the-desktop-transcribes-a-meeting-recording-through-foundry-then-removes-the-audio.md", ".devbook/tech/mobile.md#android-mediarecorder", ".devbook/tech/cloud.md#gpt-4o-transcribe"]
```

A meeting is an Inbox item of content kind `meeting`. It starts from the note editor's Meeting type and **Record**, or from `/notes/new?kind=meeting`, which opens a new one already recording. Only a meeting records. Its recording reaches the desktop as one more of its files, and the desktop turns it into text in its body. The journey after Stop is the staged note-file upload of **Talk Note Upload**, and the note itself syncs as **Mobile Note Sync** describes. Local ADR 0048 decides the recording, local ADR 0049 the transcription; both are built.

```mermaid
sequenceDiagram
    actor ME
    participant Editor as Note editor
    participant Rec as RecordingService
    participant Files as notes/recordings
    participant Outbox as SQLite Outbox
    participant Sync as Sync Service
    participant Desk as Desktop
    participant Worker as Transcription worker
    participant Foundry as Azure Foundry

    ME->>Editor: Record
    Editor->>Rec: Start (foreground service, type microphone)
    Rec->>Files: AAC ADTS stream, 16 kHz mono, 32 kbps
    Rec-->>ME: Ongoing notification: timer, Pause, Stop

    opt File reaches 24 MB
        Rec->>Files: Close the part, open "part 2" with no gap
    end

    ME->>Editor: Stop
    Rec->>Files: Close the file
    Rec-->>Editor: File, duration, size, sha256
    Editor->>Outbox: Note document + file, staged
    Editor-->>ME: "Recording · duration" plays in place

    loop Each file not yet uploaded
        Outbox->>Sync: PUT /api/sync/attachments/{id} (checkpointed, retried alone)
    end
    Outbox->>Sync: POST /api/sync/tasks (type note, names the file)
    Desk->>Sync: Pull the note, download the file
    Desk-->>ME: Inbox item with a player
    Desk->>Worker: Queue the note

    alt sha256 already transcribed
        Worker->>Desk: Append the kept sections if missing, remove the file
    else New recording, Foundry configured
        Worker->>Worker: Remux ADTS to M4A parts of at most 5 min
        loop Each part, in order
            Worker->>+Foundry: Transcribe (gpt-4o-transcribe, prompt = tail of the part before)
            Foundry-->>-Worker: Text, headed [hh:mm:ss] by the worker
        end
        Worker->>+Foundry: Summarize the transcript (chat deployment)
        Foundry-->>-Worker: Summary, decisions, - [ ] action items
        Worker->>Desk: Re-read the note, append ## Transcript + ## Summary, remove the file, keep the sha256
    else A part or the summary failed
        Worker-->>Desk: Nothing changes; tried again on the next pull or start
    end

    Desk->>Sync: POST /api/sync/tasks (note no longer names the file)
    Sync->>Sync: Release the dropped file's blob
```

- **Started in the foreground.** Android 11 and later let a microphone service start only while the app is on screen, so Record starts it from the open note.
- **A stream, not a container.** The file is an ADTS stream of self-contained AAC frames (local ADR 0048), so whatever was written before the app ended plays.
- **Recovered on start.** A file left in `notes/recordings/` by an ended recording is attached to its note as "Recording (interrupted)" the next time the app starts.
- **Paused by a call.** A phone call takes the microphone; the recording pauses and resumes only on Resume.
- **A note gone mid-recording.** When the pull hides the note because the desktop deleted it, the recording runs on and Stop saves it to a new note "Recording · <date>".
- **The upload is the existing one.** Each part is a note file: uploaded over any connection before the note that names it, checkpointed and retried on its own. A 409, 413 or 415 on a part sets the whole note aside, as for any file. The sync service allows `audio/aac`, `audio/mp4` and `audio/x-m4a`; the deployed service must carry that before a phone build that records ships.
- **Transcribed once, on the desktop.** `InboxRecordingTranscriptionWorker` takes one note at a time, queued by the pull that brought a recording down and, on start, for every open note with one. `TranscribeRecordingsCommand` keeps each transcribed sha256 with its sections, so a file is never sent twice. Without Foundry configured, nothing is sent and the recording stays.
- **Appended, never replaced.** The note is read again after Foundry answers, so a phone edit that arrived meanwhile is kept. A later file of a rolled-over recording appends `## Transcript (part 2)`.
- **The audio goes with the transcript.** The same save removes the file from the note; the pushed note releases its blob, as **Mobile Note Sync** says. A phone edit that names the file again is repaired from the kept sections on the next pull.

## Mobile My Day and Task Push

```meta
related: [".devbook/arc42/05-building-block-view.md#mobile-app", ".devbook/arc42/06-runtime-view.md#mobile-capture-and-sync", ".devbook/domain/work/features.task.md#my-day", ".devbook/domain/work/domain.task.md#agenda-time", ".devbook/domain/work/domain.md#completed", ".devbook/arc42/adr/0032-my-day-preferences-ride-the-task-feed.md", ".devbook/arc42/adr/0072-the-tasks-pane-groups-by-plan-and-a-plan-is-queued-as-a-whole.md"]
```

The phone's Today tab is My Day and nothing else. It reads the owner's task feed, not a My Day endpoint, and keeps only a projection of it. All four writes go through the device outbox:

- a task added for today;
- a task in today's My Day marked done or undone;
- one of its steps ticked or unticked;
- that task moved to tomorrow.

```mermaid
sequenceDiagram
    actor ME
    participant Tasks as Phone Today tab
    participant View as task_view (SQLite)
    participant Outbox as SQLite Outbox
    participant Sync as Sync Service

    ME->>Tasks: Add "Call Kim at 3pm"
    Tasks->>Outbox: INSERT outbox (id v7, kind=task, TaskChange with InMyDayOn=today, AgendaAt 15:00)
    Tasks->>View: UPSERT row (server stamp 0)
    Tasks-->>ME: In My Day at once, marked waiting

    Outbox->>+Sync: POST /api/sync/tasks (same id every attempt)
    Sync-->>-Outbox: 200 Accepted
    Outbox->>Outbox: DELETE entry

    loop Until hasMore is false
        Tasks->>+Sync: GET /api/sync/tasks?since=cursor
        alt Page
            Sync-->>-Tasks: TaskChangeRecords, next cursor
            Tasks->>View: Fold page (LWW, tombstones kept, captures skipped) + cursor
        else 400 sync.cursor_malformed / sync.cursor_expired
            Tasks->>View: Forget the cursor, pull again from the beginning
        end
    end
```

An edit to a task already in My Day takes the same path from the outbox onward:

```mermaid
sequenceDiagram
    actor ME
    participant Tasks as Phone Today tab
    participant View as task_view (SQLite)
    participant Outbox as SQLite Outbox
    participant Sync as Sync Service

    ME->>Tasks: Mark done, tick a step, or move to tomorrow
    Tasks->>View: Read the task's row
    Tasks->>Outbox: INSERT outbox (new entry id v7, kind=task, whole TaskChange under the task's id, UpdatedAt now)
    Tasks->>View: UPSERT edited row (server stamp 0)
    Tasks-->>ME: Change shown at once, marked waiting

    Outbox->>+Sync: POST /api/sync/tasks (same document every attempt)
    Sync-->>-Outbox: 200 Accepted
    Outbox->>Outbox: DELETE entry
    Tasks->>Sync: GET /api/sync/tasks?since=cursor (fold as above)
```

- **Fold the feed.** The phone pulls `GET /api/sync/tasks?since=` from its cursor until `hasMore` is false, keeping each page with its cursor in one transaction. Records fold into one `task_view` row per task:
  - the later `UpdatedAt` wins;
  - an equal stamp goes to the higher server stamp, then to the tombstone;
  - a `DeletedAt` hides the row, which is kept so page order never changes the result;
  - a non-task document never becomes a row: a `capture` is the Inbox's (ADR 0009), a `note` folds into its own view (ADR 0025).
- **Preferences are kept, not folded.** A `my-day-preferences` document is taken out of the page, the later `UpdatedAt` wins, and it is saved in the same transaction. The phone never writes it and reads `clearsOvernight: true` until one arrives (ADR 0032).
- **The roadmap plan is kept the same way.** A `work-plan` document is taken out of the page whole. Desktops write the plan under `work-plan` (local ADR 0073 §10), and the phone still reads a `roadmap-plan` one, which the replica keeps until the plan is next edited. The later `UpdatedAt` wins, and it is saved in the same transaction. The phone reads only each item's `tag` and `myDayOn` off it and never writes it (local ADR 0072 §8). A file from a build without its table pulls the feed from the start once; a file that kept it as `roadmap_plan` renames it to `work_plan` and keeps its cursor.
- **My Day is arithmetic.** The phone applies the desktop's rule ([My Day](../domain/work/requirements.task.md#my-day), [one rule](../domain/work/domain.invariants.md#invariant-a-task-and-a-plan-are-in-my-day-by-one-rule)) over `task_view` and the kept preferences (ADR 0032 §5). A plan's stamp is the `myDayOn` of the items carrying its tag, matched by the roadmap's slug. The phone has no session queue, so a plan's run state reads off its entries alone.
- **Other rows are one open list.** Timed tasks come first by agenda start, then the untimed in My Day order, with Done today below (`.devbook/domain/work/features.task.md#my-day`). A carried row has no agenda time and sits with the untimed.
- **A rejected cursor starts over.** `sync.cursor_malformed` or `sync.cursor_expired` drops the cursor and pulls from the beginning; kept rows fold to the same result. Any other failure keeps the list with one line saying why.
- **Adding is a push.** The phone builds a `TaskChange` with a `Guid.CreateVersion7()` id and the typed title. It sets type `task`, status `draft` and priority `medium`, with `CreatedAt` now and `InMyDayOn` today. When the words name a clock time ("Call Kim at 3pm"), quick add takes it out of the title and sets `AgendaAt` to it and `AgendaMinutes` to 30 ([Agenda time](../domain/work/domain.task.md#agenda-time)). It is queued as outbox kind `task` and posted to `POST /api/sync/tasks` with a capture's order, backoff and waiting marker. A retry sends the same id, and the whole-document upsert makes it idempotent (ADR 0005).
- **At once, then replaced.** The `task_view` row is written at queue time with server stamp 0, marked waiting. The pull after delivery brings back the replica's copy, which replaces it.
- **An edit is a whole document.** The later `UpdatedAt` wins whole (ADR 0005), so the phone cannot send one field. It takes the row from `task_view`, applies the edit, stamps `UpdatedAt` now and queues the whole `TaskChange` as kind `task`. If the phone's clock is behind the row's stamp, the edit is stamped one millisecond past it. An edit that changes nothing queues nothing. The edits are:
  - Done, which ticks as the desktop's checkbox does;
  - Undone, which clears `completed_on`;
  - a step edit, which changes one sub-item's status;
  - Move to tomorrow, which sets `InMyDayOn` to the local date plus one day and drops the agenda time.
- **An edit rewrites the entry text.** The desktop's next save reads fields back off the text. The phone therefore builds the title, metadata line and body from `ContentMd` and applies the desktop control's `EntryTextParser` rewrite. `EntryTextParser` reads status, `completed_on` and `in_my_day_on` back. When the body changed, it also reads the steps' statuses back by position.

  Done writes `!done` onto every step chapter; a step tick flips a `[ ]` marker or writes the step's `!done` or `!ready`. A step with no place in the text is still set in the sub-item list. `TaskEdits` is the one service the screens call.
- **Every edit gets its own entry**, with its own entry id and the task's id in the `TaskChange`. Two quick taps therefore arrive in order and a retry is idempotent. The edit shows at once, marked waiting; the marker looks for the task's id inside the queued document, since the entry id differs. A pull bringing an older copy does not undo it, because the edit's stamp is later.
- **A refused edit stays on the phone.** If the service refuses and answers the same on every retry, the outbox sets the entry aside. The row keeps the edit until another device's later write replaces it.
- **A concurrent desktop edit wins or loses whole.** The phone's narrow edits make this rare; it is the cost of sending documents rather than field changes.

A repeating task the phone ticks gets its next occurrence from the desktop:

```mermaid
sequenceDiagram
    participant Phone as Phone App
    participant Sync as Sync Service
    participant A as Desktop A
    participant B as Desktop B

    Phone->>Sync: POST /api/sync/tasks (repeating task ticked)
    A->>Sync: GET /api/sync/tasks?since=cursor
    Sync-->>A: Ticked copy of a task A held unticked
    A->>A: Replica merge runs Occurrence Spawning
    A->>Sync: POST successor (id from OccurrenceSpawning.SuccessorId)
    B->>Sync: GET /api/sync/tasks?since=cursor
    Sync-->>B: Ticked copy and successor
    B->>B: Same successor id, or already held: one document
    Phone->>Sync: GET /api/sync/tasks (successor arrives in My Day)
```

- **The phone never spawns an occurrence.** The desktop's merge runs Occurrence Spawning, as the desktop's own tick does. The successor is a desktop write that the next sync pushes and the phone pulls.
- **Nothing spawns twice.** The merge refuses a version it holds, and two desktops derive the same successor id, so the replica keeps one document. Which tick spawns and which does not is [Recurring tasks](../domain/work/requirements.task.md#recurring-tasks).

## Sync Item Lifecycle

```meta
related: [".devbook/arc42/05-building-block-view.md#mobile-app"]
```

```mermaid
stateDiagram-v2
    [*] --> Queued: Capture written to the outbox
    Queued --> Sending: Flush reaches it (oldest first)
    Sending --> Delivered: 201, or 200 for a known id
    Sending --> Delivered: 404 inbox.item_not_found for a capture edit or withdrawal
    Sending --> Backoff: No network, timeout, 5xx or 401
    Backoff --> Sending: 2s, 4s, 8s, 16s, or resume / network back
    Backoff --> Parked: Fifth failed attempt
    Parked --> Queued: Tap, resume or network back (attempts reset)
    Sending --> Refused: Any other 4xx
    Refused --> Queued: Tap to retry
    Delivered --> [*]

    note right of Parked
        "Waiting — tap to retry";
        still first in line, holds the rest
    end note
    note right of Refused
        Set aside; the queue moves past it
    end note
```

## IDE Context-aware Capture

```meta
related: [".devbook/arc42/05-building-block-view.md#ide-extensions", ".devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md"]
```

![Capturing from the VS Code extension](c4:ide-capture)

Pairing, when the extension has no credential or it was rejected:

1. ME generates a code in Settings > Devices.
2. The desktop sends `POST /api/sync/devices/codes` with its Bearer token and gets a code and `expiresAt`.
3. ME runs `backlog.pair` and types the code.
4. The extension sends `POST /api/sync/devices/pair` with the code and `deviceName`.
5. It gets 201 with `deviceId` and a credential shown once, and stores both in `SecretStorage`.

Without a stored credential the extension asks to pair before the title box and sends no inbox request.

Every capture:

1. ME runs `backlog.capture` on a selection and confirms a title box pre-filled with the selection's first line.
2. With no token cached, or one expiring within two minutes, the extension sends `POST /api/sync/devices/token` with the credential and gets `accessToken` and `expiresAt`.
3. It sends `POST /api/sync/inbox` with the title, `source=vscode` and its Bearer token.
4. On 201 it shows "Backlog: captured …".

- **A 401 from the inbox** says only that the token was refused, so the extension gets a new token and sends the same POST once more.
- **A 401 from the token endpoint** is a verdict on the credential; the extension deletes it and offers Pair with Desktop.

The extension sends the title only, with no repository context (file, line, branch). It caches nothing but the token and reaches the sync service at `backlog.cloudUrl`, not the desktop (`.devbook/arc42/05-building-block-view.md#ide-extensions`).

## Copilot App Session Capture

```meta
related: [".devbook/arc42/05-building-block-view.md#ide-extensions", ".devbook/domain/capture/domain.md#source-adapter", ".devbook/domain/capture/features.md#copilot-app-session-capture"]
```

> Not built. No `/inbox/items` route exists; agent sessions reach the desktop through
> its MCP server (local ADR 0012). The diagram is the intended flow.

A GitHub Copilot App session can capture a backlog follow-up or knowledge note from
local session metadata (`session_id`, `worktree_path`, `branch`). It goes through the
source adapter (`.devbook/domain/capture/domain.md#source-adapter`) and reuses the
local capture pipeline of the IDE extensions and desktop workers.

```mermaid
sequenceDiagram
    actor ME
    participant Copilot as GitHub Copilot App Session
    participant Adapter as Source Adapter
    participant Capture as Capture Service
    participant Store as Local Markdown
    participant API as Backend API

    ME->>Copilot: /capture "follow-up"
    Copilot->>Adapter: Build source metadata (session_id, worktree_path, branch)
    Adapter->>Capture: createItem(title, body, source=ide, metadata)
    Capture->>Store: Write to local markdown cache
    Capture->>API: POST /inbox/items
    API-->>Capture: 201 Created (id)
    Capture-->>Copilot: Item created (id, deep_link)
    Copilot-->>ME: Confirmation + deep-link

    Note over Copilot,API: Local-first path only, no credential forwarding through Cloud Service
```

## Repository Baseline Scan and Health Read

```meta
related: [".devbook/arc42/05-building-block-view.md#desktop-app", ".devbook/arc42/08-crosscutting-concepts.md#shared-data-types", ".devbook/domain/repositories/domain.md#repository-scan", ".devbook/domain/insights/features.md#what-needs-you"]
```

> Not built. No scheduler, package-registry scan or health score exists in the
> code; the diagram is the intended flow. Repositories publishes no signal:
> Insights reads the health it records (local ADR 0073 §2).

```mermaid
sequenceDiagram
    participant Scheduler as Desktop Scheduler
    participant RepoMgmt as Repositories
    participant RepoRegistry as Repository Registry
    participant Pkg as Package Registries
    participant Devbook as Devbook reader
    participant Index as Local JSON Index
    participant Insights as Insights

    Scheduler->>RepoMgmt: Start dependency scan
    RepoMgmt->>RepoRegistry: Load registered repos and manifests
    loop For each registered manifest
        RepoMgmt->>Pkg: Query latest package metadata
        Pkg-->>RepoMgmt: Current versions / advisories
    end
    RepoMgmt->>Devbook: Read the repository's tech/ ratings and versions
    Devbook-->>RepoMgmt: Ratings and approved versions
    RepoMgmt->>RepoMgmt: Flag drift and hold or retired technology
    RepoMgmt->>Index: Persist Health Score Snapshot
    Insights->>RepoMgmt: Read each registered repository's health, archived skipped
    RepoMgmt-->>Insights: Health score and breakdown
    Insights->>Insights: Raise low-health repositories under What needs you
```

## Remote PC Wake and Status Update

```meta
related: [".devbook/arc42/05-building-block-view.md#desktop-app", ".devbook/arc42/05-building-block-view.md#cloud-service"]
```

> Not built. The cloud service has no PC registry and no `/pc/wake` or
> `/pc/heartbeat` route; the diagram is the intended flow.

```mermaid
sequenceDiagram
    actor ME
    participant Desktop as Desktop App
    participant DevPC as Dev PC Management
    participant Cloud as Cloud Service
    participant Registry as Machine Registry
    participant Target as Remote Desktop Agent
    participant Insights as Insights

    ME->>Desktop: Wake remote machine
    Desktop->>DevPC: wake(machine_id)
    DevPC->>Cloud: POST /pc/wake/{machine_id}
    Cloud->>Registry: Load machine registration
    Registry-->>Cloud: MAC address, last status
    Cloud->>Target: Relay WoL packet
    Cloud-->>DevPC: 202 Accepted

    Note over Target,Cloud: Machine resumes and heartbeat starts
    Target->>Cloud: POST /pc/heartbeat
    Cloud->>Registry: Update status=online
    Cloud-->>DevPC: pc.wake-result / status update
    DevPC->>Insights: Emit machine-online signal
    Insights-->>ME: Machine visible as online
```

## Mobile Note Sync

```meta
related: [".devbook/domain/inbox/domain.md#note", ".devbook/domain/inbox/features.md#notes", ".devbook/arc42/06-runtime-view.md#meeting-recording", ".devbook/arc42/06-runtime-view.md#mobile-capture-and-sync", ".devbook/arc42/06-runtime-view.md#mobile-my-day-and-task-push", ".devbook/arc42/06-runtime-view.md#capture-attachments", ".devbook/arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md", ".devbook/arc42/adr/0005-azure-hosted-task-replica-for-multi-device-sync.md", ".devbook/arc42/adr/0025-notes-ride-the-task-feed.md"]
```

A note (`.devbook/domain/inbox/domain.md#note`), a meeting and a journal are the Inbox items that sync both ways; a meeting and a journal travel as a note does, with their kind beside the note type. The desktop hands each journal it pulls to the Brain, which appends the day's new lines (local ADR 0076 §7). The phone pulls every note and pushes those it creates or edits; the desktop pushes its own edits and a tombstone on archive or delete. Both sides are built. `.devbook/arc42/adr/0025-notes-ride-the-task-feed.md` records why notes ride the task feed.

![A note syncing both ways](c4:mobile-note-sync)

The phone's tab upserts the `note_view` row with `UpdatedAt` now and server stamp 0. It queues an outbox entry of kind `note` holding the whole document and posts it to `POST /api/sync/tasks` with type `note` and the same id each attempt, answered 200. The desktop pulls it with `GET /api/sync/tasks?since=cursor`, and the Inbox intake creates or updates the item, the later `UpdatedAt` winning. Desktop edits, archives and deletes go back as a note document or tombstone, which the phone folds into `note_view` on its next pull.

- **A third document kind.** A note travels as a task-shaped document in the `tasks` container with `type: "note"` under the Inbox item's id, following `.devbook/arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md`. Unlike a capture, nobody acknowledges a note away: the desktop takes it in and keeps pushing it.
- **Pulled with the task feed.** The phone folds every `note`-type document from `GET /api/sync/tasks?since=` into `note_view` as it folds tasks. The later `UpdatedAt` wins, an equal stamp goes to the higher server timestamp, and a `DeletedAt` hides the row. The note pull keeps its own cursor beside `task_view`'s. The task fold skips notes; the Inbox tab reads `note_view` on the phone, beside its own captures.
- **Pushed through the outbox.** The row is written at once, and the entry takes every outbox entry's order, backoff and waiting marker. A retry is idempotent. Each edit is its own entry, so offline edits go out in order. An edit is never stamped earlier than the copy it replaces, so a slow phone clock cannot undo it.
- **The desktop owns triage.** Its merge hands each `note` document to the Inbox's note port, which creates the item or applies the later edit by the note's `edited_at`. On each push the desktop sends every live note it changed itself and has not pushed yet. A flag tracks these rather than a watermark, because a note's stamp may come from the phone's clock. A note it only pulled is never sent back. A local change is stamped after the copy it replaces, whatever the clocks say.
- **Archive and delete.** The acknowledgement outbox pushes the tombstone as a `note` document, and the phone drops the row on its next pull. A phone edit arriving after the archive or deletion leaves it standing and owes the tombstone again under a later stamp. The deleted id is kept, so no later copy remakes it. The phone never pushes a tombstone.
- **Files keep their own path.** Photos and files travel as **Capture Attachments** describes, uploaded before the note document that names them; an edit uploads only added files. The service releases them when it takes the note's tombstone, as for a capture. A note edit that drops a file releases that file (local ADR 0049 amending ADR 0014). `PushTasksCommand` reads the dropped files from the copy the replica held before the push. It releases only those that the note the replica holds after the push no longer names, so an edit refused as stale releases nothing.

## Notification Reply

```meta
related: [".devbook/domain/notifications/domain.md#reply", ".devbook/domain/notifications/requirements.md#answering-from-another-device", ".devbook/arc42/08-crosscutting-concepts.md#notifications", ".devbook/arc42/adr/0039-notifications-are-an-owned-document-kind-and-push-only-nudges.md", ".devbook/arc42/06-runtime-view.md#mobile-note-sync"]
```

A question raised on a desktop is answered from the phone. Desktop A owns the
notification, so the phone's reply only proposes an answer, and Desktop A decides.
Local ADR 0039 records the decision. The scenario is built; the Android push was
deployed on 2026-11-04, and no push reaches a phone until the hub has its FCM credential.

```mermaid
sequenceDiagram
    participant Source as Source on Desktop A
    participant Owner as Notifications on Desktop A
    participant Sync as Sync Service
    participant Phone as Phone

    Phone->>Sync: PUT notifications/push with its FCM token, once paired
    Source->>Owner: PublishAsync(question)
    Owner->>Owner: Store locally, show a Windows notification
    Owner->>Sync: POST notification with its push preview
    Sync-->>Phone: Push through Notification Hubs: new, so it sends
    Phone->>Sync: GET notifications feed, then show the tray entry
    Phone->>Phone: Lock-screen action or inline reply into the outbox
    Phone->>Sync: Flush the outbox: POST reply
    Sync-->>Owner: Web PubSub nudge
    Owner->>Sync: GET replies
    Owner->>Owner: Check the reply against the answer spec, accept the first valid one
    Owner->>Source: HandleAnswerAsync(answer)
    Owner->>Sync: POST notification, state Answered
    Sync-->>Phone: Push, state answered
    Phone->>Phone: Take the entry out of the tray
    Phone->>Sync: GET notifications feed, shows "Answered from this phone"
```

- **The push carries no body.** It is data-only; the OS notification shows the title and summary. The phone pulls the feed before showing the entry, since the actions come from the pulled answer spec, and pulls the body when the person opens it.
- **Only a transition pushes.** The service pushes when a notification is new or changes state; the owner's 10-minute presence re-push sends nothing.
- **The tray answers only what fits.** Which questions get actions is [Answering from another device](../domain/notifications/requirements.md#answering-from-another-device); any other question opens in the app.
- **An offline owner delays the answer, not the reply.** The reply waits in the `notificationReplies` container. The phone shows "delivers on wake" until Desktop A wakes, pulls and accepts it.
- **A missed nudge costs only time.** Desktop A runs a full exchange on every nudge and one to catch up when its socket opens. While a question is open and the socket is down, it polls for replies every two minutes.
- **The answer survives a restart.** Desktop A stores the accepted answer in SQLite before calling the source's handler and replays it to a handler that was not running. The handler must therefore accept the same answer twice.
- **A late reply is rejected with its reason**, by the [Reply](../domain/notifications/domain.invariants.md#invariant-a-reply-to-a-closed-question-is-rejected) invariant, and the phone shows which answer won.

## Talk Note Attach

```meta
related: [".devbook/domain/events/features.md#attach-a-talk-note", ".devbook/domain/events/domain.md#attachment-request", ".devbook/arc42/adr/0050-events-is-its-own-bounded-context.md", ".devbook/arc42/adr/0035-goals-and-impediments-replace-sprints.md", ".devbook/arc42/06-runtime-view.md#mobile-note-sync", ".devbook/arc42/05-building-block-view.md#mobile-app"]
```

The phone writes no knowledge event, so it attaches a Talk note by asking a
desktop. The request rides the task feed, as the phone's impediment edit does
(ADR 0035 §8), and the answer comes back on the `knowledgeEvents` feed. Local
ADR 0050 records the decision. The scenario is built.

```mermaid
sequenceDiagram
    actor ME
    participant Phone as Phone (event page)
    participant Outbox as SQLite Outbox
    participant Sync as Sync Service
    participant Merge as Desktop task sync<br/>(TaskFeedMerge)
    participant Events as Events<br/>(IEventAttachmentRequests)
    participant Worker as KnowledgeEventSyncWorker

    ME->>Phone: Pick a note or meeting the event does not list, Attach
    Phone->>Outbox: Entry (kind=event-attachment-request: event id, note id, note title)
    Outbox->>+Sync: POST /api/sync/tasks (same request id each attempt)
    Sync-->>-Outbox: 200, entry deleted
    Merge->>Sync: GET /api/sync/tasks?since=cursor
    Merge->>+Events: ApplyAsync(request)
    alt Attached
        Events->>Events: Add a Talk Note Link, save the event
    else Already attached or incomplete
        Events->>Events: Write nothing
    end
    Events-->>-Merge: Outcome
    Merge->>Sync: Next task push: the request's tombstone
    Worker->>Sync: POST /api/sync/knowledge-events (the changed event)
    Phone->>Sync: GET /api/sync/knowledge-events?since=cursor
    Phone-->>ME: The event lists the note, and the note reads "Attached to" it
```

- **The event page starts it.** It offers the notes and meetings the phone holds
  that the event does not list yet. A skipped event offers none, and the note
  page only shows where it stands.
- **No document answers the request.** The event lists the note once the pulled
  event carries its Talk Note Link. Until then the event page and the note's
  Event section both show the outbox state of the request: waiting, parked,
  refused or sent. A note waiting or sent is not offered again.
- **Every answer but one retires the request.** Attached, already attached and
  incomplete each queue a tombstone, so a second desktop or a second tap links
  nothing twice.
- **An unknown event defers the request.** A desktop that holds no event by that
  id yet keeps the request and offers it again after each pull.
- **A desktop without Events holds the request.** A head without the port leaves
  it on the replica for another desktop. With the `events` area off, a desktop
  defers it and applies it once the area is on again.
- **A deferred request survives a restart.** The desktop keeps it in
  `held-attachment-requests.json`, beside the knowledge event feed's progress.
  It lets go once Events answers it, another desktop's tombstone arrives, or
  the request proves unreadable.
- **The answer leaves within seconds.** On a paired desktop with sync and the
  `events` area on, every Events save starts a knowledge event cycle a few
  seconds later. That includes the applied request. The footer's Sync runs
  that loop too.

## Main Window Close, Hide and Quit

```meta
related: [".devbook/arc42/adr/0043-a-surface-can-open-in-its-own-window.md#5-each-window-has-its-own-view-state-closing-the-main-window-hides-it-to-the-tray", ".devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md#1-the-server-lives-in-the-desktop-process-over-streamable-http-on-loopback", ".devbook/design/interaction-guidelines.md#save-timing-and-debounce"]
```

Closing the desktop app's main window hides it to a notification-area icon, so the process
and its MCP listener keep running. Local ADR 0043 §5 records the decision, and it is built.

```mermaid
stateDiagram-v2
    [*] --> Shown: App starts, MCP listener binds
    [*] --> Hidden: Start at sign-in
    Shown --> Hidden: Close with the tray setting on
    Shown --> Exiting: Close with the tray setting off, or Quit
    Hidden --> Shown: Open Backlog, double-click, second launch, link, toast, Show in main window
    Hidden --> Exiting: Quit, sign-out, shutdown, MSIX update
    Shown --> Exiting: Sign-out, shutdown, MSIX update
    Exiting --> [*]: Flush, close every window, remove the icon
```

- **A hide flushes as a close does.** The navigation and window-bounds stores are written before the window hides, so a hidden app that is later ended loses nothing.
- **Hidden is not idle.** The MCP listener answers and `open_window` opens pop-outs. Popped-out windows stay open, and a jump to the main window re-shows it.
- **A second launch finds the running app.** A plain launch is redirected to the running instance, as a `backlog://` link already is, so two apps never compete for the MCP port.
- **The first hide says where the app went.** A one-time toast says Backlog is still running in the tray.
- **Start at sign-in enters Hidden directly.** The MSIX `StartupTask` starts the app with no window, so the tools are up before the first session. The setting is off by default and works only in the installed app.
- **Exiting is the only way out.** Quit, sign-out, shutdown and an MSIX update all flush, close every window and remove the icon. With the tray setting off, a close goes there too.
