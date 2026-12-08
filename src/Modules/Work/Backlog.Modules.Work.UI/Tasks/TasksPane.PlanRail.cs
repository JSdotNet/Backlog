using Backlog.Modules.Work.UI.Goals;
using Backlog.UI.Components.Badges;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// The Tasks list's plan rail (local ADR 0072 §1, §2, §3;
/// <c>.devbook/domain/work/features.task.md#plans-view</c>).
/// <para>
/// The List layout always draws the rail: there is no switch that takes it away, and it
/// opens on Now, across plans. It stands on the left of the list and takes the plan
/// chips' place on the tag strip — the people and the general tags stay there — and at
/// 48rem or narrower it folds into the bar's Plan menu. The Board and a host that offers
/// no rail draw none.
/// </para>
/// </summary>
public partial class TasksPane
{
    /// <summary>Whether the host groups the list by plan: the Tasks surface does. False
    /// for a pane drawn on its own, which keeps one list of every entry under the chip bar
    /// and no rail.</summary>
    [Parameter]
    public bool GroupsByPlan { get; set; }

    /// <summary>Whether the rail is drawn: the list, grouped by plan. The Board is
    /// unchanged.</summary>
    private bool PlansGrouped => Layout == TasksLayout.List && GroupsByPlan;

    /// <summary>Whether the rail stands beside the list: a wide column. On a narrow one
    /// it is drawn inside the Plan menu instead — one form, never both.</summary>
    private bool PlanRailBeside => PlansGrouped && !ListNarrow;

    /// <summary>
    /// Puts the state in step with the view. The rail opens on Now, across plans the
    /// first time it is drawn; a view without the rail — the Board, or a pane that offers
    /// none — lets go of what only the rail and its bar have a control for, so nothing
    /// narrows the list out of sight.
    /// </summary>
    private void SyncRailScope()
    {
        if (PlansGrouped)
        {
            State.OpenRail();
            return;
        }

        State.SetNowAcrossPlansFilter(false);
        State.SetWithoutPlanFilter(false);
        State.SetQueuedFilter(null);
        // Select → new plan's line of acts belongs to the rail's bar; the Board's
        // selection bar draws the bulk groups.
        _selectingForNewPlan = false;
    }

    /// <summary>The tags the strip draws: every one without the rail; beside it, all but
    /// the plans and No plan, which the rail lists.</summary>
    private IReadOnlyList<TagFilterOption> StripTags =>
        PlansGrouped
            ? State.TagFilters.Where(tag => tag.Value != TasksDesktopState.NoPlanTag && TagText.Kind(tag.Value) is not TagKind.Plan).ToList()
            : State.TagFilters;

    /// <summary>
    /// What names the open impediment holding a Blocked plan back (local ADR 0035 §5), read
    /// in process: an impediment is Work's own (local ADR 0075 §3). With no reader composed
    /// a Blocked plan reads plain Blocked.
    /// </summary>
    private PlanImpedimentReader? _planImpediments;
    private bool _planImpedimentsResolved;
    private IDisposable? _planImpedimentsWatch;

    /// <summary>Resolves the window's reader once and watches it, so the rail and the
    /// folded lines draw again when an impediment is raised, linked or resolved.</summary>
    private void FollowPlanImpediments()
    {
        if (_planImpedimentsResolved) return;

        _planImpedimentsResolved = true;
        _planImpediments = Services.GetService<PlanImpedimentReader>();
        _planImpedimentsWatch = _planImpediments?.Watch(HandleSessionRequestsChanged);
    }

    private void StopFollowingPlanImpediments()
    {
        _planImpedimentsWatch?.Dispose();
        _planImpedimentsWatch = null;
        _planImpediments = null;
    }

    /// <summary>The rail's plans, with their counts and run states — a Blocked one with
    /// the impediment that holds it or one of its open entries back. Which plans it lists
    /// follows the bar's plan chips, so a slice narrows it to the plans with an entry in
    /// it; each plan's <c>done/total</c> counts the whole plan in every selection
    /// (<see cref="TasksDesktopState.WholePlanChip"/>), as its run state does.</summary>
    private IReadOnlyList<PlanRailPlan> RailPlans() =>
        PlanRail.Plans(
            State.RailPlanChips(),
            State.ScopedRows,
            _planSessions.Open,
            SessionQueueRows(),
            ReadsAsNext,
            PlanImpedimentOf);

    private string? PlanImpedimentOf(string plan, IReadOnlyList<EntryRow> open) =>
        _planImpediments?.TitleOf(plan, [.. open.Where(row => row.Id is not null).Select(row => row.Id!.Value)]);

    /// <summary>Whether an entry reads under Next in its plan's sections — the one
    /// reading the rail's <c>N ready</c>, the expanded plan and its folded note share.</summary>
    private bool ReadsAsNext(EntryRow row) =>
        PlanEntryState.PlanTagOf(row) is { } tag
        && State.PlanEntryStateOf(row, PlanRunOf(tag)) is { } state
        && PlanSections.SectionOf(row, state) is PlanSection.Next;

    /// <summary>How many open entries are plan work in a session, off the rows the
    /// repository scope leaves in view — the pool the bar's scope chips count.</summary>
    private int NowAcrossPlansCount => State.ScopedRows.Count(State.IsInPlanSession);

    /// <summary>How many open entries are in no plan, off the same pool: Without plan's
    /// count (local ADR 0072 §3).</summary>
    private int WithoutPlanCount => State.ScopedRows.Count(TasksDesktopState.IsOpenUnplanned);

    private void OnRailItemPressed(PlanRailItem item, string? planTag = null) =>
        State.SelectRailItem(item, planTag);

    /// <summary>The coloured text's slug, by run state: the badge wears it as
    /// <c>plan-rail__state--&lt;slug&gt;</c>.</summary>
    private static string RailStateSlug(PlanRunState state) => state switch
    {
        PlanRunState.Running => "running",
        PlanRunState.Queued => "queued",
        PlanRunState.Blocked => "blocked",
        _ => "quiet",
    };

    /// <summary>A plan row's accessible name: its name, progress and state.</summary>
    private static string RailPlanLabel(PlanRailPlan plan) =>
        string.IsNullOrEmpty(plan.StateText)
            ? $"{plan.Name}, {plan.Done} of {plan.Total} done"
            : $"{plan.Name}, {plan.Done} of {plan.Total} done, {plan.StateTitle}";
}
