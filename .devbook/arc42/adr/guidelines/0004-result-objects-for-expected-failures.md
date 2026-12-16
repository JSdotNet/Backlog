# ADR 0004: Result objects for expected failures

```meta
related: [".devbook/arc42/05-building-block-view.md", ".devbook/arc42/09-architecture-decisions.md", ".devbook/arc42/adr/0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md"]
```

Inherited from the organization's ADR 0004 (decided 2026-06-01,
`guide/adrs/0004-standardize-result-objects-for-expected-failures.md`), imported
2026-08-27.

## Decision

`Result` / `Result<T>` is the contract for **expected** outcomes at application
boundaries. Exceptions are for the genuinely unexpected.

1. Application handlers and use cases return `Result` / `Result<T>` for expected
   business outcomes.
2. Domain models keep enforcing their own invariants, and may raise
   domain-specific exceptions internally to do so.
3. The application layer translates those into a failed `Result` before the
   outcome crosses a boundary.
4. Delivery adapters — UI, HTTP, messaging — map `Result` states onto their own
   transport (see [0017](0017-http-error-contract-and-problem-details.md) for
   HTTP).
5. Unexpected technical faults — I/O failure, infrastructure outage,
   serialization fault — stay exception-driven.

A result carries: success, an optional value, a machine-readable code, a
human-readable message, and optionally validation detail.

## How Backlog applies it

- `JSdotNet.Domain.Results`, in `src/Libraries/JSdotNet.Domain/`, holds `Result`,
  `Result<T>`, `Ok`, `Failure`, and `Error`
  ([local ADR 0079](../0079-domain-rules-are-named-return-result-and-are-proved-by-knockout-tests.md)).
  Module handlers return them; the desktop and mobile hosts branch on them.
- `Error` is a `readonly record struct (Code, Message, ErrorType)` — a stable
  code such as `entry.not_found`, a message safe to show the person using the
  app, and a type a host maps to UI state or an HTTP status.
- `Result` is a C# union of `Ok` and `Failure`, and `Result<T>` of `Ok<T>` and `Failure`, so a
  success cannot carry an error. A `Failure` carries one `Error` or more and refuses an empty
  list or `Error.None`; an `Error`, or an array of them, converts implicitly to a failed
  `Result`. `Error` is no case of its own.
- **The HTTP surface is rule 4 in one file.** Every handler in
  `Backlog.Modules.Sync` returns `Result` / `Result<T>`, and
  `Backlog.Modules.Sync.Api/Endpoints/SyncResults.cs` is the single place a
  `Result` becomes a response — so two endpoints cannot disagree about which
  status a conflict is. See
  [0017](0017-http-error-contract-and-problem-details.md).

## Deviations and gaps

- **Domain models do not throw for their invariants** (rule 2). Local ADR 0079 makes
  each invariant a named rule whose violation the aggregate returns as an `Error`
  coded by the rule id, so the application layer has no exception to translate.
  The rule id is the code inside a domain only: a delivery adapter (rule 4)
  translates it to the code its edge already publishes, unless that edge never published
  a code a client relied on for the refusal, as Work's goal and impediment refusals.
- The shape is richer than the organization's sketch — one `Error` value object
  rather than loose `ErrorCode` / `ErrorMessage` strings, plus an `ErrorType`
  classification. Same contract, better typed.
- **Two replica conditions travel as exceptions rather than as failed results**,
  by rule 5 and deliberately: "the store is still starting" and "that
  continuation is older than the feed still reaches" are not answers to the
  question a handler asked, and threading a failure union through the port to
  carry them would put noise in four signatures for something no handler can act
  on. `ReplicaFaultFilter` turns each into the same problem body every other
  failure gets, at the boundary rather than in the endpoints.
