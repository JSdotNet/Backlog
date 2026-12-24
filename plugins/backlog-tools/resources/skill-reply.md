---
name: skill-reply
description: How every skill in the Backlog plugins opens and shapes its reply — the version line, where a sibling plugin's path resolves, and the report's shape.
---

# Skill reply

Every skill in `backlog-tools`, `backlog-desktop` and `backlog-herdr` points here instead of
repeating these rules. The `pr-walkthrough` and `pr-review` of `herdr-ide`, which run without this
plugin, keep their part in `plugins/herdr-ide/resources/review-reply.md` in JSdotNet/herdr-ide.

## Version line

- Open the reply with `<plugin>@<version>`: `<plugin>` is the skill's own plugin, `version` is
  read from `../../.claude-plugin/plugin.json` relative to the skill's folder (not this file's),
  never recalled.
- Read that file by its absolute path with the file-read tool, not a shell command.

## Sibling plugins

- A `backlog-tools/` or `backlog-desktop/` path in a skill is in that sibling plugin:
  `../../../<plugin>/` from the skill folder in a checkout of this repository, else the newest
  version folder under `../../../../<plugin>/` where the host installed it.
- A skill outside `backlog-tools` repeats this resolution in its pointer here, because it needs
  it to find this file.

## Report shape

- Shape the report per the `show-me` skill, when it is installed: a report that hands work
  back, asks for a decision or reports a finished change opens with its orientation card, and a
  table or picture comes before prose.
- Keep the prose to `chat-reports.md`.
- A skill's own report step names what its report holds, and its own form wins: a report it
  says to give verbatim, as a machine value, or in a set number of lines keeps that form, and a
  condition it sets for the card decides when the card appears.
