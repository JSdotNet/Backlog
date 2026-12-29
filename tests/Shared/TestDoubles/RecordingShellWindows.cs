using Backlog.Desktop.UI.Shell;
using Backlog.SharedKernel;

namespace Backlog.Tests;

/// <summary>
/// The head's windows, recorded: every window asked for, every title, close,
/// activation, pin and remember, and what each window last reported showing. Each
/// open is answered with <paramref name="answer"/> — built, unless a test says
/// otherwise.
/// </summary>
/// <param name="answer">What every <see cref="OpenAsync"/> answers; built when omitted.</param>
internal sealed class RecordingShellWindows(Task<bool>? answer = null) : IShellWindows
{
    private static readonly IReadOnlyDictionary<string, string> NoQuery = new Dictionary<string, string>();

    /// <summary>Every window asked for, in order, with the query it was handed or an
    /// empty one.</summary>
    public List<(string SurfaceId, IReadOnlyDictionary<string, string> Query)> Opened { get; } = [];

    /// <summary>Every call, in order: the surface for an open, <c>main</c> for a
    /// call that brings the main window back.</summary>
    public List<string> Calls { get; } = [];

    /// <summary>The surfaces asked for as a window to bring forward when one is open;
    /// each is in <see cref="Opened"/> as well.</summary>
    public List<string> Focused { get; } = [];

    /// <summary>What each window's page offered to show requests with, while it does.</summary>
    public Dictionary<string, Func<SurfaceRequest, Task>> Attached { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, string> Titles { get; } = new(StringComparer.Ordinal);

    public List<string> Closed { get; } = [];

    public int Activations { get; private set; }

    public bool CanRemember { get; init; }

    public List<string> Remembered { get; } = [];

    /// <summary>The surface and the query, keys in order, last reported.</summary>
    public (string SurfaceId, string Query)? LastShowing { get; private set; }

    public bool CanKeepOnTop { get; init; }

    public HashSet<string> OnTop { get; } = new(StringComparer.Ordinal);

    public void Open(string surfaceId, IReadOnlyDictionary<string, string>? query = null)
    {
        Calls.Add(surfaceId);
        Opened.Add((surfaceId, query ?? NoQuery));
    }

    public Task<bool> OpenAsync(string surfaceId, IReadOnlyDictionary<string, string>? query = null)
    {
        Open(surfaceId, query);
        return answer ?? Task.FromResult(true);
    }

    public Task<bool> FocusOrOpenAsync(string surfaceId, IReadOnlyDictionary<string, string> query)
    {
        Focused.Add(surfaceId);
        return OpenAsync(surfaceId, query);
    }

    /// <summary>The surfaces asked for as any window on them; each is in
    /// <see cref="Opened"/> as well.</summary>
    public List<string> FocusedAny { get; } = [];

    /// <summary>For each of <see cref="FocusedAny"/>, whether an open window was to turn to the
    /// query.</summary>
    public List<bool> Shows { get; } = [];

    public Task<bool> FocusAnyOrOpenAsync(string surfaceId, IReadOnlyDictionary<string, string> query, bool show = false)
    {
        FocusedAny.Add(surfaceId);
        Shows.Add(show);
        return OpenAsync(surfaceId, query);
    }

    public IDisposable? Attach(string windowKey, Func<SurfaceRequest, Task> show)
    {
        Attached[windowKey] = show;
        return new Attachment(() => Attached.Remove(windowKey));
    }

    private sealed class Attachment(Action detach) : IDisposable
    {
        public void Dispose() => detach();
    }

    /// <summary>The keys of the windows open here.</summary>
    public HashSet<string> Keys { get; } = new(StringComparer.Ordinal);

    public bool HasWindow(string windowKey) => Keys.Contains(windowKey);

    public void Close(string windowKey) => Closed.Add(windowKey);

    public void SetTitle(string windowKey, string title) => Titles[windowKey] = title;

    /// <summary>True as in the desktop head, unless a test plays a browser's tab.</summary>
    public bool CanActivateMainWindow { get; init; } = true;

    public void ActivateMainWindow()
    {
        Calls.Add("main");
        Activations++;
    }

    public bool IsRemembered(string windowKey) => Remembered.Contains(windowKey);

    public void SetRemembered(string windowKey, bool remembered)
    {
        Remembered.Remove(windowKey);
        if (remembered) Remembered.Add(windowKey);
    }

    /// <summary>The keys of the windows whose page said it went, empty for one no head names.</summary>
    public List<string> Gone { get; } = [];

    public void ReportGone(string windowKey) => Gone.Add(windowKey);

    private readonly HashSet<string> _open = new(StringComparer.Ordinal);

    public event Action? OpenChanged;

    public bool IsOpen(string surfaceId) => _open.Contains(surfaceId);

    /// <summary>Plays a window on <paramref name="surfaceId"/> opening or closing.</summary>
    public void SetOpen(string surfaceId, bool open)
    {
        if (open ? _open.Add(surfaceId) : _open.Remove(surfaceId)) OpenChanged?.Invoke();
    }

    /// <summary>The query of every report, in order, as reported.</summary>
    public List<IReadOnlyDictionary<string, string>> Reports { get; } = [];

    public void ReportShowing(string windowKey, string surfaceId, IReadOnlyDictionary<string, string> query)
    {
        Reports.Add(new Dictionary<string, string>(query, StringComparer.Ordinal));
        LastShowing = (surfaceId, string.Join(';', query
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key}={pair.Value}")));
    }

    public bool IsOnTop(string windowKey) => OnTop.Contains(windowKey);

    public void SetOnTop(string windowKey, bool onTop)
    {
        if (onTop) OnTop.Add(windowKey);
        else OnTop.Remove(windowKey);
    }
}
