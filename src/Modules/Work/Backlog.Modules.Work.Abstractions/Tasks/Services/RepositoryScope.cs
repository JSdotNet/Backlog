using Backlog.SharedKernel;
using Backlog.SharedKernel.Results;

namespace Backlog.Modules.Work.Abstractions.Tasks.Services;

/// <summary>
/// An <c>owner/name</c> a session sent, as a repository this product knows.
/// <para>
/// Local ADR 0012 §4: every tool whose answer depends on a repository takes the
/// argument in <c>owner/name</c> form, read from the git remote by the calling
/// skill, and the server maps it through
/// <see cref="IRepositoryDirectory.Resolve"/> — which already matches a name
/// containing a <c>/</c> against <see cref="TasksRepositoryRef.Id"/> without
/// regard to case. There is no second matching rule here, on purpose: a tool that
/// normalized the name itself would be a second opinion about what a repository
/// is called.
/// </para>
/// <para>
/// <see cref="IRepositoryDirectory.Register"/> is never called from here: "a session
/// mentioning a repository is not a plan introducing one". A name the directory does
/// not know is an ordinary answer that says so. A tool that creates an entry against
/// <c>JSdotNet/Backlog</c> cannot bring <c>JSdotNet/Backlog</c> into existence — the
/// create is refused instead, before anything is written, which is why every tool
/// resolves before it reads or saves.
/// </para>
/// <para>
/// Beside <see cref="IRepositoryDirectory"/> rather than in one context's MCP tool group
/// because every group that takes a repository argument asks it — Work, Goals, Devbook,
/// Sessions and Notifications each ship their tools from their own adapters project
/// (local ADR 0074 §2), and none of them may reference another's.
/// </para>
/// </summary>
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
