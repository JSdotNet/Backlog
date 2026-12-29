---
name: c4-components
description: "Generate the C4 component level of this repository's arc42 workspace from its module or project graph into .devbook/architecture/c4/generated/components.dsl, against the c4 and code of each bounded context's context.md and building block, and report what has no code folder or description. Use when: devbook:c4-update runs, refresh the component level, the generated components are stale."
goal: "Write .devbook/architecture/c4/generated/components.dsl from this repository's module graph — one component per context.md or building block whose code folder holds a module, reopened under its hand-written container with !element and tagged with its subdomain class where the source carries one, and one relationship per reference between two of them — or say the level was skipped and why; and report every module in no context.md's, building block's, or workspace element's code folder and every component with no description, inventing neither."
---

# C4 Components

Generate level 3 from the code. **Edit this file** — the source and the command are this
repository's; what the file must hold and what is reported are fixed by the wrapper's goal.

## Source

Invoke `app-defaults:c4-components`, which reads every `.csproj` with no build against the
`c4` and `code` of each `context.md` and building block; a project's `<Description>` and `<C4Tags>` are its
component's description and tags. When that skill is not in the skill list, skip this level
and say `app-defaults` is not installed.

## Writes

`.devbook/architecture/c4/generated/components.dsl`, opening with a comment that names its generator
and says no person edits it. Each component sits inside `!element <system>.<container> { … }`,
under the `c4` element of the `context.md` or building block whose `code` folder holds its module most
closely. A bounded context hosted as a component carries `Core`, `Supporting`, or `Generic` as
a tag from the source, since the checker refuses `!element` on a component.

## Report

Each module in no `code` folder, a `context.md`'s, a building block's, or a workspace element's `code`
property, and each component with no description, one line each. A person decides every one: never
invent a context, a block, a `code` folder, or a description to silence it.
