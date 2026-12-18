namespace Backlog.SharedKernel;

/// <summary>
/// The Brain as a member of the header's repository scope: the scope of everything
/// filed against no repository, carried in the ordered alias list as the reserved
/// <see cref="Value"/> (local ADR 0027 §5). The helpers here are what every reader of a
/// scope list needs to know about that value.
/// </summary>
public static class BrainScope
{
    /// <summary>The reserved scope member meaning Brain: the empty string.</summary>
    public const string Value = "";

    /// <summary>What the Brain is called wherever a scope is put into words.</summary>
    public const string Name = "Brain";

    /// <summary>Whether <paramref name="member"/> is the Brain. Null is not: only the
    /// exact reserved value is.</summary>
    public static bool Is(string? member) => member is { Length: 0 };

    /// <summary>Whether the scope holds the Brain.</summary>
    public static bool In(IEnumerable<string?> scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return scope.Any(Is);
    }

    /// <summary>The scope's repositories, the Brain left out, in their order.</summary>
    public static IReadOnlyList<string> Repositories(IEnumerable<string?> scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return [.. scope.Where(member => !string.IsNullOrEmpty(member)).Select(member => member!)];
    }

    /// <summary>A scope member as a reader sees it: <see cref="Name"/> for the Brain,
    /// else the alias itself.</summary>
    public static string Display(string member) => Is(member) ? Name : member;

    /// <summary>The scope as prose, in its order, comma-separated, the Brain by name.
    /// Empty for an empty scope, so a caller writes its own "every repository".</summary>
    public static string Label(IEnumerable<string> scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return string.Join(", ", scope.Select(Display));
    }
}
