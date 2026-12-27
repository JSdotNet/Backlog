# ADR 0062: Repository automation stays PowerShell and Node, not C# file-based apps History

```meta
related: [".devbook/architecture/adr/0062-repository-automation-stays-powershell-and-node.md"]
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-23 | Accepted as proposed. | A person, on [PR #2806](https://github.com/JSdotNet/Backlog/pull/2806). |
| 2026-12-23 | Names the rule by its new number, inherited ADR 0015, which now also asks for PowerShell. One wrong number, org ADR 0098 §1, is corrected. The choice does not change. | app-defaults renumbered its records and split the **Scripts** rule off. |
| 2026-12-20 | Levelled with inherited ADR 0015 (then 0001), whose imported copy is cited and lists this difference. The choice does not change. | Plan `backlog-solution-refactor`, entry `adr-architecture`, after the app defaults were imported again. |
| 2026-11-25 | Proposed: keep PowerShell and Node; a new script outside those two roles is a C# file-based app in `scripts/`. | Review entry 22 of plan `app-defaults-rollout` found the org ADR 0015 (then 0001) Scripts difference with no local decision. |
