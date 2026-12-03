---
name: adr-scope
description: What a decision record may hold and where screen layout, interaction and business rules go instead; a change that contradicts only such text in an old record is no escalation.
paths:
  - ".devbook/arc42/adr/**"
  - ".devbook/design/**"
  - ".devbook/domain/**"
---

# Decision record scope

`devbook-arc42.md` § Decision records says what a record holds. This repository adds where the
rest goes, because records here have collected screen layout and product rules.

| Content | Home |
| --- | --- |
| An architecture choice — a reversal costs a migration | `.devbook/arc42/adr/<concern>.md` |
| Screen layout, a control, an interaction, what a pane shows | `.devbook/design/` or `.devbook/domain/<context>/features.md` |
| A business rule — what the product promises or forbids | `.devbook/domain/<context>/requirements.md`, or an invariants subpage when a type enforces it |

A record names the architecture choice and links the chapter that holds the layout or the rule;
it never restates it.

## Escalation

A change that contradicts only layout, interaction or a business rule written in an old record
is not a new architectural decision. It updates the design or domain chapter — `flow-spec` for
the chapter, `flow-code` for the code — and moves the stale text out of the record in the same
change. Escalate to a decision record only when the change reverses the architecture choice
itself.
