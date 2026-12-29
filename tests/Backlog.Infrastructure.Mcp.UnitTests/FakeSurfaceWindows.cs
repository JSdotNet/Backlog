using Backlog.SharedKernel;

namespace Backlog.Infrastructure.Mcp.UnitTests;

/// <summary>
/// An <see cref="ISurfaceWindowHost"/> that records what it was asked, with a native
/// window or without one, and a web page served or not.
/// </summary>
internal sealed class FakeSurfaceWindows(bool nativeWindows = true, int? listenerPort = 5757) : ISurfaceWindowHost
{
    /// <summary>The feature a test switches off to take <c>roadmap</c> out of the catalog.</summary>
    public const string RoadmapFeature = "roadmap";

    /// <summary>The feature a test switches off to take the older id <c>factory</c> out of
    /// the catalog.</summary>
    public const string FactoryFeature = "factory";

    public List<(string SurfaceId, IReadOnlyDictionary<string, string> Query)> Opened { get; } = [];

    public List<(string SurfaceId, IReadOnlyDictionary<string, string> Query)> Linked { get; } = [];

    public Task<bool> TryOpenWindowAsync(string surfaceId, IReadOnlyDictionary<string, string> query)
    {
        if (!nativeWindows) return Task.FromResult(false);

        Opened.Add((surfaceId, query));
        return Task.FromResult(true);
    }

    /// <summary>The caller each web link was minted for, in the order asked.</summary>
    public List<string> Callers { get; } = [];

    public Uri? WebLink(string surfaceId, IReadOnlyDictionary<string, string> query, string caller)
    {
        if (listenerPort is not { } port) return null;

        Linked.Add((surfaceId, query));
        Callers.Add(caller);
        return new Uri($"http://localhost:{port}" + SurfaceLink.Path(surfaceId, query.Append(new("t", "token"))));
    }

    /// <summary>
    /// A catalog of the surfaces the desktop registers, with the keys each takes: Tasks,
    /// Board, the Roadmap behind <see cref="RoadmapFeature"/>, the Devbook, which the older id
    /// <c>factory</c> opens on its tab, the Brain, which has one window and is what the
    /// Devbook with <c>scope=brain</c> reads as, and the Calendar, Events and Insights, which have one window too.
    /// </summary>
    public static SurfaceCatalog Catalog(FakeAppFeatureSettings? features = null) =>
        new(
            [
                new ShellSurface("tasks", "Tasks", ShellSurfaceGroup.View, 0, typeof(object), QueryKeys: ["plan", "linked", "entry"]),
                new ShellSurface("board", "Board", ShellSurfaceGroup.View, 3, typeof(object), QueryKeys: ["plan", "linked"]),
                new ShellSurface("roadmap", "Roadmap", ShellSurfaceGroup.View, 1, typeof(object), RoadmapFeature, ["plan"]),
                new ShellSurface("devbook", "Devbook", ShellSurfaceGroup.Takeover, 0, typeof(object), QueryKeys: ["chapter", "tab", "scope", "request"]),
                new ShellSurface("brain", "Brain", ShellSurfaceGroup.Takeover, 1, typeof(object), QueryKeys: ["chapter"])
                {
                    Window = new ShellSurfaceWindow(Single: true),
                },
                new ShellSurface("calendar", "Calendar", ShellSurfaceGroup.Takeover, 2, typeof(object))
                {
                    Window = new ShellSurfaceWindow(Single: true),
                },
                new ShellSurface("events", "Events", ShellSurfaceGroup.Takeover, 3, typeof(object), QueryKeys: ["event"])
                {
                    Window = new ShellSurfaceWindow(Single: true),
                },
                new ShellSurface("insights", "Insights", ShellSurfaceGroup.Takeover, 4, typeof(object), QueryKeys: ["tab"])
                {
                    Window = new ShellSurfaceWindow(Single: true),
                },
            ],
            features ?? Everything(),
            [
                new OlderSurfaceId("factory", "devbook", new Dictionary<string, string> { ["tab"] = "factory" }, FactoryFeature),
                new OlderSurfaceId("devbook", "brain", new Dictionary<string, string>()) { Asked = new Dictionary<string, string> { ["scope"] = "brain" } },
            ]);

    private static FakeAppFeatureSettings Everything() => new(RoadmapFeature, FactoryFeature);
}
