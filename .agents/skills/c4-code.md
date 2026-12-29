---
name: c4-code
description: "Generate the C4 code level of this repository's arc42 workspace — one class diagram per component of the domain types it holds — into .devbook/architecture/c4/generated/, and report the types no code folder or domain/ alias covers. Use when: devbook:c4-update runs, regenerate the code diagrams, the generated code level is stale."
goal: "Write .devbook/architecture/c4/generated/code.dsl, one image view per component scoped to that component, and its Mermaid classDiagram under .devbook/architecture/c4/generated/code/<component>.mmd, from this repository's domain types — removing a diagram no component produces any more — or say the level was skipped and why; and report every domain type in no context.md's, building block's, or workspace element's code folder and every one no domain/ chapter carries in aliases, inventing neither."
---

# C4 Code

Generate level 4 from the code. **Edit this file** — the source, the domain markers, and the
command are this repository's; what the files must hold and what is reported are fixed by the
wrapper's goal.

## Source

Invoke `app-defaults:c4-code` over the solution, restored first, with the domain markers
`IAggregateRoot`, `IEntity`, and `IDomainEvent` unless this repository names
its own. When that skill is not in the skill list, skip this level and say `app-defaults` is
not installed.

## Writes

Both open with a comment that names the generator and says no person edits them.

- `code/<component>.mmd`: a Mermaid `classDiagram` of the component's aggregate roots with the
  entities and value objects they hold. Another root is a boundary, not entered.
- `code.dsl`: `image <component> <key> { mermaid code/<component>.mmd }` per diagram, with
  `<component>` a three-part identifier. `workspace.dsl` includes it inside `views`, and the
  component's `context.md` embeds `c4:<key>` under `## Structure`.

The same code gives the same bytes. A load that saw only part of the code would read as types
removed: write nothing and say so.

## Report

Each domain type in no `code` folder, a `context.md`'s, a building block's, or a workspace element's `code`
property, and each one no `domain/` chapter carries in `aliases`, one line each. A person decides every
one: never invent an alias, a context, a block, or a `code` folder to silence it.
