using JSdotNet.Domain.Results;

namespace JSdotNet.Domain.Validation;

/// <summary>
/// The rule failures a <see cref="CommandValidator"/> run raised, by the object and member
/// they were raised on. <c>Microsoft.Extensions.Validation</c> keeps only each failure's
/// message, so the rule attributes record their <see cref="Results.Error"/> here as they fail
/// and the validator joins them back to the members that failed.
/// </summary>
internal sealed class RuleFailureCapture
{
    private static readonly AsyncLocal<RuleFailureCapture?> s_current = new();

    // Async rules run in parallel, so the list takes a lock.
    private readonly Lock _gate = new();
    private readonly List<(object Container, string Member, Error Error)> _failures = [];

    /// <summary>Opens a capture for the current async flow; dispose it to close it.</summary>
    public static Scope Open()
    {
        var previous = s_current.Value;
        var capture = new RuleFailureCapture();
        s_current.Value = capture;
        return new Scope(capture, previous);
    }

    /// <summary>
    /// Records that a rule refused <paramref name="member"/> of <paramref name="container"/>
    /// with <paramref name="error"/>; outside a validation run it records nothing.
    /// </summary>
    public static void Record(object container, string? member, Error error)
    {
        if (s_current.Value is not { } capture || member is null)
        {
            return;
        }

        lock (capture._gate)
        {
            capture._failures.Add((container, member, error));
        }
    }

    /// <summary>
    /// The rule error raised on <paramref name="member"/> of <paramref name="container"/>
    /// whose message is <paramref name="message"/>, if one was.
    /// </summary>
    public bool TryFind(object? container, string member, string message, out Error error)
    {
        lock (_gate)
        {
            foreach (var failure in _failures)
            {
                if (Raises(failure, container, member)
                    && string.Equals(failure.Error.Message, message, StringComparison.Ordinal))
                {
                    error = failure.Error;
                    return true;
                }
            }

            error = default;
            return false;
        }
    }

    /// <summary>Every rule error raised on <paramref name="member"/> of <paramref name="container"/>, in the order raised.</summary>
    public IReadOnlyList<Error> FindAll(object? container, string member)
    {
        lock (_gate)
        {
            return [.. _failures.Where(failure => Raises(failure, container, member)).Select(failure => failure.Error)];
        }
    }

    private static bool Raises((object Container, string Member, Error Error) failure, object? container, string member) =>
        ReferenceEquals(failure.Container, container) && string.Equals(failure.Member, member, StringComparison.Ordinal);

    /// <summary>Restores the capture that was current before <see cref="Open"/>.</summary>
    public readonly struct Scope(RuleFailureCapture capture, RuleFailureCapture? previous) : IDisposable
    {
        /// <summary>The capture this scope opened.</summary>
        public RuleFailureCapture Capture { get; } = capture;

        /// <inheritdoc />
        public void Dispose() => s_current.Value = previous;
    }
}
