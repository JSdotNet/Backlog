using Microsoft.Extensions.Time.Testing;

namespace Backlog.UI.Components.UnitTests;

/// <summary>What a quit asks of every editor open in any window: write what is still waiting,
/// for at most the bound, on a clock the tests move by hand.</summary>
public sealed class PendingEditsTests
{
    private static readonly TimeSpan Bound = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(5);

    private readonly FakeTimeProvider _clock = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Every_editors_edit_is_written_before_the_flush_answers()
    {
        var edits = new PendingEdits(_clock);
        var first = new TaskCompletionSource();
        var second = new TaskCompletionSource();
        using var one = edits.Register(() => !first.Task.IsCompleted, () => first.Task);
        using var two = edits.Register(() => !second.Task.IsCompleted, () => second.Task);

        var flush = edits.FlushAllAsync(Bound);
        first.SetResult();
        Assert.False(flush.IsCompleted);

        second.SetResult();
        await flush.WaitAsync(Patience, Token);
    }

    [Fact]
    public async Task An_editor_that_fails_does_not_keep_the_others_from_writing()
    {
        var edits = new PendingEdits(_clock);
        var written = false;
        using var failing = edits.Register(() => true, () => throw new InvalidOperationException("The editor is gone."));
        using var writing = edits.Register(() => !written, async () =>
        {
            await Task.Yield();
            written = true;
        });

        await edits.FlushAllAsync(Bound).WaitAsync(Patience, Token);

        Assert.True(written);
    }

    [Fact]
    public async Task An_editor_that_never_answers_holds_the_quit_no_longer_than_the_bound()
    {
        var edits = new PendingEdits(_clock);
        using var stalled = edits.Register(() => true, () => new TaskCompletionSource().Task);

        var flush = edits.FlushAllAsync(Bound);
        _clock.Advance(Bound - TimeSpan.FromMilliseconds(1));
        Assert.False(flush.IsCompleted);

        _clock.Advance(TimeSpan.FromMilliseconds(1));
        await flush.WaitAsync(Patience, Token);
    }

    [Fact]
    public async Task An_editor_that_blocks_its_thread_holds_the_quit_no_longer_than_the_bound()
    {
        var edits = new PendingEdits(_clock);
        using var release = new ManualResetEventSlim();
        var gaveUp = false;
        using var stalled = edits.Register(() => true, () =>
        {
            gaveUp = !release.Wait(Patience, Token);
            return Task.CompletedTask;
        });

        var flush = edits.FlushAllAsync(Bound);
        _clock.Advance(Bound);
        await flush.WaitAsync(Patience, Token);

        Assert.False(gaveUp);
        release.Set();
    }

    [Fact]
    public async Task Text_typed_while_another_editor_still_writes_is_written_too()
    {
        var edits = new PendingEdits(_clock);
        var slow = new TaskCompletionSource();
        var typed = "first";
        var stored = string.Empty;
        using var typing = edits.Register(() => stored != typed, () =>
        {
            stored = typed;
            return Task.CompletedTask;
        });
        using var writing = edits.Register(() => !slow.Task.IsCompleted, () =>
        {
            // The first editor has written by the time this one is let go.
            SpinWait.SpinUntil(() => stored == "first", Patience);
            typed = "first and more";
            slow.SetResult();
            return Task.CompletedTask;
        });

        await edits.FlushAllAsync(Bound).WaitAsync(Patience, Token);

        Assert.Equal("first and more", stored);
    }

    [Fact]
    public async Task An_editor_with_nothing_unsaved_is_not_asked_to_write()
    {
        var edits = new PendingEdits(_clock);
        var asked = false;
        using var idle = edits.Register(() => false, () =>
        {
            asked = true;
            return Task.CompletedTask;
        });

        await edits.FlushAllAsync(Bound).WaitAsync(Patience, Token);

        Assert.False(asked);
    }

    [Fact]
    public async Task An_editor_that_left_is_not_asked()
    {
        var edits = new PendingEdits(_clock);
        var asked = 0;
        using var open = edits.Register(() => asked == 0, () => Ask(1));
        edits.Register(() => true, () => Ask(10)).Dispose();

        await edits.FlushAllAsync(Bound).WaitAsync(Patience, Token);

        Assert.Equal(1, asked);

        Task Ask(int weight)
        {
            Interlocked.Add(ref asked, weight);
            return Task.CompletedTask;
        }
    }

    /// <summary>Windows asks about a sign-out inside a message on the UI thread, whose queue does
    /// not run until the answer.</summary>
    [Fact]
    public async Task A_thread_that_blocks_on_the_flush_does_not_keep_an_edit_from_being_written()
    {
        var edits = new PendingEdits(_clock);
        var written = false;
        using var writing = edits.Register(() => !written, async () =>
        {
            await Task.Yield();
            written = true;
        });

        var answered = await OnAThreadWhoseQueueStandsStill(() => edits.FlushAllAsync(Bound).Wait(Patience, Token));

        Assert.True(answered);
        Assert.True(written);
    }

    [Fact]
    public async Task A_folder_is_saved_once_every_save_out_under_it_has_ended()
    {
        var edits = new PendingEdits(_clock);
        var folder = Path.Combine(Path.GetTempPath(), "docs");
        var first = edits.Saving(Path.Combine(folder, "notes.md"));
        var second = edits.Saving(Path.Combine(folder, "deeper", "notes.md"));

        var saved = edits.SavedAsync(folder);
        first.Dispose();
        Assert.False(saved.IsCompleted);

        second.Dispose();
        await saved.WaitAsync(Patience, Token);
    }

    [Fact]
    public async Task A_save_that_hangs_in_another_folder_is_not_waited_for()
    {
        var edits = new PendingEdits(_clock);
        var folder = Path.Combine(Path.GetTempPath(), "docs");
        using var hanging = edits.Saving(Path.Combine(folder + "-archive", "notes.md"));

        await edits.SavedAsync(folder).WaitAsync(Patience, Token);
    }

    [Fact]
    public async Task An_edit_still_waiting_on_its_delay_is_left_waiting()
    {
        var edits = new PendingEdits(_clock);
        var written = false;
        using var typing = edits.Register(() => !written, () =>
        {
            written = true;
            return Task.CompletedTask;
        });

        await edits.SavedAsync(Path.GetTempPath()).WaitAsync(Patience, Token);

        Assert.False(written);
    }

    private static Task<bool> OnAThreadWhoseQueueStandsStill(Func<bool> ask)
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new StandingStill());
            answer.SetResult(ask());
        });
        thread.Start();
        return answer.Task;
    }

    private sealed class StandingStill : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
        }
    }
}
