# Inbox

```meta
index: root
type: context
c4: [backlog.desktop.inbox]
related: [.devbook/arc42/05-building-block-view.md#desktop-app]
```

The Inbox is the processing queue for all captured input. It decides what
happens to an item after it arrives.

Inside the boundary:

- the Inbox Items that [Capture](../capture/domain.md#capture) delivers;
- their triage, classification and routing;
- the reader's own lists and groups.

Outside it: the capture sources, which [Capture](../capture/domain.md#capture)
owns, and what an item becomes once it is routed. A
[Task](../work/domain.task.md#task) belongs to Tasks, and a
[Knowledge Note](../brain/domain.md#knowledge-note) in the person's
[Brain](../brain/domain.md#brain) to Devbook. How a synced capture reaches the
Inbox's intake is decided in
`.devbook/arc42/adr/0009-captures-are-a-document-kind-on-the-replica.md`.

```mermaid
flowchart LR
    C["Capture"] -->|delivers an Inbox Item| Q["Incoming queue"]
    Q --> T{"Triage"}
    T -->|routes| K["Task"]
    T -->|routes To Brain| N["Knowledge Note"]
    T -->|defers| D["Deferred"]
    T -->|archives| A["Archived"]
```

The Inbox is always on. The Inbox option in the Home shell's header is the way to the [incoming queue](features.md#incoming-queue) on the desktop, and the settings screen always carries the Inbox page where the [routing rules](#inbox-routing-rules) are written. The `inbox-pane` flag switched all of it while triage was built and is retired. A `features.json` that still names it loads, and the next save leaves the key out ([Feature Enablement](../../arc42/08-crosscutting-concepts.md#feature-enablement)).

## Inbox routing rules

```meta
type: setting
key: inbox-routing-rules.json
scope: user
default: no rules
related: [.devbook/domain/inbox/features.md#classification-and-enrichment]
tests: [unit:dotnet:Backlog.Modules.Inbox.Adapters.UnitTests.FileSystem.InboxRoutingRulesStoreTests, unit:dotnet:Backlog.Desktop.UI.UnitTests.SettingsInboxRoutingRulesTests, unit:dotnet:Backlog.Modules.Inbox.UnitTests.InboxRoutingRuleTests]
```

This setting says which repository the reader wants an item to go to, as a list of rules. Each
rule is one line, `pattern => owner/repo`. The pattern's first character says
what it is read against:

- `#design` matches one of the item's tags.
- `@alice` matches the person who shared the item.
- Anything else matches the capture channel or the source link: `youtube`,
  `*github.com/JSdotNet/*`.

`*` stands for any run of characters, and the match ignores case.

A rule only proposes. Every rule an open item matches puts that repository on
the item's suggestion row, and nothing is assigned until the reader takes the
chip. A rule that matches too much costs a rejected chip, not a wrong entry.

The rules are written in the one card of the Inbox page of Settings, Inbox
routing rules. The page's headline counts the rules in force:
`2 routing rules sort what lands in the Inbox.`, or
`No routing rules yet; everything lands in the Inbox unsorted.` A refused set
does not move it.

The whole set is refused when one line does not read, and the message names that
line. So the rules in use are always the last set that read. They are the
reader's own, kept in `inbox-routing-rules.json` next to the app's other
per-user settings, and never synced.

## Over MCP

Agents reach this context through the [MCP channel](../../arc42/05-building-block-view.md#mcp-channel), `Backlog.Infrastructure.Mcp` (local ADRs 0012, 0073 §6).

- `InboxTools`: `list_inbox_items`, `read_inbox_item`, `archive_inbox_item` and `capture_to_inbox`, always listed.
