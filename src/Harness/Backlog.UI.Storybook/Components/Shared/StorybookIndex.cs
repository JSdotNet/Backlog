using Backlog.UI.Components.Menus;

namespace Backlog.UI.Storybook.Components.Shared;

/// <summary>
/// The one list of pages in this storybook. The sidebar and the introduction
/// both render from here, because they used to hold two hand-maintained copies
/// of the same eleven links and a new page could be added to one and forgotten
/// in the other.
/// </summary>
/// <remarks>
/// The order is one rule: <b>nothing is shown before its parts</b>. The library is
/// read top to bottom by someone who has not met it, so a page may only use
/// components that a page above it has already introduced. That rule, not taste,
/// is what fixes the sequence:
/// <list type="number">
/// <item><b>Parts.</b> Input and action, Structure and navigation, Feedback,
/// Content, Devbook — the components that compose into everything
/// else.</item>
/// <item><b>Subjects.</b> Goals, Integrations, Task list, Roadmap, Goals view, Insights — a set of
/// components that only mean something together, each its own chapter because
/// each is its own convention.</item>
/// <item><b>Combined usage.</b> The whole surfaces: a document, a folder, an
/// editor, a comparison. Last, because every one of them is several chapters
/// above it at once.</item>
/// </list>
/// <para>
/// <c>StorybookOrderTests</c> enforces the rule from this file. It reads the pages
/// in the order they appear here, takes each component's own chapter to be the
/// first page that documents its library folder and draws it, and fails on a page
/// that draws a component whose chapter comes later. The bends it allows are the
/// ones recorded in the comments below, each a decision rather than an argument:
/// Foundations draws an Alert, a Spinner and a Badge as chrome for its
/// measurement; Inputs draws the SelectField its repeat picker is; Selection bar
/// fills its slot with a TaskActionPane; Data table fills two cells from
/// Integrations; References draws the record a reference also lives in. A bend
/// recorded here and not in the test's list fails, and so does one listed there
/// that this file no longer makes.
/// </para>
/// <para>
/// What the pages themselves say is how a component is used. What it is allowed to
/// look like is in `.design`, linked from each page header — see
/// <see cref="DesignGuideline"/>.
/// </para>
/// </remarks>
internal static class StorybookIndex
{
    /// <summary>A page in the storybook. <paramref name="Summary"/> is the blurb
    /// on the introduction's card; the sidebar shows the title alone.
    /// <para>
    /// <paramref name="Exact"/> is for a page that has a subpage under its own
    /// path. The sidebar highlights on a prefix, so without it a parent stays lit
    /// while you are reading its child and two rows claim to be the current page.
    /// </para></summary>
    internal sealed record Page(string Href, string Title, string Summary, bool Exact = false);

    internal sealed record Group(string Title, IReadOnlyList<Page> Pages);

    public static IReadOnlyList<Group> Groups { get; } =
    [
        // Foundations is the one page that bends the rule by nature: a token page
        // precedes every component page, and it draws a Spinner while it waits
        // for the document, an Alert when a type family is not loaded, and a
        // Badge on every swatch's contrast mark. Feedback and Badges introduce
        // those three later. They are chrome for the measurement rather than its
        // subject, so the bend is recorded — here and in StorybookOrderTests —
        // rather than resolved by moving a token page under two component pages.
        //
        // The icon set is not one of those bends: it is introduced here, on its
        // own chapter, because a glyph is a foundation in the same sense a type
        // scale is and `typography-and-layout.md` governs both in one chapter.
        // Every page under it may draw one without borrowing from anywhere.
        new("Overview",
        [
            new("", "Introduction", "Why the library exists and what this host is for."),
            new("foundations", "Foundations", "The colour, type, spacing and motion tokens every component is built from.")
        ]),

        // The smallest things first: a control that takes one value or performs
        // one act, then the values those controls carry, then the one page here
        // made out of the others.
        new("Input and action",
        [
            new("buttons", "Buttons", "AppButton, IconButton, ButtonGroup, ToggleButton, CopyButton."),

            // A recorded bend: the repeat picker is a SelectField, and Selects
            // introduces that two pages down. The repeat is one of the
            // dates-and-times set a scheduled thing takes, and the picker is the
            // smallest part of that story, so it stays with the dates rather
            // than splitting the set across two chapters.
            new("inputs", "Inputs", "TextField, TextArea, SearchBox, Toggle, Checkbox — plus the dates, times and repeats a scheduled thing is set with, and TaskAction over them."),

            // Directly after Inputs and not a story on it: a set of choices
            // that is one stop in the tab order, with the arrows moving through
            // it, is a keyboard convention of its own. It draws only its own
            // component, whose choices wear the toggle button Buttons introduced.
            new("radio-group", "Radio group", "RadioGroup: one choice out of several, one tab stop, the arrow keys moving the choice and the focus together."),

            // Directly after Inputs and not folded into it. Every control on that
            // page hands back what the user typed; this one hands back the contents
            // of a file it read and size-checked itself, which is a different
            // bargain with the host and the only reason the component exists.
            new("file-field", "File field", "FileField: a picked file, read here and handed to the host as text."),

            // Ahead of Attachment strip, which plays a recording on its tile with
            // it: nothing is shown before its parts. Its own page because playing
            // a file the host holds — read once, released when it goes — is a
            // bargain with the host no other control here makes.
            new("audio-player", "Audio player", "AudioPlayer: a recording the host holds, played in place with the browser's own controls, named for its file."),

            // After File field, and its own page for the same reason: it is what
            // a host shows once files are picked, and a refusal it draws on a
            // tile is a convention of its own. It draws an IconButton, which
            // Buttons introduced above, and an AudioPlayer, introduced just above.
            new("attachment-strip", "Attachment strip", "AttachmentStrip: the files on something being written, with their name, type and size — and why, on a tile the host refused."),

            // Badges before Selects, and by the rule: BadgeSelect draws its
            // options as a Badge, and the ready-made selectors show the
            // StatusBadge a picked value renders as. A badge is a value with a
            // class on it, sitting on the rows, headers and pickers this group is
            // about, which is why it is here and not in Content.
            new("badges", "Badges", "Badge, StatusBadge, PriorityBadge, TagChip, MetadataBadge, EffortChip, ModeChip, StageMark, StageLegend: a value, and the class that says what kind of value it is.", Exact: true),

            // Under Badges because a kind is a value with a class on it, drawn
            // as a mark instead of a word — and the row it leads is made of the
            // source badge and the person chip the page above introduced.
            new("badges/capture-kinds", "Capture kinds", "CaptureKindMarker: the ten marks a captured thing's kind is drawn as, and the inbox row they lead — kind, channel and person on one meta line."),

            // Under Badges because it is a Badge of the `linked` kind: a value — an
            // item's key — with the class that says where it came from, drawn from
            // a connector's descriptor rather than from a family of its own.
            new("badges/source", "Source badge", "SourceBadge: where a linked task came from — the connector's name and the item's key, opening the item at the source, and the neutral badge for a connector this build does not know."),
            new("selects", "Selects", "SelectField, BadgeSelect, EnumSelect, TagMultiSelect and the three ready-made selectors."),

            // Last in the group, because it is the one page here made out of the
            // others: the bar is a Checkbox from Inputs, an AppButton from
            // Buttons and a slot the host fills with whatever selectors it
            // needs. Nothing is shown before its parts, so it reads after all
            // three.
            //
            // A recorded bend: the slot demo fills the slot with a TaskActionPane
            // and its TaskActionGroup, whose chapter is Task list, well below.
            // That is the composition the backlog arrived at, and a slot shown
            // with nothing in it would not say what the slot is for.
            new("selection-bar", "Selection bar", "SelectionBar: the count, the select-all, the way out of a selection, and a slot for whatever a host can do to every picked row at once.")
        ]),

        new("Structure and navigation",
        [
            new("layout", "Layout", "Tabs, Card, SectionHeader, FoldControl, SplitPane."),
            new("menus", "Menus", "TreeView, MenuList, ContextMenu, NavList, OpenFolderButton.", Exact: true),

            // Under Menus rather than a row on it, because it carries a convention
            // of its own — one tab stop, the arrows, a menu on every row, and a
            // rename in place — and a convention read as one of six sibling
            // stories is a convention nobody reads. After Menus, and by the rule:
            // it opens the ContextMenu the page above introduces, and the Badge
            // and TextField it draws inside its rows are further up still.
            new("menus/list-nav", "List navigation", "ListNav: fixed rows, folds of rows under headings, loose rows, each with its count — and a click, a right-click and a rename in place on every one."),

            // Last in the group: the chrome a phone app wears around its pages — the
            // tabs along the bottom and the sync line in the title bar. It draws
            // nothing but its own two components, so it could sit anywhere after
            // Buttons; it sits with navigation because the tab bar is navigation.
            new("app-shell", "App shell", "The desktop header's view switch and takeovers, and the phone's TabBar and SyncStatusLine: its destinations and where its sync stands."),

            // After App shell: the parts of the page the phone opens on, inside
            // that chrome. Its own page and not a row on Task list, because a day
            // read at a glance — a share, the task on now, a row that ticks and
            // opens as two targets — is a convention of its own. It draws only its
            // own three components and the Badge a row's trailing slot holds,
            // which Badges introduced above.
            new("today", "Today", "DayProgress, NowCard and DayTaskRow: how far through the day the person is, the task the day is on, and every other task picked for it."),

            // After Today, because it is where a Today row and the card's Details
            // lead. Its own page rather than more stories on Today: a task read
            // whole, with its steps as a checklist and the footer's two edits, is
            // a different subject from a day read at a glance. It draws only its
            // own component.
            new("task-detail", "Task detail", "DayTaskDetail: one task opened from the phone's day — its chips, its steps as a checklist, its own text, Move to tomorrow and Mark done."),

            // After Task detail, because its Focus on this is the way in. Its own
            // page rather than another story there: a countdown to the end of a
            // block, worked through a step at a time, is a subject of its own. It
            // draws only its own component; DayStep, its input, was introduced
            // with Task detail above.
            new("focus", "Focus", "DayFocus: one timed task worked on now — a ring counting down to the end of its block, the current step, and Step done or Complete task."),

            // After Focus: the phone's fourth tab, and the last of its pages. Its own
            // page rather than stories on Progress, because the stand-up read on a
            // phone — a goal as a card that opens its page, a block grouped by goal,
            // an impediment's state as the list that moves it — is a convention of
            // its own, and the Goals chapter is the desktop's Goals view. It draws its
            // own components, the Badge Badges introduced and the RadioGroup Radio
            // group did, both above.
            new("standup", "Stand-up", "StandupGoalCard, GoalStackedBar, WeekSpark, StandupWorkList, StandupImpedimentCard and ImpedimentStateSteps: the phone's Stand-up tab, a goal's page and an impediment's page.")
        ]),

        // Ahead of Content because Content composes it: a document that saves says
        // so with a SaveIndicator, and an empty file view is an EmptyState. Small
        // utility components, so a short group — but a group whose parts the four
        // chapters below all reach for.
        new("Feedback",
        [
            new("feedback", "Feedback", "Alert, Callout, EmptyState, SetupSteps, FlowSteps, RunStages, StatusDot, StageStrip, Spinner, Skeleton, SaveIndicator, Toast, ToastTray."),
            new("overlays", "Overlays", "Modal and ConfirmDialog."),

            // After Overlays: the phone's capture sheet is a sheet over the
            // screen it was opened from, and the row beside it is how what it
            // sent reads on the Inbox tab. Its own page, not a story on Today,
            // because it draws an Alert and the AttachmentStrip a host fills it
            // with, and Alert is introduced on Feedback just above.
            new("capture", "Capture", "CaptureSheet and CaptureRow: one thought sent to the Inbox, kept as a note or added to today, and how one of the phone's own captures reads while it makes its way to the desktop.")
        ]),

        // The base content items — what a snippet, a table, a diagram and a block
        // of markdown render as — and then the file pane built out of them. The
        // other surfaces are in Combined usage: a folder, a document with
        // comments, an editor beside its read view, a comparison.
        //
        // Ordered by the rule. Code first: the Story chrome draws a CodeView under
        // every sample on every page, and each markdown subpage draws one beside
        // its read view. Data table before the diagram pages, because the C4 page
        // lays a workspace's elements out as a DataTable. Diagrams before
        // Markdown, because Diagrams in markdown hands a fence to DiagramView and
        // the page that introduces DiagramView has to come first. Markdown and its
        // subpages after those, and the file pane last, after every content item
        // it draws.
        //
        // The file pane is in Content rather than Combined usage because a reader
        // looking for how to show a file looks here. What it composes below the
        // page's own markup — a metadata record from the Devbook chapter, a
        // comparison from Combined usage — is drawn inside FileHeader and
        // FileContent rather than by the pages, so the order test does not see it
        // and it is noted here rather than listed as a bend.
        new("Content",
        [
            new("code", "Code", "CodeView: a snippet with syntax highlighting, line numbers and a copy button."),

            // A recorded bend: a DataTable cell is a template the caller fills,
            // and the examples fill some of theirs with a ProviderMark and an
            // IntegrationStateChip from the Integrations chapter below. The
            // component is a base content item — rows of records under headings —
            // so it belongs here by kind, and what it borrows is borrowed in
            // exactly the part it declines to own. Moving the page under
            // Integrations would file a table under a subject it is not about.
            new("data-table", "Data table", "DataTable: rows of records under column headings, in sections or flat — the frame is the component's and the cells are the caller's."),

            new("diagrams", "Diagrams", "DiagramView for mermaid, GraphView for node/edge data.", Exact: true),

            // Directly under the page that introduces DiagramView, because it puts
            // DiagramView to a use that page does not: a source that is not a
            // fence at all — a Structurizr workspace read into mermaid at render
            // time — and an element list drawn as the DataTable above.
            new("diagrams/c4", "C4 from Structurizr DSL", "One workspace authored in c4hero, drawn as a landscape, a context, a container and a deployment view — and what the reader refuses to guess at."),
            new("diagrams/domain-model", "Domain model", "DomainModelView and DomainModelDiagram: a context's classDiagram drawn as consistency-boundary bands, with mermaid when the fence cannot be arranged."),
            new("diagrams/domain-model-fields", "Domain model fields", "DomainModelFieldsView and DomainServiceInvocations: Model's Fields tab — the root's fields in the model file's purpose groups beside what it owns, and how each domain service runs."),
            new("diagrams/domain-events", "Domain events", "DomainEventContracts: Model's Events tab — an All events index with the picked event's contract beneath, and what the context listens to."),

            // Under Diagrams: a map is a picture of where things are, and
            // component-libraries.md#diagram-and-graph-strategy rules it with the
            // other drawings. It draws the IconButton Buttons introduced and the
            // Callout Feedback did, both above.
            new("diagrams/tile-map", "Tile map", "TileMap: online map tiles through the vendored Leaflet, with the library's own pins, edge pills, zoom and fit controls, legend and attribution over them — and the notes for no source and tiles out of reach."),
            new("graph-explorer", "Graph explorer", "GraphExplorer: lanes, spine and cluster layouts over one model."),
            new("graph-atlas", "Graph atlas", "GraphAtlas: a graph drawn as a place — clustered in depth on a canvas, with the list beside it that the keyboard actually operates."),
            new("lobes-atlas", "Lobes atlas", "The atlas renderer's lobes drawing: each scope a brain, each mark in one region of it — All, the Brain, a devbook and a ghost scope."),

            new("markdown", "Markdown", "MarkdownView: every block and inline the read view renders, each beside the source that produced it.", Exact: true),
            new("markdown/diagrams", "Diagrams in markdown", "What happens when a fenced block names a diagram language: MarkdownView hands it to DiagramView."),
            new("markdown/rich-text", "Rich text editing", "MarkdownEditor: a formatting toolbar over the markdown source, and what each button writes."),

            // Beside Rich text editing, the other way of writing markdown: in
            // place rather than in a box. By the rule — every block it renders is
            // MarkdownBlockView from the Markdown page, a diagram fence goes to
            // DiagramView from Diagrams, and the open block is TextArea from
            // Input and action, all above.
            new("markdown/live-editing", "Live editing", "MarkdownLiveEditor: every block rendered but the one holding the caret, which opens as its own source — a paragraph, a list, a table or a diagram at a time."),

            // Two more subpages of Markdown, about two inlines the parser gives a
            // class of this product's own rather than a plain element. They are
            // here and not under Devbook because neither is a metadata
            // subject: a tag and a reference are both things an author writes in
            // the middle of a sentence, and the record is only the other place one
            // of them turns up.
            //
            // Tags before References, and by the rule: everything the Tags page
            // draws — TagChip, TagMultiSelect, the markdown inline itself — is in
            // Input and action or on the parent page above. References is a
            // recorded bend. It is the page that introduces DevbookReferenceLink,
            // but it also draws a MetadataView, and the Devbook chapter that
            // introduces the record is two groups below. The page is about the
            // inline, not about the field, and somebody who has just read what an
            // inline renders as looks for what a path in a sentence renders as in
            // the same place.
            new("markdown/tags", "Tags", "The `#tag` inline: what makes one, what it renders as, and why the chip in a body is not the TagChip component even though the two share a class."),
            new("markdown/references", "References", "A path written in a body: what a reference is, and the two places one appears — in prose, through the inline-target hook, and in a metadata record."),

            // The file pane, after every content item it draws, and then its two
            // halves as subpages under it. The pane first inverts "nothing is
            // shown before its parts" and does so on purpose: a reader looking for
            // how to show a file looks for the pane, not for one end of it, and the
            // nesting makes the halves read as the pane taken apart. The href
            // alone carries that, since a subpage's path under its parent's is
            // what the sidebar indents on. The pages draw FileView, FileHeader and
            // FileContent each on its own page, so the order test has nothing to
            // say about the inversion.
            //
            // Header before content, and by the rule rather than by taste: the header
            // is where a file's own record is drawn, and the content page refers to it
            // for the identity the region does not carry.
            //
            // The pane is matched exactly, like every other page with a subpage under
            // its own path — without it the parent stays lit while you are reading a
            // half, and two rows claim to be the current page.
            new("file-view", "File view", "FileView: the container over both halves. What a file's name decides it is read as, and how edit, compare and read are arbitrated between.", Exact: true),
            new("file-view/header", "File header", "FileHeader: the half of a file pane that says which file this is and stays put — the path, the name, the file's own record, and the three things a reader does to it."),
            new("file-view/content", "File content", "FileContent: the half that holds the file and scrolls — prose or source, the frontmatter strip above it, a comparison, or a body the host brought.")
        ]),

        // Directly after Content, because that is what it extends: the chapter view
        // is MarkdownView with one fence read differently, so a reader arrives here
        // having just met the component being extended.
        //
        // The four pages document one convention from several angles — the meta
        // block, then what a status word in it means, then every field of it one at
        // a time, and last the two shapes a whole record is assembled into — so
        // they are read as a chapter and not picked out of a list. That is also
        // why the group is named for its subject rather than for a job, and why the
        // parent page is not named "Devbook" a second time: the group title
        // sits uppercased directly above it, and the same words twice in two type
        // styles read as a rendering fault.
        //
        // There were five. References left for Content, under Markdown, because a
        // reference is not only a metadata subject: an address written in the prose
        // of a chapter is the same reference drawn by the same component, and the
        // page that says so belongs beside the other inlines. What stays here is
        // which fields hold one, which is a fact about the record.
        new("Devbook",
        [
            new("devbook", "Metadata", "The fenced meta block a devbook chapter carries: every field drawn as a record, and the parameters that turn the drawing on. Opt-in throughout — nothing already rendering changed.", Exact: true),
            new("devbook/state", "State", "What scoping a status buys: five folder vocabularies under one tone scale, a caller's own words where no folder applies, and a flag on a value that is in neither."),

            // After State rather than before it: two of its fourteen stories are
            // the status, and a reader who has just met the vocabularies recognises
            // the word instead of taking it on trust. Its `related`, `depends-on`
            // and `implements` stories draw addresses, and what an address is is on
            // Markdown → References, above this group.
            new("devbook/fields", "Fields", "Every kind of metadata on its own: one story per field, the line an author writes, and the smallest component that draws that value."),

            // Last of the group, and last by the rule rather than by taste: it is
            // the first page that draws a whole record rather than one field, so
            // every shape on it was introduced by Fields directly above. The two
            // components it documents are the two ways a record is assembled — a
            // chapter's and a file's — and a reader who has not met the fields
            // would be reading a composition of parts they have not seen.
            //
            // It draws FileHeader too, beside the bare file shape, because a record
            // read without the surface it sits on is only half of what an author
            // wrote. That is the rule holding rather than bending: File header is in
            // Content, which is above this group, so the header has been introduced
            // by the time this page borrows it.
            new("devbook/chapter-and-file", "Chapter and file", "The two shapes a whole record takes: a chapter's block folded into its heading, and a file's drawn wherever the surface says which file this is — bare, and in the header it was drawn for."),

            // After Chapter and file rather than beside Fields, and that is the
            // ordering rule holding rather than bending. A type marker is a field's
            // value drawn as a mark, so Fields introduces the field; but where the
            // mark lands is a chapter's heading and a file's kind line, which is
            // exactly the pair the page above documents. A reader who has not met
            // both shapes would be looking at a mark with nowhere to put it.
            new("devbook/type-markers", "Type markers", "The eighteen marks a `.domain` type is drawn as: seven for what the file is, eleven for what a chapter describes, all built from a dot, a diamond and a boundary so the set reads as one grammar rather than eighteen drawings."),

            // After Type markers, because every unit, card and event line here is led
            // by one. The Domain view's Domain page (local ADR 0047): it draws Tabs,
            // Card, EmptyState and MarkdownView from groups above, and its own
            // renderers.
            new("devbook/domain-units", "Domain units", "DomainUnitPage, DomainAggregateAbout, DomainServiceAbout, DomainEventList, DomainLinkRow and DomainGlossary: a `domain.md` read one unit at a time — a captioned chapter bar over an unsplit file, About as a summary for an aggregate, You can count on for a domain service."),
            // Features and Requirements draw DomainRuleList, which Always true below
            // introduces: the list is that tab's rows shown elsewhere, so the order bends
            // the way it does for the tab itself.
            new("devbook/domain-features", "Domain features", "DomainFeatureBoard: a context's features in columns by what they build on, each card with its sub-features, flag or setting and proved requirements, and the detail picking one opens."),
            new("devbook/domain-requirements", "Domain requirements", "DomainRequirementsView, as the design lays it out: the summary cards, features by tested, each requirement a card with its SHALL sentence, proof mark and Given / When / Then rows, and a long feature's rest as rows."),
            new("devbook/domain-behaviour", "Domain behaviour", "DomainBehaviourView behind the behaviour-view flag: a context's features, requirements and journeys as one graph read from three roots, every node folded to its first line, proof chips, Proved by with the part's shot, and DomainBehaviourFrame's screenshots."),

            // After Domain units, whose aggregate page this is the second tab of. The
            // order bends one way here: Domain units draws DomainUnitPage, whose
            // Always true tab is this page's DomainAlwaysTrue, before this page
            // introduces it. It bends that way because the tab is a part of the unit
            // page — read the page first, then the tab — as Model's tabs follow it.
            new("devbook/domain-always-true", "Always true", "DomainAlwaysTrue and DomainRuleList: an aggregate's Always true tab — each rule's claim marked by its proof and counted, in a card per group the chapter writes or else per concept it is enforced at, where each is enforced folded until asked for — and the list every other page shows a unit's rules with in place, each linking back to its row."),

            // After Domain units, whose chapter bar offers it: the Glossary unit read
            // whole, with its filters and its Easily confused pairs.
            new("devbook/domain-glossary", "Domain glossary", "DomainGlossary: every term and model chapter of a context, A–Z, with its kind, its aliases as code chips and its first sentence — a find box that matches aliases too, All / Model / Terms / Borrowed pills with counts, proposed and deprecated badges, and Easily confused beside the list for terms that name each other."),

            // The Domain view's drawings (local ADR 0047): a lifecycle drawn as one
            // row of states, flowcharts and sequences in the same style; a diagram
            // none of them reads keeps DiagramView's rendering.
            new("devbook/domain-flows", "Domain flows", "DomainChapterFlows, DomainFlowFigures, DomainFlowRow, DomainFlowchart and DomainSequence: the lifecycles and processes a domain chapter opens with, drawn below its unit's About card — a `stateDiagram-v2` as one row of states, forward transitions above, the ways back below, the restore loop round the outside — with flowcharts and sequences in the same cards and lines."),

            // After the kinds' own pages: any other file of a context opens as
            // written (domain/devbook requirement "Any other file opens as written").
            new("devbook/domain-files", "Domain files", "DomainFilePage: a file the Domain view has no page of its own for — actors.md, skills.md, a page a context adds — as written: the unit pages' hero with its kind, title, lead and related links, then each chapter under its heading."),

            // The board atop a context's page, then the page that holds it
            // above its Overview (local ADR 0047).
            new("devbook/domain-neighbours", "Domain neighbours", "DomainNeighboursView: a context's dependency tables as a board — listens to, listen to, hand in hand — with outside systems as dashed cards."),
            new("devbook/domain-context", "Domain context", "DomainContextView: a bounded context's one page — its neighbours, then its Overview: its badges and lead, its boundary inside and outside, what it holds, how well it is proved and how settled, its switches and the questions its pages answer."),

            // After the context page, which a card on the map opens: the
            // Domain view's Context map page (local ADR 0047).
            new("devbook/domain-context-map", "Domain context map", "ContextMapView and ContextMapDiagram: `context-map.md` as Map — every context a card on an ellipse, a line per pair, amber between core contexts, dashed when not built — and as List, in reading order."),

            // Last, because it is the one page of the group that is not about the
            // meta block: a review note is the convention's second fence, and the
            // chapter it sits in — heading, record, prose — is everything the pages
            // above have introduced. It draws Badge and MarkdownView, both from
            // groups higher up, so nothing here is shown before its parts.
            new("devbook/annotations", "Review notes", "DevbookAnnotationNote: the devbook convention's `annotation` fence drawn as a read-only review note under the passage it is about — never as the YAML it is written in, and never as the person's own margin remark."),

            // After Review notes, which it is the counterpart of: that page is the
            // repository's fence, this one where the person's own margin remarks are
            // — marked on a menu row. Its own page because a mark that rolls up a
            // folder is a convention of its own. It draws TreeView, which Menus
            // introduced above, and its own mark.
            new("devbook/remark-marks", "Remark marks", "DevbookRemarkMark: a page with margin remarks marked in the Devbook menu — an open count, a quiet ring once all are resolved, nothing without — and a folder carrying the mark of the pages beneath it."),

            // After Review notes, last in the chapter: the Brain is a devbook of the
            // person's own (local ADR 0026), and this is where its folder is chosen.
            // It draws a TextField, two AppButtons and an Alert, all introduced in
            // Input and action and Feedback above, and its own card.
            new("devbook/brain-folder", "Brain folder", "BrainFolderCard: where the person's Brain lives — a folder outside every repository, picked once — whether it is synced, that its database never is, and Create conventions while its README or CONVENTIONS is missing."),

            // After Brain folder, because the pane reads the folder that page
            // picks, and its first-use prompt sends the reader back there. It
            // draws Badge, ButtonGroup, ToggleButton, Alert, EmptyState and
            // AppButton, all introduced in groups above this one, and no
            // component of its own: the pane is a module's and cannot render here.
            new("devbook/brain-pane", "Brain in the pane", "The Devbook pane on the Brain: the Brain badge after its title, the Brain | repository switch, the life lens, the Brain setup popover, the collection tabs, the warning for OneDrive's conflict copies, and the prompt to set up a Brain."),

            // The five Brain tabs that draw a whole surface of their own (local ADR
            // 0076), after the pane whose tab strip opens them: the inbox's clarify
            // queue, the books shelf, the meetings, the people and the journal, the phone's Journal pages with
            // it. Each is a module's or the phone app's view and cannot render here,
            // so each is drawn from library parts only — Badge, SearchBox, AppButton,
            // ButtonGroup, ToggleButton, Checkbox, RadioGroup, DataTable, TextField,
            // TextArea, Modal, Alert, EmptyState and the icons, all introduced above.
            // Brain books bends the rule once: its series progress is the
            // MetricMeter Usage metrics introduces further down, because a share of
            // a known whole is that meter's shape and Metrics sits with the
            // dashboards, after every surface.
            new("devbook/brain-inbox", "Brain inbox", "The Brain's Inbox tab as a clarify queue: the waiting notes grouped by type, and for the one picked its properties, suggested home, six outcomes and action lines."),
            new("devbook/brain-books", "Brain books", "The Brain's Books tab as a shelf: Up next, Read and Wishlist with their counts, the author and series chips, covers or the table, the book picked beside it with its series progress, and Add book."),
            // Brain meetings draws WeekSpark for its strip, which Stand-up above
            // introduces, beside the parts the shelf's comment names.
            new("devbook/brain-meetings", "Brain meetings", "The Brain's Meetings tab: To process, Processed and All with their counts, the Customer list, the Last 12 weeks strip, the list by month, the meeting picked with its attendees and action lines, Process meeting, and New meeting."),
            new("devbook/brain-people", "Brain people", "The Brain's People tab: Search, the cards grouped by organisation with their counts, each card's initials, role, life and last met date, the person picked with Met and Mentioned in, and Add person."),
            // Brain events draws SelectField and RadioGroup from the parts above,
            // beside the parts the shelf's comment names.
            new("devbook/brain-events", "Brain events", "The Brain's Events tab: the Event picker, the header with its counts, All, With notes and Watch later, the slots by day, and the session picked with its slide photos, notes, Recording and Session page."),
            new("devbook/brain-journal", "Journal", "The journal on the desktop and the phone: the Journal tab on today, the Ctrl+J quick-jot, and the phone's today and past-days pages."),

            // Last in the chapter, after the Brain pages: like Brain in the pane it
            // is a module's surface drawn from library parts only — Tabs from Layout,
            // introduced above — because the AI section's views live in the Devbook
            // module and cannot render here; each panel links the page below that
            // shows its board instead.
            new("devbook/ai-tabs", "AI tabs", "The tab strip over the AI section's chapters: Adoption, Cohesion, Model and Devbook on the library's Tabs, Adoption open first, each panel pointing to the page that shows its board."),

            // After the strip it sits under: AdoptionBoard, the Adoption tab's board, is a
            // library component, so it renders here; its parts beyond its own — ToggleButton
            // from Buttons — are introduced above.
            new("devbook/ai-adoption", "AI adoption", "AdoptionBoard: how far each AI usage has got — the strip per stage and layer, three findings counted from the cards, the evidence legend and its toggle, and the ladder grid with the pull-request divider."),

            // After AI tabs and AI adoption, because it is what the Cohesion tab draws. It
            // draws ButtonGroup, ToggleButton and AppButton, all introduced above.
            new("devbook/cohesion", "Cohesion board", "CohesionBoard: the Cohesion tab's board — usages on the stage lanes and layer bands, their hand-offs as arrows, the four views, a picked usage's fed by, hands on to and built on, and the platforms row."),

            // After AI tabs and AI adoption, because it is what the Model tab draws. It draws
            // DevbookStatusPill and AppButton, both introduced above.
            new("devbook/delivery-path", "Delivery path", "DeliveryPathBoard: the Model tab's board — the stages with their where-labels and the pull-request marker, sub-stages as cards of usages, the feedback arrow, the layers beneath, and a picked usage lighting every card it sits in."),

            // After the Model tab's page, in tab order, and last: the Devbook tab.
            // Drawn from library parts, Card and Badge from above, because the
            // Devbook module's view cannot render here.
            new("devbook/devbook-adoption", "Devbook adoption", "The AI section's Devbook tab: one Card per stack component read from the stamps in `.devbook/config.json` — a full stack, a partial one and none.")
        ]),

        // The first subject, ahead of Integrations rather than with Goals where its
        // context is: the goal control is drawn on the work cards, the task side panel
        // and the roadmap shelf, which are all below, so the page that introduces it has
        // to come first or each of those would be a bend. It is made of parts only — a
        // Modal, a SearchBox, two TextFields, ToggleButtons, an EmptyState, a Callout, an
        // Alert and AppButtons, all introduced above.
        new("Goals",
        [
            new("goals", "Goals", "GoalControl and GoalPicker: the Goal line a task, a plan or a pull request carries, and the dialog that attaches it to one open goal or a new one — searching, nothing to choose, the goal that holds it already, and the note before a move.")
        ]),

        // The second subject-named group with subpages, for the reason recorded
        // against the first: its five pages document one convention from several
        // angles — the same readiness-and-lifecycle idea explains the act, the
        // reference, the density rule and the AI proposal — so they are read as a
        // chapter rather than picked out of a list. It is a subject and not a job
        // for the same reason it cannot go anywhere else: its components span
        // input-and-action, content and feedback, and no job-named group can hold
        // it without splitting it across three.
        //
        // Here rather than lower, because it is one of the two chapters most often
        // opened to be followed rather than browsed; and not higher, because its AI
        // subpage extends MarkdownView the same way the chapter view above it does.
        new("Integrations",
        [
            new("integrations", "Availability and lifecycle", "Whether the product can perform an outward act at all, and if not why, plus the five states one act moves through. The substrate the other four pages are built on.", Exact: true),
            new("integrations/actions", "Actions", "The six acts the product performs on an external tool, the two hand-offs to an agent session, and which of them wear a provider mark."),
            new("integrations/references", "References", "Issues, pull requests and agent sessions that live outside the product: their state, their drift against local truth, and when it was last read."),
            // After the references: a work card is a session or a pull request with
            // more said about it, beside the task it worked on.
            new("integrations/work", "Work cards", "WorkSessionCard, WorkPullRequestCard, WorkLinks, WorkLinksPanel and WorkLinkPicker: a session or a pull request as a card beside its task, a pull request card with its status line, the two columns that say None yet, with Unlink beside each card and no column for a feature that is off, the side panel section, and the picker behind linking one to a task."),
            new("integrations/density", "Density and overflow", "The same acts as a header toolbar, an inline row, an icon-only cluster and a set of menu items, and how the budget decides which."),
            new("integrations/ai", "AI in the document", "Rewriting a block and resolving a comment, attached to the comment model that already exists."),

            // The pages about connecting a tool rather than acting on one. The first
            // draws a Card, the switches, two SelectFields and two AppButtons, all
            // introduced above, and the ProviderMark the first page of this chapter
            // did.
            new("integrations/connected-targets", "Connected targets", "ConnectedTargetEditor: one repository or product connected to a task source, and the options its sync runs by — the card a connector settings page draws per target."),

            // Last in the chapter: signing in to the tool those targets come
            // through. It draws the ProviderMark, an AppButton and an Alert, all
            // introduced above.
            new("integrations/connector-sign-in", "Connector sign-in", "ConnectorSignIn: who is signed in to one outside tool tasks can follow, and the one button that changes it — the line a connector settings page draws per connector that signs in.")
        ]),

        // Its own chapter, out of Input and action where its pages used to be three
        // rows among seven. A task row is a composition — a checkbox, a title that
        // renames in place, a metadata line, badges, actions — so it belongs after
        // the parts, and the parts it is made of have stories of their own on
        // Inputs: the date, the time, the repeat, and TaskAction over them.
        //
        // The panel follows the row for the same reason the row follows the fields:
        // it is the whole of one task, so it is read after the list it opens from.
        new("Task list",
        [
            new("task-list", "Task list", "TaskItem and TaskListView: the controls a list of things-to-do is made of.", Exact: true),
            // After the row and before the panel: a card states the row's facts,
            // stacked for a board column, so it is read once the row is known.
            new("task-list/card", "Task card", "TaskCard: one task as a card in a board column — the row's facts stacked, a raised priority as a small chevron, what it waits on, one line of repository, sub-items, date, work badges and effort, and the whole card one control that opens the task."),
            // After the card it lays out: a board is columns of them.
            new("task-list/board", "Task board", "TaskBoard: tasks in columns of cards, each column headed by its count, its summed points and how many are not estimated — and a card dragged between status columns only where the host's rule allows, the refused columns saying why."),
            new("task-list/panel", "Task side panel", "TaskPanel, TaskActionPane and TaskAction: the whole of one task beside its list — a title you can tick and retitle, tags, the detail rows in two columns, then its sub-items or its markdown."),
            new("task-list/prompts", "Prompt tasks", "A body on a row, and the ids it waits on: a whole prompt on a task, and prompts chained so they run in order — derived, edited, and wired by dragging.")
        ]),

        // Its own chapter for the same reason Task list is: two components, one
        // convention — a plan against a quarter-ruled axis — and it was previously
        // the last of twelve rows under Content, where a timeline read as another
        // kind of content rather than as the one thing on the page.
        new("Roadmap",
        [
            new("roadmap", "Roadmap", "RoadmapTimeline and RoadmapTimelineBar: a plan against a quarter-ruled time axis, with swimlanes, dependency arrows and bars you can drag — and RoadmapPlanShelf, the work still waiting for a place on it.", Exact: true),
            new("roadmap/goals", "Goals band", "The Roadmap's Goals band: a locked span per goal below the Dates band, its landing marker, a goal's mark and an impediment's warning on the plan bars, and selecting a goal picking out its plans.")
        ]),

        // Its own chapter, after Roadmap: goals and the stand-up are a convention of
        // their own, read over iteration windows rather than over a plan's axis.
        new("Goals view",
        [
            // Before the Goals view, which draws it on every goal's pull requests: nothing
            // is shown before its parts.
            new("pull-request-status", "Pull request status", "PullRequestStatus: a pull request's #n pill, its checks as passed/total and its approvals as received/required, each a glyph and a count in the mark's ink, the words said only to a screen reader — on every pull request row in Goals and the Pull requests pane."),
            new("goals-view", "Goals view", "GoalsBoard, GoalCard, GoalProgressBar, StandUpPanel, ImpedimentRow and GoalCreateDialog: the Goals view — the iteration switch and its windows, each goal with its stacked bar, forecast and attached work, No goal, and the stand-up with Finished, Planned and the impediment state picker and note.")
        ]),

        new("Insights",
        [
            new("usage-metrics", "Usage metrics", "MetricTile, MetricGrid, MetricSparkline, MetricBars, MetricBreakdownBar, MetricRanking, MetricMeter, MetricBreakdown, MetricStatus."),
            new("ai-usage", "AI usage and cost", "The same components composed into the view they were built for: what AI cost this fortnight, on what, and for whom."),
            new("productivity", "Productivity over time", "MetricScore, MetricTrellis, MetricHeatmap, MetricSpotlight, MetricStackedArea, MetricStackedBars: a score, where the time went, and how one hue compares them across repositories and weeks."),
            new("session-list", "Session list", "EffortChip and StageStrip: the effort a session ran at on one gold ladder, and how far its delivery run got — the parts the Sessions pane's rows and detail panel are drawn with.")
        ]),

        // A subject of its own: the notification centre's question card. After
        // Insights and before Settings, and by the rule: it draws the Badge,
        // AppButton, Checkbox, TextArea and Alert the parts groups introduced, and
        // its body is the MarkdownView Content introduced, Mermaid through
        // DiagramView included.
        new("Notifications",
        [
            new("notification-card", "Notification card", "NotificationCard: one alert or question and where it came from, read in Markdown and answered in place — buttons for a set answer, checkboxes for several, a plain-text box for an open answer, Acknowledge on an alert, and the answer that won or the reason it closed.")
        ]),

        // A subject of its own after Insights, and after it by the rule: a settings
        // card shows a figure in the MetricTile Insights introduces, and the frame
        // is the Insights panel. Read card, then menu, then the frame that holds
        // both - nothing is shown before its parts. Agents comes last: its rows sit
        // inside a SettingsCard, and they draw the Toggle, Badge, buttons and
        // CodeView the parts groups introduced.
        new("Settings",
        [
            new("settings-card", "Settings card", "SettingsCard: one card on a settings page — a heading, a sentence saying what it is for, an action in its corner, and the controls."),
            new("settings-menu", "Settings menu", "SettingsMenuGroup: one group of the settings menu — a small uppercase label and a link per page, the page on screen marked current."),
            new("settings-frame", "Settings frame", "SettingsFrame and SettingsHeadline: the panel, the way back, the group and the one-sentence headline a page writes, Saved as you go, and the menu beside the page."),
            new("settings-agents", "Agents", "AgentGrantRow, AgentScopeSwitches, AgentRegistration and AgentAccessRequest: the MCP server page's agents, each with its scopes, switches opened in place, Revoke confirmed in place, the same row without scopes for a paired device, the registration a new agent is given, and a request waiting for the person.")
        ]),

        // Last, and last by the rule rather than by convention: every page here
        // composes several chapters above it into one surface, and a reader who
        // arrives having read them recognises the parts instead of meeting them for
        // the first time inside something bigger.
        //
        // Ordered among themselves by the same rule. The document comes first, the
        // folder that lists files after it, and the editor and the comparison last
        // — they are a document twice over, once as source and once as rendering.
        //
        // The file the folder lists is in Content, not here: a reader looking for
        // how to show a file looks there. Folder view stays where it is, because a
        // folder is not a base content item — it is a surface over a tree of
        // entries, drawn with TreeView from Menus rather than anything in Content —
        // so the argument that placed the file pane does not reach it.
        new("Combined usage",
        [
            new("markdown-document", "Markdown document", "MarkdownDocument and every option a read view takes: a way into the editor, a copy button, comments inline and comments in the margin."),
            new("folder-view", "Folder view", "FolderView with all of its options: a folder's header, and what is in it as a tree."),
            new("entry-edit", "Entry edit", "The same markdown being written: source beside read view, auto-save, task toggling, sub-items."),

            // After Entry edit: a note being written on a phone is the same
            // auto-save without a save button, at a phone's width and with a
            // phone's tools. Its own page because a list a search narrows and an
            // editor whose only word on saving is one line are a convention of
            // their own. It draws its own two components and the SearchBox,
            // EmptyState, SaveIndicator, ToggleButton, AppButton and
            // AttachmentStrip pages above introduce — which is why it is here and
            // not beside Today, above Feedback.
            // A recorded bend: RecordingBar carries conventions of its own — its
            // state said three ways, a timer that is no live region, a level in
            // words — which would earn it a page. It stays here because it has
            // one host, the note being written, and its four states read against
            // the NoteEditor stories above them; a page of its own would draw that
            // editor a second time or show the bar out of the place it lives.
            new("notes", "Notes", "NoteRow, NoteEditor and RecordingBar: a list of notes newest first that a search narrows, one note being written that saves on its own, and a meeting recorded into it."),
            new("compare", "Section comparison",
                "ChangeScopePicker, ChangedFileList and MarkdownCompareView: which change to look at, which file, and what moved in it — aligned by heading, never by line."),
            // Straight after Section comparison: an opened change set draws each
            // document with MarkdownCompareView, so the comparison is met first.
            new("change-sets", "Change sets",
                "ChangeSetList, ChangeSetRestorePanel and ChangeSetRestoreOutcome: the change journal read back — who changed what and when, filtered by who, each document's text before beside its text now — and a restore confirmed in the row, then what it restored, kept and could not write."),

            // Last: the Devbook pane's Technology page is a whole surface made of
            // chapters from every group above — the metric tiles from Insights,
            // the table from Content, the status badge and select from Devbook and
            // Selects, the toggles and search from Input and action. Nothing is
            // shown before its parts, so it reads after all of them.
            new("technology", "Technology page", "The Technology page's Overview: summary tiles, type chips, search and sort, the table of technologies, the inspector on the selected one, and the placeholder a later view shows.")
        ])
    ];

    /// <summary>Every page, flattened — what the introduction's card grid shows.</summary>
    public static IReadOnlyList<Page> AllPages { get; } =
        [.. Groups.SelectMany(group => group.Pages)];

    /// <summary>Every page except the introduction itself, which links to the rest.</summary>
    public static IReadOnlyList<Page> ComponentPages { get; } =
        [.. AllPages.Where(page => page.Href.Length > 0)];

    /// <summary>The sidebar's links for one group. Prefix matching is what keeps
    /// the right row highlighted for a whole-path href; the introduction and any
    /// page with a subpage under it are matched exactly instead, so a parent does
    /// not stay lit while its child is the page being read.</summary>
    public static IReadOnlyList<NavItem> NavItemsFor(Group group) =>
        [.. group.Pages.Select(page => new NavItem(page.Href, page.Title, Match: page.Href.Length == 0 || page.Exact))];
}
