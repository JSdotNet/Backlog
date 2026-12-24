using Aspire.Hosting.ApplicationModel;

namespace Backlog.Aspire.AppHost;

/// <summary>
/// Labels the containers this AppHost starts with the worktree that owns them.
///
/// <para>The herdr orchestrator starts each session in a worktree of its own and hands it that
/// worktree's path as <c>BACKLOG_WORKTREE</c> (local ADR 0094 §15). Once the session's pull
/// request merged or closed and its tab ended, the project manager's release (local ADR 0094 §16
/// item 9) removes the containers labelled <c>backlog.worktree=&lt;path&gt;</c> with that path,
/// together with their anonymous volumes (<c>docker rm -v</c>) and the worktree's Aspire network
/// once no container uses it, and nothing else — so an <c>aspire start --isolated</c> run in such
/// a worktree labels its containers here. Only containers carry the label: Aspire gives its
/// persistent network no label, and the emulators use anonymous volumes only, so both are
/// removed by ownership rather than by label. Outside an orchestrator session the variable is
/// unset and no label is added.</para>
///
/// <para><c>WorktreeLabelTests</c> (<c>tests/Backlog.Aspire.EndToEndTests</c>) proves the label
/// closed-box: it starts the app model with the variable set and reads the label back off the
/// containers with the Docker CLI.</para>
/// </summary>
internal static class WorktreeOwnership
{
    /// <summary>The environment variable the orchestrator sets to the session's worktree.</summary>
    public const string EnvironmentVariable = "BACKLOG_WORKTREE";

    /// <summary>The Docker label the project manager's release selects a worktree's containers by.</summary>
    public const string Label = "backlog.worktree";

    /// <summary>The <c>docker run</c> arguments that label a container with the worktree, or none
    /// when <paramref name="worktree"/> is unset.</summary>
    public static string[] LabelArguments(string? worktree) =>
        string.IsNullOrWhiteSpace(worktree) ? [] : ["--label", $"{Label}={worktree.Trim()}"];

    /// <summary>Labels the container with the worktree <c>BACKLOG_WORKTREE</c> names, when it
    /// names one.</summary>
    public static IResourceBuilder<T> WithWorktreeLabel<T>(this IResourceBuilder<T> builder)
        where T : ContainerResource
    {
        var arguments = LabelArguments(Environment.GetEnvironmentVariable(EnvironmentVariable));
        return arguments.Length == 0 ? builder : builder.WithContainerRuntimeArgs(arguments);
    }
}
