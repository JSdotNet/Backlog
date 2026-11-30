namespace Backlog.UI.Components.UnitTests;

/// <summary>
/// A picture a host fetches itself: shown from memory once its bytes arrive, its name in its
/// place until then and when there are none — and never the bytes of a picture it no longer
/// shows. The centre reuses one image slot across notifications, so a slow load for the
/// notification picked before must not land on the one picked now.
/// </summary>
public sealed class HostedImageTests
{
    private static readonly byte[] Board = [0x89, 0x50, 0x4E, 0x47, 1];
    private static readonly byte[] Detail = [0x89, 0x50, 0x4E, 0x47, 2];

    [Fact]
    public void A_load_still_running_when_the_source_changes_never_shows_its_picture()
    {
        using var context = new BunitContext();
        var slow = new TaskCompletionSource<HostedImageContent?>(TaskCreationOptions.RunContinuationsAsynchronously);
        CancellationToken slowToken = default;

        var image = context.Render<HostedImage>(parameters => parameters
            .Add(p => p.Alt, "board.png")
            .Add(p => p.Source, "a/backlog-local-image:0")
            .Add(p => p.Load, token =>
            {
                slowToken = token;
                return slow.Task;
            }));

        image.Render(parameters => parameters
            .Add(p => p.Alt, "detail.png")
            .Add(p => p.Source, "b/backlog-local-image:0")
            .Add(p => p.Load, _ => Task.FromResult<HostedImageContent?>(new HostedImageContent("image/png", Detail))));

        image.WaitForAssertion(() => Assert.Equal(DataUri(Detail), image.Find("img").GetAttribute("src")));

        slow.SetResult(new HostedImageContent("image/png", Board));

        image.WaitForAssertion(() => Assert.True(slowToken.IsCancellationRequested));
        Assert.Equal(DataUri(Detail), image.Find("img").GetAttribute("src"));
        Assert.Equal("detail.png", image.Find("img").GetAttribute("alt"));
    }

    [Fact]
    public void A_load_that_answers_nothing_shows_the_name()
    {
        using var context = new BunitContext();

        var image = context.Render<HostedImage>(parameters => parameters
            .Add(p => p.Alt, "gone.png")
            .Add(p => p.Source, "gone")
            .Add(p => p.Load, _ => Task.FromResult<HostedImageContent?>(null)));

        Assert.Equal("gone.png", image.Find(".md-image--inert").TextContent);
        Assert.Empty(image.FindAll("img"));
    }

    private static string DataUri(byte[] bytes) => $"data:image/png;base64,{Convert.ToBase64String(bytes)}";
}
