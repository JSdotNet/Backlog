---
name: cards
description: How dispatch-sessions cards a session request or mend start on a turn the person did not type, and settles the card once a click starts it.
---

# Cards

Read at step 7 or 8 on a turn the person did not type: a `/loop` line, a Monitor event, a wake-up
or a `<side-sessions-event>`. Claude Desktop refuses `initiation: user_asked` there, and a claim's
lease is 2 minutes while a card waits for a click.

- Claim nothing. Per request with no card, at most three a turn: the same `start_session` as step 7
  with `initiation: own_initiative`; add `{ requestId, proposalId, title }` to a scratch card file
  kept across turns; say once that a click starts it. A mend start is carded the same way, once per
  pull request.
- On a turn the person typed: claim, then start a carded request by its `proposal_id` alone. A
  start refused for the turn → `released`, then card it.
- Step 5 settles each card once its session exists or its request left the queue.
