using Backlog.SharedKernel;

namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>
/// An <c>owner/name</c> a session sent, as a repository this product knows, mapped only
/// through <see cref="IRepositoryDirectory.Resolve"/> and never registered: a name the
/// directory does not know is an ordinary answer that says so (local ADR 0093 §4).
/// </summary>
/// <remarks>No matching rule of its own, so no tool second-guesses what a repository is
/// called; beside <see cref="IRepositoryDirectory"/> because every context's MCP tool
/// group asks it and none may reference another's (local ADR 0085 §8).</remarks>
public static class RepositoryScope
{
    /// <summary>The code every unknown-repository answer carries.</summary>
    public const string NotFoundCode = "repository.not_found";

    /// <summary>The code an answer to a call with no repository carries.</summary>
    public const string RequiredCode = "repository.required";

    /// <summary>What a call with no repository is told.</summary>
    public const string RequiredMessage =
        "A repository is required, in owner/name form — the git remote of the checkout you are working in.";

    /// <summary>What a call with no repository is told by a tool that also takes
    /// the Brain, so the refusal names both things the argument can be.</summary>
    public const string RequiredOrBrainMessage =
        "A repository is required, in owner/name form — the git remote of the checkout you are working in — or "
        + BrainNoteAddress.Scope + " for the Brain.";

    /// <summary>The repository, or the error naming what was asked for. Never a
    /// registration. <paramref name="acceptsBrain"/> is set by a tool that takes
    /// <see cref="BrainNoteAddress.Scope"/> too — matched before this is asked — so
    /// that its refusal of a blank argument says so.</summary>
    public static Result<TasksRepositoryRef> Resolve(IRepositoryDirectory directory, string? repository, bool acceptsBrain = false)
    {
        ArgumentNullException.ThrowIfNull(directory);

        var name = repository?.Trim();

        if (string.IsNullOrEmpty(name))
        {
            return Error.Validation(RequiredCode, acceptsBrain ? RequiredOrBrainMessage : RequiredMessage);
        }

        return directory.Resolve(name) is { } resolved
            ? resolved
            : Error.NotFound(NotFoundCode, $"No repository is registered as '{name}'.");
    }
}
