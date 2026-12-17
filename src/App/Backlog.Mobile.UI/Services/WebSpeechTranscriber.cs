using Microsoft.JSInterop;

namespace Backlog.Mobile.UI.Services;

/// <summary>
/// <see cref="ISpeechTranscriber"/> over the browser's Web Speech API, for the
/// mobile web harness.
/// </summary>
/// <remarks>
/// Deliberately not registered in the MAUI head: the Android System WebView generally has no
/// <c>webkitSpeechRecognition</c>. The Dictation setting is read every turn; with no detection
/// in Web Speech, Dutch and English listens for Dutch.
/// </remarks>
public sealed class WebSpeechTranscriber(IJSRuntime js, ISpeechSettingsStore settings) : ISpeechTranscriber
{
    private const string ModulePath = "./_content/Backlog.Mobile.UI/speech.js";

    private const string Unavailable = "Speech recognition is not available here.";

    private readonly SemaphoreSlim _moduleGate = new(1, 1);

    private IJSObjectReference? _module;
    private DotNetObjectReference<WebSpeechTranscriber>? _self;
    private TaskCompletionSource<SpeechTranscript>? _pending;

    /// <inheritdoc />
    public async ValueTask<bool> IsSupportedAsync(CancellationToken cancellationToken = default)
    {
        var module = await LoadModuleAsync(cancellationToken);
        if (module is null) return false;

        try
        {
            return await module.InvokeAsync<bool>("isSupported", cancellationToken);
        }
        catch (Exception ex) when (IsBrowserGone(ex))
        {
            return false;
        }
    }

    /// <inheritdoc />
    public async Task<SpeechTranscript> ListenAsync(CancellationToken cancellationToken = default)
    {
        var module = await LoadModuleAsync(cancellationToken);
        if (module is null) return SpeechTranscript.Failed(Unavailable);

        // Created before the call into JS: the recogniser can fail fast enough
        // that OnFailed arrives while `start` is still awaiting.
        var pending = new TaskCompletionSource<SpeechTranscript>(TaskCreationOptions.RunContinuationsAsynchronously);
        Interlocked.Exchange(ref _pending, pending)?.TrySetResult(SpeechTranscript.Failed("Listening was restarted."));

        _self ??= DotNetObjectReference.Create(this);

        // No device language from here: a null tag leaves it to speech.js, which asks the
        // browser for its own.
        var request = DictationRequest.For(settings.Language, deviceLanguage: null, supportsDetection: false);

        try
        {
            await module.InvokeVoidAsync("start", cancellationToken, _self, request.Language);
        }
        catch (JSException ex)
        {
            Settle(SpeechTranscript.Failed(ex.Message));
        }
        catch (Exception ex) when (IsBrowserGone(ex))
        {
            Settle(SpeechTranscript.Failed(Unavailable));
        }

        await using var registration = cancellationToken.Register(
            () => pending.TrySetResult(SpeechTranscript.Failed("Listening was cancelled.")));

        return await pending.Task;
    }

    /// <inheritdoc />
    public async ValueTask StopAsync()
    {
        if (_module is null) return;

        try
        {
            await _module.InvokeVoidAsync("stop");
        }
        catch (JSException)
        {
            // The recogniser was already finished; the result is on its way.
        }
        catch (Exception ex) when (IsBrowserGone(ex))
        {
        }
    }

    /// <summary>Called from <c>speech.js</c> when the recogniser produced words.</summary>
    [JSInvokable]
    public Task OnRecognizedAsync(string text)
    {
        Settle(SpeechTranscript.Heard(text ?? string.Empty));
        return Task.CompletedTask;
    }

    /// <summary>Called from <c>speech.js</c> with the Web Speech error code.</summary>
    [JSInvokable]
    public Task OnFailedAsync(string error)
    {
        Settle(SpeechTranscript.Failed(Describe(error)));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        Settle(SpeechTranscript.Failed("Listening stopped."));

        if (_module is not null)
        {
            try
            {
                await _module.InvokeVoidAsync("stop");
                await _module.DisposeAsync();
            }
            catch (JSException)
            {
            }
            catch (Exception ex) when (IsBrowserGone(ex))
            {
                // The circuit is already gone; there is nothing left to tidy on
                // the other side. Same reasoning as CopyButton's teardown.
            }

            _module = null;
        }

        _self?.Dispose();
        _self = null;
        _moduleGate.Dispose();
    }

    private void Settle(SpeechTranscript result) =>
        Interlocked.Exchange(ref _pending, null)?.TrySetResult(result);

    private async ValueTask<IJSObjectReference?> LoadModuleAsync(CancellationToken cancellationToken)
    {
        if (_module is not null) return _module;

        await _moduleGate.WaitAsync(cancellationToken);
        try
        {
            return _module ??= await js.InvokeAsync<IJSObjectReference>("import", cancellationToken, ModulePath);
        }
        catch (JSException)
        {
            return null;
        }
        catch (Exception ex) when (IsBrowserGone(ex))
        {
            return null;
        }
        finally
        {
            _moduleGate.Release();
        }
    }

    /// <summary>
    /// The three ways "there is no browser to talk to right now" arrives:
    /// prerendering (nothing is attached yet), a dropped circuit, and a call
    /// cancelled while the circuit was tearing down. None of them is a fault of
    /// this feature, and none of them should reach the screen as an exception.
    /// </summary>
    private static bool IsBrowserGone(Exception ex) =>
        ex is JSDisconnectedException or InvalidOperationException or OperationCanceledException or ObjectDisposedException;

    /// <summary>
    /// The Web Speech error codes, in words a person can act on. The raw code is
    /// kept for anything unrecognised so an unexpected browser still says
    /// something specific.
    /// </summary>
    private static string Describe(string? error) => error switch
    {
        "not-allowed" or "service-not-allowed" =>
            MicrophoneAccess.DeniedInBrowser,
        "no-speech" => "Nothing was heard. Try again and speak once the button is on.",
        "audio-capture" => "No microphone was found.",
        "network" => "Speech recognition needs the network and could not reach it.",
        "aborted" => "Listening stopped before anything was recognised.",
        "language-not-supported" => "Speech recognition does not support the dictation language here. Choose another in Settings.",
        "not-supported" => Unavailable,
        null or "" => "Speech recognition failed.",
        _ => $"Speech recognition failed ({error})."
    };
}
