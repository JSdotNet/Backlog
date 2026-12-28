using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Brain and the Devbook as surfaces of their own (local ADR 0098 §2, §4 and §6): what the
/// window of each offers, and the older way of naming the Brain that reads as it.
/// </summary>
public sealed class BrainSurfaceRegistrationTests
{
    [Fact]
    public void The_brain_has_one_window_without_repository_controls()
    {
        Assert.True(Catalog().TryGet("brain", out var brain));

        Assert.Equal(new ShellSurfaceWindow(Single: true, RepositoryChips: false, ShowInMainWindow: false, Served: true), brain.Window);
    }

    [Fact]
    public void A_devbook_window_shows_one_repository_and_goes_nowhere_else()
    {
        Assert.True(Catalog().TryGet("devbook", out var devbook));

        Assert.Equal(new ShellSurfaceWindow(ShowInMainWindow: false, OneRepository: true, Served: true), devbook.Window);
    }

    [Theory]
    [InlineData("brain", "work/plan.md", "brain", "chapter=work/plan.md")]
    [InlineData("brain", null, "brain", "")]
    [InlineData("brain", "", "brain", "chapter=")]
    [InlineData("JSdotNet/Backlog", "a.md", "devbook", "chapter=a.md;scope=JSdotNet/Backlog")]
    [InlineData(null, "a.md", "devbook", "chapter=a.md")]
    public void The_devbook_on_the_brain_reads_as_the_brain_and_on_a_repository_stays_the_devbook(
        string? scope, string? chapter, string surfaceId, string expected)
    {
        var query = new Dictionary<string, string>();
        if (chapter is not null) query["chapter"] = chapter;
        if (scope is not null) query["scope"] = scope;

        var read = Catalog().Read("devbook", query);

        Assert.Equal(surfaceId, read.SurfaceId);
        Assert.Equal(expected, string.Join(';', read.Query.Select(pair => $"{pair.Key}={pair.Value}")));
    }

    private static ISurfaceCatalog Catalog()
    {
        var registered = new ServiceCollection().AddShellSurfaces()
            .Select(descriptor => descriptor.ImplementationInstance)
            .ToList();
        var surfaces = registered.OfType<ShellSurface>().Where(surface => surface.Id is "devbook" or "brain");
        using var temp = new TemporaryDirectory("backlog-brain-surface-tests");
        return new SurfaceCatalog(
            surfaces,
            new AppFeatureSettingsStore(AppFeatures.All, temp.Combine("features.json")),
            registered.OfType<OlderSurfaceId>());
    }
}
