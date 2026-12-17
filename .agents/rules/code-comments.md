---
name: code-comments
description: What a comment in Backlog's code says and what it leaves to the devbook - the member's contract and a local reason stay in code, a domain term, rule, invariant or decision is linked, never retold, and history goes to the commit.
paths:
  - "src/**"
  - "tests/**"
---

# Code comments

A comment says what the code cannot, about this code only.

## XML docs

- **Contract.** A `///` doc states what the member means, its units, and what `null` or an
  empty value means.
- **Local reason.** It may add why the code is shaped this way, in at most three lines, when
  the shape would otherwise invite a wrong "fix".

## Linked, never retold

A domain term, rule, invariant or decision gets one line that links where it is written:

```csharp
/// <summary>Number of Human Turns in the transcript; <c>null</c> where the source records none.</summary>
/// <remarks>Term: .devbook/domain/sessions/domain.md#human-turn</remarks>
```

- Link a chapter as `.devbook/<path>#anchor`, a decision as `local ADR nnnn §n`.
- If the devbook does not have it yet, the rule goes into the devbook first, through
  `flow-spec`; the comment then links it.

## No history

What a member used to mean, what it was renamed from, or which change introduced it belongs
in the commit and the pull request, not the comment.

## Inline comments

A `//` comment explains a non-obvious why. It never says what the next line does.

## Checked

`tools/devbook/check-metadata.mjs` resolves every `.devbook/` path, anchor and `local ADR nnnn §n`
in a comment under `src/` and `tests/`, one after code included; a dead link fails CI. It reads
one line at a time, so keep `local ADR nnnn §n` on one line. An ADR
without numbered headings is cited without a `§n`.
