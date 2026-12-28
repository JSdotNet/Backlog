---
name: notify-evidence
description: "Send the person a notification they can decide from alone — one to six frames from the run's evidence manifest, a failure first, one outcome line, and a link to the pull request's Evidence section — through the Backlog surface. Use when: a flow hands a run to Personal Validation or reports back, 'notify me with the screenshots'."
goal: "Let the person decide from the notification alone: send one to six frames, a failed frame first, else the after shot of the claim the change is about, one line saying the outcome, and a link to the pull request's Evidence section, through the Backlog surface's notify, or ask when a decision is wanted, with each frame a png, jpeg, or webp path under the git worktree root; never send a frame the run's evidence manifest does not list; and when no Backlog surface is bound, send nothing and say that it was skipped and why."
---

# Notify Evidence

Pick the frames and send them. **Edit this file** — the wording and the choice among frames are
yours; what comes back is fixed by the wrapper's goal.

## Bound?

Find the Backlog server's `notify` and `ask` tools in the live tool list, by name, never by a
fixed prefix. None: send nothing, and return `skipped: no Backlog surface bound`.

## Pick

From the run's manifest — the one `publish-evidence` wrote, else the local one under
`.evidence/publish/<short-sha>/` — take `screenshot` items and the PNGs a `journey` item's
`run.json` lists:

1. Every `failed` frame first.
2. Then the `role: after` frame of the claim the change is about; with no failure, at least that.
3. Fill to six, at most, with the `after` frames that have no claim — each shows a criterion no
   chapter states, which only the person can accept — then the other touched claims' `after` frames.

Keep a frame only when its file is still under the worktree root and ends `.png`, `.jpg`,
`.jpeg`, or `.webp`; Backlog refuses the whole call for one bad path. No frame left: send the
text alone and say no frame was listed.

## Send

- **Title:** `<repository> · <change> · <what the person must do>`.
- **Summary:** one outcome line — `<n> passed, <n> failed · depth <depth>`.
- **Body:** the link to the pull request's `#evidence` section; without a pull request yet, the
  manifest path.
- **Images:** the frames' full paths, in the order above.
- `ask` with the gate's choices when the caller is a gate, else `notify`, with `severity`
  `warning` when a frame failed.

## Return

`sent` with the notification id and the frames sent, or `skipped` and why.
