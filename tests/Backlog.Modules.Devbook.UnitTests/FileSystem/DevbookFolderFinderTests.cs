namespace Backlog.Modules.Devbook.UnitTests.FileSystem;

/// <summary>Which folder on disk a pick in the Devbook menu stands for, against a real
/// folder.</summary>
public sealed class DevbookFolderFinderTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("devbook-folder-finder-tests");
    private readonly DevbookFolderFinder _finder = new();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void No_path_beneath_the_area_is_the_area_itself(string? relativePath)
    {
        var found = _finder.Find(Location(".domain", _temp.Path), relativePath);

        Assert.Equal(new DevbookFoundFolder(DevbookFoundFolderState.Found, _temp.Path), found);
    }

    [Fact]
    public void An_area_folder_that_is_gone_is_missing_and_names_where_it_was_expected()
    {
        var gone = _temp.Combine("gone");

        Assert.Equal(new DevbookFoundFolder(DevbookFoundFolderState.Missing, gone), _finder.Find(Location(".domain", gone)));
    }

    [Fact]
    public void A_folder_beneath_the_area_is_found()
    {
        var target = Create("intake", "drafts");

        Assert.Equal(
            new DevbookFoundFolder(DevbookFoundFolderState.Found, target),
            _finder.Find(Location(".domain", _temp.Path), "intake/drafts"));
    }

    [Fact]
    public void A_folder_beneath_the_area_that_is_not_there_is_missing()
    {
        Assert.Equal(
            new DevbookFoundFolder(DevbookFoundFolderState.Missing, _temp.Combine("intake")),
            _finder.Find(Location(".domain", _temp.Path), "intake"));
    }

    /// <summary>The sibling exists and shares the area's name as a prefix, so neither
    /// existence nor a bare prefix match may let it through.</summary>
    [Theory]
    [InlineData("../domain-private")]
    [InlineData("intake/../../domain-private")]
    public void A_path_that_leaves_the_area_is_outside_it_even_where_a_folder_exists(string relativePath)
    {
        var root = Create("domain");
        Create("domain-private");

        Assert.Equal(DevbookFoundFolderState.OutsideRoot, _finder.Find(Location(".domain", root), relativePath).State);
    }

    [Theory]
    [InlineData(".agent", ".agents")]
    [InlineData(".agent/guides", ".agents/guides")]
    public void The_instructions_agent_folder_falls_back_to_agents(string relativePath, string expected)
    {
        Create(".agents", "guides");

        Assert.Equal(
            new DevbookFoundFolder(DevbookFoundFolderState.Found, Path.GetFullPath(_temp.Combine(expected))),
            _finder.Find(Location("instructions", _temp.Path), relativePath));
    }

    [Fact]
    public void An_agent_folder_that_is_there_wins_over_agents()
    {
        Create(".agents");
        var agent = Create(".agent");

        Assert.Equal(agent, _finder.Find(Location("instructions", _temp.Path), ".agent").FullPath);
    }

    [Fact]
    public void With_neither_agent_folder_the_missing_one_is_the_one_asked_for()
    {
        Assert.Equal(
            new DevbookFoundFolder(DevbookFoundFolderState.Missing, _temp.Combine(".agent")),
            _finder.Find(Location("instructions", _temp.Path), ".agent"));
    }

    [Fact]
    public void Only_the_instructions_fall_back_to_agents()
    {
        Create(".agents");

        Assert.Equal(DevbookFoundFolderState.Missing, _finder.Find(Location(".domain", _temp.Path), ".agent").State);
    }

    public void Dispose() => _temp.Dispose();

    private string Create(params string[] segments)
    {
        var path = Path.Combine([_temp.Path, .. segments]);
        Directory.CreateDirectory(path);
        return path;
    }

    private static DevbookFolderLocation Location(string key, string fullPath) =>
        new(key, true, null, null, null, fullPath);
}
