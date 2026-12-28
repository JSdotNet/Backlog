---
name: c4-code
description: "Generate the C4 code level of this repository's arc42 workspace — one class diagram per component of the domain types it holds — into .devbook/architecture/c4/generated/, and report the types no code folder or domain/ alias covers. Use when: devbook:c4-update runs, regenerate the code diagrams, the generated code level is stale."
---

**Goal, fixed by devbook:** "Write .devbook/architecture/c4/generated/code.dsl, one image view per component scoped to that component, and its Mermaid classDiagram under .devbook/architecture/c4/generated/code/<component>.mmd, from this repository's domain types — removing a diagram no component produces any more — or say the level was skipped and why; and report every domain type in no context.md's, building block's, or workspace element's code folder and every one no domain/ chapter carries in aliases, inventing neither."

Read `.agents/skills/c4-code.md` and follow it. It is this repository's own procedure; where it
and the goal above disagree, the procedure is what needs fixing.
