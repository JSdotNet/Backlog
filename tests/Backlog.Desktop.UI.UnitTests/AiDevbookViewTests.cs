using Backlog.Infrastructure.GitHub;

using Bunit;

using Microsoft.Extensions.DependencyInjection;
using Backlog.Modules.Devbook.FileSystem;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The AI adoption record is the second folder drawn by the document-folder
/// view, and these tests are about the two things that differ from Design
/// rather than about the view — <see cref="DesignDevbookViewTests"/> owns that.
/// <para>
/// The first is the shape of the folder: no README, an adoption map as the
/// root, stage files numbered so the flow orders itself, and a
/// <c>concepts.md</c> after them. The second is the vocabulary: a rating on the
/// <c>.tech</c> ladder that is required, so the record never offers "No status"
/// and a word from the editorial folders is a typo here. Everything else — the
/// file view for a selected chapter, the status written to the addressed fence,
/// the reference callback — is the same code path Design already proves.
/// </para>
/// </summary>
public sealed class AiDevbookViewTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    [Fact]
    public async Task The_overview_reads_the_folder_in_flow_order_with_the_map_first()
    {
        await using var harness = CreateHarness();

        var component = harness.Render(selectedPath: null);

        component.WaitForAssertion(() => Assert.Equal(3, component.FindAll(".folder-document").Count));

        // Alphabetically `adoption-map.md` sorts after every numbered stage and
        // `concepts.md` after that. The map is the root and opens the folder; the
        // rest is the numbering doing its job with no declaration behind it.
        Assert.Equal(
            ["AI adoption map", "Specify", "Concepts"],
            component.FindAll(".folder-devbook__nav-link").Select(link => link.QuerySelector("span")!.TextContent));

        Assert.Single(component.FindAll("[data-testid='ai-devbook-view']"));
        Assert.Empty(component.FindAll("[data-testid='design-devbook-view']"));
    }

    /// <summary>
    /// The list's pill reads a file's <c>rating</c>, the field the devbook
    /// renamed the ladder to, and falls back to <c>status</c> for a repository
    /// that has not migrated — so a <c>rating:</c> block draws its word, and one
    /// carrying both draws the rating, while a <c>status:</c>-only block still
    /// draws.
    /// </summary>
    [Fact]
    public async Task The_list_pill_reads_the_rating_and_falls_back_to_the_status()
    {
        await using var harness = CreateHarness();
        File.WriteAllText(
            Path.Combine(harness.AiFolder, "01-specify.md"),
            Specify.ReplaceLineEndings("\n").Replace("status: adopted\ntype: stage", "rating: trial\ntype: stage", StringComparison.Ordinal));
        File.WriteAllText(
            Path.Combine(harness.AiFolder, "concepts.md"),
            Concepts.ReplaceLineEndings("\n").Replace("status: adopted\ntype: concepts", "status: adopted\nrating: hold\ntype: concepts", StringComparison.Ordinal));

        var component = harness.Render(selectedPath: null);

        component.WaitForAssertion(() => Assert.Equal(3, component.FindAll(".folder-devbook__nav-link").Count));

        Assert.Equal(
            [("AI adoption map", "adopted"), ("Specify", "trial"), ("Concepts", "hold")],
            component.FindAll(".folder-devbook__nav-link").Select(link =>
                (link.QuerySelector("span")!.TextContent, link.QuerySelectorAll("span").Skip(1).FirstOrDefault()?.TextContent.Trim())));
    }

    [Fact]
    public async Task A_chapter_rated_on_the_ladder_wears_the_ladder_s_badge()
    {
        await using var harness = CreateHarness();

        var component = harness.Render(selectedPath: null);

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".folder-section .devbook-record select")));

        // `trial` is Provisional on the shared scale, exactly as it is in `.tech`,
        // and the control offers the five words of the ladder and nothing else:
        // a required rating has no "No status" row to clear it with.
        var select = component.FindAll(".folder-section .devbook-record select")[0];
        Assert.Equal(
            ["candidate", "trial", "adopted", "hold", "retired"],
            select.QuerySelectorAll("option").Select(option => option.GetAttribute("value")));
        Assert.Equal("trial", select.GetAttribute("value"));
    }

    [Fact]
    public async Task A_status_picked_on_an_ai_chapter_is_written_to_that_chapter_s_fence()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(selectedPath: null);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".folder-section .devbook-record select")));

        component.FindAll(".folder-section .devbook-record select")[0].Change("adopted");

        // The map carries a file-level block and no chapters, so the first
        // chapter control on the page is "Devbook skills" in 01-specify.md, and it
        // is that fence that changes. The file's own block staying `adopted` is
        // half the assertion: the writer addressed
        // `.ai/01-specify.md#devbook-skills`, not the file.
        component.WaitForAssertion(
            () =>
            {
                var text = File.ReadAllText(Path.Combine(harness.AiFolder, "01-specify.md")).ReplaceLineEndings();
                Assert.Contains("## Devbook skills\n```meta\nrating: adopted".ReplaceLineEndings(), text, StringComparison.Ordinal);
                Assert.Contains("# Specify\n```meta\nstatus: adopted\ntype: stage".ReplaceLineEndings(), text, StringComparison.Ordinal);
                Assert.DoesNotContain("status: trial", text, StringComparison.Ordinal);
            },
            TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task A_status_that_landed_says_so_when_the_area_cannot_be_read_again()
    {
        await using var harness = CreateHarness();
        var folders = UnreadableDevbookFolderSource.Install(harness.Context);
        var component = harness.Render(selectedPath: null);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(StatusSelect)));

        folders.MakeContentUnreadable("backlog");
        await component.Find(StatusSelect).ChangeAsync(new() { Value = "adopted" });

        Assert.Contains("rating: adopted", await File.ReadAllTextAsync(Path.Combine(harness.AiFolder, "01-specify.md"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal(
            "The status was saved, but the AI area could not be read again. The devbook folder moved while it was being read.",
            component.Find(".folder-devbook__message").TextContent.Trim());
        Assert.NotEmpty(component.FindAll(StatusSelect));
    }

    [Fact]
    public async Task A_status_that_could_not_be_written_says_why_and_not_that_it_was_saved()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(selectedPath: null);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(StatusSelect)));

        File.Delete(Path.Combine(harness.AiFolder, "01-specify.md"));
        await component.Find(StatusSelect).ChangeAsync(new() { Value = "adopted" });

        var message = component.Find(".folder-devbook__message").TextContent;
        Assert.Contains("01-specify.md", message, StringComparison.Ordinal);
        Assert.DoesNotContain("was saved", message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_re_read_that_fails_after_another_repository_opened_says_nothing_there()
    {
        await using var harness = CreateHarness();
        var folders = UnreadableDevbookFolderSource.Install(harness.Context);
        var component = harness.Render(selectedPath: null);
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(StatusSelect)));
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        folders.MakeContentUnreadable("backlog", release.Task);

        var picking = component.Find(StatusSelect).ChangeAsync(new() { Value = "adopted" });
        component.Render(parameters => parameters.Add(view => view.RepositoryAlias, "fork"));
        component.WaitForAssertion(() => Assert.Equal("adopted", component.Find(StatusSelect).GetAttribute("value")));
        release.SetResult();
        await picking;

        Assert.Empty(component.FindAll(".folder-devbook__message"));
        Assert.NotEmpty(component.FindAll(StatusSelect));
    }

    private const string StatusSelect = ".folder-section .devbook-record select";

    [Fact]
    public async Task A_selected_stage_file_is_read_through_the_file_view_with_the_ai_vocabulary()
    {
        await using var harness = CreateHarness();

        var component = harness.Render("01-specify.md");

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='ai-chapter-file']")));
        Assert.Single(component.FindAll(".folder-devbook--chapter"));

        // The chapter's fence is folded into its heading, and the control it
        // draws is the ladder's — the same select the overview offered.
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='ai-chapter-file-body'] .devbook-record select")));
        var select = component.FindAll("[data-testid='ai-chapter-file-body'] .devbook-record select")[0];
        Assert.Contains("adopted", select.QuerySelectorAll("option").Select(option => option.GetAttribute("value")));
        Assert.DoesNotContain(string.Empty, select.QuerySelectorAll("option").Select(option => option.GetAttribute("value") ?? string.Empty));
    }

    /// <summary>
    /// The one place the AI view asks for a word Design does not: a chapter that
    /// says <c>draft</c> is a typo in <c>.ai</c>, and the record has to show it as
    /// one — a pill rather than a control — instead of drawing it as if the
    /// folder had a <c>draft</c>.
    /// </summary>
    [Fact]
    public async Task An_editorial_status_is_a_typo_in_the_ai_folder()
    {
        await using var harness = CreateHarness();

        var component = harness.Render(selectedPath: null);

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(".folder-section")));

        var sections = component.FindAll(".folder-section");
        // The chapter's own section, not the map's: the picture above the map
        // is drawn by the tabs and carries no status control of its own.
        var contextEngineering = Assert.Single(
            sections,
            section => section.TextContent.Contains("Context engineering", StringComparison.Ordinal)
                && section.QuerySelector("[data-testid='ai-tabs']") is null);
        Assert.Empty(contextEngineering.QuerySelectorAll(".devbook-record select"));
        Assert.Contains("draft", contextEngineering.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_overview_draws_the_tabs_in_place_of_the_map_s_diagram()
    {
        await using var harness = CreateHarness();

        var component = harness.Render(selectedPath: null);

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='ai-tabs']")));

        // The picture replaced the hand-drawn form rather than sitting beside it,
        // and the chapter list is still drawn under it.
        Assert.DoesNotContain("flowchart LR", component.Markup, StringComparison.Ordinal);
        Assert.Equal(3, component.FindAll(".folder-document").Count);

        // The four views in order, on the shared strip, Adoption open first.
        var tabs = component.FindAll("[data-testid='ai-tabs-list'] [role='tab']");
        Assert.Equal(["Adoption", "Cohesion", "Model", "Devbook"], tabs.Select(tab => tab.TextContent.Trim()));
        Assert.Equal(["true", "false", "false", "false"], tabs.Select(tab => tab.GetAttribute("aria-selected")));
        Assert.Single(component.FindAll("[data-testid='ai-adoption-view']"));
        Assert.Empty(component.FindAll("[data-testid='ai-cohesion-view']"));
    }

    [Theory]
    [InlineData("ai-cohesion-tab", "ai-cohesion-view")]
    [InlineData("ai-model-tab", "ai-model-view")]
    [InlineData("ai-devbook-tab", "devbook-adoption-view")]
    public async Task Each_tab_opens_its_own_view(string tab, string view)
    {
        await using var harness = CreateHarness();
        var component = harness.Render(selectedPath: null);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='ai-tabs']")));

        component.Find($"[data-testid='{tab}']").Click();

        component.WaitForAssertion(() => Assert.Single(component.FindAll($"[data-testid='{view}']")));
        Assert.Equal("true", component.Find($"[data-testid='{tab}']").GetAttribute("aria-selected"));
        Assert.Empty(component.FindAll("[data-testid='ai-adoption-view']"));
    }

    /// <summary>The overview and the open map draw the picture in two places in
    /// the tree, so the open tab is the host's to keep: opening the map must not
    /// send the reader back to Adoption.</summary>
    [Fact]
    public async Task The_chosen_tab_survives_opening_the_adoption_map()
    {
        await using var harness = CreateHarness();
        var component = harness.Render(selectedPath: null);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='ai-tabs']")));

        component.Find("[data-testid='ai-model-tab']").Click();
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='ai-model-view']")));

        component.Render(parameters => parameters.Add(view => view.SelectedPath, "adoption-map.md"));

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='ai-chapter-file']")));
        Assert.Equal("true", component.Find("[data-testid='ai-model-tab']").GetAttribute("aria-selected"));
        Assert.Single(component.FindAll("[data-testid='ai-model-view']"));
    }

    [Fact]
    public async Task The_open_adoption_map_is_headed_by_the_tabs()
    {
        await using var harness = CreateHarness();

        var component = harness.Render("adoption-map.md");

        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='ai-chapter-file']")));
        Assert.Single(component.FindAll("[data-testid='ai-tabs']"));

        // Capped to fill the pane under the picture, the file would be a sliver;
        // the section scrolls the two together instead.
        Assert.Empty(component.FindAll(".folder-devbook--chapter"));
    }

    /// <summary>A folder change can redraw the picture while its window closes, when the window's
    /// services can no longer be asked for anything. The tabs are drawn from the folder as it is now.</summary>
    [Fact]
    public async Task The_tabs_still_follow_the_folder_once_the_windows_services_are_gone()
    {
        await using var harness = CreateHarness();
        var window = new ClosingWindow();
        window.Add<IDevbookFolderSource>(harness.Context.Services, harness.Folders);
        var component = harness.Render(selectedPath: null);
        component.WaitForAssertion(() => Assert.Single(component.FindAll("[data-testid='ai-tabs']")));

        window.Close();
        File.WriteAllText(
            Path.Combine(harness.AiFolder, "01-specify.md"),
            Specify.Replace("## Devbook skills", "## Drafting skills", StringComparison.Ordinal));
        harness.Folders.NotifyContentChanged();

        component.WaitForAssertion(() => Assert.Contains(
            "Drafting skills", component.Find("[data-testid='ai-adoption-view']").TextContent, StringComparison.Ordinal));
        await ClosingWindow.AssertNoRedrawFailedAsync(harness.Context);
    }

    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }

    private Harness CreateHarness()
    {
        var temp = new TemporaryDirectory("backlog-ai-view-tests");
        _temps.Add(temp);
        var root = temp.Path;
        var repository = Path.Combine(root, "repo");
        var ai = Path.Combine(repository, ".ai");
        Directory.CreateDirectory(ai);

        // Written out of flow order on purpose: the view has to order them, and
        // a fixture written in order would pass on a view that did not.
        File.WriteAllText(Path.Combine(ai, "concepts.md"), Concepts);
        File.WriteAllText(Path.Combine(ai, "adoption-map.md"), AdoptionMap);
        File.WriteAllText(Path.Combine(ai, "01-specify.md"), Specify);

        var gitHubSettings = new GitHubSettingsStore(Path.Combine(root, "github.json"));
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog\nfork = someone/Backlog");
        Assert.Empty(errors);
        Assert.IsType<Ok>(gitHubSettings.SetRepositories(repositories).Value);
        gitHubSettings.SetCloneDirectory("backlog", repository);
        gitHubSettings.SetCloneDirectory("fork", repository);

        var context = new BunitContext();
        context.JSInterop.Mode = JSRuntimeMode.Loose;
        var folders = new DevbookFolderSource(gitHubSettings);
        context.Services.AddSingleton<IDevbookFolderSource>(folders);
        context.Services.AddSingleton<AiDevbookProvider>();
        context.Services.AddSingleton<DevbookChapterWriter>();

        return new Harness(context, folders, ai);
    }

    /// <summary>The root: a file-level block and no per-chapter ones, as
    /// <c>devbook-ai.md</c> has it.</summary>
    private const string AdoptionMap = """
        # AI adoption map
        ```meta
        status: adopted
        type: adoption-map
        ```

        How this project develops with AI, stage by stage.

        | Stage | File |
        | --- | --- |
        | Specify | 01-specify.md |

        ## The loop

        ```mermaid
        flowchart LR
            plan --> code
        ```
        """;

    /// <summary>A stage file: one chapter per thing used at the stage, each
    /// rated on the ladder. No <c>stage</c> field — the file is the stage.</summary>
    private const string Specify = """
        # Specify
        ```meta
        status: adopted
        type: stage
        ```

        Turning an intent into an agreed chapter.

        ## Devbook skills
        ```meta
        status: trial
        type: skill
        stage: [specify]
        depends-on: [".tech/tooling.md#claude-code"]
        ```

        - **Used for** — drafting devbook chapters from a request.
        - **Adopted by** — one maintainer, on feature branches.
        - **Evidence** — none yet.
        """;

    /// <summary>Concepts span the flow, so they carry <c>stage</c>. The status
    /// here is deliberately a word from the editorial folders: it is what the
    /// typo case looks like in this folder.</summary>
    private const string Concepts = """
        # Concepts
        ```meta
        status: adopted
        type: concepts
        ```

        The ideas the practices rest on.

        ## Context engineering
        ```meta
        status: draft
        type: concept
        stage: [specify]
        ```

        Load only the chapters the task needs.
        """;

    private sealed record Harness(BunitContext Context, DevbookFolderSource Folders, string AiFolder) : IAsyncDisposable
    {
        public IRenderedComponent<AiDevbookView> Render(string? selectedPath) =>
            Context.Render<AiDevbookView>(parameters => parameters
                .Add(view => view.RepositoryAlias, "backlog")
                .Add(view => view.SelectedPath, selectedPath));

        public async ValueTask DisposeAsync() => await Context.DisposeAsync();
    }
}
