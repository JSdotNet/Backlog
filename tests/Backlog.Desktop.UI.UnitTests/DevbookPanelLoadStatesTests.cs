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

    [Fact]
    public async Task A_read_of_a_repository_since_left_does_not_end_the_wait_for_the_next_one()
    {
        using var workspace = DevbookWorkspace.Create();
        var folders = new FlakyDevbookFolderSource(workspace.Folders) { Held = true };
        await using var context = Context(workspace, folders);

        var component = context.Render<InstructionsDevbookPanel>();
        var left = ShowAsync(component, DevbookWorkspace.Alias);
        var next = ShowAsync(component, "other");

        folders.Release(DevbookWorkspace.Alias);
        await left;

        Assert.NotEmpty(component.FindAll("[data-testid='instructions-loading']"));

        folders.Release();
        await next;

        Assert.Empty(component.FindAll("[data-testid='instructions-loading']"));
    }

    [Fact]
    public async Task Going_back_to_a_repository_on_screen_does_not_wait_for_the_one_that_was_left()
    {
        using var workspace = DevbookWorkspace.Create();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        await using var context = Context(workspace, folders);

        var component = context.Render<InstructionsDevbookPanel>();
        await ShowAsync(component, DevbookWorkspace.Alias);

        folders.Held = true;
        var left = ShowAsync(component, "other");
        await ShowAsync(component, DevbookWorkspace.Alias);

        Assert.Empty(component.FindAll("[data-testid='instructions-loading']"));
        Assert.Contains("Instructions: Alpha", component.Markup, StringComparison.Ordinal);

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

    [Fact]
    public void Going_back_to_a_repository_that_read_before_another_failed_shows_its_instructions()
    {
        using var workspace = DevbookWorkspace.Create();
        var folders = new FlakyDevbookFolderSource(workspace.Folders);
        using var context = Context(workspace, folders);

        var component = context.Render<InstructionsDevbookPanel>(parameters => parameters
            .Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias));
        component.WaitForAssertion(() => Assert.Contains("Instructions: Alpha", component.Markup, StringComparison.Ordinal));

        folders.FailuresLeft = 1;
        component.Render(parameters => parameters.Add(parameter => parameter.RepositoryAlias, "other"));
        component.WaitForAssertion(() => Assert.NotEmpty(component.FindAll("[data-testid='instructions-load-error']")));

        component.Render(parameters => parameters.Add(parameter => parameter.RepositoryAlias, DevbookWorkspace.Alias));

        component.WaitForAssertion(() =>
        {
            Assert.Contains("Instructions: Alpha", component.Markup, StringComparison.Ordinal);
            Assert.Empty(component.FindAll("[data-testid='instructions-load-error']"));
        });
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

    /// <summary>Points the panel at a repository; the task ends when the read that starts does.</summary>
    private static Task ShowAsync(IRenderedComponent<InstructionsDevbookPanel> component, string? alias) =>
        component.InvokeAsync(() => component.Instance.SetParametersAsync(
            ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(InstructionsDevbookPanel.RepositoryAlias)] = alias
            })));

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

        public bool Held { get; set; }

        public int FailuresLeft { get; set; }

        public int ContentReads { get; private set; }

        public void Release() => _release.TrySetResult();

        /// <summary>Lets only one repository's reads go on.</summary>
        public void Release(string repositoryAlias) => ReleaseOf(repositoryAlias).TrySetResult();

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

            if (Held) await Task.WhenAny(_release.Task, ReleaseOf(repositoryAlias).Task);

            if (FailuresLeft > 0)
            {
                FailuresLeft--;
                throw new IOException($"The {key} folder moved while it was being read.");
            }

            return await inner.PrepareContentAsync(key, repositoryAlias, relativePaths, cancellationToken);
        }
    }
}
