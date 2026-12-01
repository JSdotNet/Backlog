# Capture

```meta
type: dependencies
related: [.devbook/arc42/05-building-block-view.md#desktop-app]
```

> Dependencies this bounded context has on other bounded contexts or
> modules, and known dependents. Note the DDD relationship pattern,
> integration mechanism, and published contract for each relationship.

## Outbound dependencies

| Depends on (context/module) | DDD pattern | Integration mechanism | Contract | Why |
|---|---|---|---|---|
| [Inbox](../inbox/domain.md#inbox-item) | Customer/Supplier (Capture = customer of Inbox intake) | Async handoff ([Desktop App](../../arc42/05-building-block-view.md#desktop-app)) | `.devbook/domain/capture/domain.md#itemcaptured` | The Inbox accepting a normalized capture into its [incoming queue](../inbox/features.md#incoming-queue). |
| External sources (listed below) | ACL | Polling and event intake | `.devbook/domain/capture/domain.md#source-adapter` | Third-party content to normalize. |

- **Inbox:** From another device a capture travels through the sync replica. On
  the desktop, a source monitor hands a new entry to the Inbox in-process
  ([Desktop App](../../arc42/05-building-block-view.md#desktop-app)).
- **External sources:**
  - YouTube;
  - websites/RSS;
  - IMAP email;
  - the browser;
  - IDE-class hosts: VS Code, Visual Studio, and the GitHub Copilot App.

## Inbound dependents (known)

| Consumer (context/module) | DDD pattern | Integration mechanism | Contract | What it relies on |
|---|---|---|---|---|
| [Inbox](../inbox/domain.md#inbox-item) | OHS + Published Language (Capture = supplier) | Published event | `.devbook/domain/capture/domain.md#itemcaptured` | The normalized capture shape and its source link. |

## Notes

- The `Source Adapter` service is an anti-corruption layer. It translates external
  formats into the Capture shape, so no external model crosses the boundary. Those formats are:
  - video metadata;
  - RSS diffs;
  - email MIME;
  - selections from an IDE or an agentic session.
- The GitHub Copilot App adapter is planned. It would run locally against the
  session's worktree, like the IDE extension adapters, with no new credential surface.
- Delivery to Inbox is intentionally one-way and fire-and-forget; Capture never
  reads Inbox state.
- [Composable monitors](features.md#composable-monitors) may one day run on an
  existing self-hosted automation platform, xyOps being the candidate. It would then sit behind the
  same `Source Adapter` layer and gain an outbound row above. The table omits it until that choice is made.
