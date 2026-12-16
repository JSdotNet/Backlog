using Backlog.Modules.Factory.Sequencing;
using Backlog.Modules.Repositories.Abstractions;
using Backlog.Modules.Repositories.Abstractions.Services;
using Backlog.Modules.Work.Abstractions.Goals.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Goals.Services;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.DataTransferObjects;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Factory.Adapters.Gates;

/// <summary>
/// The fact gates' facts (local ADR 0081 §5), read through the published surfaces of the contexts
/// that keep them, never their stores:
/// <list type="bullet">
/// <item><c>dependencies</c>: every <c>after:</c> of the run's entry, resolved as the Tasks pane
/// resolves it, is done or archived.</item>
/// <item><c>no-impediment</c>: no open impediment holds back the entry or a plan it belongs to.</item>
/// <item><c>pr-checks</c>: the open pull request whose head is the worktree's branch has passing
/// checks — none at all is no pass — and, where the gate asks, an approving review (ADR 0042 §2).</item>
/// <item><c>in-iteration</c>: the goal that holds the entry, or a plan it belongs to, is due by
/// the last day of the current iteration; an entry no goal holds is never held back.</item>
/// </list>
/// Work's services are scoped to a window, so each reading resolves them in a scope of its own. A
/// service the host did not compose, or a read that fails, holds the gate — never clears it.
/// </summary>
/// <param name="scopes">Where Work's scoped services are resolved.</param>
/// <param name="pullRequests">Repository Management's pull-request contract, or null in a host without it.</param>
/// <param name="headBranch">The branch a worktree has checked out, or null.</param>
public sealed class BacklogGateFacts(
    IServiceScopeFactory scopes,
    IPullRequests? pullRequests,
    Func<string, CancellationToken, Task<string?>> headBranch) : IGateFacts
{
    /// <inheritdoc />
    public async Task<FactReading> ReadAsync(FactGateRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        try
        {
            if (request.Kind == FactGates.PrChecks) return await PullRequestChecksAsync(request, cancellationToken).ConfigureAwait(false);

            if (request.EntryId is not { } entryId)
            {
                return FactReading.Clear($"The run pinned no entry, so no {request.Kind} fact holds it back.");
            }

            var scope = scopes.CreateAsyncScope();
            await using (scope.ConfigureAwait(false))
            {
                var services = scope.ServiceProvider;
                if (services.GetService<ITaskItems>() is not { } tasks) return FactReading.Holds("This host composed no Tasks.");

                var all = await tasks.ListAsync(cancellationToken).ConfigureAwait(false);
                if (all.FirstOrDefault(task => task.Id == entryId) is not { } entry)
                {
                    return FactReading.Holds($"No entry {entryId:D} to read the {request.Kind} fact of.");
                }

                return request.Kind switch
                {
                    FactGates.Dependencies => Dependencies(entry, all),
                    FactGates.NoImpediment => await ImpedimentsAsync(services, entry, cancellationToken).ConfigureAwait(false),
                    FactGates.InIteration => await IterationAsync(services, entry, cancellationToken).ConfigureAwait(false),
                    _ => FactReading.Holds($"Backlog reads no {request.Kind} fact."),
                };
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            return FactReading.Holds($"The {request.Kind} fact could not be read: {exception.Message}");
        }
    }

    /// <summary>Every entry <paramref name="entry"/> depends on is done or archived.</summary>
    internal static FactReading Dependencies(TaskItemDto entry, IReadOnlyList<TaskItemDto> all)
    {
        var after = entry.DependsOn ?? [];
        if (after.Count == 0) return FactReading.Clear("The entry depends on nothing.");

        var index = new DependencyResolution.CandidateIndex([.. all.Select(task => new DependencyResolution.Candidate(task.Id, task.ImportItemId, task.ImportPlanId))]);
        var byId = all.ToDictionary(task => task.Id);
        var open = new List<string>();

        foreach (var value in after)
        {
            var resolved = DependencyResolution.Resolve(value, index, entry.ImportPlanId, entry.Tags);

            if (!Guid.TryParse(resolved, out var id) || !byId.TryGetValue(id, out var predecessor))
            {
                open.Add($"'{value}' (no such entry)");
                continue;
            }

            if (predecessor.Status is not (EntryStatus.Done or EntryStatus.Archived)) open.Add($"'{predecessor.Title}'");
        }

        return open.Count == 0
            ? FactReading.Clear($"Every entry it depends on is done ({after.Count}).")
            : FactReading.Holds($"It waits on {string.Join(", ", open)}.");
    }

    private static async Task<FactReading> ImpedimentsAsync(IServiceProvider services, TaskItemDto entry, CancellationToken cancellationToken)
    {
        if (services.GetService<IImpediments>() is not { } impediments) return FactReading.Holds("This host composed no impediments.");

        if (await impediments.ListAsync(cancellationToken: cancellationToken).ConfigureAwait(false) is not Ok<IReadOnlyList<ImpedimentDto>> { Value: var open })
        {
            return FactReading.Holds("The open impediments could not be read.");
        }

        return OpenImpediments(entry, open);
    }

    /// <summary>No open impediment holds back <paramref name="entry"/> or a plan it belongs to.</summary>
    internal static FactReading OpenImpediments(TaskItemDto entry, IReadOnlyList<ImpedimentDto> impediments)
    {
        var plans = Plans(entry);

        var holding = impediments
            .Where(impediment => impediment.IsOpen && impediment.HoldsBack.Any(item =>
                (item.TaskId == entry.Id)
                || (item.PlanTag is { } tag && plans.Contains(tag.TrimStart('+')))))
            .Select(impediment => $"'{impediment.Title}'")
            .ToList();

        return holding.Count == 0
            ? FactReading.Clear("No open impediment holds the entry or its plan back.")
            : FactReading.Holds($"Held back by {string.Join(", ", holding)}.");
    }

    private static async Task<FactReading> IterationAsync(IServiceProvider services, TaskItemDto entry, CancellationToken cancellationToken)
    {
        if (services.GetService<IGoals>() is not { } goals || services.GetService<IStandUp>() is not { } standUp)
        {
            return FactReading.Holds("This host composed no goals.");
        }

        GoalDto? goal = null;
        foreach (var item in new[] { GoalItemDto.ForTask(entry.Id) }.Concat(Plans(entry).Select(GoalItemDto.ForPlan)))
        {
            if (await goals.FindGoalOfAsync(item, cancellationToken).ConfigureAwait(false) is Ok<GoalDto?> { Value: { } found })
            {
                goal = found;
                break;
            }
        }

        if (goal is null) return FactReading.Clear("No goal holds the entry, so no iteration holds it back.");

        if (await standUp.ReadAsync(cancellationToken).ConfigureAwait(false) is not Ok<StandUpDto> { Value: var reading })
        {
            return FactReading.Holds("The current iteration could not be read.");
        }

        var due = reading.Goals.FirstOrDefault(candidate => candidate.Id == goal.Id)?.DueDate ?? goal.DueDate;
        return InIteration(goal.Title, due, reading.Next.Last);
    }

    /// <summary>A goal due by <paramref name="iterationLast"/> falls in the current iteration.</summary>
    internal static FactReading InIteration(string goal, DateOnly? due, DateOnly iterationLast) =>
        due is not { } day || day <= iterationLast
            ? FactReading.Clear($"The goal '{goal}' is due in the current iteration.")
            : FactReading.Holds($"The goal '{goal}' is due on {day:yyyy-MM-dd}, after the current iteration ends on {iterationLast:yyyy-MM-dd}.");

    private async Task<FactReading> PullRequestChecksAsync(FactGateRequest request, CancellationToken cancellationToken)
    {
        if (pullRequests is null) return FactReading.Holds("This host reads no pull requests.");

        if (await headBranch(request.Worktree, cancellationToken).ConfigureAwait(false) is not { } branch)
        {
            return FactReading.Holds("The worktree's branch could not be read.");
        }

        var listing = await pullRequests.ListOpenAsync([request.Repository], cancellationToken: cancellationToken).ConfigureAwait(false);
        var pullRequest = listing.PullRequests.FirstOrDefault(open =>
            string.Equals(open.RepositoryFullName, request.Repository, StringComparison.OrdinalIgnoreCase)
            && string.Equals(open.HeadRefName, branch, StringComparison.Ordinal));

        return pullRequest is null
            ? FactReading.Waiting($"No open pull request has the head {branch} yet.")
            : Checks(pullRequest.Number, pullRequest.Checks, pullRequest.Approvals.Decision, pullRequest.Approvals.Approvals, request.ApprovingReview);
    }

    /// <summary>The pull request's checks pass — none at all is no pass — and, where asked, a
    /// review approves it.</summary>
    internal static FactReading Checks(int number, PullRequestCheckState checks, PullRequestReviewDecision decision, int approvals, bool approvingReview)
    {
        if (checks == PullRequestCheckState.Pending)
        {
            return FactReading.Waiting($"Pull request #{number}'s checks are still running.");
        }

        if (checks != PullRequestCheckState.Passing)
        {
            return FactReading.Holds(checks switch
            {
                PullRequestCheckState.None => $"Pull request #{number} has no checks, which is no pass.",
                _ => $"Pull request #{number} has a failing check.",
            });
        }

        if (approvingReview && decision != PullRequestReviewDecision.Approved && approvals == 0)
        {
            return FactReading.Holds($"Pull request #{number}'s checks pass, but no review approves it yet.");
        }

        return FactReading.Clear(approvingReview
            ? $"Pull request #{number}'s checks pass and a review approves it."
            : $"Pull request #{number}'s checks pass.");
    }

    /// <summary>The plans the entry belongs to: its import plan and its tags, without a sigil.</summary>
    private static HashSet<string> Plans(TaskItemDto entry)
    {
        var plans = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(entry.ImportPlanId)) plans.Add(entry.ImportPlanId.TrimStart('+'));
        foreach (var tag in entry.Tags) plans.Add(tag.TrimStart('+', '#'));
        return plans;
    }
}
