using Backlog.Desktop.UI.Shell;
using Backlog.Tests;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A demo's New window over the head's windows (local ADR 0043 §4, §6): one more
/// window on <c>devbook-demo</c> with exactly the surface's keys, and the window
/// titled where the head named it.
/// </summary>
public sealed class ShellDevbookDemoWindowsTests
{
    [Fact]
    public void A_demo_opens_another_window_on_the_demo_surface_with_its_repository_page_demo_and_place()
    {
        var windows = new RecordingShellWindows();
        var demos = new ShellDevbookDemoWindows(windows, new CurrentShellWindow());

        demos.Open("backlog", "tasks/features.md", ".domain/tasks/features.demo.html", "walkthrough/capture");
        demos.Open("backlog", "tasks/features.md", ".domain/tasks/features.demo.html", "walkthrough/capture");

        Assert.Equal(2, windows.Opened.Count);
        var (surfaceId, query) = windows.Opened[0];
        Assert.Equal("devbook-demo", surfaceId);
        Assert.Equal(
            new Dictionary<string, string>
            {
                ["repo"] = "backlog",
                ["page"] = "tasks/features.md",
                ["demo"] = ".domain/tasks/features.demo.html",
                ["place"] = "walkthrough/capture",
            },
            query);
    }

    [Fact]
    public void A_demo_with_no_place_opens_without_a_place_key()
    {
        var windows = new RecordingShellWindows();

        new ShellDevbookDemoWindows(windows, null).Open("backlog", "tasks", ".domain/tasks/demo.html", null);

        Assert.Equal(["demo", "page", "repo"], windows.Opened.Single().Query.Keys.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void The_Brain_is_written_as_brain()
    {
        var windows = new RecordingShellWindows();

        new ShellDevbookDemoWindows(windows, null).Open(BrainScope.Value, "tasks", ".domain/tasks/demo.html", null);

        Assert.Equal("brain", windows.Opened.Single().Query["repo"]);
    }

    [Theory]
    [InlineData("demo-window-1", true)]
    [InlineData(null, false)]
    public void The_window_is_titled_only_where_the_head_named_it(string? key, bool titled)
    {
        var windows = new RecordingShellWindows();

        new ShellDevbookDemoWindows(windows, new CurrentShellWindow { Key = key }).SetTitle("features.demo.html");

        Assert.Equal(titled ? ["features.demo.html"] : [], windows.Titles.Values);
    }

    [Fact]
    public void A_host_without_windows_cannot_open_a_demo_window()
    {
        Assert.False(new ShellDevbookDemoWindows(null, null).CanOpen);
        Assert.True(new ShellDevbookDemoWindows(new RecordingShellWindows(), null).CanOpen);
    }
}
