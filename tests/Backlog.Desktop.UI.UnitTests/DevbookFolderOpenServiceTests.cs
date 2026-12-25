using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Contracts;
using Backlog.Modules.Devbook.FileSystem;

namespace Backlog.Desktop.UI.UnitTests;

public sealed class DevbookFolderOpenServiceTests : IDisposable
{
    private readonly List<TemporaryDirectory> _temps = [];

    [Fact]
    public async Task Opens_nested_knowledge_folder_in_configured_area()
    {
        var repo = TempDir();
        var target = Path.Combine(repo, ".domain", "intake");
        Directory.CreateDirectory(target);
        var launcher = new RecordingFolderEditorLauncher();
        var service = new DevbookFolderOpenService(new DevbookFolderSource(NewSettingsStore(repo)), new DevbookFolderFinder(), launcher);

        await service.OpenAsync("domain", "intake", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(Path.GetFullPath(target), launcher.OpenedFolder);
    }

    [Fact]
    public async Task Opens_area_root_folder()
    {
        var repo = TempDir();
        var target = Path.Combine(repo, ".domain");
        Directory.CreateDirectory(target);
        var launcher = new RecordingFolderEditorLauncher();
        var service = new DevbookFolderOpenService(new DevbookFolderSource(NewSettingsStore(repo)), new DevbookFolderFinder(), launcher);

        await service.OpenAsync("domain", ".domain", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(Path.GetFullPath(target), launcher.OpenedFolder);
    }

    [Fact]
    public async Task Opens_agents_folder_when_instructions_menu_displays_agent()
    {
        var repo = TempDir();
        var target = Path.Combine(repo, ".agents", "guides");
        Directory.CreateDirectory(target);
        var launcher = new RecordingFolderEditorLauncher();
        var service = new DevbookFolderOpenService(new DevbookFolderSource(NewSettingsStore(repo)), new DevbookFolderFinder(), launcher);

        await service.OpenAsync("instructions", ".agent/guides", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(Path.GetFullPath(target), launcher.OpenedFolder);
    }

    /// <summary>
    /// A review folder's root menu node carries the folder's own path
    /// (<c>defaults</c>) while its key is <c>review/defaults</c>; the node path
    /// names the root the key already resolved to, so it must not be appended a
    /// second time (<c>defaults\defaults</c>).
    /// </summary>
    [Theory]
    [InlineData("defaults", "")]
    [InlineData("defaults/tech", "tech")]
    [InlineData("tech", "tech")]
    public async Task Opens_review_folder_from_its_menu_node_path(string nodePath, string expectedRelative)
    {
        var repo = TempDir();
        var reviewRoot = Path.Combine(repo, "defaults");
        Directory.CreateDirectory(Path.Combine(reviewRoot, "tech"));
        var settings = NewSettingsStore(repo);
        Assert.IsType<Ok>(settings.AddReviewFolder("backlog", "defaults").Value);
        var launcher = new RecordingFolderEditorLauncher();
        var service = new DevbookFolderOpenService(new DevbookFolderSource(settings), new DevbookFolderFinder(), launcher);

        await service.OpenAsync(DevbookReviewFolders.Key("defaults"), nodePath, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(reviewRoot, expectedRelative))),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(launcher.OpenedFolder!)));
    }

    [Fact]
    public async Task Rejects_paths_outside_knowledge_root()
    {
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".domain"));
        var service = new DevbookFolderOpenService(new DevbookFolderSource(NewSettingsStore(repo)), new DevbookFolderFinder(), new RecordingFolderEditorLauncher());

        var error = await Assert.ThrowsAsync<DevbookFolderOpenException>(() => service.OpenAsync("domain", "../outside", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal("The selected devbook folder is outside the configured devbook root.", error.Message);
    }

    [Fact]
    public async Task Says_where_a_missing_folder_was_expected()
    {
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".domain"));
        var launcher = new RecordingFolderEditorLauncher();
        var service = new DevbookFolderOpenService(new DevbookFolderSource(NewSettingsStore(repo)), new DevbookFolderFinder(), launcher);

        var error = await Assert.ThrowsAsync<DevbookFolderOpenException>(() => service.OpenAsync("domain", "intake", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal($"The devbook folder was not found at {Path.GetFullPath(Path.Combine(repo, ".domain", "intake"))}.", error.Message);
        Assert.Null(launcher.OpenedFolder);
    }

    /// <summary>
    /// The launcher lives in the file-system adapter and knows nothing about
    /// knowledge, so it fails with the neutral <see cref="FolderEditorLaunchException"/>.
    /// The panes catch one type, so this service is the translation point — and a
    /// translation that reworded the message would change what the user reads
    /// about a VS Code that is not installed, which is the whole point of that
    /// message. So: same text, original kept as the cause.
    /// </summary>
    [Fact]
    public async Task Reports_a_launcher_failure_as_a_knowledge_failure_without_rewording_it()
    {
        const string launcherMessage = "Couldn't open VS Code. Install the 'code' command.";
        var repo = TempDir();
        Directory.CreateDirectory(Path.Combine(repo, ".domain"));
        var failure = new FolderEditorLaunchException(launcherMessage);
        var service = new DevbookFolderOpenService(
            new DevbookFolderSource(NewSettingsStore(repo)),
            new DevbookFolderFinder(),
            new ThrowingFolderEditorLauncher(failure));

        var error = await Assert.ThrowsAsync<DevbookFolderOpenException>(() => service.OpenAsync("domain", ".domain", cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal(launcherMessage, error.Message);
        Assert.Same(failure, error.InnerException);
    }

    [Fact]
    public async Task Opens_the_brain_root_folder()
    {
        var brainFolder = TempDir();
        var launcher = new RecordingFolderEditorLauncher();
        var service = new DevbookFolderOpenService(new DevbookFolderSource(NewSettingsStore(TempDir())), new DevbookFolderFinder(), launcher);

        await service.OpenBrainAsync(new BrainFolderSource(() => brainFolder), TestContext.Current.CancellationToken);

        Assert.Equal(Path.GetFullPath(brainFolder), Path.GetFullPath(launcher.OpenedFolder!));
    }

    [Fact]
    public async Task Refuses_to_open_a_brain_with_no_folder_set()
    {
        var launcher = new RecordingFolderEditorLauncher();
        var service = new DevbookFolderOpenService(new DevbookFolderSource(NewSettingsStore(TempDir())), new DevbookFolderFinder(), launcher);

        await Assert.ThrowsAsync<DevbookFolderOpenException>(() => service.OpenBrainAsync(new BrainFolderSource(() => null), TestContext.Current.CancellationToken));
        Assert.Null(launcher.OpenedFolder);
    }

    [Fact]
    public async Task Reports_a_launcher_failure_on_the_brain_without_rewording_it()
    {
        const string launcherMessage = "Couldn't open VS Code. Install the 'code' command.";
        var brainFolder = TempDir();
        var failure = new FolderEditorLaunchException(launcherMessage);
        var service = new DevbookFolderOpenService(new DevbookFolderSource(NewSettingsStore(TempDir())), new DevbookFolderFinder(), new ThrowingFolderEditorLauncher(failure));

        var error = await Assert.ThrowsAsync<DevbookFolderOpenException>(() => service.OpenBrainAsync(new BrainFolderSource(() => brainFolder), TestContext.Current.CancellationToken));

        Assert.Equal(launcherMessage, error.Message);
        Assert.Same(failure, error.InnerException);
    }

    public void Dispose()
    {
        foreach (var temp in _temps) temp.Dispose();
    }

    private GitHubSettingsStore NewSettingsStore(string repo)
    {
        var path = Path.Combine(TempDir(), "github.json");
        var settings = new GitHubSettingsStore(path);
        var (repositories, errors) = GitHubSettings.ParseText("JSdotNet/Backlog");
        Assert.Empty(errors);
        settings.SetRepositories(repositories);
        settings.SetCloneDirectory("backlog", repo);
        return settings;
    }

    private string TempDir()
    {
        var temp = new TemporaryDirectory("devbook-folder-open-tests");
        _temps.Add(temp);
        return temp.Path;
    }

    private sealed class RecordingFolderEditorLauncher : IFolderEditorLauncher
    {
        public string? OpenedFolder { get; private set; }

        public Task OpenFolderAsync(string folderPath, CancellationToken cancellationToken = default)
        {
            OpenedFolder = folderPath;
            return Task.CompletedTask;
        }

        public Task OpenFileAsync(string filePath, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class ThrowingFolderEditorLauncher(FolderEditorLaunchException failure) : IFolderEditorLauncher
    {
        public Task OpenFolderAsync(string folderPath, CancellationToken cancellationToken = default) =>
            throw failure;

        public Task OpenFileAsync(string filePath, CancellationToken cancellationToken = default) =>
            throw failure;
    }
}
