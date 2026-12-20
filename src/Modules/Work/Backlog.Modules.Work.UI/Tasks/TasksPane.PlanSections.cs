using System.Globalization;
using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// The Plans view's main column while a plan is selected on the rail (local ADR 0097 §13;
/// <c>.devbook/domain/work/features.task.md#plans-view</c>): the plan read as Now, Next and
/// Later by <see cref="PlanSections"/>, and nothing else.
/// </summary>
public partial class TasksPane
{
    /// <summary>Raised with a plan's name to open it on the Roadmap; the heading offers
    /// no Roadmap link while the host wired nothing.</summary>
    [Parameter]
    public EventCallback<string> OnOpenRoadmap { get; set; }

    /// <summary>Whether Later's done list is open; it opens on its line.</summary>
    private PlanSection? _planLaterOpen;

    /// <summary>Whether Later's waiting waves are folded under the unlock line. They read
    /// open: the rest of the plan is what the person selected it to see.</summary>
    private bool _planWaitingShut;

    /// <summary>The plan whose Later line was opened, so selecting another plan shuts it.</summary>
    private string? _planLaterPlan;

    /// <summary>Whether the main column reads as plan sections: the Plans view on a
    /// wide or narrow column with a plan the rail lists selected. A plan pressed some
    /// other way that the rail does not list keeps the one list.</summary>
    private bool PlanSectionsShown =>
        PlansGrouped
        && State.SelectedPlan is { } selected
        && !State.NowAcrossPlansOnly
        && State.MyDayOn is null
        && RailPlans().Any(plan => string.Equals(plan.Tag, selected, StringComparison.OrdinalIgnoreCase));

    /// <summary>The selected plan expanded, or null when the rail lists no such plan.</summary>
    private PlanSectionsView? SelectedPlanSections(IReadOnlyList<PlanRailPlan> plans)
    {
        if (State.SelectedPlan is not { } tag) return null;
        if (plans.FirstOrDefault(plan => string.Equals(plan.Tag, tag, StringComparison.OrdinalIgnoreCase)) is not { } selected) return null;

        if (!string.Equals(_planLaterPlan, selected.Tag, StringComparison.OrdinalIgnoreCase))
        {
            _planLaterPlan = selected.Tag;
            _planLaterOpen = null;
            _planWaitingShut = false;

            // Coming back to a plan asks for its branch's pull request again.
            _planBranchAsked = null;

            // A plan opened on its own stays open only while it stays selected:
            // coming back to it later shows the sections again.
            if (!string.Equals(_planFocus, selected.Tag, StringComparison.OrdinalIgnoreCase)) _planFocus = null;
        }

        return PlanSections.Build(selected, State.PlanEntryStatesOf(selected.Tag, PlanRunOf(selected.Tag)), State.ResolvedDependsOn, State.RepositoryAliasFor);
    }

    /// <summary>The plan's run as the pane knows it: its open request, and the stage each
    /// entry's plan session reported. An entry no session reports reads off its own status.</summary>
    private PlanRun PlanRunOf(string tag) => PlanRun.From(_planSessions.OpenFor(tag), _planStages);

    /// <summary>Where the stages come from, or null when the host composed none.</summary>
    private IPlanEntryStages? _planStageSource;

    /// <summary>The last answer <see cref="_planStageSource"/> gave, by entry id.</summary>
    private IReadOnlyDictionary<Guid, string> _planStages = PlanRun.None.Stages;

    /// <summary>Moved by every read of the stages, so a slow read that answers after a
    /// newer one is dropped rather than drawing the older answer.</summary>
    private int _planStagesVersion;

    /// <summary>Starts listening for the plan sessions' stages and reads them once.</summary>
    private void StartPlanStages()
    {
        _planStageSource = Services.GetService(typeof(IPlanEntryStages)) as IPlanEntryStages;
        if (_planStageSource is null) return;

        _planStageSource.Changed += HandlePlanStagesChanged;
        _ = RefreshPlanStagesAsync();
    }

    private void StopPlanStages()
    {
        if (_planStageSource is not null) _planStageSource.Changed -= HandlePlanStagesChanged;
    }

    private void HandlePlanStagesChanged() => _ = RefreshPlanStagesAsync();

    /// <summary>Reads the stages again and redraws, on the renderer's thread and only
    /// when no newer read set out after this one.</summary>
    private async Task RefreshPlanStagesAsync()
    {
        if (_planStageSource is null) return;

        var version = Interlocked.Increment(ref _planStagesVersion);
        IReadOnlyDictionary<Guid, string> answer;

        try
        {
            answer = await _planStageSource.ReadAsync().ConfigureAwait(false);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            answer = PlanRun.None.Stages;
        }

        try
        {
            await InvokeAsync(() =>
            {
                if (version != Volatile.Read(ref _planStagesVersion)) return;

                _planStages = answer;
                StateHasChanged();
            }).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // The pane went while the read was out.
        }
    }

    /// <summary>How long a plan branch's pull request answer is drawn before the next render
    /// asks again: the contract's own reuse age, so asking again costs nothing sooner.</summary>
    private static readonly TimeSpan PlanBranchAnswerAge = TimeSpan.FromMinutes(1);

    /// <summary>The port, once resolved; null where the host composed none.</summary>
    private IBranchPullRequests? _planBranchSource;

    /// <summary>The branch whose pull request was last asked for, with the repositories it
    /// was asked in, so a render asks once per plan rather than once per frame. Cleared to
    /// ask again: on selecting a plan, on a merge act anywhere, and once the answer ages.</summary>
    private string? _planBranchAsked;

    /// <summary>When <see cref="_planBranchAsked"/> was asked.</summary>
    private DateTimeOffset _planBranchAskedAt;

    /// <summary>Ends the lookup still out when another sets out, or the pane goes.</summary>
    private CancellationTokenSource? _planBranchLookup;

    /// <summary>What the last finished lookup found, for <see cref="_planBranchFoundFor"/>.</summary>
    private BranchPullRequest? _planBranchFound;

    /// <summary>The branch the answer in <see cref="_planBranchFound"/> belongs to.</summary>
    private string? _planBranchFoundFor;

    private void StartPlanBranchPullRequests()
    {
        _planBranchSource = Services.GetService(typeof(IBranchPullRequests)) as IBranchPullRequests;
        if (_planBranchSource is not null) _planBranchSource.Changed += HandlePlanBranchPullRequestsChanged;
    }

    private void StopPlanBranchPullRequests()
    {
        if (_planBranchSource is not null) _planBranchSource.Changed -= HandlePlanBranchPullRequestsChanged;
        _planBranchLookup?.Cancel();
        _planBranchLookup?.Dispose();
        _planBranchLookup = null;
    }

    /// <summary>A merge act landed somewhere: the next render asks again.</summary>
    private void HandlePlanBranchPullRequestsChanged()
    {
        try
        {
            _ = InvokeAsync(() =>
            {
                _planBranchAsked = null;
                StateHasChanged();
            });
        }
        catch (ObjectDisposedException)
        {
            // The pane went.
        }
    }

    private DateTimeOffset PlanBranchNow =>
        (Services.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System).GetUtcNow();

    /// <summary>
    /// The plan branch's own pull request — the one whose head is <c>plan/&lt;name&gt;</c> —
    /// or null while none is known. A render asks <see cref="IBranchPullRequests"/> when
    /// nothing was asked for this plan yet or the answer has aged, in the repositories the
    /// plan's entries link pull requests in — every active one when they link none, or
    /// when those hold none — and redraws when it answers. Nothing is asked with GitHub
    /// off or where the host composed no port.
    /// </summary>
    private BranchPullRequest? PlanBranchPullRequestOf(PlanSectionsView view)
    {
        if (!IsFeatureEnabled(TasksFeatures.GitHubIntegration) || _planBranchSource is not { } port) return null;

        IReadOnlyCollection<string>? repositories = view.Entries
            .SelectMany(entry => entry.Row.PullRequestLinks)
            .Select(pr => pr.Repository.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (repositories.Count == 0) repositories = null;

        var ask = $"{view.Branch}|{(repositories is null ? "*" : string.Join(",", repositories))}";
        var now = PlanBranchNow;
        if (!string.Equals(_planBranchAsked, ask, StringComparison.OrdinalIgnoreCase) || now - _planBranchAskedAt >= PlanBranchAnswerAge)
        {
            _planBranchAsked = ask;
            _planBranchAskedAt = now;

            _planBranchLookup?.Cancel();
            _planBranchLookup?.Dispose();
            _planBranchLookup = new CancellationTokenSource();
            _ = FindPlanBranchPullRequestAsync(port, view.Branch, repositories, ask, _planBranchLookup.Token);
        }

        // The answer kept for this branch still draws while the next ask is out.
        return string.Equals(_planBranchFoundFor, view.Branch, StringComparison.OrdinalIgnoreCase) ? _planBranchFound : null;
    }

    private async Task FindPlanBranchPullRequestAsync(
        IBranchPullRequests port,
        string branch,
        IReadOnlyCollection<string>? repositories,
        string ask,
        CancellationToken cancellationToken)
    {
        BranchPullRequest? found;
        try
        {
            found = await port.OfHeadBranchAsync(branch, repositories, cancellationToken).ConfigureAwait(false)
                // A plan pull request in a repository none of its entries link is still its own.
                ?? (repositories is null ? null : await port.OfHeadBranchAsync(branch, null, cancellationToken).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            // A newer ask, or the pane going, ended this one.
            return;
        }
        catch (Exception)
        {
            found = null;
        }

        try
        {
            await InvokeAsync(() =>
            {
                // A plan selected since then asked again; its answer is the one to draw.
                if (!string.Equals(_planBranchAsked, ask, StringComparison.OrdinalIgnoreCase)) return;

                _planBranchFound = found;
                _planBranchFoundFor = branch;
                StateHasChanged();
            }).ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            // The pane went while the lookup was out.
        }
    }

    private void TogglePlanLater(PlanSection section)
    {
        if (section is PlanSection.Waiting)
        {
            _planWaitingShut = !_planWaitingShut;
            return;
        }

        _planLaterOpen = _planLaterOpen == section ? null : section;
    }

    /// <summary>A Next row's type and points: <c>prompt · 5 pt</c>.</summary>
    private static string PlanRowTypeAndPoints(EntryRow row) =>
        row.PreviewEffort is { } points
            ? $"{row.PreviewType.ToString().ToLowerInvariant()} · {points.ToString(CultureInfo.InvariantCulture)} pt"
            : row.PreviewType.ToString().ToLowerInvariant();

    /// <summary>
    /// Whether a plan row or wave card draws a selection box: only while Select is on
    /// (interaction-guidelines.md#focus-and-selection, <i>Entering a multi-select</i>), and
    /// only for a row in view. The plan is read over every row, so it can hold one the
    /// filters hide; <see cref="TasksDesktopState.SetSelection"/> drops such an id, and a box
    /// that never ticks would say the opposite of what it does.
    /// </summary>
    private bool CanPickPlanRow(EntryRow row) =>
        State.SelectionMode && State.FilteredRows.Exists(shown => shown.TaskId == row.TaskId);

    private bool IsPlanRowPicked(EntryRow row) => State.SelectedIds.Contains(row.TaskId);

    /// <summary>Escape on a plan row's or wave card's box: out of Select in one press, as
    /// on the list's row line (<see cref="OnRowDismiss"/>) and the chip
    /// (interaction-guidelines.md#focus-and-selection, <i>Leaving a multi-select</i>).</summary>
    private void OnPlanRowBoxKeyDown(KeyboardEventArgs e)
    {
        if (e.Key is "Escape") OnRowDismiss();
    }

    /// <summary>Whether a plan row or wave card paints as picked: its box is drawn and ticked.</summary>
    private bool IsPlanRowShownPicked(EntryRow row) => CanPickPlanRow(row) && IsPlanRowPicked(row);

    /// <summary>A plan row's wrap, painted as picked while Select is on and its box is ticked.</summary>
    private string PlanSectionRowWrapClass(EntryRow row) =>
        IsPlanRowShownPicked(row) ? "plan-sections__row-wrap plan-sections__row-wrap--picked" : "plan-sections__row-wrap";

    /// <summary>A wave card's wrap: faded while it waits, painted as picked while Select
    /// is on and its box is ticked.</summary>
    private string PlanWaveCardWrapClass(PlanWaveEntry card)
    {
        var classes = card.Waiting ? "plan-waves__card-wrap plan-waves__card-wrap--waiting" : "plan-waves__card-wrap";

        return IsPlanRowShownPicked(card.Entry.Row) ? classes + " plan-waves__card-wrap--picked" : classes;
    }

    /// <summary>
    /// A plan row's box pressed: the selection with this row added or taken out, handed to
    /// the state as the list's box hands it over. One row at a time — a Shift range has no
    /// order to run along across the sections and waves.
    /// </summary>
    private void OnPlanRowPicked(EntryRow row, bool picked)
    {
        var ids = new HashSet<string>(State.SelectedIds, StringComparer.Ordinal);

        if (picked) ids.Add(row.TaskId);
        else ids.Remove(row.TaskId);

        State.SetSelection(ids);
    }
}
