using System.Globalization;

using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Brain.Abstractions;

namespace Backlog.Modules.Brain.Adapters;

/// <summary>
/// Answers <see cref="IBrainJournalSchedule"/> from the device's
/// <see cref="ShellNavigationStore"/>, under its <c>brainJournalSendAt</c> key: per
/// device, never in the Brain folder, on the footing of the life lens
/// (<see cref="BrainLifeLensChoice"/>). A host that composed no store holds the
/// time for the life of this instance.
/// </summary>
public sealed class BrainJournalSchedule : IBrainJournalSchedule, IDisposable
{
    private readonly ShellNavigationStore? _store;
    private TimeOnly _held = IBrainJournalSchedule.DefaultSendAt;
    private TimeOnly _last;
    private readonly Lock _gate = new();

    public BrainJournalSchedule(ShellNavigationStore? store)
    {
        _store = store;
        _last = SendAt;
        if (_store is not null) _store.Changed += OnStoreChanged;
    }

    public event Action? Changed;

    public TimeOnly SendAt => _store is null ? _held : Parse(_store.BrainJournalSendAt);

    public void SetSendAt(TimeOnly sendAt)
    {
        if (_store is not null)
        {
            // The default writes no key; the store announces its own save.
            _store.SetBrainJournalSendAt(sendAt == IBrainJournalSchedule.DefaultSendAt ? null : Format(sendAt));
            return;
        }

        _held = sendAt;
        OnStoreChanged();
    }

    public void Dispose()
    {
        if (_store is not null) _store.Changed -= OnStoreChanged;
    }

    /// <summary>A stored <c>HH:mm</c> as a time; the default for anything else.</summary>
    internal static TimeOnly Parse(string? stored) =>
        TimeOnly.TryParseExact(stored, ["HH:mm", "H:mm"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time
            : IBrainJournalSchedule.DefaultSendAt;

    internal static string Format(TimeOnly time) => time.ToString("HH:mm", CultureInfo.InvariantCulture);

    private void OnStoreChanged()
    {
        lock (_gate)
        {
            var sendAt = SendAt;
            if (sendAt == _last) return;

            _last = sendAt;
        }

        Changed?.Invoke();
    }
}
