# Capture

```meta
index: root
type: context
c4: [backlog.desktop.capture]
related: [.devbook/arc42/05-building-block-view.md#desktop-app]
```

Capture owns **how items enter the system**. Once an item reaches the
[Inbox](../inbox/domain.md#inbox-item) as an Inbox Item, Capture's responsibility ends. The
sources are:

- mobile devices;
- automated monitors;
- email subscriptions;
- web clippers;
- IDE-class hosts: IDE extensions, and agentic session tools such as the GitHub
  Copilot App;
- manual import.

Outside it: triage, routing, and everything that happens to an item after it
arrives, which the [Inbox](../inbox/domain.md#inbox-item) answers. In-app feedback
is the one capture that does not reach the Inbox: it is filed as an issue on the
product's own repository.

```mermaid
flowchart LR
    S[Source] -->|raw content| C[Capture: acquires and normalizes]
    C -->|delivers| I[Inbox Item]
```

## Capture sources

```meta
type: setting
key: capture-sources.json
scope: user
default: every source off, with no targets
related: [.devbook/domain/capture/features.md#run-capture-now, .devbook/domain/capture/features.md#youtube-monitor, .devbook/domain/capture/features.md#website-monitor, .devbook/domain/capture/features.md#event-page-monitor, .devbook/domain/capture/features.md#news-email-ingestion, .devbook/domain/capture/domain.md#capture-source, .devbook/domain/inbox/features.md#add-by-hand]
tests: [unit:dotnet:Backlog.Modules.Capture.Adapters.UnitTests.FileSystem.CaptureSourcesSettingsStoreTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.CaptureSourcesPanelTests, unit:dotnet:Backlog.Modules.Capture.UnitTests.RunCaptureCommandHandlerTests]
```

This setting says which sources Capture watches and what each one is pointed at.
It holds the [capture sources](domain.md#capture-source) that can be
monitored: YouTube, website, event page, and email, one entry each, in that order.
An entry has:

- the source's kind, written as its slug (`youtube`, `website`, `event_page`, `email`);
- whether it is on;
- its list of targets.

A target is a channel or
feed URL or handle, a page URL, or a sender address. The event page entry is
listed and run only while the [Events area](../events/context.md#events-area) is
on. Switched off, the entry stays in the file as it was. Targets are identifiers
only, never a credential, because the file is plain text meant for hand-editing.
Nothing is watched until the reader switches a source on.

The reader edits it in the Sources panel on the [Inbox](../inbox/features.md#add-by-hand),
where the switch and the targets commit the moment they change. The panel shows
the file's path. [Run capture now](features.md#run-capture-now) reads it when a
run starts and polls only the sources that are on.

The setting is the reader's own, kept in `capture-sources.json`
under `%LOCALAPPDATA%\Backlog` and never synced between devices. It has its
own file rather than a section of `settings.json`, which only points at the
workspace. Two other files sit beside it:

- the **capture run log**, `capture-runs.json`, keeps what the last runs found,
  per source, for the reader;
- the **target ledger**, `capture-targets.json`, remembers per target the entries
  a run has already passed over, so a run delivers each entry once.

The file is read tolerantly, so a hand-edit never stops the app from opening.
Targets are trimmed, blank ones are dropped, and duplicates are folded.
An unreadable or unmonitorable kind is dropped, and a
source missing from the file comes back switched off. A corrupt file
falls back to nothing watched. A save that cannot be written keeps the
change for the session and says so.

## Over MCP

This context has no tool group on the [MCP channel](../../arc42/05-building-block-view.md#mcp-channel), `Backlog.Infrastructure.Mcp` (local ADRs 0012, 0073 §6). `capture_to_inbox` is the [Inbox](../inbox/context.md#over-mcp)'s: an agent's capture lands as an Inbox Item.
