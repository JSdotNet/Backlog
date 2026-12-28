namespace Backlog.SharedKernel.UnitTests;

/// <summary>
/// The catalog the shell reads its surfaces from (local ADR 0098 §2): ordered by
/// group then <see cref="ShellSurface.Order"/>, filtered by each surface's feature,
/// refusing a duplicate id, and answering "not available" for an id it cannot offer.
/// </summary>
public class SurfaceCatalogTests
{
    private sealed class First;
    private sealed class Second;

    private static ShellSurface Surface(string id, ShellSurfaceGroup group, int order, string? featureKey = null) =>
        new(id, id, group, order, typeof(First), featureKey);

    [Fact]
    public void Surfaces_AreOrderedByGroupThenOrder_ViewsFirst()
    {
        var catalog = new SurfaceCatalog(
            [
                Surface("dashboard", ShellSurfaceGroup.Takeover, 20),
                Surface("roadmap", ShellSurfaceGroup.View, 20),
                Surface("devbook", ShellSurfaceGroup.Takeover, 10),
                Surface("tasks", ShellSurfaceGroup.View, 10),
            ],
            new Features());

        Assert.Equal(["tasks", "roadmap", "devbook", "dashboard"], catalog.Surfaces.Select(surface => surface.Id));
    }

    [Fact]
    public void ASurfaceThatIsAnotherWhileItsFeatureIsOff_IsOfferedAsThatOneUntilTheFeatureIsOnAgain()
    {
        var features = new Features("atlas-flag");
        var catalog = new SurfaceCatalog(
            [Surface("atlas", ShellSurfaceGroup.Takeover, 10, "atlas-flag") with { WhileOff = Surface("atlas", ShellSurfaceGroup.Takeover, 10) with { Title = "Off" } }],
            features);

        Assert.Equal("Off", Assert.Single(catalog.Surfaces).Title);
        Assert.True(catalog.TryGet("atlas", out var off));
        Assert.Equal("Off", off.Title);

        features.Disabled.Clear();

        Assert.True(catalog.TryGet("atlas", out var on));
        Assert.NotEqual("Off", on.Title);
        Assert.Same(on, Assert.Single(catalog.Surfaces));
    }

    [Fact]
    public void ASurfaceWhoseFeatureIsOff_IsLeftOutAndNotAvailable_UntilTheFeatureIsOnAgain()
    {
        var features = new Features("devbook-flag");
        var catalog = new SurfaceCatalog(
            [
                Surface("tasks", ShellSurfaceGroup.View, 10),
                Surface("devbook", ShellSurfaceGroup.Takeover, 10, "devbook-flag"),
            ],
            features);

        Assert.Equal(["tasks"], catalog.Surfaces.Select(surface => surface.Id));
        Assert.False(catalog.TryGet("devbook", out _));

        features.Disabled.Clear();

        Assert.Equal(["tasks", "devbook"], catalog.Surfaces.Select(surface => surface.Id));
        Assert.True(catalog.TryGet("devbook", out var devbook));
        Assert.Equal("devbook", devbook.Id);
    }

    [Fact]
    public void ASecondSurfaceWithAnIdAlreadyRegistered_IsRefused()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new SurfaceCatalog(
            [
                Surface("devbook", ShellSurfaceGroup.Takeover, 10),
                new ShellSurface("devbook", "Other", ShellSurfaceGroup.Takeover, 20, typeof(Second)),
            ],
            new Features()));

        Assert.Contains("'devbook'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnUnknownId_IsNotAvailable()
    {
        var catalog = new SurfaceCatalog([Surface("devbook", ShellSurfaceGroup.Takeover, 10)], new Features());

        Assert.False(catalog.TryGet("nowhere", out var surface));
        Assert.Null(surface);
    }

    [Fact]
    public void TheReservedProposalsId_IsNotAvailable_WhileNothingRegistersIt()
    {
        var catalog = new SurfaceCatalog([Surface("devbook", ShellSurfaceGroup.Takeover, 10)], new Features());

        Assert.False(catalog.TryGet(ShellSurface.ProposalsId, out _));
        Assert.DoesNotContain(catalog.Surfaces, surface => surface.Id == ShellSurface.ProposalsId);
    }

    [Theory]
    [InlineData("notes", "side=mine;page=a.md", "mine", "page=a.md")]
    [InlineData("notes", "side=theirs;page=a.md", "notes", "page=a.md;side=theirs")]
    [InlineData("notes", "", "notes", "")]
    [InlineData("mine", "page=a.md", "mine", "page=a.md")]
    [InlineData("nowhere", "page=a.md", "nowhere", "page=a.md")]
    public void ARequest_IsReadByTheSurfaceThatReadsItsOlderName_AndIsOtherwiseAsGiven(
        string surfaceId, string query, string readId, string readQuery)
    {
        ISurfaceCatalog catalog = new SurfaceCatalog([Surface("notes", ShellSurfaceGroup.Takeover, 10), Mine()], new Features(), [NotesOnMySide]);

        var read = catalog.Read(surfaceId, Parse(query));

        Assert.Equal(readId, read.SurfaceId);
        Assert.Equal(readQuery, string.Join(';', read.Query.OrderBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => $"{pair.Key}={pair.Value}")));
    }

    [Fact]
    public void AnOlderName_KeepsItsMeaning_WhileTheSurfaceThatReadsItIsNotOnOffer()
    {
        ISurfaceCatalog catalog = new SurfaceCatalog(
            [Surface("notes", ShellSurfaceGroup.Takeover, 10), Mine("mine-flag")],
            new Features("mine-flag"),
            [NotesOnMySide]);

        Assert.Equal("notes", catalog.Read("notes", Parse("side=mine")).SurfaceId);
    }

    [Fact]
    public void ARequestWithoutAQuery_IsReadWithAnEmptyOne()
    {
        ISurfaceCatalog catalog = new SurfaceCatalog([Mine()], new Features());

        Assert.Empty(catalog.Read("mine", null).Query);
    }

    private static ShellSurface Mine(string? featureKey = null) => Surface("mine", ShellSurfaceGroup.Takeover, 20, featureKey);

    /// <summary><c>notes</c> with <c>side=mine</c>, which is <c>mine</c> now.</summary>
    private static readonly OlderSurfaceId NotesOnMySide = new("notes", "mine", new Dictionary<string, string>())
    {
        Asked = new Dictionary<string, string> { ["side"] = "mine" },
    };

    [Fact]
    public void An_older_id_that_stands_for_another_older_one_is_read_through_both()
    {
        var catalog = new SurfaceCatalog(
            [Surface("notes", ShellSurfaceGroup.Takeover, 10), Mine()],
            new Features(),
            [NotesOnMySide, new OlderSurfaceId("diary", "notes", new Dictionary<string, string> { ["page"] = "today.md" })]);

        var read = catalog.Read("diary", Parse("side=mine"));

        Assert.Equal("mine", read.SurfaceId);
        Assert.Equal(new Dictionary<string, string> { ["page"] = "today.md" }, read.Query);
    }

    private static Dictionary<string, string> Parse(string query) =>
        query.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(pair => pair.Split('=')).ToDictionary(pair => pair[0], pair => pair[1]);

    private static readonly OlderSurfaceId Moved = new(
        "factory", "devbook", new Dictionary<string, string> { ["tab"] = "factory" }, "factory-flag");

    private static SurfaceCatalog WithAnOlderId(Features features) =>
        new([Surface("devbook", ShellSurfaceGroup.Takeover, 10)], features, [Moved]);

    [Fact]
    public void An_older_id_reads_as_its_surface_and_query()
    {
        var read = WithAnOlderId(new Features())
            .Read("factory", new Dictionary<string, string> { ["scope"] = "JSdotNet/Backlog", ["tab"] = "other" });

        Assert.Equal("devbook", read.SurfaceId);
        Assert.Equal(new Dictionary<string, string> { ["scope"] = "JSdotNet/Backlog", ["tab"] = "factory" }, read.Query);
    }

    [Fact]
    public void An_older_id_whose_feature_is_off_is_not_offered()
    {
        var catalog = WithAnOlderId(new Features("factory-flag"));
        var query = new Dictionary<string, string> { ["scope"] = "JSdotNet/Backlog" };

        var read = catalog.Read("factory", query);

        Assert.Equal("factory", read.SurfaceId);
        Assert.Equal(query, read.Query);
        Assert.False(catalog.TryGet(read.SurfaceId, out _));
    }

    [Theory]
    [InlineData("devbook")]
    [InlineData("nowhere")]
    [InlineData("Factory")]
    [InlineData("")]
    public void Any_other_id_reads_as_itself(string surfaceId)
    {
        var query = new Dictionary<string, string> { ["chapter"] = "a.md" };

        var read = WithAnOlderId(new Features()).Read(surfaceId, query);

        Assert.Equal(surfaceId, read.SurfaceId);
        Assert.Equal(query, read.Query);
    }

    [Fact]
    public void An_older_id_a_surface_already_has_is_refused()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new SurfaceCatalog(
            [Surface("devbook", ShellSurfaceGroup.Takeover, 10), Surface("factory", ShellSurfaceGroup.Takeover, 20)],
            new Features(),
            [Moved]));

        Assert.Contains("'factory'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void An_older_id_registered_twice_is_refused()
    {
        var error = Assert.Throws<InvalidOperationException>(() => new SurfaceCatalog(
            [Surface("devbook", ShellSurfaceGroup.Takeover, 10)], new Features(), [Moved, Moved]));

        Assert.Contains("'factory'", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheNavigator_RaisesTheRequestWithItsQuery_AndAnEmptyQueryWhenNoneIsGiven()
    {
        var navigator = new SurfaceNavigator();
        var requests = new List<SurfaceRequest>();
        navigator.ShowRequested += requests.Add;

        navigator.Show("devbook", new Dictionary<string, string> { ["chapter"] = "arc42/adr/0040.md" });
        navigator.Show("tasks");

        Assert.Collection(
            requests,
            first =>
            {
                Assert.Equal("devbook", first.SurfaceId);
                Assert.Equal("arc42/adr/0040.md", first.Value("chapter"));
            },
            second =>
            {
                Assert.Equal("tasks", second.SurfaceId);
                Assert.Empty(second.Query);
                Assert.Null(second.Value("entry"));
            });
    }

    private sealed class Features(params string[] disabled) : IAppFeatureSettings
    {
        public HashSet<string> Disabled { get; } = new(disabled, StringComparer.Ordinal);

        public event Action? Changed { add { } remove { } }

        public AppFeatureSettings Current => new();

        public string SettingsPath => string.Empty;

        public bool IsEnabled(string key) => !Disabled.Contains(key);

        public string? SetEnabled(string key, bool enabled) => null;
    }
}
