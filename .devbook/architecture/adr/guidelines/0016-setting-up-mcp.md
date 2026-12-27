# ADR 0016: Setting up MCP

```meta
related: [".devbook/architecture/adr/0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md", ".devbook/architecture/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0016 (dated 2026-12-20,
`defaults/arc42/adr/0016-setting-up-mcp.md`), imported 2026-12-23.

## Decision

**Shape.**

- The C# SDK (`ModelContextProtocol` 2.x) over stateless Streamable HTTP, hosted in the app's API host.
- A tool sits in the file of the use case it exposes, maps its arguments to the command and calls that one
  handler. The handler pipeline traces and validates the call.
- Tools are for actions, resources for read-only data, prompts for workflows.
- Each server ships its own skill, and also serves it as a prompt and a resource.
- A confirmation is an `input_required` round trip. Long work runs as a Task. No call holds a stream open
  while it waits.

**Security.**

- The server is an OAuth 2.1 protected resource, with PKCE always on and no dynamic client registration.
  A client is known by its Client ID Metadata Document.
- The agent and the user are two identities. The agent exchanges the user's token for one scoped to the
  server (RFC 8693), and no token is passed through.
- A call runs only when the user may make it and this agent may make it for that user.
- Tools are annotated read-only or destructive, and a destructive one asks for confirmation.
- Tools are rate-limited, and every call writes an audit record with a hash of its arguments.

## How Backlog applies it

- **The desktop app hosts the `backlog` server** on `127.0.0.1` (local ADR 0093 §1). The desktop web harness
  hosts the same tools.
- The sync service serves a small remote server at `/mcp`, stateless, for the Inbox
  (`RemoteInboxTools`). It publishes protected-resource metadata and uses OAuth 2.1 with PKCE (local ADR
  0093 §19).
- **A tool is nested in the file of its use case** and calls that one handler. Each module lists its own in
  a tool set, and `Backlog.Infrastructure.Mcp` holds the tools no context owns.
- Tools carry read-only and destructive annotations.
- Every tool needs a scope the agent's grant carries, checked per call ([0011](0011-security.md)).
  Windows Hello confirms the sensitive ones on the desktop.
- `mcp-audit.db` records every call to the desktop server, admitted or refused.

## Deviations and gaps

**Deviation**
([local ADR 0093 §10](../0093-backlogs-mcp-server-hosting-telemetry-grants-and-scopes.md#10-a-local-agent-holds-a-grant-and-a-broker-mints-its-tokens)): the local
server authenticates by grant, and the remote one knows one static client. There is no client metadata
document and no token exchange.

**Gaps:**

- The server has no skill of its own, and serves no prompt and no resource. Local ADR 0093
  proposes it.
- Dev PCs' tools sit together in one class, `DevPcsMcpTools`, in that app's own server.
- No tool call is rate-limited.
