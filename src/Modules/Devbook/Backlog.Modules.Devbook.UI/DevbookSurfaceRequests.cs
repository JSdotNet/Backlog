namespace Backlog.Modules.Devbook.UI;

/// <summary>
/// The open requests the Devbook surface has followed in one window
/// (<see cref="DevbookPane.OnOpenReferenceFollowed"/>), for a chapter or a tab. Window-scoped because the surface
/// is mounted afresh each time and its query still carries the last press.
/// </summary>
public sealed class DevbookSurfaceRequests
{
    /// <summary>What the window's Devbook now shows (<see cref="DevbookPane.OnShown"/>).</summary>
    public event Action<DevbookShown>? Shown;

    private string? _current;
    private string? _followed;
    private long _sequence;

    /// <summary>The pane's request for <paramref name="chapter"/> asked by the
    /// press <paramref name="request"/>, or null once that press was followed.</summary>
    public DevbookOpenRequest? For(string? chapter, string? request) =>
        SequenceOf(chapter, request) is { } sequence ? new DevbookOpenRequest(chapter!, sequence) : null;

    /// <summary>As <see cref="For"/>, for the supplied tab <paramref name="tab"/>.</summary>
    public DevbookTabRequest? ForTab(string? tab, string? request) =>
        SequenceOf(tab, request) is { } sequence ? new DevbookTabRequest(tab!, sequence) : null;

    private long? SequenceOf(string? asked, string? request)
    {
        if (string.IsNullOrEmpty(asked) || string.IsNullOrEmpty(request)) return null;
        if (string.Equals(request, _followed, StringComparison.Ordinal)) return null;

        if (!string.Equals(request, _current, StringComparison.Ordinal))
        {
            _current = request;
            _sequence++;
        }

        return _sequence;
    }

    /// <summary>Raises <see cref="Shown"/>.</summary>
    internal void Show(DevbookShown shown) => Shown?.Invoke(shown);

    /// <summary>Lets go of the last press, so the same one asked again is a new request.</summary>
    internal void Forget() => _current = _followed = null;

    /// <summary>The pane followed the request with <paramref name="sequence"/>.</summary>
    public void Followed(long sequence)
    {
        if (sequence == _sequence) _followed = _current;
    }
}
