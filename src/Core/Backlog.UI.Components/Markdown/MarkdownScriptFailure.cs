using Microsoft.JSInterop;

namespace Backlog.UI.Components.Markdown;

/// <summary>The ways a component's script call fails without it being the component's fault.</summary>
public static class MarkdownScriptFailure
{
    /// <summary>Whether <paramref name="ex"/> is one: no script (<see cref="JSException"/>), a
    /// circuit gone or going (<see cref="JSDisconnectedException"/>, and
    /// <see cref="InvalidOperationException"/> where there is no JS runtime to call), or a call
    /// that was cancelled (<see cref="TaskCanceledException"/>, from an interop timeout or a page
    /// that reloads). None may escape a render or a disposal and take the steps queued behind it
    /// with it.</summary>
    public static bool Is(Exception ex) =>
        ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException;
}
