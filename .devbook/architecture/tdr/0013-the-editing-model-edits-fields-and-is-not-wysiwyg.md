# TDR 0013: The editing model edits fields, and is not yet WYSIWYG

```meta
date: 2026-11-30
related: [".devbook/design/content-editing.md#materialization", ".devbook/architecture/05-building-block-view.md#ui-components", ".devbook/architecture/11-risks-and-technical-debt.md#technical-debt"]
severity: low
```

## Status

**Identified** — 2026-11-30, carried over from the design guidelines' known gaps
(plan `devbook-folder-ownership`, entry `backlog-owners`). No option below is chosen;
the repository owner decides which one is taken.

## The debt

**The editing model edits fields, and is not yet WYSIWYG.** The backlog's
detail pane edits an entry a field at a time: a title, the body, a date, a
dependency. The canonical Markdown is a keyboard shortcut away: the escape
hatch `#raw-markdown-escape-hatch` asks for, not the primary surface
`#editing-model` rules out. What `#editing-model` still lacks is the rich-text
part. The body is a Markdown editor with a formatting toolbar, not a WYSIWYG
view, and there is no slash menu (`#slash-and-inline-commands`) and no inline
autoformat.

Markdown being canonical is therefore trivially satisfied.
`#round-trip-fidelity` is under pressure only where a field rewrite touches
text it was not asked about. Each of those rewrites is therefore scoped to one chapter
and leaves the rest byte-for-byte.

Steps have no control of their own. A step is a `##` chapter, edited in the
body as source. The desktop detail therefore does not draw the sub-item
rendering `#task-structure` describes, indented with a strikethrough
done-state. A `scenario:` image in the body likewise shows as the text written.

The anchors are `design/content-editing.md`'s.

Carried over from:

- `design/content-editing.md`, *Materialization*, "What is true today"

## Impact

A person edits the body as Markdown source rather than as rendered text, and a step reads as source rather than as an indented, struck-through sub-item.

## Remediation options

### Option A — Adopt `MarkdownLiveEditor` in the detail pane

- *Pro:* rendered blocks with the caret block as source.
- *Con:* no product screen adopts it yet.

## Measurable outcome

Resolved when the entry body is edited as rendered text with a slash menu, or the editing model is rewritten to the field editor that is built.
