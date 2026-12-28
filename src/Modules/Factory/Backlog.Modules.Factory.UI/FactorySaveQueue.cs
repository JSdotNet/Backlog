using Backlog.Modules.Factory.Contracts;

namespace Backlog.Modules.Factory.UI;

/// <summary>
/// The saves of one repository's configuration in one window, and how the last one ended. It
/// outlives the page an edit was made on, so the page opened next shows the edit that is still
/// being saved, or that could not be. Used on the window's dispatcher alone.
/// </summary>
/// <param name="clock">Times how long a save takes.</param>
internal sealed class FactorySaveQueue(TimeProvider clock)
{
    private static readonly TimeSpan SlowAfter = TimeSpan.FromSeconds(5);

    private (string Configuration, Func<Task<FactorySaveResult>> Write)? _waiting;
    private string? _writing;

    /// <summary>The newest edit, until a save has written it; null when every edit is
    /// written.</summary>
    public string? Unsaved { get; private set; }

    /// <summary>Why <see cref="Unsaved"/> is not written yet, as the page says it; null while
    /// nothing is wrong.</summary>
    public string? Failure { get; private set; }

    /// <summary>Whether <see cref="Unsaved"/> could not be saved, rather than only takes
    /// long.</summary>
    public bool Failed { get; private set; }

    /// <summary>What the last save that wrote an edit answered, or null before the first.</summary>
    public FactorySaveResult? Written { get; private set; }

    /// <summary>Ends once no edit is being saved or waits to be. Never faults.</summary>
    public Task Running { get; private set; } = Task.CompletedTask;

    /// <summary>A save is slow, failed, or wrote the newest edit. One a newer edit waits behind
    /// is only told when it failed: the newer one answers for the map.</summary>
    public event Action<FactorySaveNews>? Told;

    /// <summary>Saves one at a time, in the order the edits were made: an edit made while a
    /// save is running waits for it, and only the newest of those waiting is written, so an
    /// older configuration can never land after a newer one.</summary>
    public Task SaveAsync(string configuration, Func<Task<FactorySaveResult>> write)
    {
        Unsaved = configuration;
        Failure = null;
        Failed = false;
        _waiting = (configuration, write);
        if (Running.IsCompleted) Running = DrainAsync();
        return Running;
    }

    /// <summary>Drops the edit that waits behind the running save, unwritten: the newest edit is
    /// then the one being saved.</summary>
    public void DropWaiting()
    {
        if (_waiting is null) return;
        _waiting = null;
        Unsaved = _writing;
    }

    /// <summary>Lets go of an edit that could not be saved: the map draws something newer. An
    /// edit still being saved stays.</summary>
    public void Forget()
    {
        if (!Running.IsCompleted) return;
        Unsaved = null;
        Failure = null;
        Failed = false;
    }

    private async Task DrainAsync()
    {
        while (_waiting is { } next)
        {
            _waiting = null;
            _writing = next.Configuration;
            await SaveOneAsync(next.Write);
        }
    }

    private async Task SaveOneAsync(Func<Task<FactorySaveResult>> write)
    {
        // Why the save before this one failed says nothing about this one.
        Failure = null;
        Failed = false;
        var save = Task.Run(write);
        FactorySaveResult result;
        try
        {
            try
            {
                result = await save.WaitAsync(SlowAfter, clock);
            }
            catch (TimeoutException)
            {
                Tell("Saving is taking longer than it should. The edit is kept here and written when the store answers.");
                result = await save;
            }
        }
#pragma warning disable CA1031 // Any failure of the store is said beside the map, not thrown out of the edit.
        catch (Exception exception)
#pragma warning restore CA1031
        {
            Fail($"Could not save the configuration: {exception.Message}");
            return;
        }

        if (_waiting is not null) return;

        if (result.Outcome == FactorySaveOutcome.TooLarge)
        {
            Fail("This configuration is larger than a draft may hold, so it was not saved. Remove a lane or a gate.");
            return;
        }

        Unsaved = null;
        Failure = null;
        Written = result;
        Told?.Invoke(new(null, result));
    }

    private void Fail(string failure)
    {
        Failed = true;
        Tell(failure);
    }

    private void Tell(string failure)
    {
        Failure = failure;
        Told?.Invoke(new(failure, null));
    }
}

/// <summary>What became of a save.</summary>
/// <param name="Failure">Why the edit is not written, or not yet; null when it is.</param>
/// <param name="Result">What the save answered; null with a <paramref name="Failure"/>.</param>
internal sealed record FactorySaveNews(string? Failure, FactorySaveResult? Result);
