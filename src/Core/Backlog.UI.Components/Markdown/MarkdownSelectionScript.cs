using Microsoft.JSInterop;

namespace Backlog.UI.Components.Markdown;

/// <summary>
/// One view's hold on <c>backlogSelectionComment</c>, the script that floats a comment button
/// beside text selected in a passage and says which words a remark was started from.
/// </summary>
/// <typeparam name="TView">The view the script calls back, through its
/// <c>[JSInvokable] CommentOnSelectionAsync(int, string?)</c>.</typeparam>
internal sealed class MarkdownSelectionScript<TView>(IJSRuntime js, TView view) : IAsyncDisposable
    where TView : class
{
    private DotNetObjectReference<TView>? _reference;

    private bool _attached;

    /// <summary>Set once the script has failed to attach, so it is not asked again on every
    /// render. The passage's own button is then the only way to start a remark.</summary>
    private bool _unavailable;

    /// <summary>What the view's root wears as <c>data-md-select</c>, only while it takes
    /// remarks: the script finds the view by it.</summary>
    public string Id { get; } = $"md-select-{Guid.NewGuid():N}";

    /// <summary>Hands the view to the script while it takes remarks, and withdraws it when it
    /// does not. Called after every render.</summary>
    public async Task SyncAsync(bool takesRemarks)
    {
        if (_unavailable || takesRemarks == _attached) return;

        // Recorded before the call, so a render landing while it is in flight does not ask
        // a second time.
        _attached = takesRemarks;

        try
        {
            if (takesRemarks)
            {
                _reference ??= DotNetObjectReference.Create(view);
                await js.InvokeVoidAsync("backlogSelectionComment.attach", Id, _reference);
            }
            else
            {
                await js.InvokeVoidAsync("backlogSelectionComment.detach", Id);
            }
        }
        catch (Exception ex) when (MarkdownScriptFailure.Is(ex))
        {
            _attached = false;
            _unavailable = true;
        }
    }

    /// <summary>The words selected in the block at <paramref name="blockIndex"/> when its
    /// button was pressed: the script answers from the selection as it stood then, since the
    /// press itself may collapse it. Null when there were none, or without the script.</summary>
    public async Task<string?> QuoteAsync(int blockIndex)
    {
        if (!_attached || _unavailable) return null;

        try
        {
            return await js.InvokeAsync<string?>("backlogSelectionComment.quote", Id, blockIndex);
        }
        catch (Exception ex) when (MarkdownScriptFailure.Is(ex))
        {
            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_attached)
        {
            _attached = false;

            try
            {
                await js.InvokeVoidAsync("backlogSelectionComment.detach", Id);
            }
            catch (Exception ex) when (MarkdownScriptFailure.Is(ex))
            {
            }
        }

        _reference?.Dispose();
        _reference = null;
    }
}

/// <summary>The ways a call to a read view's script fails without it being the view's fault.</summary>
internal static class MarkdownScriptFailure
{
    /// <summary>Whether <paramref name="ex"/> is one: no script (<see cref="JSException"/>), a
    /// circuit gone or going (<see cref="JSDisconnectedException"/>, and
    /// <see cref="InvalidOperationException"/> where there is no JS runtime to call), or a call
    /// that timed out (<see cref="TaskCanceledException"/>, the Blazor Server harness's interop
    /// timeout). None may escape the render and take the focus step queued behind it with it.</summary>
    public static bool Is(Exception ex) =>
        ex is JSException or JSDisconnectedException or InvalidOperationException or TaskCanceledException;
}
