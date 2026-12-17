namespace Backlog.UI.Components.Buttons;

/// <summary>
/// The one act a component has in flight, so the button that started it can show
/// <see cref="AppButton.Busy"/> and a second press is ignored rather than run twice.
/// One act per component, not per button; the others show blocked through <see cref="IsAnyRunning"/>.
/// Rule: .devbook/design/interaction-guidelines.md#busy-actions
/// <para>The owner is told to render when the act settles because <c>ComponentBase</c> does
/// not re-render after a handler that faults, which would leave the button drawn busy.</para>
/// </summary>
internal sealed class PendingAct(Action onSettled)
{
    private readonly Action _onSettled = onSettled ?? throw new ArgumentNullException(nameof(onSettled));

    /// <summary>The key of the act in flight, or null when none is.</summary>
    public string? Running { get; private set; }

    /// <summary>Whether the act named <paramref name="key"/> is the one in flight.</summary>
    public bool IsRunning(string key) => Running == key;

    /// <summary>Whether any act is in flight — the cue for the owner to show its
    /// other acts as blocked rather than let a press on them look lost.</summary>
    public bool IsAnyRunning => Running is not null;

    /// <summary>Runs <paramref name="act"/> under <paramref name="key"/>, or does
    /// nothing while another act is still running. A failure goes on to the
    /// caller after the owner has been told to render.</summary>
    public async Task RunAsync(string key, Func<Task> act)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(act);

        if (Running is not null) return;

        Running = key;
        try
        {
            await act();
        }
        finally
        {
            Running = null;
            _onSettled();
        }
    }
}
