---
name: run-plan-item-close
description: The connector calls run-plan-item makes once the work is done — answering the notes on chapters it rewrote and updating the entry and its run.
---

# Closing an item through the connector

## Notes

- List the notes on each chapter this item rewrote — `devbook_list_notes` per chapter address,
  `list_annotations` per `chapterPath` — since one may carry a remark the change now answers.
- When `list_annotations` answers `archived: true`, the repository's devbook is read-only: skip
  this.
- Answer each open note by steps 3–5 of `../../handle-remarks/SKILL.md` and its table, answering
  first and resolving second. Answer in the store only: devbook contract 38 retired the
  `annotation` fence and the checker rejects one.
- Name the notes answered; never push. `handle-remarks` is the skill to invoke when
  notes are the whole job.

## Entry

The flow's Work Item Update phase speaks to the entry, with these calls once each after the pull
request opens:

- `link_change` with the pull request number, so the task links to it. It is not idempotent: call
  it once.
- `comment` with the pull request link, the Personal Validation decision, the check or QA result,
  anything the item asked for that changed on the way, and every sub-item that landed but still
  reads open — the person ticks those by hand.

The entry stays In progress while its pull request is open. When the person merges it while this
session is open, or `gh pr view` reports it merged into the default branch or its plan's
integration branch, `transition` it to Done; a later merge is caught by a re-paste or by
`../../close-merged/SKILL.md`.

The run itself — `record_prompt` with the pasted entry, `set_run_context` with the approval, the
pull request URL in the Create Pull Request stage's `links` — follows the flow's surface contract.
