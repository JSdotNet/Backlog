---
name: notify-evidence
description: "Send the person a notification they can decide from alone — one to six frames from the run's evidence manifest, a failure first, one outcome line, and a link to the pull request's Evidence section — through the Backlog surface. Use when: a flow hands a run to Personal Validation or reports back, 'notify me with the screenshots'."
---

**Goal, fixed by devbook:** Let the person decide from the notification alone: send one to six frames, a failed frame first, else the after shot of the claim the change is about, one line saying the outcome, and a link to the pull request's Evidence section, through the Backlog surface's notify, or ask when a decision is wanted, with each frame a png, jpeg, or webp path under the git worktree root; never send a frame the run's evidence manifest does not list; and when no Backlog surface is bound, send nothing and say that it was skipped and why.

Read `.agents/skills/notify-evidence.md` and follow it. It is this repository's own procedure; where it
and the goal above disagree, the procedure is what needs fixing.
