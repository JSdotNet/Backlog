# ADR 0011: Setting up MCP

```meta
related: [".devbook/arc42/adr/0012-backlog-is-an-mcp-server-inside-the-desktop-app.md", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md", ".devbook/arc42/adr/0059-tokenless-mcp-calls-get-the-scopes-the-person-opens-to-them.md", ".devbook/arc42/adr/0069-the-backlog-mcp-server-keeps-grants-and-serves-its-own-skill.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0011 (as of 2026-12-20,
`defaults/arc42/adr/0011-setting-up-mcp.md`), imported 2026-12-20.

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
- The agent and the user are two identities. The agent exchanges the user's token for one scoped to the
  server (RFC 8693), and no token is passed through.
- A call runs only when the user may make it and this agent may make it for that user.
- Tools are annotated read-only or destructive, and a destructive one asks for confirmation.
- Tools are rate-limited, and every call writes an audit record with a hash of its arguments.

## How Backlog applies it

- **The desktop app hosts the `backlog` server** on `127.0.0.1` (local ADR 0012). The desktop web harness
  hosts the same tools.
- The sync service serves a small remote server at `/mcp`, stateless, for the Inbox
  (`RemoteInboxTools`). It publishes protected-resource metadata and uses OAuth 2.1 with PKCE (local ADR
  0058 §8).
- Each module registers its own tools from its `.Adapters` project, and `Backlog.Infrastructure.Mcp`
  holds the parts no context owns. Tools carry read-only and destructive annotations.
- Every tool needs a scope the agent's grant carries, checked per call ([0008](0008-security.md)).
  Windows Hello confirms the sensitive ones on the desktop.
- `mcp-audit.db` records every call to the desktop server, admitted or refused.

## Deviations and gaps

**Deviation**
([local ADR 0069](../0069-the-backlog-mcp-server-keeps-grants-and-serves-its-own-skill.md)): the local
server authenticates by grant, and the remote one knows one static client. There is no client metadata
document and no token exchange.

**Gaps:**

- The server has no skill of its own, and serves no prompt and no resource. Local ADR 0069 decides it, not
  yet built.
- Tools are grouped in classes per module and many call façades. Plan `backlog-solution-refactor` moves
  each tool into the file of its use case ([0003](0003-solution-structure.md#deviations-and-gaps)).
- No tool call is rate-limited.
