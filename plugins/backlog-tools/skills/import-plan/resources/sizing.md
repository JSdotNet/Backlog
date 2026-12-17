---
name: import-plan-sizing
description: How import-plan gives every step its effort points, in one pass once all are drafted.
---

# Sizing the steps

Size every step in one pass once all are drafted: a point only means something beside the others.

- **The `estimate` skill, when the session has one** — the repository's own sizing procedure, held
  to reference work that already landed. Invoke it with each step's title, kind and instructions
  and write the points it returns unchanged. Its table is this run's input: run it in a sub-agent
  when the host has one; loaded inline, write the points into the entries and go straight on in
  the same turn.
- **Otherwise this fallback**, relative within this plan. Give the most typical step `3` and size
  every other against it on the 1/2/3/5/8/13/21 scale: a fraction of its work is `1` or `2`, about
  twice `5`, about three times `8`. Size a `task` or `test` by the user's work the same way. Then
  compare the steps pairwise and fix any pair whose points disagree with how their work compares.
  Split a step at `13` or `21` in two unless the source names it one unit.

The sign-off task stays `effort:1` either way.
