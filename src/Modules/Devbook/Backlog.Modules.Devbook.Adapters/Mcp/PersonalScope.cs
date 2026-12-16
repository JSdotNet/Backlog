using Backlog.SharedKernel;

namespace Backlog.Modules.Devbook.Adapters.Mcp;

/// <summary>
/// The Brain as a session names it on the wire: <c>#brain</c>, in the place a
/// devbook tool otherwise takes a repository's <c>owner/name</c>
/// (<c>.devbook/domain/brain/features.md#mcp-brain-scope</c>). Matched before
/// <see cref="RepositoryScope.Resolve"/>; case and surrounding whitespace are forgiven.
/// </summary>
/// <remarks>Rule: .devbook/domain/brain/context.md#over-mcp</remarks>
internal static class PersonalScope
{
    /// <summary>The Brain's name in a tool's <c>repository</c> argument, and the
    /// <c>repository</c> every Brain answer carries.</summary>
    internal const string Value = BrainNoteAddress.Scope;

    /// <summary>Whether <paramref name="repository"/> names the Brain.</summary>
    internal static bool Is(string? repository) =>
        string.Equals(repository?.Trim(), Value, StringComparison.OrdinalIgnoreCase);

    /// <summary>A note's repository alias as a refusal puts it into words: the
    /// Brain by its wire name, else the alias itself.</summary>
    internal static string Display(string? repositoryAlias) =>
        string.IsNullOrEmpty(repositoryAlias) ? $"the Brain ({Value})" : repositoryAlias;
}
