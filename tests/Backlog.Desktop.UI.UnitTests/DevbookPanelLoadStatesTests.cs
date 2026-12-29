using System.Collections.Concurrent;
using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// What each Devbook panel shows while its folder is being read, and when the read
/// fails (.devbook/design/interaction-guidelines.md, Loading States and Error
/// States).
/// <para>
/// Every panel is one whole-panel load with nothing laid out until the folder is
/// in, so the wait is the library's spinner — not an alert saying "Loading". A
/// folder that could not be read is this section failing, so it is announced as an
/// alert, and it carries a Retry that asks the folder again: before this, the first
/// read throwing left the panel on its loading line for good, with nothing to press.
/// </para>
/// <para>
/// Driven through the folder source rather than through each store, because that is
/// the one port the stores read through and the place a folder moving mid-pull
/// actually throws.
/// </para>
/// </summary>
public sealed class DevbookPanelLoadStatesTests
{
    public static TheoryData<string> Panels => ["arc42", "technology", "design", "instructions"];

    /// <summary>The panels with an editor.</summary>
    public static TheoryData<string> EditingPanels => ["instructions", "arc42", "design"];

    /// <summary>The panels that tell of a save lost after the editor closed.</summary>
    public static TheoryData<string> LosingPanels => ["instructions", "design"];

    /// <summary><see cref="LosingPanels"/> by how the save fails; see <see cref="MakeUnwritableAsync"/>.</summary>
    public static TheoryData<string, string> LostSaves => new()
    {
        { "instructions", "deleted" },
        { "instructions", "held" },
        { "design", "deleted" },
        { "design", "held" }
    };

    /// <summary><see cref="LostSaves"/> by what the repository opened next holds.</summary>
    public static TheoryData<string, string, string> LostSavesPerRepositoryState => new()
    {
        { "instructions", "deleted", "readable" },
        { "instructions", "held", "readable" },
        { "instructions", "deleted", "without the folder" },
        { "instructions", "held", "without the folder" },
        { "instructions", "deleted", "unreadable" },
        { "instructions", "held", "unreadable" },
        { "design", "deleted", "readable" },
        { "design", "held", "readable" },
        { "design", "deleted", "without the folder" },
        { "design", "held", "without the folder" },
        { "design", "deleted", "unreadable" },
        { "design", "held", "unreadable" }
    };

    /// <summary>The panels that take their content off screen while they load it.</summary>
    public static TheoryData<string> BlankingPanels => ["instructions", "arc42"];

    [Theory]
    [MemberData(nameof(Panels))]
    public void A_panel_waiting_on_its_folder_shows_a_spinner_rather_than_a_loading_alert(string panel)
    {
        using var workspace = DevbookWorkspace.Create();
        var folders = new FlakyDevbookFolderSource(workspace.Folders) { Held = true };
        using var context = Context(workspace, folders);

        var component = context.Render(Panel(panel));

        component.WaitForAssertion(() =>
        {
            var spinner = component.Find($"[data-testid='{panel}-loading']");
            Assert.Contains("spinner", spinner.ClassList);
            Assert.Equal("status", spinner.GetAttribute("role"));
        });
        Assert.Empty(component.FindAll(".app-error-message"));
        Assert.DoesNotContain("area...", component.Markup, StringComparison.Ordinal);

        folders.Release();

        component.WaitForAssertion(() => Assert.Empty(component.FindAll($"[data-testid='{panel}-loading']")));
    }

    [Theory]
    [MemberData(nameof(Panels))]
    public void A_folder_that_could_not_be_read_is_an_alert_with_a_retry_that_reads_it_again(string panel)
    {
        using var workspace = DevbookWorkspace.Create();
        var folders = new FlakyDevbookFolderSource(workspace.Folders) { FailuresLeft = 1 };
        using var context = Context(workspace, folders);

        var component = context.Render(Panel(panel));

        component.WaitForAssertion(() =>
        {
            var error = component.Find($"[data-testid='{panel}-load-error']");
            Assert.Equal("alert", error.GetAttribute("role"));
            Assert.Contains("Could not read", error.TextContent, StringComparison.Ordinal);
            Assert.NotNull(error.QuerySelector($"[data-testid='{panel}-load-retry']"));
            Assert.Empty(component.FindAll($"[data-testid='{panel}-loading']"));
        });

        var readsBeforeRetry = folders.ContentReads;

        component.Find($"[data-testid='{panel}-load-retry']").Click();

        component.WaitForAssertion(() =>
        {
            Assert.True(folders.ContentReads > readsBeforeRetry);
            Assert.Empty(component.FindAll($"[data-testid='{panel}-load-error']"));
            Assert.Empty(component.FindAll($"[data-testid='{panel}-loading']"));
            Assert.Contains(Loaded(panel), component.Markup, StringComparison.Ordinal);
        });
    }

    /// <summary>The failure alert is checked before anything else the panel
    /// renders, so a folder change that reads the folder successfully has to clear
    /// it too — not only the Retry. Left set, the panel stayed on "Could not read"
    /// over a folder it had just read.</summary>
    [Theory]
    [MemberData(nameof(Panels))]
    public void A_folder_change_that_reads_the_folder_clears_the_failure_alert(string panel)
    {
        using var workspace = DevbookWorkspace.Create();
        var folders = new FlakyDevbookFolderSource(workspace.Folders) { FailuresLeft = 1 };
        using var context = Context(workspace, folders);

        var component = context.Render(Panel(panel));

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll($"[data-testid='{panel}-load-error']")));

        var readsBeforeChange = folders.ContentReads;

        folders.NotifyContentChanged();

        component.WaitForAssertion(() =>
        {
            Assert.True(folders.ContentReads > readsBeforeChange);
            Assert.Empty(component.FindAll($"[data-testid='{panel}-load-error']"));
            Assert.Contains(Loaded(panel), component.Markup, StringComparison.Ordinal);
        });
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task An_instructions_read_that_ends_after_its_repository_was_left_changes_nothing(int failures)
    {
        using var workspace = DevbookWorkspace.Create();
        var folders = new FlakyDevbookFolderSource(workspace.Folders) { Held = true, FailuresLeft = failures };
        await using var context = Context(workspace, folders);

        var component = context.Render<InstructionsDevbookPanel>();
        var left = ShowAsync(component, DevbookWorkspace.Alias);
        await ShowAsync(component, null);

        folders.Release();
        await left;

        Assert.Empty(component.FindAll("[data-testid='instructions-load-error']"));
        Assert.Contains("Select a repository to read its instructions", component.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void A_retry_that_is_out_shows_the_spinner_and_never_says_no_source_is_configured()
    {
        using var workspace = DevbookWorkspace.Create();
        var folders = new FlakyDevbookFolderSource(workspace.Folders) { FailuresLeft = 1 };
        using var context = Context(workspace, folders);

        var component = context.Render<InstructionsDevbookPanel>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias));
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='instructions-load-error']")));

        folders.Held = true;
        component.Find("[data-testid='instructions-load-retry']").Click();

        Assert.DoesNotContain("No instruction source is configured", component.Markup, StringComparison.Ordinal);
        Assert.NotEmpty(component.FindAll("[data-testid='instructions-loading']"));

        folders.Release();
    }

    [Theory]
    [InlineData("instructions", 0)]
    [InlineData("instructions", 1)]
    [InlineData("arc42", 0)]
    [InlineData("arc42", 1)]
    public async Task A_read_of_a_repository_since_left_does_not_end_the_wait_for_the_next_one(string panel, int failures)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);

        var component = await RenderLoadedAsync(context, panel);
        folders.Held = true;
        folders.FailuresLeft = failures;
        var left = await StartShowingAsync(component, "left");
        var next = await StartShowingAsync(component, "other");

        folders.Release("left");
        await left;

        Assert.NotEmpty(component.FindAll($"[data-testid='{panel}-loading']"));

        folders.Release();
        await next;

        Assert.Empty(component.FindAll($"[data-testid='{panel}-loading']"));
    }

    [Theory]
    [MemberData(nameof(BlankingPanels))]
    public async Task Going_back_to_a_repository_on_screen_does_not_wait_for_the_one_that_was_left(string panel)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);

        var component = await RenderLoadedAsync(context, panel);

        folders.Held = true;
        var left = await StartShowingAsync(component, "other");
        await ShowAsync(component, DevbookWorkspace.Alias);

        Assert.Empty(component.FindAll($"[data-testid='{panel}-loading']"));
        Assert.Contains(Content(panel), component.Markup, StringComparison.Ordinal);

        folders.Release();
        await left;
    }

    [Fact]
    public async Task A_folder_change_keeps_the_instructions_on_screen_while_it_reads_them_again()
    {
        using var workspace = DevbookWorkspace.Create();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);

        var component = context.Render<InstructionsDevbookPanel>();
        await ShowAsync(component, DevbookWorkspace.Alias);
        var reads = folders.ContentReads;

        folders.Held = true;
        folders.NotifyContentChanged();
        component.WaitForAssertion(() => Assert.True(folders.ContentReads > reads));
        component.Render();

        Assert.Empty(component.FindAll("[data-testid='instructions-loading']"));
        Assert.Contains("Instructions: Alpha", component.Markup, StringComparison.Ordinal);

        folders.Release();
    }

    [Fact]
    public void The_alert_for_one_repository_is_gone_while_the_next_one_is_being_read()
    {
        using var workspace = DevbookWorkspace.Create();
        var folders = new FlakyDevbookFolderSource(workspace.Folders) { FailuresLeft = 1 };
        using var context = Context(workspace, folders);

        var component = context.Render<InstructionsDevbookPanel>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias));
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='instructions-load-error']")));

        folders.Held = true;
        component.Render(parameters => parameters.Add(parameter => parameter.RepositoryAlias, "other"));

        Assert.Equal(2, folders.ContentReads);
        Assert.Empty(component.FindAll("[data-testid='instructions-load-error']"));

        folders.Release();
    }

    [Theory]
    [MemberData(nameof(Panels))]
    public async Task Going_back_to_a_repository_that_read_before_another_failed_shows_its_content(string panel)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);

        var component = await RenderLoadedAsync(context, panel);

        folders.FailuresLeft = 1;
        await ShowAsync(component, "other");
        Assert.NotEmpty(component.FindAll($"[data-testid='{panel}-load-error']"));

        await ShowAsync(component, DevbookWorkspace.Alias);

        Assert.Empty(component.FindAll($"[data-testid='{panel}-load-error']"));
        Assert.Contains(Content(panel), component.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Panels))]
    public async Task A_read_that_fails_after_its_repository_was_left_raises_no_alert(string panel)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);

        var component = await RenderLoadedAsync(context, panel);

        folders.Held = true;
        folders.FailuresLeft = 1;
        var left = await StartShowingAsync(component, "other");
        await ShowAsync(component, DevbookWorkspace.Alias);

        folders.Release();
        await left;

        Assert.Equal(0, folders.FailuresLeft);
        Assert.Empty(component.FindAll($"[data-testid='{panel}-load-error']"));
        Assert.Contains(Content(panel), component.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Panels))]
    public async Task A_read_that_fails_after_a_newer_one_answered_raises_no_alert(string panel)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);

        var component = await RenderLoadedAsync(context, panel);

        await ShowAsync(component, "other");
        folders.Held = true;
        var older = await StartShowingAsync(component, DevbookWorkspace.Alias);
        folders.Release("other");
        await ShowAsync(component, "other");
        folders.Held = false;
        await ShowAsync(component, DevbookWorkspace.Alias);

        folders.FailuresLeft = 1;
        folders.Release();
        await older;

        Assert.Equal(0, folders.FailuresLeft);
        Assert.Empty(component.FindAll($"[data-testid='{panel}-load-error']"));
        Assert.Contains(Content(panel), component.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("arc42")]
    [InlineData("technology")]
    [InlineData("design")]
    public async Task A_read_that_fails_while_a_newer_one_is_out_raises_no_alert(string panel)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);

        var component = Render(context, panel, "first", Chapter(panel));
        folders.Held = true;
        var older = await StartShowingAsync(component, DevbookWorkspace.Alias);
        var other = await StartShowingAsync(component, "other");
        var newer = await StartShowingAsync(component, DevbookWorkspace.Alias);

        folders.FailuresLeft = 1;
        folders.ReleaseOldest();
        await older;

        Assert.Equal(0, folders.FailuresLeft);
        Assert.Empty(component.FindAll($"[data-testid='{panel}-load-error']"));

        folders.Release();
        await Task.WhenAll(other, newer);

        Assert.Contains(Content(panel), component.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_architecture_read_that_fails_while_a_newer_one_is_out_never_shows_the_repository_read_in_between()
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);

        var component = Render(context, "arc42", "first", Chapter("arc42"));
        folders.Held = true;
        var older = await StartShowingAsync(component, DevbookWorkspace.Alias);
        folders.Held = false;
        await ShowAsync(component, "other");
        folders.Held = true;
        var newer = await StartShowingAsync(component, DevbookWorkspace.Alias);

        folders.FailuresLeft = 1;
        folders.ReleaseOldest();
        await older;

        Assert.NotEmpty(component.FindAll("[data-testid='arc42-loading']"));
        Assert.DoesNotContain("No architecture folder here yet", component.Markup, StringComparison.Ordinal);

        folders.Release();
        await newer;

        Assert.Empty(component.FindAll("[data-testid='arc42-loading']"));
        Assert.Contains(Content("arc42"), component.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_chapter_asked_for_while_another_repository_failed_is_read_from_the_one_gone_back_to()
    {
        const string chapter = ".arc42/05-building-blocks.md";
        using var workspace = CreateWorkspaceWithEveryFolder();
        AddOtherRepository(workspace);
        WriteChapter(workspace.RepositoryPath, chapter, "# Building Blocks\n\nThe blocks of Alpha.\n");
        WriteChapter(workspace.SecondRepositoryPath, chapter, "# Building Blocks\n\nThe blocks of Beta.\n");
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);

        var component = await RenderLoadedAsync(context, "arc42");
        folders.FailuresLeft = 1;
        await ShowAsync(component, "other", chapter);
        Assert.NotEmpty(component.FindAll("[data-testid='arc42-load-error']"));

        await ShowAsync(component, DevbookWorkspace.Alias, chapter);

        Assert.Contains("The blocks of Alpha.", component.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("The blocks of Beta.", component.Markup, StringComparison.Ordinal);

        await component.Find(Control("arc42", "edit")).ClickAsync(new());

        component.WaitForAssertion(() => Assert.Contains("The blocks of Alpha.", component.Find("textarea").GetAttribute("value"), StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_chapter_asked_for_while_its_repository_failed_opens_on_retry()
    {
        const string chapter = ".arc42/05-building-blocks.md";
        using var workspace = CreateWorkspaceWithEveryFolder();
        AddOtherRepository(workspace);
        WriteChapter(workspace.SecondRepositoryPath, ".arc42/01-introduction.md", "# Introduction\n\nGoals of Beta.\n");
        WriteChapter(workspace.SecondRepositoryPath, chapter, "# Building Blocks\n\nThe blocks of Beta.\n");
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);

        var component = await RenderLoadedAsync(context, "arc42");
        folders.FailuresLeft = 1;
        await ShowAsync(component, "other", chapter);

        await component.Find("[data-testid='arc42-load-retry']").ClickAsync(new());

        component.WaitForAssertion(() => Assert.Contains("The blocks of Beta.", component.Markup, StringComparison.Ordinal));
    }

    [Theory]
    [MemberData(nameof(Panels))]
    public async Task The_repository_on_screen_that_fails_after_another_one_read_alerts_and_can_be_retried(string panel)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);

        var component = await RenderLoadedAsync(context, panel);

        folders.FailuresLeft = 1;
        await ShowAsync(component, "other");
        Assert.NotEmpty(component.FindAll($"[data-testid='{panel}-load-error']"));
        var reads = folders.ContentReads;

        await component.Find($"[data-testid='{panel}-load-retry']").ClickAsync(new());

        component.WaitForAssertion(() => Assert.Empty(component.FindAll($"[data-testid='{panel}-load-error']")));
        Assert.True(folders.ContentReads > reads);
        Assert.DoesNotContain(Content(panel), component.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(Panels))]
    public async Task Going_back_to_a_repository_that_now_fails_too_alerts_and_can_be_retried(string panel)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);

        var component = await RenderLoadedAsync(context, panel);

        folders.FailuresLeft = 2;
        await ShowAsync(component, "other");
        await ShowAsync(component, DevbookWorkspace.Alias);

        Assert.Equal(0, folders.FailuresLeft);
        Assert.NotEmpty(component.FindAll($"[data-testid='{panel}-load-error']"));

        await component.Find($"[data-testid='{panel}-load-retry']").ClickAsync(new());

        component.WaitForAssertion(() => Assert.Contains(Content(panel), component.Markup, StringComparison.Ordinal));
        Assert.Empty(component.FindAll($"[data-testid='{panel}-load-error']"));
    }

    [Fact]
    public async Task An_architecture_chapter_that_cannot_be_read_with_its_folder_is_an_alert()
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        await using var context = Context(workspace, workspace.Folders);
        using var reader = new LockingChapterFileReader();
        context.Services.AddSingleton<DevbookChapterFileReader>(reader);

        var component = Render(context, "arc42", DevbookWorkspace.Alias, Chapter("arc42"));

        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='arc42-load-error']")));
    }

    [Fact]
    public async Task A_retry_reads_the_architecture_chapter_that_could_not_be_read_with_its_folder()
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        await using var context = Context(workspace, workspace.Folders);
        using var reader = new LockingChapterFileReader();
        context.Services.AddSingleton<DevbookChapterFileReader>(reader);
        var component = Render(context, "arc42", DevbookWorkspace.Alias, Chapter("arc42"));
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='arc42-load-error']")));

        reader.Unlock();
        await component.Find("[data-testid='arc42-load-retry']").ClickAsync(new());

        // Without the chapter's own text the panel still draws what it parsed, and offers no Edit.
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(Control("arc42", "edit"))));
        await component.Find(Control("arc42", "edit")).ClickAsync(new());
        component.WaitForAssertion(() => Assert.Contains(Content("arc42"), component.Find("textarea").GetAttribute("value"), StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_architecture_chapter_that_fails_while_a_newer_read_is_out_never_shows_the_last_repositorys_text()
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        AddOtherRepository(workspace);
        WriteChapter(workspace.SecondRepositoryPath, Chapter("arc42")!, "# Introduction\n\nGoals of Beta.\n");
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);
        using var reader = new LockingChapterFileReader { Locking = false };
        context.Services.AddSingleton<DevbookChapterFileReader>(reader);

        var component = Render(context, "arc42", "other", Chapter("arc42"));
        component.WaitForAssertion(() => Assert.Contains("Goals of Beta.", component.Markup, StringComparison.Ordinal));
        folders.Held = true;
        var older = await StartShowingAsync(component, DevbookWorkspace.Alias);
        await ShowAsync(component, "other");
        var newer = await StartShowingAsync(component, DevbookWorkspace.Alias);

        reader.Locking = true;
        folders.ReleaseOldest();
        await older;

        Assert.NotEmpty(component.FindAll("[data-testid='arc42-loading']"));
        Assert.Empty(component.FindAll("[data-testid='arc42-load-error']"));

        // The host draws again before the newer read is in.
        await ShowAsync(component, DevbookWorkspace.Alias);

        Assert.DoesNotContain("Goals of Beta.", component.Markup, StringComparison.Ordinal);
        Assert.Empty(component.FindAll("[data-testid='arc42-load-error']"));

        reader.Unlock();
        folders.Release();
        await newer;

        Assert.Contains(Content("arc42"), component.Markup, StringComparison.Ordinal);
        await component.Find(Control("arc42", "edit")).ClickAsync(new());
        component.WaitForAssertion(() => Assert.Contains(Content("arc42"), component.Find("textarea").GetAttribute("value"), StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_architecture_chapter_that_fails_in_a_folder_change_stays_and_is_read_once_per_ask()
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        await using var context = Context(workspace, workspace.Folders);
        using var reader = new LockingChapterFileReader { Locking = false };
        context.Services.AddSingleton<DevbookChapterFileReader>(reader);
        var component = await RenderLoadedAsync(context, "arc42");
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll(Control("arc42", "edit"))));
        WriteChapter(workspace.RepositoryPath, Chapter("arc42")!, "# Introduction\n\nGoals written elsewhere.\n");

        reader.Locking = true;
        var reads = reader.Reads;
        var renders = component.RenderCount;
        workspace.Folders.NotifyContentChanged();
        component.WaitForState(() => reader.Reads > reads && component.RenderCount > renders);

        Assert.Equal(reads + 1, reader.Reads);
        Assert.Contains(Content("arc42"), component.Markup, StringComparison.Ordinal);
        Assert.NotEmpty(component.FindAll(Control("arc42", "edit")));

        await ShowAsync(component, DevbookWorkspace.Alias);

        Assert.Equal(reads + 2, reader.Reads);
        Assert.Contains(Content("arc42"), component.Markup, StringComparison.Ordinal);
        Assert.Empty(component.FindAll("[data-testid='arc42-load-error']"));

        reader.Unlock();
        await ShowAsync(component, DevbookWorkspace.Alias);

        Assert.Contains("Goals written elsewhere.", component.Markup, StringComparison.Ordinal);
    }

    /// <summary>.devbook/design/interaction-guidelines.md#error-states</summary>
    [Theory]
    [InlineData("shared.md")]
    [InlineData("technology-graph.md")]
    public async Task A_technology_file_that_cannot_be_read_is_an_alert_with_a_retry_that_reads_it_again(string file)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        await using var context = Context(workspace, workspace.Folders);
        using var fileLock = LockTechnologyFile(workspace, file);

        var component = Render(context, "technology", DevbookWorkspace.Alias, selectedPath: null);

        component.WaitForAssertion(() =>
        {
            var error = component.Find("[data-testid='technology-load-error']");
            Assert.Equal("alert", error.GetAttribute("role"));
            Assert.Contains("Could not read", error.TextContent, StringComparison.Ordinal);
            Assert.Empty(component.FindAll("[data-testid='technology-tabs']"));
        });

        fileLock.Dispose();
        await component.Find("[data-testid='technology-load-retry']").ClickAsync(new());

        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("[data-testid='technology-load-error']"));
            Assert.Contains(Content("technology"), component.Markup, StringComparison.Ordinal);
        });
    }

    /// <summary>.devbook/design/interaction-guidelines.md#empty-states</summary>
    [Fact]
    public async Task A_technology_folder_without_its_root_file_is_an_empty_state_that_names_the_file()
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        DeleteTechnologyRoot(workspace);
        await using var context = Context(workspace, workspace.Folders);

        var component = Render(context, "technology", DevbookWorkspace.Alias, selectedPath: null);

        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='technology-loading']")));
        AssertTechnologyRootMissing(component);
        Assert.Equal("Open in VS Code", component.Find("[data-testid='technology-open-vscode-button']").TextContent.Trim());
    }

    /// <summary>.devbook/design/interaction-guidelines.md#empty-states</summary>
    [Fact]
    public async Task A_technology_folder_without_its_root_file_says_why_it_could_not_be_opened()
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        DeleteTechnologyRoot(workspace);
        await using var context = Context(workspace, workspace.Folders);
        var component = Render(context, "technology", DevbookWorkspace.Alias, selectedPath: null);
        component.WaitForAssertion(() => AssertTechnologyRootMissing(component));

        await component.Find("[data-testid='technology-open-vscode-button']").ClickAsync(new());

        component.WaitForAssertion(() => Assert.Contains(
            "only available in the desktop app",
            component.Find("[data-testid='technology-open-vscode-error']").TextContent,
            StringComparison.Ordinal));
    }

    /// <summary>.devbook/design/interaction-guidelines.md#empty-states</summary>
    [Fact]
    public async Task A_branch_snapshot_without_its_technology_root_file_offers_no_folder_to_open()
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        DeleteTechnologyRoot(workspace);
        await using var context = Context(workspace, new StubFolderSource(workspace.RepositoryPath, DevbookSourceKind.Branch));

        var component = Render(context, "technology", DevbookWorkspace.Alias, selectedPath: null);

        component.WaitForAssertion(() => AssertTechnologyRootMissing(component));
        Assert.Empty(component.FindAll("[data-testid='technology-open-vscode-button']"));
    }

    /// <summary>.devbook/design/interaction-guidelines.md#error-states</summary>
    [Fact]
    public async Task A_technology_folder_that_cannot_be_listed_is_an_alert_with_a_retry_and_never_a_missing_file()
    {
        if (!OperatingSystem.IsWindows()) return;

        using var workspace = CreateWorkspaceWithEveryFolder();
        // With the root file there, listing the layers fails anyway and this proves nothing.
        DeleteTechnologyRoot(workspace);
        await using var context = Context(workspace, workspace.Folders);
        using var denial = ListingDenial.Deny(new DirectoryInfo(Path.Combine(workspace.RepositoryPath, ".tech")));

        var component = Render(context, "technology", DevbookWorkspace.Alias, selectedPath: null);

        component.WaitForAssertion(() => Assert.Empty(component.FindAll("[data-testid='technology-loading']")));
        Assert.Equal("alert", component.Find("[data-testid='technology-load-error']").GetAttribute("role"));
        Assert.DoesNotContain("No technology graph", component.Markup, StringComparison.Ordinal);

        denial.Dispose();
        await component.Find("[data-testid='technology-load-retry']").ClickAsync(new());

        component.WaitForAssertion(() => AssertTechnologyRootMissing(component));
    }

    /// <summary>.devbook/design/interaction-guidelines.md#scoped-loading</summary>
    [Fact]
    public async Task A_technology_file_that_fails_in_a_folder_change_leaves_the_view_on_screen()
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);
        var component = await RenderLoadedAsync(context, "technology");
        using var fileLock = LockTechnologyFile(workspace, "shared.md");

        var reads = folders.ContentReads;
        var renders = component.RenderCount;
        folders.NotifyContentChanged();

        // The panel renders once the read is over, whether or not it failed.
        component.WaitForState(() => folders.ContentReads > reads && component.RenderCount > renders);

        Assert.Contains(Content("technology"), component.Markup, StringComparison.Ordinal);
        Assert.NotEmpty(component.FindAll("[data-testid='technology-tabs']"));
        Assert.Empty(component.FindAll("[data-testid='technology-load-error']"));
    }

    /// <summary>.devbook/design/interaction-guidelines.md#scoped-loading</summary>
    [Theory]
    [MemberData(nameof(EditingPanels))]
    public async Task Leaving_the_editor_of_a_folder_that_cannot_be_read_keeps_the_document(string panel)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);
        var component = await RenderEditorAsync(context, panel);

        folders.FailuresLeft = 1;
        await component.Find(Control(panel, "done")).ClickAsync(new());

        Assert.Equal(0, folders.FailuresLeft);
        Assert.Empty(component.FindAll("textarea"));
        Assert.Empty(component.FindAll($"[data-testid='{panel}-load-error']"));
        Assert.Contains(Content(panel), component.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(EditingPanels))]
    public async Task Text_saved_on_leaving_the_editor_is_what_shows_and_what_edit_opens_when_the_folder_cannot_be_read(string panel)
    {
        const string typed = "Typed just before leaving.";
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);
        var component = await RenderEditorAsync(context, panel);

        folders.FailuresLeft = int.MaxValue;
        await component.Find("textarea").InputAsync(new() { Value = $"# Rewritten\n\n{typed}\n" });
        await component.Find(Control(panel, "done")).ClickAsync(new());

        Assert.Contains(typed, await File.ReadAllTextAsync(ChapterFile(workspace, panel), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        component.WaitForAssertion(() =>
        {
            Assert.Empty(component.FindAll("textarea"));
            Assert.Contains(typed, component.Markup, StringComparison.Ordinal);
        });

        await component.Find(Control(panel, "edit")).ClickAsync(new());

        component.WaitForAssertion(() => Assert.Contains(typed, component.Find("textarea").GetAttribute("value"), StringComparison.Ordinal));
    }

    /// <summary>.devbook/design/interaction-guidelines.md#save-state-indicator-vocabulary</summary>
    [Theory]
    [MemberData(nameof(EditingPanels))]
    public async Task Text_saved_while_editing_stays_in_the_editor_when_the_folder_cannot_be_read_again(string panel)
    {
        const string typed = "# Rewritten\n\nTyped and still editing.\n";
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);
        var component = await RenderEditorAsync(context, panel);

        folders.FailuresLeft = 1;
        await component.Find("textarea").InputAsync(new() { Value = typed });
        await component.Find("textarea").BlurAsync(new());

        Assert.Equal(0, folders.FailuresLeft);
        Assert.Contains("Typed and still editing.", await File.ReadAllTextAsync(ChapterFile(workspace, panel), TestContext.Current.CancellationToken), StringComparison.Ordinal);
        Assert.Equal("Saved", component.Find("[data-testid='devbook-chapter-save-state']").TextContent.Trim());
        Assert.Equal(typed, component.Find("textarea").GetAttribute("value"));
        Assert.Empty(component.FindAll($"[data-testid='{panel}-load-error']"));
    }

    /// <summary>.devbook/design/interaction-guidelines.md#error-states</summary>
    [Theory]
    [MemberData(nameof(LostSaves))]
    public async Task Done_tells_in_the_panel_which_file_was_not_saved_and_why(string panel, string failure)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        await using var context = Context(workspace, workspace.Folders);
        var toasts = AddToasts(context);
        var component = await RenderEditorAsync(context, panel);
        await component.InputAsync("textarea", Typed);
        using var unwritable = await MakeUnwritableAsync(ChapterFile(workspace, panel), failure);

        await component.ClickAsync(Control(panel, "done"));

        await AssertToldInThePanelAsync(component, panel, toasts);
        Assert.Empty(component.FindAll("textarea"));
    }

    [Theory]
    [MemberData(nameof(LostSaves))]
    public async Task A_lost_save_stays_told_when_the_folder_is_read_again(string panel, string failure)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);
        var toasts = AddToasts(context);
        var component = await RenderEditorAsync(context, panel);
        await component.InputAsync("textarea", Typed);
        using var unwritable = await MakeUnwritableAsync(ChapterFile(workspace, panel), failure);
        await component.ClickAsync(Control(panel, "done"));
        await AssertToldInThePanelAsync(component, panel, toasts);

        var reads = folders.ContentReads;
        var renders = component.RenderCount;
        workspace.Folders.NotifyContentChanged();

        await Polling.WaitUntilAsync(() => Task.FromResult(folders.ContentReads > reads && component.RenderCount > renders));
        await AssertToldInThePanelAsync(component, panel, toasts);
    }

    [Theory]
    [MemberData(nameof(LostSaves))]
    public async Task Opening_another_file_tells_above_it_which_file_was_not_saved(string panel, string failure)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        WriteChapter(workspace.RepositoryPath, OtherChapter(panel), "# The other file\n\nProse.\n");
        await using var context = Context(workspace, workspace.Folders);
        var toasts = AddToasts(context);
        var component = await RenderEditorAsync(context, panel);
        await component.InputAsync("textarea", Typed);
        using var unwritable = await MakeUnwritableAsync(ChapterFile(workspace, panel), failure);

        await ShowAsync(component, DevbookWorkspace.Alias, OtherFile(panel));

        await component.WaitForAssertionAsync(() => Assert.Contains("The other file", component.Markup, StringComparison.Ordinal));
        await AssertToldInThePanelAsync(component, panel, toasts);
    }

    [Theory]
    [MemberData(nameof(LostSavesPerRepositoryState))]
    public async Task Opening_another_repository_tells_which_file_was_not_saved(string panel, string failure, string otherRepository)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        AddOtherRepository(workspace);
        if (otherRepository == "without the folder") Directory.Delete(Path.Combine(workspace.SecondRepositoryPath, panel == "design" ? ".design" : ".github"), recursive: true);
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);
        var toasts = AddToasts(context);
        var component = await RenderEditorAsync(context, panel);
        await component.InputAsync("textarea", Typed);
        using var unwritable = await MakeUnwritableAsync(ChapterFile(workspace, panel), failure);
        if (otherRepository == "unreadable") folders.FailuresLeft = int.MaxValue;

        await ShowAsync(component, "other");

        await AssertToldInThePanelAsync(component, panel, toasts);
        Assert.Equal(otherRepository == "unreadable", component.FindAll($"[data-testid='{panel}-load-error']").Count == 1);
    }

    /// <summary>The other repository has a file of the same name, and it is on screen.</summary>
    [Theory]
    [MemberData(nameof(LostSaves))]
    public async Task Opening_another_repository_tells_that_the_file_not_saved_is_the_first_ones(string panel, string failure)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        AddOtherRepository(workspace);
        await using var context = Context(workspace, workspace.Folders);
        var toasts = AddToasts(context);
        var component = await RenderEditorAsync(context, panel);
        await component.InputAsync("textarea", Typed);
        var file = Path.GetFullPath(ChapterFile(workspace, panel));
        using var unwritable = await MakeUnwritableAsync(file, failure);

        await ShowAsync(component, "other");

        await AssertToldInThePanelAsync(component, panel, toasts);
        Assert.Contains(file, component.Find(LostSaveAlert(panel)).TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(LostSaves))]
    public async Task Leaving_the_area_raises_one_error_toast_that_says_which_file_was_not_saved_and_why(string panel, string failure)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        await using var context = Context(workspace, workspace.Folders);
        var toasts = AddToasts(context);
        var component = await RenderEditorAsync(context, panel);
        await component.InputAsync("textarea", Typed);
        using var unwritable = await MakeUnwritableAsync(ChapterFile(workspace, panel), failure);

        await context.DisposeComponentsAsync();

        var toast = Assert.Single(toasts.Visible);
        Assert.Equal(ToastSeverity.Error, toast.Severity);
        AssertNamesFileAndReason(panel, toast.Message);
    }

    [Theory]
    [MemberData(nameof(LosingPanels))]
    public async Task Edit_takes_down_the_alert_of_a_lost_save(string panel)
    {
        using var workspace = CreateWorkspaceWithEveryFolder();
        await using var context = Context(workspace, workspace.Folders);
        var toasts = AddToasts(context);
        var component = await RenderEditorAsync(context, panel);
        await component.InputAsync("textarea", Typed);
        using var unwritable = await MakeUnwritableAsync(ChapterFile(workspace, panel), "held");
        await component.ClickAsync(Control(panel, "done"));
        await AssertToldInThePanelAsync(component, panel, toasts);

        await component.ClickAsync(Control(panel, "edit"));

        await component.WaitForAssertionAsync(() => Assert.NotEmpty(component.FindAll("textarea")));
        Assert.Empty(component.FindAll(LostSaveAlert(panel)));
    }

    private const string Typed = "# Rewritten\n\nTyped and never saved.\n";

    private static ToastChannel AddToasts(BunitContext context)
    {
        var toasts = new ToastChannel();
        context.Services.AddSingleton<IToastChannel>(toasts);
        return toasts;
    }

    private static string LostSaveAlert(string panel) => $"[data-testid='{panel}-chapter-save-error']";

    /// <summary>The file <see cref="WriteChapter"/> puts beside the panel's own, from the repository's root.</summary>
    private static string OtherChapter(string panel) => panel == "design" ? ".design/other.md" : ".github/instructions/other.instructions.md";

    /// <summary><see cref="OtherChapter"/> as the host names it.</summary>
    private static string OtherFile(string panel) => panel == "design" ? "other.md" : OtherChapter(panel);

    private static async Task AssertToldInThePanelAsync(IRenderedComponent<IComponent> component, string panel, ToastChannel toasts)
    {
        await component.WaitForAssertionAsync(() => AssertNamesFileAndReason(panel, component.Find(LostSaveAlert(panel)).TextContent));
        Assert.Equal("alert", component.Find(LostSaveAlert(panel)).GetAttribute("role"));
        Assert.Empty(toasts.Visible);
    }

    private static void AssertNamesFileAndReason(string panel, string message) =>
        Assert.Matches($@"^Could not save .*{(panel == "design" ? @"README\.md" : @"copilot-instructions\.md")}\. \S", message);

    /// <summary>Makes every write of the file fail: <c>deleted</c> at once, <c>held</c> only at the
    /// replace, with a reason that does not name the file. Held lasts until disposed.</summary>
    private static async Task<IDisposable?> MakeUnwritableAsync(string path, string failure)
    {
        if (failure == "held") return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);

        // A panel's own read may still have the file open.
        await Polling.WaitUntilAsync(() =>
        {
            try
            {
                File.Delete(path);
                return Task.FromResult(true);
            }
            catch (IOException)
            {
                return Task.FromResult(false);
            }
        });
        return null;
    }

    /// <summary>What each panel shows once its folder did read. The workspace
    /// writes a design folder, and neither an architecture nor a
    /// technology one, so those two answer with their own "no folder here" state —
    /// which is still the load succeeding.</summary>
    private static string Loaded(string panel) => panel switch
    {
        "arc42" => "No architecture folder here yet",
        "technology" => "Open repository settings",
        "instructions" => "Instructions: Alpha",
        _ => "Design: Alpha"
    };

    /// <summary>What only <see cref="DevbookWorkspace.Alias"/> shows, in <see cref="CreateWorkspaceWithEveryFolder"/>.</summary>
    private static string Content(string panel) => panel switch
    {
        "arc42" => "Goals of Alpha.",
        "technology" => "Alpha Runtime",
        "instructions" => "Instructions: Alpha",
        _ => "Design: Alpha"
    };

    /// <summary>The chapter each editor opens, as the host names it.</summary>
    private static string? Chapter(string panel) => panel switch
    {
        "arc42" => ".arc42/01-introduction.md",
        "instructions" => ".github/copilot-instructions.md",
        "design" => "README.md",
        _ => null
    };

    private static string ChapterFile(DevbookWorkspace workspace, string panel) =>
        Path.Combine(workspace.RepositoryPath, panel == "design" ? ".design" : string.Empty, Chapter(panel)!);

    /// <summary>Keeps the file from every other reader until disposed.</summary>
    private static FileStream LockTechnologyFile(DevbookWorkspace workspace, string file) =>
        new(Path.Combine(workspace.RepositoryPath, ".tech", file), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    private static void DeleteTechnologyRoot(DevbookWorkspace workspace) =>
        File.Delete(Path.Combine(workspace.RepositoryPath, ".tech", "technology-graph.md"));

    private static void AssertTechnologyRootMissing(IRenderedComponent<IComponent> component)
    {
        var missing = component.Find("[data-testid='technology-root-missing']");
        Assert.Contains("No technology graph", missing.TextContent, StringComparison.Ordinal);
        Assert.Contains("technology-graph.md", missing.TextContent, StringComparison.Ordinal);
        Assert.Empty(component.FindAll("[data-testid='technology-tabs']"));
        Assert.Empty(component.FindAll("[data-testid='technology-load-error']"));
        Assert.DoesNotContain("Open repository settings", component.Markup, StringComparison.Ordinal);
    }

    private static string Control(string panel, string action) =>
        $"[data-testid='{(panel == "instructions" ? "instructions-document" : $"{panel}-chapter-file")}-{action}']";

    /// <summary>The workspace, with an architecture and a technology folder added.</summary>
    private static DevbookWorkspace CreateWorkspaceWithEveryFolder()
    {
        var workspace = DevbookWorkspace.Create();

        var arc42 = Directory.CreateDirectory(Path.Combine(workspace.RepositoryPath, ".arc42")).FullName;
        File.WriteAllText(Path.Combine(arc42, "01-introduction.md"), "# Introduction\n\nGoals of Alpha.\n");

        var tech = Directory.CreateDirectory(Path.Combine(workspace.RepositoryPath, ".tech")).FullName;
        File.WriteAllText(Path.Combine(tech, "technology-graph.md"), "# Technology graph\n\nThe overview.\n");
        File.WriteAllText(
            Path.Combine(tech, "shared.md"),
            "# Shared Technologies\n\n```meta\nstatus: adopted\ntype: layer\n```\n\n## Alpha Runtime\n\n```meta\nstatus: adopted\ntype: runtime\n```\n\nA runtime.\n");

        return workspace;
    }

    /// <summary>Configures the workspace's second folder as the repository <c>other</c>.</summary>
    private static void AddOtherRepository(DevbookWorkspace workspace)
    {
        var repository = Assert.Single(workspace.RepositorySettings.Current.Repositories);
        Assert.IsType<Ok>(workspace.RepositorySettings.SetRepositories(
            [repository, repository with { Name = "Other", Alias = "other", CloneDirectory = workspace.SecondRepositoryPath }]).Value);
    }

    private static void WriteChapter(string repositoryPath, string chapter, string text)
    {
        var path = Path.Combine(repositoryPath, chapter);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
    }

    private static async Task<IRenderedComponent<IComponent>> RenderLoadedAsync(BunitContext context, string panel)
    {
        var component = Render(context, panel, DevbookWorkspace.Alias, Chapter(panel));
        await component.WaitForAssertionAsync(() => Assert.Contains(Content(panel), component.Markup, StringComparison.Ordinal));
        return component;
    }

    private static async Task<IRenderedComponent<IComponent>> RenderEditorAsync(BunitContext context, string panel)
    {
        var component = await RenderLoadedAsync(context, panel);
        await component.WaitForAssertionAsync(() => Assert.NotEmpty(component.FindAll(Control(panel, "edit"))));
        await component.Find(Control(panel, "edit")).ClickAsync(new());
        await component.WaitForAssertionAsync(() => Assert.NotEmpty(component.FindAll("textarea")));
        return component;
    }

    /// <summary>The component that reads the folder: for the design area the view inside its
    /// wrapper, so that <see cref="ShowAsync"/> can await the read.</summary>
    private static IRenderedComponent<IComponent> Render(BunitContext context, string panel, string? alias, string? selectedPath)
    {
        return panel switch
        {
            "arc42" => Of<Arc42DevbookPanel>(),
            "technology" => context.Render<TechnologyDevbookPanel>(parameters => parameters.Add(parameter => parameter.RepositoryAlias, alias)),
            "instructions" => Of<InstructionsDevbookPanel>(),
            _ => Of<DesignDevbookView>().FindComponent<DocumentDevbookView>()
        };

        IRenderedComponent<TPanel> Of<TPanel>() where TPanel : IComponent =>
            context.Render<TPanel>(builder =>
            {
                builder.OpenComponent<TPanel>(0);
                builder.AddAttribute(1, "RepositoryAlias", alias);
                builder.AddAttribute(2, "SelectedPath", selectedPath);
                builder.CloseComponent();
            });
    }

    /// <summary>Points the panel at a repository; the task ends when the read that starts does.
    /// The chapter asked for stays as it is without a <paramref name="selectedPath"/>.</summary>
    private static async Task ShowAsync(IRenderedComponent<IComponent> component, string? alias, string? selectedPath = null) =>
        await await StartShowingAsync(component, alias, selectedPath);

    /// <summary><see cref="ShowAsync"/>, ending once the read is out; the task it hands back ends with it.</summary>
    private static async Task<Task> StartShowingAsync(IRenderedComponent<IComponent> component, string? alias, string? selectedPath = null)
    {
        var parameters = new Dictionary<string, object?> { ["RepositoryAlias"] = alias };
        if (selectedPath is not null) parameters["SelectedPath"] = selectedPath;

        var shown = Task.CompletedTask;
        await component.InvokeAsync(() =>
        {
            shown = component.Instance.SetParametersAsync(ParameterView.FromDictionary(parameters));
        });
        return shown;
    }

    private static BunitContext Context(DevbookWorkspace workspace, IDevbookFolderSource folders)
    {
        var context = workspace.CreateBunitContext(folders);
        context.Services.AddSingleton<TechnologyDevbookService>();
        return context;
    }

    /// <summary>A fragment rather than the typed builder, whose parameter
    /// selectors cannot be written against a type chosen at run time.</summary>
    private static RenderFragment Panel(string panel) => builder =>
    {
        builder.OpenComponent(0, panel switch
        {
            "arc42" => typeof(Arc42DevbookPanel),
            "technology" => typeof(TechnologyDevbookPanel),
            "instructions" => typeof(InstructionsDevbookPanel),
            _ => typeof(DesignDevbookView)
        });
        builder.AddAttribute(1, "RepositoryAlias", DevbookWorkspace.Alias);
        builder.CloseComponent();
    };

    /// <summary>
    /// Delegates every question, and can hold or fail the content read every store
    /// makes: <c>Held</c> keeps it out until <see cref="Release()"/>, and
    /// <c>FailuresLeft</c> throws the way a folder moving mid-pull does, that many
    /// times, before reading normally.
    /// </summary>
    // Differs from StubFolderSource: wraps another source and can hold or fail its content reads.
    private sealed class FlakyDevbookFolderSource(IDevbookFolderSource inner) : IDevbookFolderSource
    {
        private readonly TaskCompletionSource _release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly ConcurrentDictionary<string, TaskCompletionSource> _releases = [];

        private readonly ConcurrentQueue<TaskCompletionSource> _held = [];

        public bool Held { get; set; }

        public int FailuresLeft { get; set; }

        public int ContentReads { get; private set; }

        public void Release() => _release.TrySetResult();

        /// <summary>Lets only one repository's reads go on.</summary>
        public void Release(string repositoryAlias) => ReleaseOf(repositoryAlias).TrySetResult();

        /// <summary>Lets only the read held longest go on.</summary>
        public void ReleaseOldest()
        {
            Assert.True(_held.TryDequeue(out var oldest));
            oldest.TrySetResult();
        }

        private TaskCompletionSource ReleaseOf(string? repositoryAlias) =>
            _releases.GetOrAdd(repositoryAlias ?? string.Empty, _ => new(TaskCreationOptions.RunContinuationsAsynchronously));

        public event Action? Changed
        {
            add => inner.Changed += value;
            remove => inner.Changed -= value;
        }

        public IReadOnlyList<DevbookFolderSetting> Folders(string? repositoryAlias) => inner.Folders(repositoryAlias);

        public DevbookFolderLocation Resolve(string key, string? repositoryAlias = null) => inner.Resolve(key, repositoryAlias);

        public void NotifyContentChanged() => inner.NotifyContentChanged();

        public async Task<DevbookFolderLocation> PrepareContentAsync(
            string key,
            string? repositoryAlias = null,
            IReadOnlyCollection<string>? relativePaths = null,
            CancellationToken cancellationToken = default)
        {
            ContentReads++;

            if (Held)
            {
                var own = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _held.Enqueue(own);
                await Task.WhenAny(_release.Task, ReleaseOf(repositoryAlias).Task, own.Task);
            }

            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new IOException($"The {key} folder moved while it was being read.");
            }

            return await inner.PrepareContentAsync(key, repositoryAlias, relativePaths, cancellationToken);
        }
    }

    /// <summary>While <see cref="Locking"/>, hands a chapter's text over and then keeps the file
    /// from every other reader.</summary>
    private sealed class LockingChapterFileReader : DevbookChapterFileReader, IDisposable
    {
        private FileStream? _lock;

        public bool Locking { get; set; } = true;

        public int Reads { get; private set; }

        internal override async Task<string> ReadAllTextAsync(string path, CancellationToken cancellationToken)
        {
            Reads++;
            var text = await base.ReadAllTextAsync(path, cancellationToken);
            if (Locking) _lock ??= new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return text;
        }

        public void Unlock()
        {
            Locking = false;
            _lock?.Dispose();
            _lock = null;
        }

        public void Dispose() => _lock?.Dispose();
    }
}
