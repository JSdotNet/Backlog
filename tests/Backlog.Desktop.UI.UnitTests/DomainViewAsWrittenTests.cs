using Backlog.Infrastructure.GitHub;

using Bunit;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Domain view's As written reading held across a repository switch. The pane
/// keeps the view mounted and the selected path when the repository changes, so the
/// same relative path can name another repository's copy of the file. That copy is
/// another file: a Compare baseline read from the first, or an edit mode opened on
/// it, must not carry over to it.
/// </summary>
public sealed class DomainViewAsWrittenTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    /// <summary>Each repository's chapter has a last commit of its own that differs
    /// from its working copy. Compared with its last commit in the first, then
    /// switched to the second: the comparison is closed and its baseline is back on
    /// As opened, and compared with the last commit again it is the second's own,
    /// never the first's.</summary>
    [Fact]
    public void Compare_does_not_carry_over_to_another_repositorys_copy_of_the_file()
    {
        using var harness = CreateHarness();

        var component = harness.Render(harness.First);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-chapter-file-compare']")), Patience);
        component.Find("[data-testid='domain-chapter-file-compare']").Click();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-chapter-file-baseline-committed']")), Patience);
        component.Find("[data-testid='domain-chapter-file-baseline-committed']").Click();
        component.WaitForAssertion(() => Assert.Contains(FirstCommit, Body(component), StringComparison.Ordinal), Patience);

        component.Render(parameters => parameters.Add(view => view.RepositoryAlias, harness.Second));

        component.WaitForAssertion(() => Assert.Contains("The second repository's map.", Body(component), StringComparison.Ordinal), Patience);
        component.WaitForAssertion(() => Assert.Equal("false", component.Find("[data-testid='domain-chapter-file-compare']").GetAttribute("aria-pressed")), Patience);
        Assert.DoesNotContain(FirstCommit, Body(component), StringComparison.Ordinal);

        component.Find("[data-testid='domain-chapter-file-compare']").Click();
        component.WaitForAssertion(() => Assert.Equal("true", component.Find("[data-testid='domain-chapter-file-baseline-opened']").GetAttribute("aria-pressed")), Patience);
        Assert.Equal("false", component.Find("[data-testid='domain-chapter-file-baseline-committed']").GetAttribute("aria-pressed"));
        component.Find("[data-testid='domain-chapter-file-baseline-committed']").Click();

        component.WaitForAssertion(() => Assert.Contains(SecondCommit, Body(component), StringComparison.Ordinal), Patience);
        Assert.DoesNotContain(FirstCommit, Body(component), StringComparison.Ordinal);
    }

    private const string FirstCommit = "What the first map said at its last commit.";
    private const string SecondCommit = "What the second map said at its last commit.";

    private static string Body(IRenderedComponent<DomainViewAsWritten> component) =>
        component.Find("[data-testid='domain-chapter-file']").TextContent;

    [Fact]
    public void An_open_editor_does_not_carry_over_to_another_repositorys_copy_of_the_file()
    {
        using var harness = CreateHarness();

        var component = harness.Render(harness.First);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-chapter-file-edit']")), Patience);
        component.Find("[data-testid='domain-chapter-file-edit']").Click();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("textarea")), Patience);

        component.Render(parameters => parameters.Add(view => view.RepositoryAlias, harness.Second));

        component.WaitForAssertion(() => Assert.Contains("The second repository's map.", component.Find("[data-testid='domain-chapter-file'] .file-view__body").TextContent, StringComparison.Ordinal), Patience);
        Assert.Empty(component.FindAll("textarea"));
    }

    /// <summary>.devbook/design/interaction-guidelines.md#scoped-loading</summary>
    [Fact]
    public async Task Text_saved_while_editing_stays_in_the_editor_when_the_folder_cannot_be_read_again()
    {
        using var harness = CreateHarness();
        var component = await RenderEditorAsync(harness);

        harness.Folders.MakeContentUnreadable(harness.First);
        await component.Find("textarea").InputAsync(new() { Value = Typed });
        await component.Find("textarea").BlurAsync(new());

        Assert.Empty(component.FindAll("[data-testid='domain-view-written-problem']"));
        Assert.Equal(Typed, component.Find("textarea").GetAttribute("value"));
        Assert.Equal("Saved", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim());
    }

    [Fact]
    public async Task Text_saved_on_leaving_the_editor_is_what_shows_and_what_edit_opens_when_the_folder_cannot_be_read()
    {
        using var harness = CreateHarness();
        var component = await RenderEditorAsync(harness);

        harness.Folders.MakeContentUnreadable(harness.First);
        await component.Find("textarea").InputAsync(new() { Value = Typed });
        await component.Find("[data-testid='domain-chapter-file-done']").ClickAsync(new());

        component.WaitForAssertion(() => Assert.Contains("Typed over the map.", Body(component), StringComparison.Ordinal), Patience);
        Assert.Empty(component.FindAll("textarea"));

        await component.Find("[data-testid='domain-chapter-file-edit']").ClickAsync(new());

        Assert.Equal(Typed, component.Find("textarea").GetAttribute("value"));
    }

    [Fact]
    public async Task Leaving_the_editor_of_a_file_another_program_holds_says_it_could_not_be_read()
    {
        using var harness = CreateHarness();
        var component = await RenderEditorAsync(harness);

        harness.Folders.MakeContentUnreadable(harness.First);
        await using var held = new FileStream(Path.Combine(FirstFolder(harness), "context-map.md"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await component.Find("[data-testid='domain-chapter-file-done']").ClickAsync(new());

        component.WaitForAssertion(() => Assert.Contains("The file could not be read", Problem(component), StringComparison.Ordinal), Patience);
    }

    [Fact]
    public async Task Leaving_the_editor_of_a_folder_that_is_gone_says_the_file_could_not_be_read()
    {
        using var harness = CreateHarness();
        var component = await RenderEditorAsync(harness);

        harness.Folders.MakeContentUnreadable(harness.First);
        Directory.Delete(FirstFolder(harness), recursive: true);
        await component.Find("[data-testid='domain-chapter-file-done']").ClickAsync(new());

        component.WaitForAssertion(() => Assert.Contains("The file could not be read", Problem(component), StringComparison.Ordinal), Patience);
    }

    /// <summary>The page's first chapter read is overtaken by a reference to its companion file.</summary>
    [Fact]
    public async Task A_companion_opened_before_the_page_was_in_stays_in_the_editor_when_the_folder_cannot_be_read_again()
    {
        using var harness = CreateHarness();
        AddPageWithCompanion(harness);
        var reader = new HeldChapterFileReader("domain.md");
        harness.Context.Services.AddSingleton<DevbookChapterFileReader>(reader);
        var component = harness.Render(harness.First, PagePath);
        await reader.Started.WaitAsync(Patience, TestContext.Current.CancellationToken);

        component.Render(parameters => parameters.Add(view => view.Focus, Companion));
        component.WaitForAssertion(() => Assert.Contains("The companion's rule.", Body(component), StringComparison.Ordinal), Patience);
        reader.Release();
        await component.Find("[data-testid='domain-chapter-file-edit']").ClickAsync(new());

        harness.Folders.MakeContentUnreadable(harness.First);
        await component.Find("textarea").InputAsync(new() { Value = Typed });
        await component.Find("textarea").BlurAsync(new());

        Assert.Empty(component.FindAll("[data-testid='domain-view-written-problem']"));
        Assert.Equal(Typed, component.Find("textarea").GetAttribute("value"));
    }

    [Fact]
    public async Task A_companion_opened_while_another_repository_is_read_does_not_hide_that_it_cannot_be()
    {
        using var harness = CreateHarness();
        AddPageWithCompanion(harness);
        var component = harness.Render(harness.First, PagePath);
        component.WaitForAssertion(() => Assert.Contains("The page's model.", Body(component), StringComparison.Ordinal), Patience);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        harness.Folders.MakeContentUnreadable(harness.Second, release.Task);

        component.Render(parameters => parameters.Add(view => view.RepositoryAlias, harness.Second));
        component.Render(parameters => parameters.Add(view => view.Focus, Companion));
        component.WaitForAssertion(() => Assert.Contains("The companion's rule.", Body(component), StringComparison.Ordinal), Patience);
        release.SetResult();

        component.WaitForAssertion(() => Assert.Contains("The file could not be read", Problem(component), StringComparison.Ordinal), Patience);
    }

    [Fact]
    public async Task A_companion_opened_once_the_folder_is_gone_leaves_the_message_that_it_cannot_be_read()
    {
        using var harness = CreateHarness();
        AddPageWithCompanion(harness);
        var component = harness.Render(harness.First, PagePath);
        component.WaitForAssertion(() => Assert.Contains("The page's model.", Body(component), StringComparison.Ordinal), Patience);
        harness.Folders.MakeContentUnreadable(harness.First);
        Directory.Delete(FirstFolder(harness), recursive: true);
        harness.Folders.NotifyContentChanged();
        component.WaitForAssertion(() => Assert.Contains("The file could not be read", Problem(component), StringComparison.Ordinal), Patience);

        // Awaited to its end: the message is already up, so waiting for it proves nothing.
        await component.InvokeAsync(() => component.Instance.SetParametersAsync(ParameterView.FromDictionary(new Dictionary<string, object?>
        {
            [nameof(DomainViewAsWritten.Focus)] = Companion
        })));

        Assert.Contains("The file could not be read", Problem(component), StringComparison.Ordinal);
    }

    private const string PagePath = "tasks/domain.md";

    private static readonly DevbookFocus Companion = new("rule", 1) { File = "tasks/domain.invariants.md" };

    private static void AddPageWithCompanion(Harness harness)
    {
        var context = Directory.CreateDirectory(Path.Combine(FirstFolder(harness), "tasks")).FullName;
        File.WriteAllText(Path.Combine(context, "domain.md"), "# Tasks\n\nThe page's model.\n");
        File.WriteAllText(Path.Combine(context, "domain.invariants.md"), "# Invariants\n\nThe companion's rule.\n");
    }

    private static string FirstFolder(Harness harness) => harness.Folders.Resolve(".domain", harness.First).FullPath!;

    [Fact]
    public void A_first_read_that_fails_says_the_file_could_not_be_read()
    {
        using var harness = CreateHarness();
        harness.Folders.MakeContentUnreadable(harness.First);

        var component = harness.Render(harness.First);

        component.WaitForAssertion(() => Assert.Contains("The file could not be read", Problem(component), StringComparison.Ordinal), Patience);
    }

    [Fact]
    public void Another_repository_that_cannot_be_read_does_not_keep_the_first_ones_file_on_screen()
    {
        using var harness = CreateHarness();
        var component = harness.Render(harness.First);
        component.WaitForAssertion(() => Assert.Contains("The first repository's map.", Body(component), StringComparison.Ordinal), Patience);

        harness.Folders.MakeContentUnreadable(harness.Second);
        component.Render(parameters => parameters.Add(view => view.RepositoryAlias, harness.Second));

        component.WaitForAssertion(() => Assert.Contains("The file could not be read", Problem(component), StringComparison.Ordinal), Patience);
        Assert.DoesNotContain("The first repository's map.", component.Markup, StringComparison.Ordinal);
    }

    private const string Typed = "# Context Map\n\nTyped over the map.\n";

    private static string Problem(IRenderedComponent<DomainViewAsWritten> component) =>
        component.Find("[data-testid='domain-view-written-problem']").TextContent;

    private static async Task<IRenderedComponent<DomainViewAsWritten>> RenderEditorAsync(Harness harness)
    {
        var component = harness.Render(harness.First);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-chapter-file-edit']")), Patience);
        await component.Find("[data-testid='domain-chapter-file-edit']").ClickAsync(new());
        component.WaitForAssertion(() => Assert.Single(component.FindAll("textarea")), Patience);
        return component;
    }

    /// <summary>The reading can redraw while its window closes, when the window's services can no
    /// longer be asked for anything.</summary>
    [Fact]
    public void Compare_still_opens_once_the_windows_services_are_gone()
    {
        using var harness = CreateHarness();
        var window = new ClosingWindow();
        window.Add(harness.Context.Services, harness.Folders);

        var component = harness.Render(harness.First);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='domain-chapter-file-compare']")), Patience);

        window.Close();
        component.Find("[data-testid='domain-chapter-file-compare']").Click();

        component.WaitForAssertion(() => Assert.Equal("true", component.Find("[data-testid='domain-chapter-file-compare']").GetAttribute("aria-pressed")), Patience);
    }

    private Harness CreateHarness()
    {
        var first = NewRoot("The first repository's map.");
        var second = NewRoot("The second repository's map.");

        var settings = new WorkspaceSettingsStore(Path.Combine(first, "store"));
        var gitHub = new GitHubSettingsStore(Path.Combine(first, "github", "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog\nfork = someone/Backlog");
        Assert.Empty(errors);
        var configured = repositories
            .Select((entry, index) => entry with { CloneDirectory = index == 0 ? first : second, DevbookFolders = DevbookFolderSetting.Defaults() })
            .ToList();
        Assert.Equal(2, configured.Count);
        Assert.IsType<Ok>(gitHub.SetRepositories(configured).Value);

        // Each repository's chapter was last committed as something else.
        var history = new StubGitFileHistory(path => GitFileAtRevisionResult.Committed(
            $"# Context Map\n\n{(path.StartsWith(first, StringComparison.OrdinalIgnoreCase) ? FirstCommit : SecondCommit)}\n"));

        var folders = new UnreadableDevbookFolderSource(new DevbookFolderSource(gitHub, settings));
        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        context.Services.AddSingleton(settings);
        context.Services.AddSingleton(gitHub);
        context.Services.AddSingleton<IDevbookFolderSource>(folders);
        context.Services.AddSingleton(new DomainDevbookStore(folders));
        context.Services.AddSingleton<DevbookChapterWriter>();
        context.Services.AddSingleton<IGitFileHistoryService>(history);

        return new Harness(context, folders, configured[0].Alias, configured[1].Alias);
    }

    private string NewRoot(string prose)
    {
        var temp = new TemporaryDirectory("backlog-domain-view-as-written");
        _temps.Add(temp);
        Directory.CreateDirectory(Path.Combine(temp.Path, ".domain"));
        File.WriteAllText(Path.Combine(temp.Path, ".domain", "context-map.md"), $"# Context Map\n\n```meta\nstatus: draft\n```\n\n{prose}\n");
        return temp.Path;
    }

    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }

    private sealed record Harness(BunitContext Context, UnreadableDevbookFolderSource Folders, string First, string Second) : IDisposable
    {
        public IRenderedComponent<DomainViewAsWritten> Render(string alias, string path = "context-map.md") =>
            Context.Render<DomainViewAsWritten>(parameters => parameters
                .Add(view => view.RepositoryAlias, alias)
                .Add(view => view.SelectedPath, path));

        public void Dispose() => Context.Dispose();
    }
}
