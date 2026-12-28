using Bunit;

using Microsoft.JSInterop;

namespace Backlog.Tests;

public sealed class RecordedCallsTests
{
    /// <summary>The dispatcher is held between two calls while the test reads: a read that does
    /// not wait for its turn sees only the first.</summary>
    [Fact]
    public async Task The_recorded_calls_are_read_only_once_the_renderer_is_idle()
    {
        var cancellation = TestContext.Current.CancellationToken;
        await using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var runtime = context.JSInterop.JSRuntime;
        var dispatcher = context.Renderer.Dispatcher;
        using var midway = new ManualResetEventSlim();
        using var resume = new ManualResetEventSlim();

#pragma warning disable BL0016 // The runtime is bUnit's fake: a call that fails should fail the test.
        var calls = Task.Run(() => dispatcher.InvokeAsync(async () =>
        {
            await runtime.InvokeVoidAsync("first", cancellation);
            midway.Set();
            resume.Wait(cancellation);
            await runtime.InvokeVoidAsync("second", cancellation);
        }), cancellation);
#pragma warning restore BL0016
        midway.Wait(cancellation);

        var read = Task.Run(() => context.RecordedCalls(), cancellation);
        await Task.WhenAny(read, Task.Delay(TimeSpan.FromMilliseconds(200), cancellation));
        resume.Set();
        await calls;

        Assert.Equal(["first", "second"], (await read).Select(call => call.Identifier));
    }
}
