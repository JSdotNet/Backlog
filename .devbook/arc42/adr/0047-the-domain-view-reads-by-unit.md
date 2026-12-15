# ADR 0047: The Domain view reads by unit

```meta
date: 2026-12-03
related: [".devbook/domain/devbook/features.md#domain-view-by-unit", ".devbook/domain/devbook/requirements.md#domain-view-by-unit", ".devbook/domain/devbook/context.md#new-domain-view", ".devbook/domain/devbook/features.md#rendered-devbook-documents", ".devbook/design/color-scheme.md#domain-view-element-tones", ".devbook/arc42/adr/0016-knowledge-folders-adopt-the-devbook-convention.md"]
```

The Domain area of the Devbook lists a bounded context's files as units. Each
row opens a page drawn for the kind of file it is, and the menu is derived from
the file names alone. No chapter gains a metadata field for the view.

## Status

```meta
```

Proposed, 2026-10-20. Built behind the
[New domain view](../../domain/devbook/context.md#new-domain-view) switch by the
plan `+devbook-domain-view`. Checked in the running app on 2026-10-20, and the
Demo button on 2026-11-09. It awaits acceptance at the
Personal Validation gate of the flow-spec run that drafted it. Renumbered from 0040 to 0044 on 2026-10-30, when the plan
merged `main`, which had taken 0040 for the Brain record and 0041–0043 since. Renumbered again from 0044 to 0045 on 2026-11-02, when the plan merged `main`, which had taken 0044 for the devbook subject state record. Renumbered a third time from 0045 to 0047 on 2026-11-06, when the plan merged `main`, which had taken 0045 for the dictation relay record; 0046 was skipped because the open `plan/c4-zoom-navigation` branch claims it. Amended in the same merge by §7 and §8, for devbook contracts 37 and 38; the History records each change.

A **local** decision, numbered in the local sequence. Every bare ADR number below
means the local one.

## Context

```meta
```

**The Domain area reads like a file browser.** A bounded context holds a fixed
set of files: its boundary, its domain, features, requirements, model, flow and
dependencies. Today each one is a page among pages, shown with its metadata. A
reader who wants to know what an aggregate guarantees opens the domain file, then
the invariants file, and puts the two together.

**Large contexts split their files.** The devbook convention lets a context
split `domain.md` into one file per aggregate, `domain.<name>.md`, each with its
own rules file. Fincent's `.devbook/domain/financieel/` is a context split that
way, and it is the worked example this decision is checked against. A flat list
of its files hides which rules belong to which aggregate.

**Functional and technical text are mixed.** Field types, how a domain service is
called and what an event carries sit beside the sentences that say what the
domain does. A reader after the second has to read past the first.

**The chapters already hold the words.** Every chapter has a heading, a first
sentence that says what it is, and the dependency tables say why each relation
exists. A view that needs new metadata would make every repository edit its
devbook before it reads well.

## Decision

```meta
```

**The units are derived from the devbook's own file names and kinds, and no
chapter gains a metadata field for the view.** A context's files are read in the
devbook reading order (ADR 0016). A file of a known kind follows its kind, a
`<kind>.<name>.md` file is a child of its kind, each further dot nests one level
deeper, and any other file opens as written. A unit's title and summary are its
chapter's heading and first sentence, and a relation reads the "Why" column of
the dependency tables. That is the contract with every repository the view
reads: it asks no repository to edit its devbook, so a devbook reads the same in
the app and in a Markdown viewer, and reversing it would mean a field on every
split chapter of every devbook.

**The view reads the devbook's own state fields, never its own.** It reads a
block's `rating`, else its `status`, as the devbook reader does, so a devbook past
contract 38 shows no workflow state and a legacy one still does. Since contract
37 a lifecycle or process is drawn where its chapter is read, and the menu stays
derived from file names, so no row stands for a diagram found inside a file.

Which file becomes which row, tab, section or button, and what each page shows,
is the feature's: [Domain view by unit](../../domain/devbook/features.md#domain-view-by-unit)
and [its requirements](../../domain/devbook/requirements.md#domain-view-by-unit).

## Consequences

```meta
```

Positive:

- **A split context reads as its aggregates.** In Fincent's
  `.devbook/domain/financieel/`, each aggregate is a row with its rules beside it
  as a tab, rather than two files the reader pairs by name.
- **Every devbook reads well as it is.** The view asks nothing of a repository:
  no field, no register, no reading-order file.
- **A functional reader is not stopped by types.** Model is where a developer
  looks, and the other pages stay in the domain's language.

Negative:

- **A chapter with a weak first sentence gets a weak summary.** The view shows
  what the chapter says. The fix is the chapter's, not the view's.
- **Two Domain views live side by side** until a later plan removes the old one
  and retires the switch.
- **A diagram outside the domain files is not drawn by the view.** Contract 37
  also opens feature and skill chapters with their flows; the Features page
  shows a feature's summary, not its prose, so those diagrams stay in the
  chapter as written.
- **The file name carries meaning.** A split file named outside the
  `<kind>.<name>.md` shape falls back to its kind's page as a page of its own.

## Options considered

```meta
```

| Option | Reads by unit | Asks the repository for | Outcome |
| --- | --- | --- | --- |
| Keep the file list | no | nothing | rejected |
| A metadata field naming each unit's parent and tab | yes | a field on every split chapter | rejected |
| Derive units from file names and kinds | yes | nothing | **chosen** |

- **Keep the file list.** It leaves the reader pairing a domain file with its
  rules and reading types beside behaviour.
- **A metadata field per unit.** It would let a file name anything as its
  parent, but every devbook would have to be edited before it read well, and the
  convention already says the same thing in the file name.

## Verification

```meta
```

Look for tests that show these behaviours:

1. **Switch off.** With `devbook-domain-view` off, the Domain area reads as before.
2. **Order.** The menu lists a context's files in the reading order.
3. **Nesting.** `domain.<name>.md` is a child of Domain, titled by its heading,
   and a further dot nests one level deeper.
4. **No row.** An invariants file, a demo and `dependencies.md` have no row, and
   show as Always true, a Demo button and the neighbours atop the context's page.
   A context's page has no tabs, however the reader reached it.
5. **Hidden.** A `_` file or folder, and the `assets/` folder, are never listed.
6. **Unsplit domain.** One `domain.md` offers its aggregates, domain services and
   Glossary in a chapter bar.
7. **Wording.** Titles are headings as written, and summaries are first sentences.
8. **Model only.** No functional page shows a field type, an invocation detail or
   an event payload.
9. **Flows in place.** A lifecycle or process a domain chapter opens with is
   drawn on its unit's Domain page, and every diagram of the repository's
   domain files is one the view draws itself.

## History

```meta
```

| Date | Change | Why |
| --- | --- | --- |
| 2026-12-15 | The Demo button became a Demo option of the page's view switch, *Unit view \| As written \| Demo*, that shows the demo in the page's place at full height (PR #2525). The 2026-11-09 row stays as written. | A strip above the page kept the page underneath and could show several demos at once; the layout itself is the feature's. |
| 2026-12-03 | Decision reduced to its contract: units derived from file names and kinds, no metadata field, the devbook's own state fields read. The file table and §1 to §8's page layout moved to the feature, which already stated them. | A record keeps the architecture only; the menu and page layout is the feature's. |
| 2026-11-12 | §7 and the file table: the Flow row and page are gone; a legacy `flow.md` opens as any other file. | A page kept for a retired file showed stale lifecycles beside the ones now drawn in place; a devbook before contract 37 is updated, not given a page of its own. |
| 2026-11-10 | The file table and §3: `assets/` is hidden, its images shown where the chapters embed them. §8: Model's Diagram draws no proposed state, and a dashed line there is a reference by id. | The table named no row for the `assets` folder the view already hid (PR #1453), and PR #1440 left open whether Diagram draws proposed parts dashed. |
| 2026-11-09 | §3 and the file table: any other file opens as written instead of a placeholder. | A file of no known kind, such as Fincent's `actors.md` or `import.md`, had a row and opened nothing. |
| 2026-11-09 | Built the Demo button: one per demo above the page, hidden until pressed. | The last page element the plan had left unbuilt. |
| 2026-11-06 | Renumbered from 0045 to 0047. Amended by §7 and §8: a lifecycle or process draws on its unit's Domain page, below About or a service's summary, and the Flow row and page stay for a legacy `flow.md`; the view reads `rating ?? status` and shows no How settled bar where no chapter states one. | The plan merged `main` at devbook 1.35.0, whose contract 37 folds every `flow.md` into the chapters it draws and whose contract 38 takes workflow state out of the Markdown; `main` took 0045 and the open `plan/c4-zoom-navigation` claims 0046. |
| 2026-11-02 | Renumbered from 0044 to 0045. | The plan merged `main`, which took 0044 for the devbook subject state record. |
| 2026-10-30 | Renumbered from 0040 to 0044. | The plan merged `main`, which took 0040 for the Brain record and 0041–0043 since. |
| 2026-10-20 | Proposed: the Domain view reads a context by unit, its menu derived from file names alone. | The Domain area read like a file browser. |
