---
name: storybook
description: How to author a storybook page and a story — which chrome component to use and which parameters to pass, where a new page goes in the index, and what the architecture tests check.
paths:
  - "src/Harness/Backlog.UI.Storybook/**"
---

# Storybook authoring

`src/Harness/Backlog.UI.Storybook` renders every component of
`src/Core/Backlog.UI.Components`, and every part a module keeps in its `.UI`
project's `Components/` folder (local ADR 0085 §5), with no application behind it.
It is the review surface for everything `.devbook/design/` specifies.

Run it standalone with `dotnet run --project src/Harness/Backlog.UI.Storybook`, or as
the `ui-storybook` Aspire resource.

## The rules

- **Nothing is shown before its parts.** The groups run: parts (input and action,
  structure, feedback, content, knowledge metadata); subjects that are a convention
  rather than a component (Integrations, Task list, Roadmap, Dashboard); then
  *Combined usage*, whole surfaces composed from everything above.
- Never restyle a library component; add page chrome only, so what it shows is what
  the app shows.
- A page states no design or UX rule. It says how a component is used and links the
  `.devbook/design` chapter that governs it.
- A page shows the one subject it is named for; a sample about another page's subject
  is linked, not drawn again. Where the reading order forces a borrow,
  `StorybookIndex` records it against the page.
- A subject with a convention of its own gets its own page, not a row in a larger
  group.
- Every sample is its own section with its own name, anchor and test id.
- A sample's explanation folds when it holds more than one paragraph, or one longer
  than two lines (220 characters); shorter, it stays open.
- Every sample carries its usage, and the content it was handed, in one collapsed
  disclosure. A sample has at most two folds, both closed; the sample between them
  is always shown.
- `components.css` is the single declaration of tokens in code; the desktop's
  `app.css` links it and adds app-specific values only. A token value changed there
  is changed in `.devbook/design` too.

## The three chrome components

Chrome frames an example. It is not a component under review, so it lives here
and never in the library.

| Component | What it is for |
|---|---|
| `Shared/StoryPage.razor` | The page. Title, one-sentence summary, the `.devbook/design` chapters that govern it, then the stories. |
| `Shared/Story.razor` | One sample. Renders the `<section>`, the anchor, the test id, and both folds. |
| `Shared/MarkdownStory.razor` | A read view of one markdown sample, so a page does not re-implement parse-and-render per story. |

## Writing a page

```razor
<StoryPage Title="Badges"
           Summary="A value, and the class that says what kind of value it is."
           Guidelines="@Rules">
    <Story ...>
</StoryPage>

@code {
    private static readonly DesignGuideline[] Rules =
    [
        new("color-scheme.md#badge-and-chip-tones", "What each badge family and each value tone means."),
        new("accessibility.md#iconography-accessibility", "Why a glyph never carries the meaning on its own.")
    ];
}
```

`DesignGuideline` takes two strings: the chapter and its anchor relative to
`.devbook/design` — no leading folder, `Label` prepends it — and one line saying what
that chapter decides for this page. The second string is the reason to open the
fold, not a summary of what is inside it.

`GuidelineChapter` then reads that section out of the repository's own file and
renders it collapsed, so the rule sits beside the component in the words the
repository holds, with no copy in between. A component page with an empty
`Guidelines` fails review; only the introduction has none.

## Writing a story

```razor
<Story Name="Status badge"
       Description="One or two sentences on how the host uses it."
       Code="@StatusCode">
    <StatusBadge Value="Active" />
</Story>

@code {
    private const string StatusCode = """
        <StatusBadge Value="Active" />
        """;
}
```

| Parameter | Pass it when |
|---|---|
| `Name` | Always. It is the heading, the `#anchor` and the `data-testid` — `Story.Slug` derives all three, so renaming a story moves its permalink. |
| `Description` | Always. Blank lines split paragraphs; pass it whole, and `Story` folds it once it passes the threshold. |
| `Code` | The usage that produced the sample. `Language` defaults to `razor`; set it only for C# or CSS. |
| `Source` | The content the sample was handed, when it draws content — the markdown a read view rendered, the fence a diagram came from. `SourceLanguage` defaults to `markdown`, `SourceLabel` to `Source`; name the content, not the act. |
| `SourceContent` | Instead of `Source`, when the content is more than one string — two versions of a file being compared. |

`Code` and `Source` land in one disclosure, two columns when both are present and
one when only one is. That disclosure is their only fold: pass both bare.

For a markdown sample, hand the same string to both `MarkdownStory.Source` and
`Story.Source`: the view and the text a reader checks it against then cannot
drift.

## Adding a page

A page is three edits. The first two are tested; the third is not, and getting
it wrong shows up only in the sidebar:

1. The `.razor` file under `Components/Pages/`, with an `@page` route.
2. An entry in `Shared/StorybookIndex.cs`, in the group its subject belongs to.
   The sidebar and the introduction both render from that one list.
3. `Exact: true` on the entry if another page's route sits under its path, or the
   parent stays highlighted while a child is open.

Placement inside `StorybookIndex` follows the ordering rule above. Where a
page cannot honour it, record the bend in a comment on the entry saying which way
the rule was bent and why — the file already carries several, and they only read
as exceptions because the rule is written.

## What is enforced

`tests/Backlog.ArchitectureTests/StorybookCoverageTests.cs`:

1. every component in the library, and every part in a module `.UI`'s `Components/`
   folder, is rendered by at least one story;
2. every page is reachable from the index;
3. every `.devbook/design` chapter and anchor a page names still resolves to a heading.

`tests/Backlog.ArchitectureTests/StorybookOrderTests.cs`:

4. every page draws only components a page above it in `StorybookIndex` has
   introduced — nothing is shown before its parts — and each bend the index
   records is listed in the test's `RecordedBends`, and nothing else is.

`UiLibraryBoundaryTests` keeps all of that possible; see
`.agents/rules/ui-components.md#where-the-library-is-reviewed`.

Nothing yet checks that a story carries its usage, or that a page stays on its
own subject. Those are review concerns until a test claims them.

## Related

- `.agents/rules/ui-components.md` — why the library exists
  and when a screen must adopt from it rather than grow its own copy.
