using Backlog.Modules.Insights.Abstractions;
using Backlog.Modules.Insights.Abstractions.Insights;
using Backlog.SharedKernel;
using Backlog.UI.Components.Metrics;
using Microsoft.AspNetCore.Components;

namespace Backlog.Modules.Insights.UI.Parts;

/// <summary>
/// What every part of the Insights view has in common: it fetches its own figures,
/// carries its own status, and refreshes on its own.
/// </summary>
/// <remarks>
/// <para>
/// No <c>try</c> around the fetch: the module already turns a provider's throw into an
/// unavailable result, so only a wiring fault stays loud.
/// </para>
/// <para>
/// No <c>ConfigureAwait(false)</c> below: continuations must return to the renderer's
/// dispatcher, or <see cref="ComponentBase.StateHasChanged"/> throws.
/// </para>
/// Rule: .devbook/domain/insights/requirements.md#requirement-one-source-failing-leaves-the-other-parts-standing
/// </remarks>
/// <typeparam name="T">What this part renders once it has it.</typeparam>
public abstract class InsightsPartBase<T> : ComponentBase, IDisposable
    where T : class
{
    private CancellationTokenSource? _inFlight;
    private InsightsScope? _fetchedFor;
    private IDisposable? _joined;
    private Func<Task>? _reload;
    private IUsageResetSettings? _usageReset;

    /// <summary>The pane's refresh fan-out, when there is a pane: a refresh here reaches
    /// every part that reads the same insight. Null for a part rendered on its own.</summary>
    [CascadingParameter]
    public InsightsRefreshes? Refreshes { get; set; }

    /// <summary>The insights this part reads, so the pane's refresh fan-out can tell
    /// which parts show the same figures. None for a part that shares no read.</summary>
    protected virtual InsightsSources Sources => InsightsSources.None;

    /// <summary>What the Insights view is looking at. Parts that cannot narrow by
    /// repository or by machine still receive it — see <see cref="FollowsRepository"/>
    /// and <see cref="FollowsMachine"/>.</summary>
    [Parameter]
    public InsightsScope Scope { get; set; } = InsightsScope.Default;

    /// <summary>Ready, Loading, Empty, or Unavailable — the four states the metric
    /// components already know how to draw.</summary>
    protected MetricStatusKind Status { get; private set; } = MetricStatusKind.Loading;

    /// <summary>The source's own words for why there is nothing to show. Null when
    /// there is something.</summary>
    protected string? StatusMessage { get; private set; }

    /// <summary>The figures, once there are some.</summary>
    protected T? Value { get; private set; }

    /// <summary>True when there is something to draw. Every part's markup branches
    /// on this before touching <see cref="Value"/>.</summary>
    protected bool IsReady => Status == MetricStatusKind.Ready && Value is not null;

    /// <summary>A refresh is reading again over figures already on screen. They stay
    /// drawn, under the frame's busy mark, until the new ones land
    /// (interaction-guidelines.md#scoped-loading, "Refresh").</summary>
    protected bool Refreshing { get; private set; }

    /// <summary>Whether the part is waiting on a read, first load or refresh — what its
    /// frame's refresh control shows.</summary>
    protected bool IsLoading => Status == MetricStatusKind.Loading || Refreshing;

    /// <summary>
    /// Whether the repository filter changes this part's answer. A part that returns
    /// false ignores the filter and says so on screen: cost parts, since no provider
    /// reports spend per repository, and the sessions part, since Claude records none.
    /// </summary>
    protected virtual bool FollowsRepository => true;

    /// <summary>
    /// Whether the machine filter changes this part's answer. False by default: neither
    /// GitHub nor a billing report knows which machine work was done from, so only the
    /// sessions part opts in.
    /// </summary>
    protected virtual bool FollowsMachine => false;

    /// <summary>
    /// Whether the window changes this part's answer. False for every cost part:
    /// <c>ICostInsights</c> takes no scope, so a window change must not re-ask the providers.
    /// </summary>
    /// <remarks>Rule: .devbook/domain/insights/requirements.md#requirement-the-window-and-machine-do-not-apply-to-devbook-or-cost</remarks>
    protected virtual bool FollowsWindow => true;

    /// <summary>Asks this part's question. One call, one part.</summary>
    protected abstract Task<InsightResult<T>> FetchAsync(CancellationToken cancellationToken);

    /// <summary>Whether an answer that arrived has anything in it, so an empty
    /// quarter reads as empty rather than as broken.</summary>
    protected abstract bool IsEmpty(T value);

    /// <summary>
    /// What this part says when the answer arrived with nothing in it, naming the thing
    /// that was absent; null for the metric components' default line about usage. Read once
    /// the empty answer is in <see cref="Value"/>, so a part can say which reason applies.
    /// </summary>
    protected virtual string? EmptyMessage => null;

    /// <summary>Drops what the module cached for this part, so a refresh goes back
    /// to the provider.</summary>
    protected abstract void InvalidateSource();

    /// <summary>
    /// The scope as this part sees it: the dimensions it follows kept, the ones it
    /// cannot answer for blanked. Compared instead of the whole scope, so a filter a part
    /// cannot honour neither re-fetches it nor flashes Loading.
    /// </summary>
    private InsightsScope Relevant(InsightsScope scope) => scope with
    {
        Repositories = FollowsRepository ? scope.Repositories : RepositoryFocus.All,
        MachineId = FollowsMachine ? scope.MachineId : null,
        Period = FollowsWindow ? scope.Period : InsightsScope.Default.Period
    };

    protected override void OnInitialized()
    {
        _reload = () => InvokeAsync(() => LoadAsync(acknowledgeFirst: true, keepContent: true));

        if (Refreshes is not null && Sources != InsightsSources.None)
        {
            _joined = Refreshes.Join(Sources, _reload);
        }
    }

    protected override async Task OnParametersSetAsync()
    {
        // Re-fetch when the part of the scope this part cares about actually changed.
        // Without this check, moving a filter would re-spend the whole call budget on
        // parts that cannot narrow by it, for an answer that cannot have changed.
        var relevant = Relevant(Scope);

        if (_fetchedFor is not null && _fetchedFor == relevant) return;

        // A filter moved, a period changed: a press, answered before the fetch.
        // A part opening for the first time is not a press, and does not yield. It
        // runs inside the parent's render batch, so a provider that did synchronous
        // work before its first await would hold the takeover's frame with it. That
        // is a provider's defect to fix where it is (interaction-guidelines.md
        // #scoped-loading, "Frame first"), not proven absent here. Yielding on
        // every first load would also turn some 140 render-then-assert tests across
        // nine Insights suites asynchronous, which is a rewrite of its own.
        var pressed = _fetchedFor is not null;
        _fetchedFor = relevant;

        await LoadAsync(acknowledgeFirst: pressed);
    }

    /// <summary>Fetches again from the provider. What the part's refresh control does —
    /// and, through the pane, every other part that reads the same insight reads again
    /// from the fresh read, so a refresh moves every figure it could have changed.</summary>
    protected async Task RefreshAsync()
    {
        InvalidateSource();

        var others = Refreshes?.AnnounceAsync(Sources, _reload!) ?? Task.CompletedTask;

        await LoadAsync(acknowledgeFirst: true, keepContent: true);
        await others;
    }

    /// <summary>Loads again over the content on screen without invalidating the source:
    /// for a choice the insight derives from on every call, such as which usage reset
    /// cuts the weeks, where a re-read would be spent for nothing.</summary>
    protected Task ReloadAsync() => LoadAsync(acknowledgeFirst: true, keepContent: true);

    /// <summary>
    /// Re-cuts this part whenever the usage resets change - a reset picked on the
    /// Sessions tab, or re-timed in Settings - for a part that draws usage weeks. Every
    /// such part mounted at once moves together, the hidden Overview tab included,
    /// without the source being read again: the insight derives its weeks from the
    /// reset on every call. Unsubscribed when the part goes.
    /// </summary>
    protected void ReloadOnChange(IUsageResetSettings usageReset)
    {
        ArgumentNullException.ThrowIfNull(usageReset);

        if (_usageReset is not null) return;

        _usageReset = usageReset;
        _usageReset.Changed += OnUsageResetChanged;
    }

    private void OnUsageResetChanged() => _ = InvokeAsync(ReloadAsync);

    private async Task LoadAsync(bool acknowledgeFirst, bool keepContent = false)
    {
        // A filter changed twice in quick succession must not let the first answer
        // arrive after the second and win.
        var previous = _inFlight;
        _inFlight = new CancellationTokenSource();
        var token = _inFlight.Token;

        if (keepContent && Value is not null && Status is MetricStatusKind.Ready or MetricStatusKind.Empty)
        {
            Refreshing = true;
        }
        else
        {
            Refreshing = false;
            Status = MetricStatusKind.Loading;
            StatusMessage = null;
            Value = null;
        }

        StateHasChanged();

        // StateHasChanged only queues the render; it is drawn when this method
        // first gives the thread back. A provider that does its first work
        // synchronously — a cache read, a file — would hold the part's loader, and
        // the press of Refresh that asked for it, behind that work
        // (interaction-guidelines.md#press-feedback, "Acknowledge before work").
        if (acknowledgeFirst) await Task.Yield();

        // Started before the previous fetch is withdrawn, not after. The module caches
        // a read as one shared call that stops when its last waiter leaves; a fetch
        // that joins it is a waiter, and one that has already been cancelled is not.
        // Withdrawing first would let a twelve-week read that was nearly done stop
        // for want of a waiter and start again from nothing, on the very gesture — a
        // filter moved during the first load — a shared read is there to survive.
        var fetch = FetchAsync(token);

        if (previous is not null)
        {
            await previous.CancelAsync();
            previous.Dispose();
        }

        InsightResult<T> result;
        try
        {
            result = await fetch;
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (token.IsCancellationRequested) return;

        Refreshing = false;

        if (!result.HasValue)
        {
            Status = MetricStatusKind.Unavailable;
            Value = default;
            StatusMessage = string.IsNullOrWhiteSpace(result.Availability.Reason)
                ? "This is not available right now."
                : result.Availability.Reason;
        }
        else if (IsEmpty(result.Value!))
        {
            Status = MetricStatusKind.Empty;
            // Value first: an EmptyMessage that says why the answer is empty reads
            // this answer, never the one before the refresh.
            Value = result.Value;
            StatusMessage = EmptyMessage;
        }
        else
        {
            Status = MetricStatusKind.Ready;
            Value = result.Value;
        }

        StateHasChanged();
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!disposing) return;

        _joined?.Dispose();
        _joined = null;

        if (_usageReset is not null)
        {
            _usageReset.Changed -= OnUsageResetChanged;
            _usageReset = null;
        }

        _inFlight?.Cancel();
        _inFlight?.Dispose();
        _inFlight = null;
    }
}
