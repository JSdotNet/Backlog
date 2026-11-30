# Devbook rule text (test fixtures)

Verbatim copies, but for the row and the two values below, of three rule files from the `devbook` plugin, taken from
`JSdotNet/ai-agent-stack` at commit `1cae539c687e15711969a60db659ac039ed09fd0`
(`plugins/devbook/rules/`), contract 19:

- `devbook-chapter-metadata.md`
- `devbook-domain.md`
- `devbook-annotations.md`

They are not instructions for this repository and nothing loads them as such.
`tests/Backlog.UI.Components.UnitTests/DevbookRuleTextContractTests.cs` reads
the value tables out of them and pins `DevbookSchema`, `DevbookStatus`,
`DevbookTypeMarkers` and `DevbookAnnotationFence` against them, the way
`DevbookSchemaContractTests` pins the database reader against
`tools/devbook/devbook-schema.mjs`. It also pins `DevbookSchema.ContractVersion`
to the contract named above.

One row is newer: the `tech/` row of the `type` table in
`devbook-chapter-metadata.md` is taken at contract 34 (`JSdotNet/devbook`
commit `04e14abe`, devbook 1.29.0), so `DevbookRuleTextContractTests` pins the
three `tech/` types it adds — `plugin`, `skill` and `agent`.

`contract-36/devbook-chapter-metadata.md` is the copy this repository vendored under
`.agents/rules/` at devbook 1.30.1, contract 36 — the last contract whose Markdown carried the
`sync` field. Contract 38 moved sync into Backlog's own direction map, so
`DevbookSyncTests` pins the application's sync vocabulary against this copy.

Two values are newer still: contract 39 (`JSdotNet/devbook` commit `98c8d05b`, devbook
1.38.0) retired the `bounded-context` chapter type and the `context-map` file type for the
C4 workspace, so they are deleted from the `domain/` rows of the two `type` tables — in
`devbook-chapter-metadata.md` and in `devbook-domain.md` — and the rest of those rows stays
at contract 19. `contract-39/` holds that commit's `devbook-chapter-metadata.md` and
`devbook-domain.md` verbatim, and `DevbookRuleTextContractTests` pins what the release
retired, and the `c4` field it moved onto `context.md`, against them.

To move to a newer contract, replace the three files with the new commit's
copies, update the commit and the contract above, drop the newer-row paragraph,
and let the failing tests name what changed.
