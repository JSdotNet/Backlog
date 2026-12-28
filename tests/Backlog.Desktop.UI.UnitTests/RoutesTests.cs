using Backlog.Desktop.UI.Shell;

using Bunit;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>The router root of a desktop window.</summary>
public sealed class RoutesTests
{
    private const string PageAddress = "/routes-tests-page";

    /// <summary>The root can be drawn again while its window closes, when the window's services can no
    /// longer be asked for anything. It still names the window and still finds the host's own page.</summary>
    [Fact]
    public async Task The_root_still_redraws_once_the_windows_services_are_gone()
    {
        using var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var window = new ClosingWindow();
        var current = new CurrentShellWindow();
        window.Add(context.Services, current);
        window.Add(context.Services, new AdditionalRouteAssemblies([typeof(RoutesTests).Assembly]));
        context.Services.GetRequiredService<NavigationManager>().NavigateTo(PageAddress);

        var root = context.Render<Routes>(parameters => parameters.Add(routes => routes.WindowKey, "first"));
        Assert.Equal("The host's own page", root.Find("h1").TextContent);

        window.Close();
        root.Render(parameters => parameters.Add(routes => routes.WindowKey, "second"));

        Assert.Equal("second", current.Key);
        Assert.Equal("The host's own page", root.Find("h1").TextContent);
        var failure = context.Renderer.UnhandledException;
        Assert.False(failure.IsCompleted, failure.IsCompleted ? $"The redraw failed: {await failure}" : null);
    }

    /// <summary>A page only this assembly carries, in a layout of its own so the shell is not composed.</summary>
    [Route(PageAddress)]
    [Layout(typeof(BareLayout))]
    public sealed class HostPage : ComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder) =>
            builder.AddMarkupContent(0, "<h1>The host's own page</h1>");
    }

    public sealed class BareLayout : LayoutComponentBase
    {
        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, Body);
    }
}
