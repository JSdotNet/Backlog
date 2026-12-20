# Filing shapes

How `tend-brain` decides an inbox-area note's lens and home, and the shape of what it files (local ADR 0092 §3 and §14). The Brain's
own rules name the homes, templates and fields; this file only says how they are applied.

## Life

`life` is the input's own `life:` field, else a folder named `work` or `personal`, in any case, anywhere in its path — the
field wins over the folder. Neither → no `life`: never inferred from the words.

## Suggested home

The rules name one home for the input → file it. They leave the person a choice — two folders fit, or the home they point at
does not exist yet → write `suggested: <home folder>` (for example `areas/work/customers/amsterdam/meetings/`) into the
input's `meta` block, adding a block above its words when it has none, and file nothing: the person, or the app's **File**
(ADR 0092 §14), files it. A later tick leaves a note that already carries `suggested:` as it is. Neither a home nor a choice
the rules give → the note waits, undecided.

## Properties

Every copy keeps its properties in one fenced `meta` block at its top: the rules' metadata, `life` when set, and `source:`.
YAML `---` front matter in the input is converted into that block, never carried over; the input keeps its own.

## Meeting note

A `meeting-note` copy follows `_templates/meeting-note`, else these sections in order: `## Summary`, `## Decisions`,
`## Open questions`, `## Actions`, then a closing `## Raw notes` holding the input's words whole and unchanged. Only the
first four are written by the skill, from those words alone; an empty one says *None*.

## Book highlight

A highlight whose `book:` names a book note (`type: book`) gets no copy: its words, quoted verbatim, with its page when given
and a relative link to the input, are appended under that note's body. No book note of that title → it waits, reported.
