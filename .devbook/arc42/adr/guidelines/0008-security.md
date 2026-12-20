# ADR 0008: Security

```meta
date: 2026-12-20
related: [".devbook/arc42/08-crosscutting-concepts.md#authentication-and-authorization", ".devbook/domain/sync/domain.md#device-assertion", ".devbook/arc42/adr/0058-agents-and-devices-authenticate-by-grant-and-key-the-owner-by-github-sign-in.md", ".devbook/arc42/adr/0059-tokenless-mcp-calls-get-the-scopes-the-person-opens-to-them.md", ".devbook/arc42/adr/0066-sync-identity-stays-github-and-device-keys-and-every-anonymous-route-is-rate-limited.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0008 (dated 2026-12-15,
`defaults/arc42/adr/0008-security.md`), imported 2026-12-20.

## Decision

**Authentication** goes through an external OpenID Connect provider, which each app chooses in its own
ADR. Apps store no passwords.

- An API validates a JWT in full: issuer, audience, lifetime and signing key.
- Public clients use the authorization code flow with PKCE. Access tokens are short-lived, and a refresh
  token never reaches `localStorage`.
- Provider claims map to the app's own claim types in one place.

**Authorization is zero trust, checked per call.**

- A fallback policy requires an authenticated user. An endpoint is anonymous only through an explicit
  `.AllowAnonymous()`.
- Rules are named, claims-based policies registered in one place, never role strings in feature code.
- Access to one record, by owner or tenant, is a resource-based check.
- A call between modules carries the caller's `ClaimsPrincipal` and is checked again. A background
  worker runs under its own narrow identity.
- Every write and every denied attempt writes an audit record: who, what, the outcome and the trace id.

**Rate limiting.** Every public or anonymous endpoint has a rate-limiting policy, partitioned per client
or user. Exceeding it answers 429 Problem Details.

## How Backlog applies it

- **The product needs no account**: standalone mode has no sign-in (`.devbook/arc42/02-constraints.md`).
- **The owner signs in with GitHub**, only to enrol the first device and to recover. The sync service
  matches the owner by GitHub's numeric user id (local ADR 0058 §1).
- **A device proves itself with a key.** It signs a `private_key_jwt` assertion with a key it cannot
  export, and gets a device token of 30 minutes. A token's
  lifetime may be set from 15 to 60 minutes. A fresh assertion takes the place of a refresh token.
- **The sync service** validates issuer, audience, lifetime and signature on each request and rejects
  another signing algorithm. Its fallback policy denies, `SyncPolicies` names the policies, and
  `OwnerScopeFilter` serves only the token's own owner.
- **The MCP surface** gives each agent a grant whose 15-minute token carries scopes. Named policies check
  them under a fallback that denies, and Windows Hello confirms the actions that are hard to undo. A
  call without a token gets only the scopes the person opened (local ADR 0059).
- The MCP listener records every admitted and refused call in `mcp-audit.db` for 30 days.

## Deviations and gaps

**Deviations**, kept on purpose:

- **The owner signs in with GitHub's OAuth, and devices use keys**, not an OpenID Connect provider
  ([local ADR 0066](../0066-sync-identity-stays-github-and-device-keys-and-every-anonymous-route-is-rate-limited.md)).
  A device key authenticates a machine, not a person. If the product gains user accounts, this decision
  governs them.
- **A host without a key store exchanges a registration credential** instead: the mobile web harness and
  the VS Code extension.
- **Calls between modules carry no `ClaimsPrincipal`.** The desktop runs as the person using the machine,
  over data on that machine, and no call inside the process crosses a trust boundary.

**Gaps:**

- The device registration, pairing-code and device-token routes and `/` are anonymous without a rate
  limit. Only the authorization server, owner enrolment and the remote MCP metadata have one. Local ADR
  0066 decides the rest, not yet built.
- The limits that exist count the whole service, not a client.
- The sync service logs its refusals and keeps no audit store. Writes between modules are not audited.

## History

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-20 | Replaced by app-defaults ADR 0008, which holds what was inherited as 0012 (authentication) and 0013 (authorization) and adds rate limiting. | Plan `backlog-solution-refactor` re-imported the app-defaults decisions. |
| 2026-11-25 | Local ADR 0058's application to the MCP surface and to device and owner identity is built, and local ADR 0059 amends it. | Plan `zero-trust-auth` landed (#1878, #1971). |
| 2026-11-12 | The MCP listener takes grant tokens only. `BACKLOG_MCP_TOKEN` is accepted under a debug setting that is off by default. | Plan `zero-trust-auth` (#1828). |
| 2026-11-11 | Applied to the MCP surface by local ADR 0058. | The listener's one plaintext token opened every tool (#1753). |
| 2026-09-07 | The sync service denies by default and checks the owner. | Device pairing built the first surface with anything to protect (#413). |
| 2026-08-27 | First imported. | The guidelines moved into the repository from the guidelines MCP server. |
