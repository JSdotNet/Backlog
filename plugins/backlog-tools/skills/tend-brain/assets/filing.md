# Filing shapes

How `tend-brain` decides an inbox-area note's lens and home, and the shape of what it files (local ADR 0092 §3 and §14). The Brain's
own rules name the homes, templates and fields; this file only says how they are applied.

## Life

`life` is the input's own `life:` field, else a folder named `work` or `personal`, in any case, anywhere in its path — the
field wins over the folder. Neither → no `life`: never inferred from the words.

## Suggested home

The rules name one home for the input → file it. They leave the person a choice — two folders fit, or the home they point at
does not exist yet → write `suggested: <home folder>` (for example `areas/work/customers/amsterdam/meetings/`) into the
input's `meta` block, adding a block above its words when it has none, and file nothing: the person, or the app's **File**
(ADR 0092 §14), files it. A later tick leaves a note that already carries `suggested:` as it is. Neither a home nor a choice
the rules give → the note waits, undecided.

## Properties

Every copy keeps its properties in one fenced `meta` block at its top: the rules' metadata, `life` when set, and `source:`.
YAML `---` front matter in the input is converted into that block, never carried over; the input keeps its own.

## Meeting note

A `meeting-note` copy follows `_templates/meeting-note`, else these sections in order: `## Summary`, `## Decisions`,
`## Open questions`, `## Actions`, then a closing `## Raw notes` holding the input's words whole and unchanged. Only the
first four are written by the skill, from those words alone; an empty one says *None*.

## Book highlight

A highlight whose `book:` names a book note (`type: book`) gets no copy: its words, quoted verbatim, with its page when given
and a relative link to the input, are appended under that note's body. No book note of that title → it waits, reported.

## Video summary

An app inbox item of kind `youtube` gets a summary from its captions, when the `watch:watch` skill is installed. Only this
section says how that skill is run here: skip its setup questions, and change none of its settings.

1. **Address.** Take the 11-character video id from the source URL and use `https://www.youtube.com/watch?v=<id>` alone, quoted. No
   such id → no summary.
2. **Language.** List the video's own language and its tracks, the uploaded subtitles and the `-orig` captions:

   ```bash
   yt-dlp --no-playlist --skip-download --no-quiet --print "language %(language)s" --list-subs -- "<url>" |
     awk '/Available subtitles/{s=1} s||/^language/||/-orig/{print substr($0,1,40)}'
   ```

   `language` is the video's language; when it is `NA`, the language of the only `-orig` track is, and with none or several it is
   not known. Take the first track that exists: uploaded subtitles in exactly that `language`, then in it with the region left out
   (`en-US` → `en`) or another, then automatic `<language>-orig`, then `<language without region>-orig`. Never a translated track,
   one of another language, or watch's own `auto`.
3. **Transcript.** Run watch's `scripts/watch.py` with that track, into a new folder under the system's temporary folder:
   `"<url>" --engine local --no-whisper --detail transcript --sub-lang <track> --out-dir <folder>`, the report redirected to a file
   there. All these options, always: without them a video or its audio may go to an outside service. Read the whole report, in parts
   when it is long; automatic captions repeat each line about three times. Its transcript line must name the track's language and
   the text must be in it. Delete the folder afterwards.
4. **Summary.** Below the person's words, in the language the rules set for notes, else the video's:

   ```markdown
   ## Summary by Claude

   *Written by Claude from the video's <automatic | uploaded> captions (<track>) on <ISO date>; not checked against the video.*

   <what the video is about and concludes, in one or two sentences>

   - [mm:ss](https://www.youtube.com/watch?v=<id>&t=<seconds>s) <one point>
   ```

   Three to eight points, each at the time its transcript line carries, in Claude's own words and from the transcript alone. Never
   paste the transcript or a run of its lines. A copy made from the file later keeps this section under its heading, apart from
   the person's words.

What stops a summary decides what happens to the item; a summary is never guessed from the title:

| Reason | Item |
| --- | --- |
| `watch:watch` or `yt-dlp` missing, no id, no known language, no track in it, a transcript that is empty or in another language, a video that is private or gone | Filed without a summary, the reason reported |
| Rate limited (HTTP 429) or no network | Waits in the app inbox, reported, and so does every video not yet tried this tick |
| Anything else: YouTube asks to sign in, HTTP 403, watch fails or hangs | Filed without a summary, the reason reported |
