using System.Threading.Channels;
using Microsoft.Playwright;
using static Microsoft.Playwright.Assertions;

namespace Backlog.EndToEndTests;

/// <summary>A page that shows what a press did only after a repeated press would have followed.</summary>
internal static class LatePage
{
    /// <summary>Longer than the second after which <see cref="Interactive.RepeatAsync"/> acts again.</summary>
    private static readonly TimeSpan Late = TimeSpan.FromSeconds(1.5);

    /// <summary>Holds back everything the server sends this page's circuit by <see cref="Late"/>, in
    /// order, so a press takes effect at once and shows late.</summary>
    public static Task DelayRedrawsAsync(IPage page) => page.RouteWebSocketAsync(url => url.Contains("_blazor", StringComparison.Ordinal), socket =>
    {
        var server = socket.ConnectToServer();
        var held = Channel.CreateUnbounded<(DateTime Due, IWebSocketFrame Frame)>();
        // Always the bytes: Playwright also fills Text for a binary frame, and a circuit's message
        // sent on as text ends the connection.
        socket.OnMessage(frame => server.Send(frame.Binary!));
        server.OnMessage(frame => held.Writer.TryWrite((DateTime.UtcNow + Late, frame)));
        _ = DeliverAsync();

        async Task DeliverAsync()
        {
            await foreach (var (due, frame) in held.Reader.ReadAllAsync(TestContext.Current.CancellationToken))
            {
                var wait = due - DateTime.UtcNow;
                if (wait > TimeSpan.Zero) await Task.Delay(wait);
                socket.Send(frame.Binary!);
            }
        }
    });

    /// <summary>Presses the footer's version once and waits for its window. The circuit answers in
    /// order, so by then the page shows every earlier press.</summary>
    public static async Task WaitForLateRedrawsAsync(IPage page)
    {
        await page.GetByTestId("app-version").ClickAsync();
        await Expect(page.GetByTestId("app-update-dialog")).ToBeVisibleAsync(new() { Timeout = 30_000 });
    }
}
