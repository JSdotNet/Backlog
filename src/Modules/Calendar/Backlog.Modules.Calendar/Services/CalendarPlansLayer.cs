using Backlog.Modules.Calendar.Contracts.DataTransferObjects;
using Backlog.Modules.Calendar.Contracts.Services;
using Backlog.Modules.Calendar.Contracts;
using Backlog.SharedKernel.Handlers;

namespace Backlog.Modules.Calendar.Services;

/// <summary>
/// The Plans layer's read policy (local ADR 0099 §4): the last read, through
/// <see cref="GetCalendarPlans"/>, of <see cref="ICalendarPlanReads"/>, and when the next one is
/// owed; a start is sent as <see cref="StartShelfPlan"/>. Without a port nothing is offered,
/// read or started.
/// </summary>
/// <remarks>
/// A read gathers the backlog per plan, so it is taken only on arriving, after the port's
/// <c>Changed</c>, and on a new day, never per render.
/// </remarks>
internal sealed class CalendarPlansLayer : ICalendarPlansLayer, IDisposable
{
    private readonly ICalendarPlanChanges? _plans;
    private readonly IQueryHandler<GetCalendarPlans.Query, CalendarPlansDto>? _read;
    private readonly ICommandHandler<StartShelfPlan.Command, Result>? _start;
    private bool _owed = true;
    private DateOnly? _readOn;

    /// <param name="plans">The read port's changes, whose <c>Changed</c> owes a read; null in a host
    /// composed without the read port.</param>
    /// <param name="read">The query a read is sent as; given with <paramref name="plans"/>.</param>
    /// <param name="start">The command a start is sent as; given with <paramref name="plans"/>.</param>
    public CalendarPlansLayer(
        ICalendarPlanChanges? plans,
        IQueryHandler<GetCalendarPlans.Query, CalendarPlansDto>? read,
        ICommandHandler<StartShelfPlan.Command, Result>? start)
    {
        if (plans is not null)
        {
            ArgumentNullException.ThrowIfNull(read);
            ArgumentNullException.ThrowIfNull(start);
        }

        _plans = plans;
        _read = read;
        _start = start;
        if (_plans is not null) _plans.Changed += OnOwed;
    }

    public event Action? Changed;

    public bool Offered => _plans is not null;

    public CalendarPlansDto Plans { get; private set; } = CalendarPlansDto.Empty;

    public bool Available => Offered && Plans.Available;

    public void Arrive() => _owed = true;

    public Task ReadIfOwedAsync(DateOnly today, CancellationToken cancellationToken = default) =>
        _plans is null || (!_owed && _readOn == today) ? Task.CompletedTask : ReadAsync(today, cancellationToken);

    public async Task ReadAsync(DateOnly today, CancellationToken cancellationToken = default)
    {
        if (_plans is null || _read is null) return;

        // Settled before the await, so a second caller arriving while this read is out
        // does not read again.
        _owed = false;
        _readOn = today;

        try
        {
            Plans = await _read.Handle(new GetCalendarPlans.Query(today), cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // A plan that cannot be read leaves the tasks on the Calendar; the bars are
            // what goes missing, not the view.
            Plans = CalendarPlansDto.Empty;
        }
    }

    public async Task<string?> StartAsync(string tag, DateOnly start, CancellationToken cancellationToken = default)
    {
        if (_plans is null || _start is null) return null;
        ArgumentException.ThrowIfNullOrWhiteSpace(tag);

        var started = await _start.Handle(new StartShelfPlan.Command(tag, start), cancellationToken);
        return started switch { Failure { Error: var error } => error.Message, _ => null };
    }

    private void OnOwed()
    {
        _owed = true;
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (_plans is not null) _plans.Changed -= OnOwed;
    }
}
