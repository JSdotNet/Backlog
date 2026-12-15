# Invariants

```meta
type: invariants
```

What each aggregate on [`domain.md`](domain.md) enforces, one chapter per aggregate: each rule, where it is enforced, and the unit test that proves it.

## Productivity Ledger

```meta
type: invariants
related: [.devbook/domain/insights/domain.md#productivity-ledger]
```

> The rules the Productivity Ledger holds its entries to.

No code yet keeps a Productivity Ledger, so its rules are not invariants yet. Once built, the ledger is to hold that:

- a recorded [Productivity Entry](domain.md#productivity-entry) is never edited or removed, and a correction arrives as a new entry;
- every entry names its source;
- every entry has an [Activity Kind](domain.md#activity-kind);
- every entry has a time range or a timestamp;
- an AI-assisted entry names the AI tool or session that did the work whenever that is known;
- computing a summary never changes a source entry.
