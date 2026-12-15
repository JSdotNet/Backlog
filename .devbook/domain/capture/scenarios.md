# Scenarios

```meta
type: scenarios
```

The end-to-end journeys of the capture context.

## Capture on the phone and find it on the desktop

```meta
type: scenario
related: [.devbook/domain/capture/features.md#mobile-capture, .devbook/domain/capture/features.md#one-tap-entry, .devbook/domain/capture/features.md#offline-first-sync, .devbook/domain/sync/features.md#pairing-a-device, .devbook/domain/sync/features.md#syncing-between-devices]
```

A person with a paired phone saves thoughts from the capture sheet and finds each one on the
desktop where they told it to go, even when the phone had no network. If this breaks, nothing
said on the move reaches the backlog.

### A thought saved to the Inbox reaches the desktop

- **Given** the phone is paired with a code the desktop issued
- **And** the phone reads Synced
- **And** the capture sheet is open with Inbox chosen
- **When** the person saves "Ask about the venue Wi-Fi" with Add to inbox
- **Then** the sheet stays open with an empty field and reads "Added to inbox — capture another"
- **And** the desktop Inbox shows "Ask about the venue Wi-Fi" as a text item from Mobile

![The desktop Inbox with the phone's capture from Mobile](shot:inbox-capture-on-desktop)

### A thought saved as a note reaches the desktop as a note

- **Given** the capture sheet is open with Note chosen
- **When** the person saves "Keynote: ship smaller" with Save note
- **Then** the sheet stays open with an empty field and reads "Note saved — capture another"
- **And** the phone Inbox's Notes chip lists the note
- **And** the desktop Inbox shows it as a note from Mobile

![The phone's note listed under the Notes chip](shot:note-on-phone)

### A thought saved for today is in My Day

- **Given** the capture sheet is open with Today chosen
- **When** the person saves "Book the train home" with Add to today
- **Then** the sheet stays open with an empty field and reads "Added to today — capture another"
- **And** the phone lists the task untimed in Today's open list
- **And** the desktop's My Day shows the task

![The desktop's My Day holding the task saved on the phone](shot:today-in-my-day)

### Captures made offline arrive once the phone is back

- **Given** the sync service cannot be reached and the phone reads Offline
- **And** the person saved three thoughts to the Inbox, one with a photo
- **When** the sync service can be reached again
- **Then** the phone sends the three captures oldest first
- **And** the phone reads Synced
- **And** the desktop Inbox shows each capture once, the photo with its item

![The desktop Inbox with the three captures made offline](shot:offline-captures-arrived)
