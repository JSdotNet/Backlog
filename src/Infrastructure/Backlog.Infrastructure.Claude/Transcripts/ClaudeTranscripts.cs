namespace Backlog.Infrastructure.Claude.Transcripts;

/// <summary>
/// Which file is a Claude session's transcript, once a session filed under two
/// project folders has been collapsed back into one. The one copy of the rule the
/// session list and the activity reader both apply.
/// </summary>
public static class ClaudeTranscripts
{
    /// <summary>
    /// Every session the history holds, with the one file that speaks for it. Ordering
    /// is not decided here: a session list and an activity read want different orders.
    /// </summary>
    /// <remarks>
    /// A transcript is a file sitting <em>directly</em> in a project folder; everything under
    /// <c>projects/&lt;slug&gt;/&lt;id&gt;/</c> belongs to that session and is none, so do not
    /// recurse. A file in place that cannot be read is still a session.
    /// </remarks>
    public static IReadOnlyList<(string SessionId, FileInfo File)> Newest(string home)
    {
        var folder = new DirectoryInfo(Path.Combine(home, "projects"));

        if (!folder.Exists) return [];

        // One session, one row — even when two project folders hold a transcript for it.
        //
        // A transcript is filed under the folder the session ran in, so a session whose
        // cwd changed — resumed in a worktree it did not start in — is written under a
        // second slug while keeping its id. That is one session filed twice rather than
        // two sessions, so two rows would be wrong on its own terms; it was worse than
        // wrong on screen, for the reason the live dedupe in ClaudeSessionReader gives.
        // Found on a real profile, where one of 377 transcripts was filed under two
        // worktrees.
        //
        // The more recently written file wins, because it is the more current record of
        // the same session: it names the folder that session ended up in, and it is the
        // copy the agent went on appending to. Ties go to the path that sorts first, and
        // that tie-break is not decoration: two copies written in the same instant would
        // otherwise be separated by whichever the directory walk happened to reach first,
        // which nothing guarantees, and the row's folder and branch would change between
        // two refreshes of an unchanged profile.
        //
        // Deduped before the cap, not after, so a session filed twice costs one place in
        // the list rather than two.
        return
        [
            .. folder
                .EnumerateDirectories()
                .SelectMany(project => project.EnumerateFiles("*.jsonl", SearchOption.TopDirectoryOnly))
                .GroupBy(
                    file => Path.GetFileNameWithoutExtension(file.Name),
                    StringComparer.OrdinalIgnoreCase)
                .Select(duplicates => duplicates
                    .OrderByDescending(file => file.LastWriteTimeUtc)
                    .ThenBy(file => file.FullName, StringComparer.OrdinalIgnoreCase)
                    .First())

                // The id off the winning file rather than off the group's key: the two
                // agree on every profile anybody has, and the key is whichever spelling
                // the walk reached first under an ignore-case comparison, which is not
                // the same promise.
                .Select(file => (SessionId: Path.GetFileNameWithoutExtension(file.Name), File: file))
        ];
    }

    /// <summary>
    /// Every agent a session spawned, with the one file that speaks for it and the session
    /// it belongs to: every <c>agent-*.jsonl</c> at any depth under
    /// <c>projects/&lt;slug&gt;/&lt;id&gt;/subagents/</c>, the session read off the path.
    /// Ordering is not decided here, as with <see cref="Newest"/>.
    /// </summary>
    /// <remarks>
    /// Recursive, since a Workflow's subagent sits under <c>subagents/workflows/wf_&lt;runId&gt;/</c>;
    /// by name, so <c>journal.jsonl</c> and <c>.meta.json</c> sidecars are not agents.
    /// </remarks>
    public static IReadOnlyList<(string SessionId, string AgentId, FileInfo File)> Spawned(string home)
    {
        var folder = new DirectoryInfo(Path.Combine(home, "projects"));

        if (!folder.Exists) return [];

        var found = new List<(string SessionId, string AgentId, FileInfo File)>();

        foreach (var project in folder.EnumerateDirectories())
        {
            foreach (var session in project.EnumerateDirectories())
            {
                var subagents = new DirectoryInfo(Path.Combine(session.FullName, "subagents"));

                // Most sessions spawn nothing at all, and an absent folder is that rather
                // than a failure: it is the ordinary case and costs nothing to say so.
                if (!subagents.Exists) continue;

                try
                {
                    found.AddRange(subagents
                        .EnumerateFiles("agent-*.jsonl", SearchOption.AllDirectories)
                        .Select(file => (
                            SessionId: session.Name,
                            AgentId: file.Name["agent-".Length..^".jsonl".Length],
                            File: file)));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException)
                {
                    // This session's agents, and no more. Letting it out would name Claude
                    // unreadable over one folder and take every other session's agents with
                    // it — the disproportion the per-file guard in the activity reader is
                    // already there to avoid.
                    continue;
                }
            }
        }

        // The dedupe ten lines above, applied to the folder beside the transcripts. Zero
        // duplicates measured today, but the mechanism that files a parent transcript
        // twice — a session resumed in a worktree it did not start in — has no reason to
        // spare what that session spawned, and two records for one agent would double it
        // in a figure whose whole point is how many there were at once.
        return
        [
            .. found
                .GroupBy(entry => entry.AgentId, StringComparer.OrdinalIgnoreCase)
                .Select(duplicates => duplicates
                    .OrderByDescending(entry => entry.File.LastWriteTimeUtc)
                    .ThenBy(entry => entry.File.FullName, StringComparer.OrdinalIgnoreCase)
                    .First())
        ];
    }
}
