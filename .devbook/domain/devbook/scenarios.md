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
- **When** the reader opens the devbook context's scenarios file in the Domain view
- **Then** the journey shows the published run's outcome for each part

![The journey's run panel with its summary and each part's outcome](shot:published-run)

### A screenshot names the evidence commit it came from

- **When** the reader looks at a screenshot of the published run
- **Then** the picture is drawn
- **And** its source line ends `evidence @` and the evidence branch's short commit

![A screenshot whose source line names the evidence commit](shot:evidence-commit)

### A requirement shows how far its proof reached

- **Given** the evidence branch holds a trace table in which a requirement's linked tests passed
- **When** the reader opens the devbook context's requirements
- **Then** that requirement's heading carries a proof mark reading passed

![A requirement heading with its proof mark beside the sync verdict badge](shot:proof-mark)

### A finished run's screenshots outlive its worktree

- **Given** a finished delivery run whose Verify stage names the journey's published manifest
- **And** its worktree has been removed
- **When** the reader opens the Verify stage's panel in Sessions
- **Then** its screenshots are drawn under "From evidence @<commit> on evidence/main"

![The Verify stage's panel drawing the screenshots from the evidence branch](shot:verify-stage-evidence)
