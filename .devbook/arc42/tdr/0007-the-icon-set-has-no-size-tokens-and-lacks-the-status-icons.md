# TDR 0007: The icon set has no size tokens and lacks the status icons

```meta
date: 2026-11-30
related: [".devbook/design/interaction-guidelines.md#materialization", ".devbook/design/typography-and-layout.md#materialization", ".devbook/design/accessibility.md#materialization", ".devbook/arc42/05-building-block-view.md#ui-components", ".devbook/arc42/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

Three design files record one gap.

From `design/interaction-guidelines.md`: **The indicator has no icon.** It renders a coloured dot rather than the
`check-circle`, `loader-2` and `x-circle` glyphs the vocabulary names, because it
has not yet adopted the icon set (`typography-and-layout.md#materialization`).
The dot is `aria-hidden`, so the text carries the state and the colour does not
carry it alone.

From `design/typography-and-layout.md`: **Icon sizes are not tokenized.** `src/Core/Backlog.UI.Components/Icons/` holds
a set of Lucide-idiom outline glyphs, each hidden from assistive technology,
but no `icon-*` size token is declared. The status icons the save-state
vocabulary names are not in the set yet.

From `design/accessibility.md`: **The icon set is small.** `src/Core/Backlog.UI.Components/Icons/` holds a set
of Lucide-idiom outline glyphs, each hidden from assistive technology. There
are no icon-size tokens, the status icons the save-state vocabulary names are
not in the set, and some metadata-line glyphs are still emoji.

Carried over from:

- `design/interaction-guidelines.md`, *Materialization*, "Known gaps"
- `design/typography-and-layout.md`, *Materialization*, "Rules and known gaps"
- `design/accessibility.md`, *Materialization*, "Gaps, tracked rather than assumed"

## Impact

Icon sizes are set per component rather than from the scale, the save indicator falls back to a dot, and emoji glyphs render differently per platform.

## Remediation options

### Option A — Declare the `icon-*` size tokens and add the status glyphs, then replace the emoji

- *Pro:* closes all three entries.
- *Con:* touches every component that sizes an icon.

## Measurable outcome

Resolved when `components.css` declares the icon sizes, the set holds the save-state glyphs the indicator draws, and no metadata line uses an emoji glyph.
