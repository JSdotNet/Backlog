# Conventions

How this Brain is laid out. Backlog reads this file to know the areas the Brain
has, the folders it leaves out, the lens folders and the collections; you can
change everything in it.

## Areas

Each area is one top folder of the Brain, and Backlog shows each area as a tab,
in the order of the rows below. Rename, reorder, add or remove rows to suit how
you work; the folder is the name on disk and the area is the name on the tab.
With no rows at all, Backlog falls back to the PARA set the table starts as.
Any other top folder that holds a note gets a tab too, after these, named after
its folder.

| Area | Folder | Holds |
|---|---|---|
| Inbox | `_inbox` | Notes not yet filed; where a capture lands. |
| Projects | `projects` | Active work with a goal and a deadline. |
| Areas | `areas` | Ongoing responsibilities without a deadline. |
| Resources | `resources` | Reference material and collected knowledge. |
| Someday | `someday` | Possibilities not committed to. |
| Archive | `archive` | Inactive notes kept for future search. |

## Lens

A note is work or personal: its `life` field says which, or else a folder
named `work` or `personal` anywhere in its path. A top folder listed here is a
lens folder: it gets no tab of its own. Each of its folders named like an
area's folder shows in that area's tab, and the rest of it under Areas, in a
group named after the lens folder. Nothing is moved.

| Folder | Life |
|---|---|

<!-- One row per lens folder. For example, the rows `| Work | work |` and
     `| Personal | personal |` make your top Work and Personal folders lenses. -->

## Collections

A collection is a tab after the areas that lists every note of one `type`,
wherever it is filed. A dated collection lists newest first. A top folder named
after a collection is that collection's, not an area.

| Collection | Type | Dated |
|---|---|---|
| Journal | `journal` | yes |
| People | `person` | no |
| Meetings | `meeting-note` | yes |
| Books | `book` | no |
| Events | `conference-session` | yes |

## Ignore

The folders listed here never get a tab, even when they hold notes. Add one per
line; Show hidden in the Brain's menu still shows them when you want to look.

- `_templates`
- `archive/processed`

## Notes

A note is a Markdown file in an area's folder, with a fenced `meta` block under
its title, as a devbook chapter has. Backlog reads a note's fields from that
block only, never from `---` front matter. The Brain's own fields:

| Field | Holds |
|---|---|
| `type` | What the note is: `meeting-note`, `person`, `book`, `journal` and so on. A collection lists by it. |
| `life` | `work` or `personal`. It follows the folder; write it to override that. |
| `para` | The note's area. It follows the folder; write it only to override that. |
| `repos` | The repositories a project note concerns. Project notes only. |
| `tasks` | The tasks the note links to. |

`_templates` holds a starting note for a meeting, a book and a journal day.

A note may link into a repository's devbook with
`repo:<alias>/<devbook path>#<slug>`. A repository's devbook never links back
into a Brain.
