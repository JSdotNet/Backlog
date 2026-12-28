---
name: c4-components
description: "Generate the C4 component level of this repository's arc42 workspace from its module or project graph into .devbook/architecture/c4/generated/components.dsl, against the c4 and code of each bounded context's context.md and building block, and report what has no code folder or description. Use when: devbook:c4-update runs, refresh the component level, the generated components are stale."
---

**Goal, fixed by devbook:** "Write .devbook/architecture/c4/generated/components.dsl from this repository's module graph — one component per context.md or building block whose code folder holds a module, reopened under its hand-written container with !element and tagged with its subdomain class where the source carries one, and one relationship per reference between two of them — or say the level was skipped and why; and report every module in no context.md's, building block's, or workspace element's code folder and every component with no description, inventing neither."

Read `.agents/skills/c4-components.md` and follow it. It is this repository's own procedure; where it
and the goal above disagree, the procedure is what needs fixing.
