namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// A page's side of dictation, shared by the capture sheet and the note page: the status line
/// each stage words while the turn is live, and what leaving the page does to a turn — the
/// device's words still arrive.
/// </summary>
public sealed class DictationSessionTests
{
    private readonly List<string> _statuses = [];

    [Fact]
    public async Task An_on_device_turn_reads_listening()
    {
        var device = new ScriptedSpeechTranscriber { Supported = true };
        var dictation = new DictationSession(device);

        var turn = dictation.ListenAsync(Dispatch, _statuses.Add);
        device.Complete(SpeechTranscript.Heard("on the phone"));
        await turn;

        Assert.Equal(["Listening…"], _statuses);
    }

    /// <summary>Nothing leaves the phone on a device turn, and the note page keeps the words
    /// heard after it closed: leaving stops the recogniser rather than throwing its turn away.</summary>
    [Fact]
    public async Task Leaving_an_on_device_turn_stops_it_and_its_words_still_arrive()
    {
        var device = new ScriptedSpeechTranscriber { Supported = true };
        var dictation = new DictationSession(device);

        var turn = dictation.ListenAsync(Dispatch, _statuses.Add);
        await dictation.LeaveAsync();
        device.Complete(SpeechTranscript.Heard("still mine"));

        Assert.Equal(1, device.StopCount);
        Assert.Equal("still mine", (await turn).Text);
    }

    /// <summary>A page left while the recogniser is still getting ready — asking for the
    /// microphone, checking it has one — cancels the turn: the recogniser never starts, nothing
    /// is stopped, and no status reaches the page.</summary>
    [Fact]
    public async Task Leaving_a_turn_the_recogniser_has_not_taken_yet_starts_none()
    {
        var device = new GatedTranscriber();
        var dictation = new DictationSession(device);

        var turn = dictation.ListenAsync(Dispatch, _statuses.Add);
        await dictation.LeaveAsync();
        device.Ready.SetResult();

        Assert.True((await turn).IsError);
        Assert.Equal(0, device.Started);
        Assert.Equal(0, device.StopCount);
        Assert.Empty(_statuses);
    }

    [Fact]
    public async Task Leaving_with_no_turn_does_nothing()
    {
        var device = new ScriptedSpeechTranscriber { Supported = true };
        var dictation = new DictationSession(device);

        await dictation.LeaveAsync();

        Assert.Equal(0, device.StopCount);
    }

    [Fact]
    public async Task A_transcriber_that_throws_is_a_failed_turn()
    {
        var dictation = new DictationSession(new ThrowingTranscriber());

        var result = await dictation.ListenAsync(Dispatch, _statuses.Add);

        Assert.Equal(SpeechTranscript.Failed("The recogniser broke."), result);
    }

    private static Task Dispatch(Action work)
    {
        work();
        return Task.CompletedTask;
    }

    /// <summary>A recogniser that takes the turn only once <see cref="Ready"/> completes, and
    /// starts none when the turn was cancelled before then, as the real ones do while they
    /// ask for the microphone.</summary>
    private sealed class GatedTranscriber : ISpeechTranscriber
    {
        public TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Started { get; private set; }

        public int StopCount { get; private set; }

        public ValueTask<bool> IsSupportedAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(true);

        public Task<SpeechTranscript> ListenAsync(CancellationToken cancellationToken = default) =>
            ListenAsync(null, cancellationToken);

        public async Task<SpeechTranscript> ListenAsync(Action<SpeechTurnStage>? onStage, CancellationToken cancellationToken = default)
        {
            await Ready.Task;
            if (cancellationToken.IsCancellationRequested) return SpeechTranscript.Failed("Left before listening.");

            Started++;
            onStage?.Invoke(SpeechTurnStage.Listening);
            return SpeechTranscript.Heard("heard");
        }

        public ValueTask StopAsync()
        {
            StopCount++;
            return ValueTask.CompletedTask;
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class ThrowingTranscriber : ISpeechTranscriber
    {
        public ValueTask<bool> IsSupportedAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult(true);

        public Task<SpeechTranscript> ListenAsync(CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("The recogniser broke.");

        public ValueTask StopAsync() => ValueTask.CompletedTask;

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
