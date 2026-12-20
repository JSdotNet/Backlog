# 03. Context and Scope

```meta
```

## Business Context

```meta
related: [".devbook/arc42/01-introduction-and-goals.md#requirements-overview"]
```

![System Context — Backlog](c4:business-context)

### Domain boundary: Capture vs. Inbox

```meta
related: [".devbook/arc42/05-building-block-view.md", ".devbook/domain/capture/domain.md#capture", ".devbook/domain/inbox/domain.md#inbox-item"]
```

The key internal boundary separates *how items enter* from *what happens after arrival*. The C4 workspace draws the bounded contexts and their relationships, and `.devbook/arc42/08-crosscutting-concepts.md#published-languages` names the `ItemCaptured` contract; this chapter records only the consequence:

| Concern | Owner |
|---|---|
| How items enter the system (sources, polling, syncing) | **Capture** |
| What happens to items after arrival (triage, classify, route) | **Inbox** |

Capture delivers normalized `InboxItem`s to the Inbox incoming queue via the
`ItemCaptured` contract (see `.devbook/domain/capture/domain.md#itemcaptured`).
Capture stays coupled to Inbox as one deployable pipeline (raw input → triage → route). It may split if capture tooling gets its own owner, which `.devbook/arc42/11-risks-and-technical-debt.md` tracks as R4.

## External Interfaces

```meta
related: [".devbook/arc42/adr/0061-the-events-map-uses-online-tiles-and-geocodes-an-address-on-save.md"]
```

| External system | Direction | Interface | Purpose |
|---|---|---|---|
| **GitHub** | out / in | HTTPS, `gh` CLI, webhooks | Issue sync (out), webhook events forwarded via cloud (in) |
| **YouTube** | in | HTTPS (API) | Poll subscribed channels for content capture |
| **Websites / RSS** | in | HTTPS (RSS, DOM diff) | Monitor sites for new content |
| **Email / IMAP** | in | IMAP | Ingest configured mailboxes as inbox items |
| **Package Registries** (npm, NuGet, PyPI) | in | HTTPS | Dependency scanning for Repositories |
| **Application Insights** | in | HTTPS | Read telemetry signals for monitoring dashboards |
| **Push Provider** (FCM) | out | HTTPS | Deliver push notifications to the Android mobile app |
| **Azure Maps** | out | HTTPS, EU endpoint | Look up a saved event address and load the Events map's tiles ([local ADR 0061](adr/0061-the-events-map-uses-online-tiles-and-geocodes-an-address-on-save.md)) |
| **Coding Agents** (Claude Code, Copilot) | out / in | MCP over loopback HTTP, CLI, file system | Agents call Backlog's tools (in); the desktop starts Copilot sessions, writes tool configuration and hooks, and reads session transcripts (out) |
| **herdr** | out / in | `hc` CLI, file system | The terminal workspace that runs Claude Code sessions in tabs: the desktop reads its live agent terminals (out); it loads the `plugins/backlog-herdr` layout and mods (in) |

Local desktop workers drive all inbound polling (YouTube, Websites, Email), so credentials never leave the machine.

## Access Channels (Scope)

```meta
related: [".devbook/arc42/05-building-block-view.md#container-view"]
```

| Channel / component | Role |
|---|---|
| **Desktop App** | Local-first full client; runs all fetch workers and manages all domains. |
| **Mobile App** | Mobile-first, offline-first capture; syncs via cloud. |
| **IDE Extensions** | VS Code, Visual Studio & GitHub Copilot App integration for backlog/knowledge browsing and capture. |
| **Cloud Service** (optional) | Thin sync/coordination layer: device sync, webhook forwarding, push, machine registry. |
| **MCP endpoint** (inside the Desktop App) | An AI session's tool surface over the running desktop app, on loopback. |

The MCP endpoint's tools cover plan items, status moves, and
[remarks](../domain/devbook/domain.md#remark) on devbook chapters. See local ADR 0093 §1 in
`.devbook/arc42/adr/`.




