using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

using Backlog.SharedKernel.Storage;

namespace Backlog.Channel.Mcp;

/// <summary>
/// The question relay's five hooks in a Claude folder's <c>settings.json</c>, the half of
/// <see cref="BacklogClaudeRegistration"/> that travels with the user-scope <c>backlog</c> server
/// and nowhere else (local ADR 0094 §10).
/// </summary>
/// <remarks>The file is the person's whole Claude configuration, so this edits the document it read
/// and puts back only the entries whose command runs an <c>ask-backlog.mjs</c> in the entry's mode,
/// wherever it lives. The build that installs last rewrites them all to its own script.</remarks>
public static partial class ClaudeQuestionHooks
{
    /// <summary>Where the hooks live in <c>settings.json</c>.</summary>
    public const string HooksPropertyName = "hooks";

    /// <summary>The script's file name, which marks an entry as ours whatever folder it is in.</summary>
    public const string ScriptFileName = "ask-backlog.mjs";

    /// <summary>One hook: the event, its matcher (or none), the script's mode and the
    /// timeout in seconds.</summary>
    public sealed record Entry(string Event, string? Matcher, string Mode, int Timeout)
    {
        /// <summary>
        /// The command line the hook runs: node on <paramref name="scriptPath"/> — the
        /// installing build's own script, an absolute path — in forward slashes inside double
        /// quotes, with nothing for a shell to expand. Claude Code runs hook commands through
        /// whichever shell the machine gives it (Git Bash, PowerShell, cmd); a variable such as
        /// <c>$LOCALAPPDATA</c> expands in only one of them, while a quoted forward-slash path
        /// reaches node unchanged under all three.
        /// </summary>
        public string Command(string scriptPath) => $"node \"{Spelled(scriptPath)}\" {Mode}";
    }

    /// <summary>The five hooks. Every mode returns at once: <c>pre</c> registers the question and
    /// lets the dialog open, never holding it for an answer from Backlog (local ADR 0094 §8),
    /// so an earlier install's 8-hour timeout is corrected to 10 seconds.</summary>
    public static IReadOnlyList<Entry> Entries { get; } =
    [
        new("PreToolUse", "AskUserQuestion", "pre", 10),
        new("PostToolUse", "AskUserQuestion", "post", 10),
        new("Stop", null, "stop", 10),
        new("UserPromptSubmit", null, "prompt", 10),
        new("SessionEnd", null, "end", 10)
    ];

    /// <summary>
    /// Adds each of the five hooks the document does not already carry, points one it
    /// carries at <paramref name="scriptPath"/> — an earlier install's <c>$LOCALAPPDATA</c>
    /// form, or another build's script — and corrects its timeout. A second one of ours for
    /// the same event is taken out, so one Backlog answers each question. Answers whether
    /// anything changed, so a rerun writes nothing.
    /// </summary>
    /// <param name="root">The <c>settings.json</c> document.</param>
    /// <param name="scriptPath">The absolute path of the installing build's script.</param>
    public static bool Merge(JsonObject root, string scriptPath)
    {
        ArgumentNullException.ThrowIfNull(root);
        RequireAbsolute(scriptPath);

        if (root[HooksPropertyName] is not JsonObject hooks)
        {
            if (root[HooksPropertyName] is not null)
            {
                throw new InvalidOperationException($"'{HooksPropertyName}' is not an object, so the question hooks cannot be added to it.");
            }

            hooks = [];
            root[HooksPropertyName] = hooks;
        }

        var changed = false;
        foreach (var entry in Entries)
        {
            if (hooks[entry.Event] is not JsonArray groups)
            {
                if (hooks[entry.Event] is not null)
                {
                    throw new InvalidOperationException($"'{HooksPropertyName}.{entry.Event}' is not an array, so the question hook cannot be added to it.");
                }

                groups = [];
                hooks[entry.Event] = groups;
            }

            var command = entry.Command(scriptPath);

            if (FindOurs(groups, entry) is { } existing)
            {
                if (existing["command"] is not JsonValue current || !current.TryGetValue<string>(out var text) || !string.Equals(text, command, StringComparison.Ordinal))
                {
                    existing["command"] = command;
                    changed = true;
                }

                if (existing["timeout"] is not JsonValue timeout || !timeout.TryGetValue<int>(out var seconds) || seconds != entry.Timeout)
                {
                    existing["timeout"] = entry.Timeout;
                    changed = true;
                }

                changed |= RemoveOurs(groups, entry, keep: existing);
                continue;
            }

            var group = new JsonObject();
            if (entry.Matcher is { } matcher)
            {
                group["matcher"] = matcher;
            }

            group["hooks"] = new JsonArray(new JsonObject
            {
                ["type"] = "command",
                ["command"] = command,
                ["timeout"] = entry.Timeout
            });
            groups.Add(group);
            changed = true;
        }

        return changed;
    }

    /// <summary>
    /// Takes the five hooks out of the document, whichever script they name — the old
    /// <c>$LOCALAPPDATA</c> form and any absolute path alike. A matcher group left with no
    /// hook goes with them, as does an event left with no group and a <c>hooks</c> object
    /// left with no event — each of those was only there to hold ours. Everything else stays.
    /// Answers whether anything changed.
    /// </summary>
    public static bool Remove(JsonObject root)
    {
        ArgumentNullException.ThrowIfNull(root);

        if (root[HooksPropertyName] is not JsonObject hooks)
        {
            return false;
        }

        var changed = false;
        foreach (var entry in Entries)
        {
            if (hooks[entry.Event] is not JsonArray groups)
            {
                continue;
            }

            var removedHere = RemoveOurs(groups, entry, keep: null);

            if (removedHere && groups.Count == 0)
            {
                hooks.Remove(entry.Event);
            }

            changed |= removedHere;
        }

        if (changed && hooks.Count == 0)
        {
            root.Remove(HooksPropertyName);
        }

        return changed;
    }

    /// <summary>
    /// Installs or removes the hooks in the <c>settings.json</c> at <paramref name="path"/>,
    /// and answers what happened in a sentence. A file that does not parse is refused rather
    /// than replaced; an absent file is an empty one, and removing from it writes nothing.
    /// </summary>
    /// <param name="path">A Claude folder's <c>settings.json</c>.</param>
    /// <param name="install">Whether to install the hooks, or remove them.</param>
    /// <param name="scriptPath">The absolute path of the installing build's own script, which every installed command names.</param>
    /// <param name="ct">Cancels the read and the write.</param>
    public static async Task<ClaudeFileEdit> ApplyAsync(string path, bool install, string scriptPath, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        RequireAbsolute(scriptPath);

        var changed = false;
        string? problem;
        try
        {
            problem = await LinkedJsonFile.EditAsync(
                path,
                root => changed = install ? Merge(root, scriptPath) : Remove(root),
                createWhenAbsent: install,
                ct).ConfigureAwait(false);
        }
        catch (InvalidOperationException ex)
        {
            return ClaudeFileEdit.Failed($"question hooks: {ex.Message} {path} was left as it is.");
        }

        if (problem is not null) return ClaudeFileEdit.Failed($"question hooks: {problem}");

        if (!changed)
        {
            return ClaudeFileEdit.Ok(install ? "question hooks were already installed." : "question hooks were already absent.");
        }

        return ClaudeFileEdit.Ok(install
            ? $"question hooks were installed in {path}."
            : $"question hooks were removed from {path}.");
    }

    /// <summary>The script path as the command spells it: forward slashes, which every shell
    /// and node read alike.</summary>
    private static string Spelled(string scriptPath)
    {
        RequireAbsolute(scriptPath);

        return scriptPath.Replace('\\', '/');
    }

    private static void RequireAbsolute(string scriptPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scriptPath);

        // Resolved once, at install time, and never left for the hook's shell to resolve
        // against whatever folder the session runs in. Fully qualified, not merely rooted:
        // "C:hooks" and "\hooks" are rooted yet still resolve against the shell's drive or folder.
        if (!Path.IsPathFullyQualified(scriptPath))
        {
            throw new ArgumentException($"The question hook script path must be fully qualified; '{scriptPath}' is not.", nameof(scriptPath));
        }
    }

    private static JsonObject? FindOurs(JsonArray groups, Entry entry)
    {
        foreach (var group in groups)
        {
            if (group?["hooks"] is not JsonArray handlers)
            {
                continue;
            }

            foreach (var handler in handlers)
            {
                if (IsOurs(handler, entry))
                {
                    return (JsonObject)handler!;
                }
            }
        }

        return null;
    }

    /// <summary>Takes every one of ours for <paramref name="entry"/> out of
    /// <paramref name="groups"/> but <paramref name="keep"/>, and a group it leaves empty with
    /// it. Answers whether anything was taken out.</summary>
    private static bool RemoveOurs(JsonArray groups, Entry entry, JsonObject? keep)
    {
        var removed = false;
        for (var g = groups.Count - 1; g >= 0; g--)
        {
            if (groups[g] is not JsonObject group || group["hooks"] is not JsonArray handlers)
            {
                continue;
            }

            var removedHere = false;
            for (var h = handlers.Count - 1; h >= 0; h--)
            {
                if (!ReferenceEquals(handlers[h], keep) && IsOurs(handlers[h], entry))
                {
                    handlers.RemoveAt(h);
                    removedHere = true;
                }
            }

            removed |= removedHere;

            if (removedHere && handlers.Count == 0)
            {
                groups.RemoveAt(g);
            }
        }

        return removed;
    }

    /// <summary>Whether a handler runs an <c>ask-backlog.mjs</c> script — in any folder,
    /// quoted or not, a <c>$LOCALAPPDATA</c> form included — in the entry's mode.</summary>
    private static bool IsOurs(JsonNode? handler, Entry entry) =>
        handler is JsonObject candidate
        && candidate["command"] is JsonValue command
        && command.TryGetValue<string>(out var text)
        && OurCommand().Match(text) is { Success: true } match
        && string.Equals(match.Groups["mode"].Value, entry.Mode, StringComparison.Ordinal);

    [GeneratedRegex("""^\s*node\s+"?(?:[^"]*[/\\])?ask-backlog\.mjs"?\s+(?<mode>[A-Za-z]+)\s*$""", RegexOptions.CultureInvariant)]
    private static partial Regex OurCommand();
}

/// <summary>What one edit of a Claude file did, in a sentence the page shows.</summary>
/// <param name="Succeeded">Whether the file now says what was asked.</param>
/// <param name="Message">What happened, or why the file was left as it was.</param>
public sealed record ClaudeFileEdit(bool Succeeded, string Message)
{
    /// <summary>The file says what was asked.</summary>
    public static ClaudeFileEdit Ok(string message) => new(true, message);

    /// <summary>The file was left as it was, for the reason given.</summary>
    public static ClaudeFileEdit Failed(string message) => new(false, message);
}
