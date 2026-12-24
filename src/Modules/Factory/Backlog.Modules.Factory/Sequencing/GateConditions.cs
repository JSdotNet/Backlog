using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Backlog.Modules.Factory.Sequencing;

/// <summary>
/// Whether a gate applies to a run (devbook's engine contract, <b>Conditional gates</b>): a
/// configuration's <c>appliesWhen</c> holds <c>target</c> — <c>default-branch</c>, or patterns
/// such as <c>main, release/*</c> — and <c>paths</c>, globs such as <c>src/payments/**</c>. A
/// gate applies unless a known fact fails a condition: an unknown target or an unknown change set
/// makes it apply, so missing knowledge can only hold a run back.
/// </summary>
public static class GateConditions
{
    /// <summary>The target value that means the repository's default branch.</summary>
    public const string DefaultBranch = "default-branch";

    /// <summary>
    /// Whether the gate applies, and — when it does not — the condition it failed and why.
    /// </summary>
    /// <param name="appliesWhen">The gate's <c>appliesWhen</c>, or null for a gate without one.</param>
    /// <param name="targetBranch">The run's pinned target branch, or null when unknown.</param>
    /// <param name="defaultBranch">The repository's default branch, or null when unknown.</param>
    /// <param name="changedPaths">The paths the change touched, old names and new, or null when
    /// unknown.</param>
    public static (bool Applies, string? Condition, string? Reason) Evaluate(
        JsonObject? appliesWhen,
        string? targetBranch,
        string? defaultBranch,
        IReadOnlyCollection<string>? changedPaths)
    {
        if (appliesWhen is null) return (true, null, null);

        if (appliesWhen["target"] is JsonValue targetValue
            && targetValue.TryGetValue<string>(out var target)
            && !string.IsNullOrWhiteSpace(target)
            && SequencerRunRules.AnUnknownFactHoldsTheGate.Check(targetBranch))
        {
            var condition = $"target: {target}";

            if (string.Equals(target.Trim(), DefaultBranch, StringComparison.Ordinal))
            {
                if (SequencerRunRules.AnUnknownFactHoldsTheGate.Check(defaultBranch) && !string.Equals(targetBranch, defaultBranch, StringComparison.Ordinal))
                {
                    return (false, condition, $"The run targets '{targetBranch}', not the default branch '{defaultBranch}'.");
                }
            }
            else
            {
                var patterns = target.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                if (patterns.Length > 0 && !patterns.Any(pattern => Matches(pattern, targetBranch ?? string.Empty)))
                {
                    return (false, condition, $"The run targets '{targetBranch}', which matches none of '{target}'.");
                }
            }
        }

        if (appliesWhen["paths"] is JsonArray paths && SequencerRunRules.AnUnknownFactHoldsTheGate.Check(changedPaths))
        {
            var globs = paths
                .OfType<JsonValue>()
                .Select(value => value.TryGetValue<string>(out var glob) ? glob : null)
                .Where(glob => !string.IsNullOrWhiteSpace(glob))
                .Select(glob => glob!.Trim())
                .ToList();

            if (globs.Count > 0 && !(changedPaths ?? []).Any(path => globs.Any(glob => Matches(glob, path))))
            {
                return (false, $"paths: {string.Join(", ", globs)}", "The change touches none of these paths.");
            }
        }

        return (true, null, null);
    }

    /// <summary>
    /// Whether <paramref name="value"/> — a branch name or a repository-relative path — matches
    /// <paramref name="glob"/>: <c>**</c> spans folders, <c>*</c> and <c>?</c> stay inside one, and
    /// everything else is literal. Case-sensitive, as git is. A leading <c>/</c> on either side is
    /// ignored, and a backslash in the value reads as a folder separator.
    /// </summary>
    /// <param name="glob">The pattern.</param>
    /// <param name="value">The branch name or path.</param>
    /// <param name="whenUnsure">The answer for a value too costly to match: true holds a gate or
    /// protects a path; a glob that exempts a path passes false.</param>
    public static bool Matches(string glob, string value, bool whenUnsure = true)
    {
        ArgumentNullException.ThrowIfNull(glob);
        ArgumentNullException.ThrowIfNull(value);

        var path = value.Replace('\\', '/').TrimStart('/');

        try
        {
            return Patterns.GetOrAdd(glob.Trim().TrimStart('/'), Pattern).IsMatch(path);
        }
        catch (RegexMatchTimeoutException)
        {
            return whenUnsure;
        }
    }

    /// <summary>Each glob's pattern, built once: a gate and the protected paths are matched
    /// against every changed path on every look.</summary>
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Regex> Patterns = new(StringComparer.Ordinal);

    private static Regex Pattern(string glob)
    {
        var pattern = new StringBuilder("^");

        for (var i = 0; i < glob.Length; i++)
        {
            var c = glob[i];

            if (c == '*' && i + 1 < glob.Length && glob[i + 1] == '*')
            {
                // "**/" matches no folder or any number of them; a bare "**" anything at all.
                if (i + 2 < glob.Length && glob[i + 2] == '/')
                {
                    pattern.Append("(?:.*/)?");
                    i += 2;
                }
                else
                {
                    pattern.Append(".*");
                    i++;
                }
            }
            else if (c == '*')
            {
                pattern.Append("[^/]*");
            }
            else if (c == '?')
            {
                pattern.Append("[^/]");
            }
            else
            {
                pattern.Append(Regex.Escape(c.ToString()));
            }
        }

        pattern.Append('$');
        return new Regex(pattern.ToString(), RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
    }
}
