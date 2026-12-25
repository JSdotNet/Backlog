using System.Text.Json.Nodes;

namespace Backlog.Modules.Factory.Sequencing;

/// <summary>The size of a run's committed change against its target, as git measured it.</summary>
/// <param name="Paths">Every path it touches, a renamed file by both names.</param>
/// <param name="Lines">Lines added plus lines removed.</param>
/// <param name="Head">The commit it was measured at, the only one a skip covers.</param>
public sealed record ChangeSize(IReadOnlyCollection<string> Paths, int Lines, string? Head = null);

/// <summary>
/// The change small enough to pass Personal Validation into the default branch (devbook's engine
/// contract, <b>Conditional gates</b>): <c>unlessSmall</c> beside <c>target: default-branch</c>
/// holds the most <c>files</c>, the most <c>lines</c>, and the <c>paths</c> it may touch. A change
/// nobody could measure is not small.
/// </summary>
public static class SmallChange
{
    /// <summary>The condition's key.</summary>
    public const string Key = "unlessSmall";

    /// <summary>The most files a configuration may allow.</summary>
    public const int MaxFiles = 10;

    /// <summary>The most lines a configuration may allow.</summary>
    public const int MaxLines = 100;

    /// <summary>Paths no small change may touch, whatever a configuration lists. The same
    /// list as devbook's local sequencer.</summary>
    public static IReadOnlyList<string> Never { get; } =
    [
        "**/.devbook/**", "**/.github/**", "**/.claude/**", "**/.claude-plugin/**", "**/.agents/**",
        "**/CLAUDE.md", "**/AGENTS.md", "**/AGENTS.local.md", "**/SKILL.md", "**/*.agent.md", "**/hooks.json", "**/.mcp.json",
        "**/CODEOWNERS", "**/.gitmodules", "**/.gitattributes", "LICENSE", "LICENSE.*", "infra/**", "**/*.bicep",
    ];

    /// <summary>Whether <paramref name="limits"/> is an <c>unlessSmall</c> the contract allows.</summary>
    public static bool IsWellFormed(JsonNode? limits) => Read(limits) is not null;

    /// <summary>Whether the run's change is within the condition's <c>unlessSmall</c>; false when
    /// either is missing, unreadable or outside the contract, and on a target not known to be the
    /// default branch.</summary>
    /// <param name="appliesWhen">Personal Validation's <c>appliesWhen</c>.</param>
    /// <param name="facts">The run's branches and its measured size.</param>
    public static bool Passes(JsonObject? appliesWhen, GateFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);

        var size = facts.Size;
        if (facts.DefaultBranch is null || !string.Equals(facts.TargetBranch, facts.DefaultBranch, StringComparison.Ordinal)) return false;
        if (Read(appliesWhen?[Key]) is not { } limits || size is null || size.Paths.Count == 0) return false;
        if (size.Paths.Count > limits.Files || size.Lines > limits.Lines) return false;

        return size.Paths.All(path =>
            limits.Paths.Any(glob => GateConditions.Matches(glob, path, whenUnsure: false))
            && !Never.Any(glob => GateConditions.Matches(glob.ToLowerInvariant(), path.ToLowerInvariant())));
    }

    private static (int Files, int Lines, IReadOnlyList<string> Paths)? Read(JsonNode? node)
    {
        if (node is not JsonObject limits || limits.Count != 3) return null;
        if (Within(limits["files"], MaxFiles) is not { } files || Within(limits["lines"], MaxLines) is not { } lines) return null;
        if (limits["paths"] is not JsonArray { Count: > 0 } array) return null;

        var paths = array.Select(item => item is JsonValue value && value.TryGetValue<string>(out var glob) ? glob : string.Empty).ToList();

        // A glob of wildcards alone names nothing, so every path would pass it.
        return paths.All(glob => glob.Any(char.IsAsciiLetterOrDigit)) ? (files, lines, paths) : null;
    }

    private static int? Within(JsonNode? node, int most) =>
        node is JsonValue value && value.TryGetValue<int>(out var number) && number >= 1 && number <= most ? number : null;
}
