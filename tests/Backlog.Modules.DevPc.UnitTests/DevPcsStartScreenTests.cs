using Backlog.Modules.DevPc.UI.DevPcs;
using Backlog.Modules.DevPc.UnitTests.DevPcs;

using Bunit;

using Microsoft.Extensions.DependencyInjection;

namespace Backlog.Modules.DevPc.UnitTests;

/// <summary>Dev PCs' start screen making a new tool list, over real files and the app's own tools service.</summary>
/// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-the-start-screen-creates-a-list</remarks>
public sealed class DevPcsStartScreenTests : IDisposable
{
    private const string List = """{ "format": 2, "applications": [ { "id": "Vendor.Tool", "name": "Tool", "provider": "winget" } ] }""";

    private readonly CheckoutOnThisPc _checkout = new();
    private readonly BunitContext _context = DevPcsToolListTests.OverviewContext(new ToolsPaneTests.FakeDevToolService());

    public DevPcsStartScreenTests()
    {
        _context.Services.AddSingleton(_checkout.Folders);
        _context.Services.AddSingleton<IDevPcsSettingsStore>(_checkout.Settings);
        _context.Services.AddSingleton<IDevToolService>(_checkout.Tools);
        _context.Services.AddSingleton<IDevPcsToolList>(_checkout.Tools);
    }

    public void Dispose()
    {
        _context.Dispose();
        _checkout.Dispose();
    }

    [Fact]
    public void A_list_from_this_PC()
    {
        _checkout.RegisterServerWithToken("s3cret");
        var start = Create(_checkout.Folder, "devpcs-create-from-this-pc");

        Assert.StartsWith("Created a tool catalog", Said(start), StringComparison.Ordinal);
        Assert.Contains("tracker", File.ReadAllText(_checkout.ListPath), StringComparison.Ordinal);
        AssertUsed(start);
    }

    [Fact]
    public void An_empty_list()
    {
        _checkout.RegisterServerWithToken("s3cret");
        var start = Create(_checkout.Folder, "devpcs-create-empty");

        Assert.True(File.Exists(_checkout.ListPath));
        Assert.DoesNotContain("tracker", File.ReadAllText(_checkout.ListPath), StringComparison.Ordinal);
        AssertUsed(start);
    }

    [Theory]
    [InlineData("devpcs-create-from-this-pc")]
    [InlineData("devpcs-create-empty")]
    public void A_folder_that_has_a_list(string button)
    {
        _checkout.WriteList(List);

        var start = Create(_checkout.Folder, button);

        Assert.Equal($"{_checkout.Folder} already has a tool list. It was left as it was, and Dev PCs uses it now.", Said(start));
        Assert.Equal(List, File.ReadAllText(_checkout.ListPath));
        AssertUsed(start);
    }

    [Theory]
    [InlineData("devpcs-create-from-this-pc")]
    [InlineData("devpcs-create-empty")]
    public void A_folder_that_cannot_be_written(string button)
    {
        _checkout.BlockWriting();

        var start = Create(_checkout.Folder, button);

        Assert.StartsWith("No list was created. ", Said(start), StringComparison.Ordinal);
        Assert.Contains(".tools", Said(start), StringComparison.Ordinal);
        Assert.False(File.Exists(_checkout.ListPath));
        Assert.True(Continue(start).HasAttribute("disabled"));
        Assert.NotEmpty(start.FindAll("[data-testid='devpcs-create']"));
    }

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-a-failed-create-keeps-the-chosen-source</remarks>
    [Fact]
    public void A_mistyped_folder()
    {
        _checkout.GitHubList = List;
        var gone = Path.Combine(_checkout.Folder, "gone");

        var start = Create(gone, "devpcs-create-empty");

        AssertStillOnGitHub(start);
        Assert.Equal($"No list was created. There is no folder {gone}.", Said(start));
        Assert.Equal(gone, start.Find("[data-testid='devpcs-create-folder']").GetAttribute("value"));
    }

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-a-failed-create-keeps-the-chosen-source</remarks>
    [Fact]
    public void A_folder_that_takes_no_list()
    {
        _checkout.GitHubList = List;
        _checkout.BlockWriting();

        AssertStillOnGitHub(Create(_checkout.Folder, "devpcs-create-from-this-pc"));
    }

    [Fact]
    public void Another_source_chosen_clears_what_the_create_came_to()
    {
        var start = Create(_checkout.Folder, "devpcs-create-empty");

        start.Find("[data-testid='devpcs-source-github']").Click();

        start.WaitForAssertion(() => Assert.Empty(start.FindAll("[data-testid='devpcs-create-status']")));
    }

    [Fact]
    public void Another_folder_typed_clears_what_the_create_came_to()
    {
        var start = Create(_checkout.Folder, "devpcs-create-empty");

        start.Find("[data-testid='devpcs-source-path']").Input(@"C:\other");

        start.WaitForAssertion(() => Assert.Empty(start.FindAll("[data-testid='devpcs-create-status']")));
    }

    [Fact]
    public void The_list_read_again_clears_what_the_create_came_to()
    {
        var start = Create(_checkout.Folder, "devpcs-create-empty");

        start.Find("[data-testid='devpcs-start-check-list']").Click();

        start.WaitForAssertion(() => Assert.Empty(start.FindAll("[data-testid='devpcs-create-status']")));
    }

    /// <summary>A list that is there but cannot be read is neither replaced nor called missing.</summary>
    [Fact]
    public void A_list_that_cannot_be_read_stays_as_it_is()
    {
        _checkout.WriteList("{ not json");

        var start = Create(_checkout.Folder, "devpcs-create-empty");

        Assert.StartsWith("No list was created. The tool list is not valid JSON", Said(start), StringComparison.Ordinal);
        Assert.Equal("{ not json", File.ReadAllText(_checkout.ListPath));
        Assert.True(Continue(start).HasAttribute("disabled"));
    }

    [Fact]
    public void A_folder_that_does_not_exist_gets_no_list()
    {
        var gone = Path.Combine(_checkout.Folder, "gone");

        var start = Create(gone, "devpcs-create-empty");

        Assert.StartsWith("No list was created. ", Said(start), StringComparison.Ordinal);
        Assert.False(Directory.Exists(gone));
    }

    /// <summary>The list is read from the source the settings file names, so nothing is written while that
    /// file still names another one.</summary>
    [Fact]
    public void A_choice_that_cannot_be_saved_creates_nothing()
    {
        Directory.CreateDirectory(_checkout.Folders.Root);
        File.WriteAllText(_checkout.Folders.SettingsPath, "{ not json");

        var start = Create(_checkout.Folder, "devpcs-create-empty");

        Assert.StartsWith("No list was created, because this folder could not be saved", Said(start), StringComparison.Ordinal);
        Assert.False(File.Exists(_checkout.ListPath));
    }

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-a-catalog-created-from-this-machine-carries-no-secret</remarks>
    [Fact]
    public void A_server_with_a_token()
    {
        _checkout.RegisterServerWithToken("s3cret");

        Create(_checkout.Folder, "devpcs-create-from-this-pc");

        Assert.DoesNotContain("s3cret", File.ReadAllText(_checkout.ListPath), StringComparison.Ordinal);
    }

    /// <remarks>Requirement: .devbook/domain/dev-pc-management/requirements.md#requirement-creating-a-catalog-from-this-machine-says-what-it-left-out</remarks>
    [Fact]
    public void What_was_left_out()
    {
        _checkout.InstallProjectPlugin();

        var start = Create(_checkout.Folder, "devpcs-create-from-this-pc");

        Assert.Contains("1 Claude plugin installed only for a project", Said(start), StringComparison.Ordinal);
    }

    [Fact]
    public void The_import_set_aside_leaves_the_new_list_on_offer()
    {
        Assert.True(_checkout.Settings.Save(new DevPcsSettings { ImportOffered = true }));

        var start = _context.Render<DevPcsStartScreen>();

        Assert.Empty(start.FindAll("[data-testid='devpcs-start-import-open']"));
        Assert.Equal("false", start.Find("[data-testid='devpcs-start-create-open']").GetAttribute("aria-expanded"));
    }

    [Fact]
    public void No_folder_named_offers_no_create()
    {
        var start = _context.Render<DevPcsStartScreen>();

        start.Find("[data-testid='devpcs-start-create-open']").Click();

        Assert.True(start.Find("[data-testid='devpcs-create-from-this-pc']").HasAttribute("disabled"));
        Assert.True(start.Find("[data-testid='devpcs-create-empty']").HasAttribute("disabled"));
    }

    /// <summary>Opens the start screen on GitHub, asks for a list in <paramref name="folder"/> with
    /// <paramref name="button"/> and waits for the answer.</summary>
    private IRenderedComponent<DevPcsStartScreen> Create(string folder, string button)
    {
        var start = _context.Render<DevPcsStartScreen>();
        start.WaitForElement("[data-testid='devpcs-source-status']");

        start.Find("[data-testid='devpcs-start-create-open']").Click();
        start.Find("[data-testid='devpcs-create-folder']").Input(folder);
        start.Find($"[data-testid='{button}']").Click();
        start.WaitForElement("[data-testid='devpcs-create-status']");

        return start;
    }

    /// <summary>The checkout is the saved source, its list is the one read, and the first start can go on.</summary>
    private void AssertUsed(IRenderedComponent<DevPcsStartScreen> start)
    {
        var settings = _checkout.Settings.Load();
        Assert.Equal((ToolListSource.Checkout, _checkout.Folder), (settings.Source, settings.CheckoutPath));
        Assert.Contains("in the checkout. You can edit this list.", start.Find("[data-testid='devpcs-source-status']").TextContent, StringComparison.Ordinal);
        Assert.False(Continue(start).HasAttribute("disabled"));
        start.WaitForAssertion(() => Assert.Empty(start.FindAll("[data-testid='devpcs-create']")));
    }

    /// <summary>GitHub is the saved source and the one read, as before the create.</summary>
    private void AssertStillOnGitHub(IRenderedComponent<DevPcsStartScreen> start)
    {
        Assert.StartsWith("No list was created. ", Said(start), StringComparison.Ordinal);
        var settings = _checkout.Settings.Load();
        Assert.Equal((ToolListSource.GitHub, null), (settings.Source, settings.CheckoutPath));
        Assert.StartsWith("Found: 1 entry on GitHub", start.Find("[data-testid='devpcs-source-status']").TextContent.Trim(), StringComparison.Ordinal);
        Assert.False(Continue(start).HasAttribute("disabled"));
        Assert.NotEmpty(start.FindAll("[data-testid='devpcs-create']"));
    }

    private static AngleSharp.Dom.IElement Continue(IRenderedComponent<DevPcsStartScreen> start) =>
        start.Find("[data-testid='devpcs-start-continue']");

    private static string Said(IRenderedComponent<DevPcsStartScreen> start) =>
        start.Find("[data-testid='devpcs-create-status']").TextContent.Trim();
}
