# ADR 0007: HTTP API

```meta
date: 2026-12-20
related: [".devbook/arc42/05-building-block-view.md#cloud-service", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md", ".devbook/arc42/adr/0065-sync-clients-share-the-contract-assembly-instead-of-a-generated-client.md", ".devbook/arc42/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0007 (as of 2026-12-20,
`defaults/arc42/adr/0007-http-api.md`), imported 2026-12-20.

## Decision

**Endpoints** are Minimal APIs, mapped in the file of the use case they expose. Each maps its route and
calls one handler. Controllers are not used. ASP.NET Core generates the OpenAPI document, and Scalar
renders it in development. Authorization, rate limits and tags are set on the route group.

**Validation.** The edge only binds. The handler pipeline checks the attributes on the command or query
([0006](0006-application-layer.md)), so the route group turns the built-in validation off with
`DisableValidation()`.

**Errors.** Every non-success response is RFC 9457 Problem Details with `type`, `title`, `status`,
`detail` and `traceId`. The `ErrorType` of a failure chooses the status, in one exhaustive mapping:

| Outcome | Status |
|---|---|
| Validation failure | 400, with an `errors` extension |
| Unauthorized, forbidden | 401, 403 |
| Not found | 404 |
| Conflict, a stale version included | 409 |
| Unexpected exception | 500, without internals |

**Clients** are generated from the OpenAPI document. No hand-written HTTP client repeats a contract.

## How Backlog applies it

- `Backlog.Modules.Sync.Api` is the only HTTP API, one route group under `/api/sync`. There is no
  controller in the solution.
- An endpoint maps its payload onto a command or query and calls the injected handler. Endpoint filters
  on the group do the shared work: `OwnerScopeFilter` resolves whose data a request is about, and
  `ReplicaFaultFilter` answers the replica's two faults.
- The OpenAPI document and Scalar are mapped in Development only. A deployed service publishes no map of
  its surface.
- `Endpoints/SyncResults.cs` is the one place a `Result` becomes a response. `type` is
  `https://backlog.jsdotnet.dev/problems/{code}`, and a `code` extension carries one of the codes
  `SyncErrorCodes` declares.
- `AddProblemDetails()`, `UseExceptionHandler()` and `UseStatusCodePages()` give an unhandled exception
  and a framework 401 the same shape, each with a `traceId`.
- A domain rule's id is not a published code. This edge translates it to one
  ([local ADR 0079 §3](../0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md#3-behaviour-returns-result-coded-by-the-rule-id)).

## Deviations and gaps

**Deviations**, kept on purpose:

- **The OAuth 2.1 authorization server answers RFC 6749 error bodies**
  ([local ADR 0058 §8](../0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md#8-a-remote-agent-reaches-backlog-through-oauth-21-on-the-sync-service)).
  Its endpoints are protocol endpoints, and a connector client reads that shape.
- **The clients are hand-written and share the service's contract assembly** (local ADR 0065).
- **Some codes choose their own status**, because the table has no row for them: 413 for a document that
  is too large, 415 for a file type, 429 and 503 for a replica that cannot answer now. A 401 answers a
  credential that did not match, and a 403 a cursor, a revocation or a
  connector action that belongs to another owner or device.

**Gaps:**

- Endpoints sit in `Endpoints/` in the host, not in the file of their use case. Plan step `wave3-sync`
  of `backlog-solution-refactor` moves Sync onto use-case files.
- Validation runs at the edge: `AddValidation()` covers the host's own request types, and endpoints
  refuse an empty capture or an oversized batch themselves.
- An edge check stops at the first rule it finds, so `errors` holds one field.

## History

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-20 | Replaced by app-defaults ADR 0007, which also holds what was inherited as 0007 (Minimal APIs) and 0017 (Problem Details). | Plan `backlog-solution-refactor` re-imported the app-defaults decisions. |
| 2026-12-15 | A request a rule refused answers with the field-keyed `errors` extension. | Plan `proven-domain-rules` (#2292) gave the sync pushes' refusals that answer. |
| 2026-11-26 | The OAuth 2.1 authorization server's endpoints are the exception. | Local ADR 0058 §8 makes it. |
| 2026-09-07 | Every endpoint of the sync service answers Problem Details with a `code`. | Device pairing and the Cosmos task replica needed a failure contract. |
| 2026-08-27 | First imported. | The guidelines moved into the repository from the guidelines MCP server. |
