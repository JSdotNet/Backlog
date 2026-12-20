# ADR 0014: Generated C4 model

```meta
related: [".devbook/arc42/05-building-block-view.md", ".devbook/arc42/adr/0046-c4-zoom-navigation-is-a-second-tab-read-from-devbook-meta.md", ".devbook/arc42/09-architecture-decisions.md"]
```

Inherited from the organization's app-defaults ADR 0014 (as of 2026-12-20,
`defaults/arc42/adr/0014-generated-c4-model.md`), imported 2026-12-20.

## Decision

**The C4 model is a devbook workspace whose levels 2 to 4 are generated, never hand-written.**

| Level | Written by | From |
|---|---|---|
| 1 System context | A person, in `workspace.dsl` | People, external systems and the app |
| 2 Containers | `c4-containers` | The AppHost's resources, through `aspire-map.json` |
| 3 Components | `c4-components` | The `.csproj` graph, and the `c4` and `code` of each chapter |
| 4 Code | `c4-code` | The types that carry a domain marker, and the records they hold |

CI runs levels 3 and 4 with `--check` and fails a pull request whose file is stale. Level 2 starts the
AppHost, so it runs with `devbook:c4-update`.

The app keeps these inputs:

- one `aspire-map.json` entry per AppHost resource, or a place in its `drop` list;
- a `<Description>` on every production project but a module's contracts, and `<C4Tags>` on each module's
  main project;
- one chapter per component, with its `c4` and `code`;
- the markers `IAggregateRoot`, `IEntity` and `IDomainEvent`;
- each aggregate, entity and value object in a `domain/` chapter's `aliases`.

## How Backlog applies it

- `workspace.dsl`, in the `arc42/` folder, is the hand-written level. The generated levels sit in
  `.devbook/arc42/c4/generated/`, written by the recipes in `.agents/skills/c4-*.md`.
- The `c4` job in `.github/workflows/devbook-metadata.yml` checks levels 3 and 4.
- Every bounded context's `context.md` names its component in `c4`.

## Deviations and gaps

- **The CI job pins the tool under its former name**, `JSdotNet.AppDefaults.C4`. Upstream renamed the
  package to `JSdotNet.Generators.C4` on 2026-12-17.
- Seven contexts name no `code`, and the Factory module has no context. Plan step
  `r9-contexts-name-modules` of `backlog-solution-refactor` closes both.
- Seven production projects have a `<Description>`
  ([0003](0003-solution-structure.md#deviations-and-gaps)).
- `aspire-map.json` has no entry for the `factoryConfigurations` container.
