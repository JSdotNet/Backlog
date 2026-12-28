# Scenarios

```meta
type: scenarios
```

The end-to-end journeys of the devbook context.

## Read a journey's published evidence

```meta
type: scenario
related: [.devbook/domain/devbook/features.md#rendered-devbook-documents, .devbook/domain/devbook/features.md#sync-verdicts-beside-a-chapter, .devbook/domain/sessions/features.md#scenario-evidence-from-a-verify-stage]
```

A reader of `backlog`'s own devbook in the Backlog desktop app sees what the evidence branch
proves: a journey's last run, the commit each screenshot came from, how far a requirement's proof
reached, and a finished run's screenshots after its worktree is gone. The evidence it reads is this
journey's own previous run, published on `evidence/main`.

### The scenarios page shows the published run

- **Given** `backlog`'s evidence branch holds a run of this journey
- **When** the reader opens the devbook context's scenarios file in the Domain view of a Devbook window on `backlog`
- **Then** the journey shows the published run's outcome for each part

![The journey's run panel with its summary and each part's outcome](shot:published-run)

### A screenshot names the evidence commit it came from

- **When** the reader looks at a screenshot of the published run
- **Then** the picture is drawn
- **And** its source line ends `evidence @` and the evidence branch's short commit

![A screenshot whose source line names the evidence commit](shot:evidence-commit)

### A requirement shows how far its proof reached

- **Given** the evidence branch holds a trace table in which a requirement's linked tests passed
- **When** the reader opens the devbook context's requirements in a Devbook window on `backlog`
- **Then** that requirement's heading carries a proof mark reading passed

![A requirement heading with its proof mark beside the sync verdict badge](shot:proof-mark)

### A finished run's screenshots outlive its worktree

- **Given** a finished delivery run whose Verify stage names the journey's published manifest
- **And** its worktree has been removed
- **When** the reader opens the Verify stage's panel in Sessions
- **Then** its screenshots are drawn under "From evidence @<commit> on evidence/main"

![The Verify stage's panel drawing the screenshots from the evidence branch](shot:verify-stage-evidence)

## Explore the architecture from context to component

```meta
type: scenario
related: [.devbook/domain/devbook/features.md#c4-zoom-navigation]
```

A reader of `backlog`'s own devbook opens its architecture and walks the C4 model down one level
at a time, from the system to its containers and into one container's components, then back up
without losing their place. The zoom surface is how a reader finds where something lives in the
architecture, so a model they cannot walk leaves its chapters without a map.

### The surface opens on the system context

- **Given** `backlog`'s devbook has a C4 model
- **When** the reader opens the Architecture area of its devbook in a Devbook window
- **Then** it shows the zoom bar, a left navigation headed by a find field and the System context view

![The architecture surface open on the System context view](shot:system-context)

### Zooming in opens the containers

- **Given** the System context view shows Prompt Backlog with a Zoom in chip
- **When** the reader double-clicks Prompt Backlog
- **Then** the Containers view of Prompt Backlog opens

![The Containers view of Prompt Backlog](shot:containers)

### A selected container names its components step

- **When** the reader selects Desktop App
- **Then** step 3 of the zoom bar reads Components Desktop App and can be picked
- **And** step 4 still reads "pick a component"

![Desktop App selected, with step 3 of the bar naming it](shot:container-selected)

### Enter opens the container's components

- **Given** Desktop App has focus on the Containers view
- **When** the reader presses Enter
- **Then** the Components view of Desktop App opens

![The Components view of Desktop App](shot:components)

### Zooming out keeps the container selected

- **Given** the Components view of Desktop App is open
- **When** the reader presses Backspace with the diagram focused
- **Then** the Containers view opens with Desktop App selected

![The Containers view again, Desktop App still selected](shot:zoomed-out)

## Leave and resolve a remark on a feature card

```meta
type: scenario
related: [.devbook/domain/devbook/features.md#domain-view-by-unit, .devbook/domain/devbook/features.md#remarks-on-a-chapter]
```

A reader of `backlog`'s own devbook leaves a remark on the *Technology view* card of the
devbook context's Features page, finds it again in As written, and resolves it from the card. A
card is where a reader of the Domain view meets a chapter, so a remark left there must be the same
remark the chapter's text shows, and resolving it must quiet the card's mark. The journey writes to
the reader's remark store, so it starts from no remark on that chapter.

### The card counts the remark left on it

- **Given** the chapter *Technology view* in the devbook context's `features.md` has no remark
- **When** the reader opens the devbook context's Features page in Unit view in a Devbook window on `backlog`
- **And** leaves the remark "Still true?" on the *Technology view* card
- **Then** the card shows the remark
- **And** the card's remark mark reads 1

![The Technology view card with its remark and a mark reading 1](shot:card-remark-left)

### As written shows the remark beside the chapter's heading

- **When** the reader opens `features.md` As written
- **Then** "Still true?" shows beside the *Technology view* heading

![As written with the remark beside the Technology view heading](shot:card-remark-as-written)

### Resolving it from the card leaves the resolved ring

- **Given** the reader is back on the Features page in Unit view
- **When** the reader resolves "Still true?" on the *Technology view* card
- **Then** the card's remark mark is a hollow ring with no count

![The Technology view card whose mark is the resolved ring](shot:card-remark-resolved)
