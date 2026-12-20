using Backlog.Modules.Work.Abstractions.Tasks;
using Backlog.UI.Components.Badges;

namespace Backlog.Modules.Work.UI.Tasks;

/// <summary>
/// The controls above the Tasks list beside the plan rail, whatever rail item is selected
/// (local ADR 0097 §13; <c>.devbook/domain/work/features.task.md#plans-view</c>): a quiet bar of
/// text tabs — the quick views, the Type, Source and #tag menus, the status tabs and the
/// sort — and Select → new plan, which turns selection on with one line of text actions
/// in place of the bulk bar's groups.
/// </summary>
public partial class TasksPane
{
    /// <summary>The bar's quick views, in the order drawn.</summary>
    internal enum QuickView
    {
        Everything,
        MyDay,
        InTheQueue,
        Waiting,
    }

    /// <summary>The statuses the selection's Status menu sets.</summary>
    private static readonly (string Label, EntryStatus Status)[] SelectionStatuses =
    [
        ("Draft", EntryStatus.Draft),
        ("Ready", EntryStatus.Ready),
        ("In progress", EntryStatus.InProgress),
        ("Done", EntryStatus.Done),
    ];

    /// <summary>The name typed into Make a plan, before it is a tag.</summary>
    private string _flatNewPlanName = string.Empty;

    /// <summary>Whether the selection was turned on by Select → new plan: the selection
    /// bar then carries the plan-making line rather than the bulk groups.</summary>
    private bool _selectingForNewPlan;

    /// <summary>Whether an entry waits for a session of its own.</summary>
    private bool IsQueuedForSession(EntryRow row) =>
        row.Id is { } id && _sessionRequests.OpenFor(id) is not null;

    /// <summary>The quick view in force: none of the three scopes is Everything.</summary>
    private QuickView QuickViewInForce =>
        State.MyDayOn is not null ? QuickView.MyDay
        : State.QueuedOnly ? QuickView.InTheQueue
        : State.WaitingForOnly ? QuickView.Waiting
        : QuickView.Everything;

    /// <summary>A quick view's label.</summary>
    private static string QuickViewLabel(QuickView view) => view switch
    {
        QuickView.MyDay => "My Day",
        QuickView.InTheQueue => "In the queue",
        QuickView.Waiting => "Waiting",
        _ => "Everything",
    };

    /// <summary>A quick view's count off the rows the repository scope leaves in view.
    /// Everything counts the open rows, by the rule My Day's count uses, so the four
    /// numbers read alike; My Day counts today's plans beside its tasks, as the header's
    /// My Day always has (local ADR 0097 §15).</summary>
    private int QuickViewCount(QuickView view) => view switch
    {
        QuickView.MyDay => MyDayCount,
        QuickView.InTheQueue => State.ScopedRows.Count(IsQueuedForSession),
        QuickView.Waiting => WaitingForCount,
        _ => State.ScopedRows.Count(row => !row.IsPreviewCompleted),
    };

    /// <summary>One quick view at a time: picking one lets go of the other two. My Day
    /// is the header's My Day filter, so it lets go of the rail item as its sun did.</summary>
    private void OnQuickViewPicked(QuickView view)
    {
        OnMyDayFilterChanged(view is QuickView.MyDay);
        State.SetQueuedFilter(view is QuickView.InTheQueue ? IsQueuedForSession : null);
        State.SetWaitingForFilter(view is QuickView.Waiting);
    }

    /// <summary>The general tags and people the #tag menu offers: never a plan, which
    /// the rail lists.</summary>
    private IReadOnlyList<TagFilterOption> BarTags =>
        [.. State.TagFilters.Where(tag => tag.Value != TasksDesktopState.NoPlanTag && TagText.Kind(tag.Value) is not TagKind.Plan)];

    /// <summary>
    /// Select → new plan (local ADR 0097 §13). Promote to plan was dropped (local ADR 0096
    /// §16), so this is the way the pane already files entries under a plan: selection on
    /// over the entries the view lists, the picked rows then made a plan through the
    /// selection's Make a plan.
    /// </summary>
    private void OnSelectForNewPlan()
    {
        _selectingForNewPlan = true;
        State.SetSelectionMode(true);
    }

    /// <summary>Every plan the backlog holds, <c>+</c> and all, for Add to plan.</summary>
    private IReadOnlyList<string> SelectionPlanTags() =>
        [.. State.Rows
            .Select(PlanEntryState.PlanTagOf)
            .OfType<string>()
            .Concat(State.RoadmapTags.Where(tag => TagText.Kind(tag) is TagKind.Plan))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(tag => tag, StringComparer.OrdinalIgnoreCase)];

    /// <summary>The plan tag a typed name makes: lower-cased, its spaces dashes, one
    /// leading <c>+</c>. Null when nothing is left.</summary>
    internal static string? PlanTagFor(string? name)
    {
        var words = (name ?? string.Empty).Trim().TrimStart('+').Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        return words.Length == 0 ? null : "+" + string.Join('-', words).ToLowerInvariant();
    }

    /// <summary>Make a plan: the picked rows filed under a new plan, which the rail then
    /// lists.</summary>
    private async Task OnMakePlanAsync()
    {
        if (PlanTagFor(_flatNewPlanName) is not { } tag) return;

        await ApplyBulkAsync(() => State.BulkAddTagsAsync([tag]), act: BulkAct.AddTags);
        _flatNewPlanName = string.Empty;
    }

    /// <summary>Add to plan: the picked rows filed under a plan the backlog already holds.</summary>
    private Task OnAddToPlanAsync(string plan) =>
        ApplyBulkAsync(() => State.BulkAddTagsAsync([plan]), act: BulkAct.AddTags);

    /// <summary>Status: one status across the picked rows.</summary>
    private Task OnSelectionStatusAsync(EntryStatus status) =>
        ApplyBulkAsync(() => State.BulkChangeStatusAsync(status));

    /// <summary>The picked rows whose own queue is offered: an unplanned prompt in one
    /// repository, not already waiting. A plan entry is queued only with its plan.</summary>
    private IReadOnlyList<EntryRow> QueueableSelection() =>
        [.. State.SelectedRows.Where(row =>
            row.Id is { } id
            && _sessionRequests.OpenFor(id) is null
            && SessionQueueOfferFor(row) is { IsEnabled: true, Only: not null })];

    /// <summary>Queue each: one session request per picked row the queue takes.</summary>
    private async Task OnQueueEachAsync()
    {
        foreach (var row in QueueableSelection())
        {
            if (row.Id is { } id && SessionQueueOfferFor(row) is { Only: { } only })
            {
                await QueueSessionInAsync(id, only);
            }
        }
    }
}
