using Backlog.SharedKernel;

namespace Backlog.Desktop.UI.Devbook;

/// <summary>
/// The query keys the Devbook surface accepts (local ADR 0098 §9), and how a
/// repository alias or the Brain is written into one.
/// </summary>
public static class DevbookSurfaceQuery
{
    /// <summary>The Devbook's id in the surface catalog.</summary>
    public const string SurfaceId = "devbook";

    /// <summary>The page or chapter to open, as authored: <c>path</c> or
    /// <c>path#anchor</c>.</summary>
    public const string Chapter = "chapter";

    /// <summary>The tab with no folder to open on: one another context supplies, by its
    /// <see cref="DevbookSuppliedTab.Id"/>, or the Quality tab, <c>quality</c>. One nothing supplies for what the surface reads
    /// is ignored, and so is one asked together with a <see cref="Chapter"/>.</summary>
    public const string Tab = "tab";

    /// <summary>What the surface reads: a repository alias, or <see cref="Brain"/>.
    /// Without it, nothing: a window asks for a repository first (local ADR 0098 §9).</summary>
    public const string Scope = "scope";

    /// <summary>Which press asked for <see cref="Chapter"/> or <see cref="Tab"/>: a new value is a new
    /// press, so the same one asked twice opens it again, and a value already
    /// followed in this window is not followed again by the next mounted surface.</summary>
    public const string Request = "request";

    /// <summary>The <see cref="Scope"/> value that names the Brain.</summary>
    public const string Brain = "brain";

    /// <summary>Every key, in the order the surface registers them.</summary>
    public static IReadOnlyList<string> Keys { get; } = [Chapter, Tab, Scope, Request];

    /// <summary>The <see cref="Scope"/> value for a repository alias, or for the
    /// Brain when <paramref name="alias"/> is <see cref="BrainScope.Value"/>.</summary>
    public static string ScopeFor(string alias) => BrainScope.Is(alias) ? Brain : alias;

    /// <summary>The repository alias a <see cref="Scope"/> value names —
    /// <see cref="BrainScope.Value"/> for <see cref="Brain"/>.</summary>
    public static string AliasFor(string scope) =>
        string.Equals(scope, Brain, StringComparison.Ordinal) ? BrainScope.Value : scope;
}
