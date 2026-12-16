using Backlog.Infrastructure.GitHub;

namespace Backlog.Infrastructure.GitHub.UnitTests;

/// <summary>
/// Which identity hue each repository wears, and where that choice is kept.
/// <para>
/// Asserted here rather than on any one screen because the whole point of moving the
/// choice out of the roadmap plan is that there is one answer — see
/// <c>.devbook/design/color-scheme.md#band-identity-tokens</c>. A test per surface would be
/// four tests of four answers.
/// </para>
/// </summary>
public class RepositoryColourTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("repository-colour-tests");

    private GitHubSettingsStore Store() => new(_temp.Combine("github.json"));

    private static GitHubRepositoryRef Repository(string alias, int? colour = null) =>
        new(alias, "JSdotNet", alias) { Colour = colour };

    // --- Resolution -----------------------------------------------------------

    [Fact]
    public void ARepositoryNobodyHasColouredTakesItsPosition()
    {
        var resolved = RepositoryColours.Resolve([Repository("one"), Repository("two"), Repository("three")]);

        Assert.Equal(1, resolved["one"]);
        Assert.Equal(2, resolved["two"]);
        Assert.Equal(3, resolved["three"]);
    }

    [Fact]
    public void AChosenColourWins()
    {
        var resolved = RepositoryColours.Resolve([Repository("one", 4), Repository("two", 2)]);

        Assert.Equal(4, resolved["one"]);
        Assert.Equal(2, resolved["two"]);
    }

    [Fact]
    public void AnAutomaticColourStepsOverTheOnesAlreadyClaimed()
    {
        // Otherwise the repository beside a deliberately-coloured one lands on the very
        // hue that choice was making room for.
        var resolved = RepositoryColours.Resolve([Repository("one"), Repository("two", 1), Repository("three")]);

        Assert.Equal(2, resolved["one"]);
        Assert.Equal(1, resolved["two"]);
        Assert.Equal(3, resolved["three"]);
    }

    [Fact]
    public void PastFiveTheHuesWrap()
    {
        var many = Enumerable.Range(1, 7).Select(index => Repository($"repo{index}")).ToList();

        var resolved = RepositoryColours.Resolve(many);

        // A sixth repository repeats the first hue rather than growing the set, which
        // the design section allows because the hue is not the identifier — the alias
        // beside it is.
        Assert.Equal(1, resolved["repo6"]);
        Assert.Equal(2, resolved["repo7"]);
        Assert.All(resolved.Values, colour => Assert.InRange(colour, 1, RepositoryColours.Available));
    }

    [Fact]
    public void EveryRepositoryGetsAHue()
    {
        var resolved = RepositoryColours.Resolve([Repository("one"), Repository("two", 3)]);

        Assert.Equal(2, resolved.Count);
    }

    // --- Storage --------------------------------------------------------------

    [Fact]
    public void AColourIsPersistedAsSoonAsItIsChosen()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog")]).Value);

        Assert.IsType<Ok>(store.SetRepositoryColour("backlog", 3).Value);

        // Read back through a second store over the same file: the house rule is no
        // save button, so the choice has to be on disk already.
        Assert.Equal(3, Store().Current.Find("backlog")!.Colour);
    }

    [Fact]
    public void AColourCanBeGivenBack()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryColour("backlog", 3).Value);

        Assert.IsType<Ok>(store.SetRepositoryColour("backlog", null).Value);

        Assert.Null(Store().Current.Find("backlog")!.Colour);

        // And the repository still has a hue — clearing the choice returns it to the
        // automatic one rather than leaving it colourless.
        Assert.Equal(1, Store().Current.ColourFor("backlog"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(-1)]
    public void AColourOutsideTheSanctionedSetIsRefused(int colour)
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog")]).Value);

        Assert.IsType<Failure>(store.SetRepositoryColour("backlog", colour).Value);
        Assert.Null(store.Current.Find("backlog")!.Colour);
    }

    [Fact]
    public void AStoredColourOutsideTheSetIsDroppedOnLoad_NotClamped()
    {
        var store = Store();

        // Straight into the file the way a hand edit would put it there.
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog") with { Colour = 9 }]).Value);

        // Clamping would hand somebody a hue they never chose and make it look like a
        // choice they had made.
        Assert.Null(Store().Current.Find("backlog")!.Colour);
    }

    [Fact]
    public void ColouringARepositoryThatIsNoLongerConfiguredIsRefused()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog")]).Value);

        Assert.IsType<Failure>(store.SetRepositoryColour("gone", 2).Value);
    }

    [Fact]
    public void RetypingTheRepositoryListKeepsTheColours()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryColour("backlog", 5).Value);

        // What Settings does when somebody edits the text box: the whole list is
        // committed again, and everything configured per repository has to survive it.
        var (repositories, errors) = GitHubSettings.ParseText("backlog = JSdotNet/Backlog\ndocs = JSdotNet/Docs");
        Assert.Empty(errors);
        Assert.IsType<Ok>(store.SetRepositories(repositories).Value);

        Assert.Equal(5, store.Current.Find("backlog")!.Colour);
    }

    [Fact]
    public void AnAliasThatNamesNothingConfiguredHasNoColour()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog")]).Value);

        Assert.Null(store.Current.ColourFor("nowhere"));
    }

    // --- The visualization gate -----------------------------------------------
    //
    // Whether the hues are drawn at all is a separate question from which hue a
    // repository wears, and it is answered in the same place for the same reason: a
    // surface that decided for itself would be a second answer. So the store keeps both
    // the choice and the visibility, and hands out a gated view of the choice.

    [Fact]
    public void TheVisualizationIsOffUntilSomebodyTurnsItOn()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog"), Repository("docs")]).Value);

        // Off is the first-run answer rather than a migration step: the identity hue is
        // an opt-in layer over a workspace that reads perfectly well without it.
        Assert.False(store.Current.ShowRepositoryColours);
        Assert.Empty(store.Current.VisibleColours());
        Assert.Null(store.Current.VisibleColourFor("backlog"));
    }

    [Fact]
    public void ASettingsFileWrittenBeforeTheToggleExistedReadsAsOff()
    {
        var path = _temp.Combine("github.json");

        // Exactly what a build from before this change left on disk: no property at all.
        File.WriteAllText(
            path,
            """
            {
              "repositories": [ { "id": "JSdotNet/Backlog", "cloneDirectory": "/tmp/backlog-clone" } ],
              "apiEndpoint": "https://api.github.com"
            }
            """);

        var store = new GitHubSettingsStore(path);

        Assert.False(store.Current.ShowRepositoryColours);
    }

    [Fact]
    public void WithTheVisualizationOnTheSurfacesSeeExactlyTheResolvedColours()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog", 4), Repository("docs")]).Value);
        Assert.IsType<Ok>(store.SetShowRepositoryColours(true).Value);

        // The gate decides whether the answer is handed over, never what the answer is.
        Assert.Equal(store.Current.Colours(), store.Current.VisibleColours());
        Assert.Equal(4, store.Current.VisibleColourFor("backlog"));
        Assert.Equal(store.Current.ColourFor("docs"), store.Current.VisibleColourFor("docs"));
    }

    [Fact]
    public void TurningTheVisualizationOnLastsPastARestart()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog")]).Value);

        Assert.IsType<Ok>(store.SetShowRepositoryColours(true).Value);

        // A second store over the same file is what the next launch does, and the house
        // rule is no save button: it has to be on disk already.
        Assert.True(Store().Current.ShowRepositoryColours);
    }

    [Fact]
    public void TurningTheVisualizationOffAgainLastsToo()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog")]).Value);
        Assert.IsType<Ok>(store.SetShowRepositoryColours(true).Value);

        Assert.IsType<Ok>(store.SetShowRepositoryColours(false).Value);

        Assert.False(Store().Current.ShowRepositoryColours);
    }

    [Fact]
    public void ChangingTheVisualizationAnnouncesItself()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog")]).Value);

        var announced = 0;
        store.Changed += () => announced++;

        Assert.IsType<Ok>(store.SetShowRepositoryColours(true).Value);

        // Every surface reading the gated answer is already on screen when it flips, and
        // the ones that read per load rather than per render — the roadmap band — only
        // redraw because they are told.
        Assert.Equal(1, announced);
    }

    [Fact]
    public void RetypingTheRepositoryListKeepsTheVisualizationOn()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog")]).Value);
        Assert.IsType<Ok>(store.SetShowRepositoryColours(true).Value);

        var (repositories, errors) = GitHubSettings.ParseText("backlog = JSdotNet/Backlog\ndocs = JSdotNet/Docs");
        Assert.Empty(errors);
        Assert.IsType<Ok>(store.SetRepositories(repositories).Value);

        // A save path that wrote the settings without carrying this forward would turn
        // somebody's visualization off behind their back the next time they edited the
        // repository list.
        Assert.True(store.Current.ShowRepositoryColours);
        Assert.True(Store().Current.ShowRepositoryColours);
    }

    [Fact]
    public void ChoosingAColourKeepsTheVisualizationOn()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog")]).Value);
        Assert.IsType<Ok>(store.SetShowRepositoryColours(true).Value);

        Assert.IsType<Ok>(store.SetRepositoryColour("backlog", 3).Value);

        Assert.True(Store().Current.ShowRepositoryColours);
    }

    [Fact]
    public void EveryOtherSavePathKeepsTheVisualizationOn()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog"), Repository("docs")]).Value);
        Assert.IsType<Ok>(store.SetShowRepositoryColours(true).Value);

        Assert.IsType<Ok>(store.SetRepositoryToken("backlog", "ghp_token").Value);
        Assert.IsType<Ok>(store.SetCloneDirectory("backlog", _temp.Combine("clone")).Value);
        Assert.IsType<Ok>(store.SetApiEndpoint("https://github.example/api/v3").Value);
        Assert.IsType<Ok>(store.RemoveRepository("docs").Value);

        Assert.True(Store().Current.ShowRepositoryColours);
    }

    /// <summary>
    /// The hue is part of what a repository is, so it is kept with the identity in
    /// the workspace folder rather than per machine. Two installs are two per-user
    /// files over one synced root, which is exactly the arrangement the split
    /// exists for.
    /// <para>
    /// It could not be otherwise: <see cref="RepositoryColours.Resolve"/> takes an
    /// unchosen hue from list position, so the answer already depends on the
    /// shared ordered list. A per-install hue would mean the same repository
    /// wearing two colours, which is the several-answers-to-one-question that
    /// <c>.devbook/design/color-scheme.md#band-identity-tokens</c> exists to forbid.
    /// </para>
    /// </summary>
    [Fact]
    public void A_colour_chosen_here_is_the_colour_on_another_install()
    {
        var here = Store();
        Assert.IsType<Ok>(here.SetRepositories([Repository("backlog"), Repository("docs")]).Value);
        Assert.IsType<Ok>(here.SetRepositoryColour("docs", 4).Value);

        // A second install: its own per-user file, the same workspace folder.
        var there = new GitHubSettingsStore(_temp.Combine("another-install", "github.json"), () => _temp.Path);

        Assert.Equal(4, there.Current.Find("docs")!.Colour);

        // And the whole resolved answer matches, not only the one chosen hue — the
        // automatic hues depend on list position, which is shared too.
        Assert.Equal(here.Current.Colours(), there.Current.Colours());
    }

    [Fact]
    public void TheChoiceItselfIsStillReadableWhileTheVisualizationIsOff()
    {
        var store = Store();
        Assert.IsType<Ok>(store.SetRepositories([Repository("backlog")]).Value);
        Assert.IsType<Ok>(store.SetRepositoryColour("backlog", 2).Value);

        // Settings' own swatches are the one control whose subject *is* the colour, so
        // they read the ungated answer and keep showing the choice with the
        // visualization off.
        Assert.Equal(2, store.Current.Find("backlog")!.Colour);
        Assert.Equal(2, store.Current.ColourFor("backlog"));
        Assert.Equal(2, store.Current.Colours()["backlog"]);
    }

    public void Dispose()
    {
        _temp.Dispose();
        GC.SuppressFinalize(this);
    }
}
