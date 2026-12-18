namespace Backlog.Modules.Work.Abstractions.Tasks;

/// <summary>The feature keys Work's task side owns.</summary>
/// <remarks>
/// A key lives with what it is a feature of, not with the settings screen that lists it; the
/// display copy stays with the screen. <see cref="GitHubIntegration"/> is a string key, not the
/// adapter class of the same name in <c>Backlog.Infrastructure.GitHub</c>.
/// </remarks>
public static class TasksFeatures
{
    /// <summary>Push a task to a GitHub issue and read its state back.</summary>
    public const string GitHubIntegration = "github-integration";
}
