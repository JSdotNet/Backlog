using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Adapters.FileSystem;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// A domain page's demo may sit in another devbook folder. A branch snapshot fetched
/// the domain folder alone, so the store asks for each such file through the folder
/// that holds it, and only for one the branch has.
/// </summary>
public sealed class DomainDevbookStoreRepositoryFilesTests : IDisposable
{
    private static readonly DevbookFolderSetting Domain = new(".domain", "Domain", ".devbook/domain");
    private static readonly DevbookFolderSetting Design = new(".design", "Design", ".devbook/design");

    private readonly TemporaryDirectory _root = new("backlog-domain-repository-files");

    public DomainDevbookStoreRepositoryFilesTests()
    {
        Directory.CreateDirectory(Path.Combine(_root.Path, ".devbook", "domain"));
        Directory.CreateDirectory(Path.Combine(_root.Path, ".devbook", "design"));
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task A_snapshot_fetches_a_listed_file_through_the_folder_that_holds_it()
    {
        var source = new FakeDevbookFolderSource(_root.Path, Domain, Design)
        {
            Source = DevbookSourceKind.Branch,
            Listing = new DevbookSnapshotFileTree(_root.Path, [new DevbookSnapshotEntry(".devbook/design/guest-page.demo.html", "blob", false)])
        };
        using var store = new DomainDevbookStore(source);

        await store.PrepareRepositoryFilesAsync(
            "backlog",
            [".devbook/design/guest-page.demo.html", ".devbook/design/gone.demo.html", ".devbook/arc42/outside.demo.html"],
            TestContext.Current.CancellationToken);

        Assert.Equal([(".design", (string?)"guest-page.demo.html")], source.Prepared);
    }

    [Fact]
    public async Task A_clone_fetches_nothing()
    {
        var source = new FakeDevbookFolderSource(_root.Path, Domain, Design);
        using var store = new DomainDevbookStore(source);

        await store.PrepareRepositoryFilesAsync("backlog", [".devbook/design/guest-page.demo.html"], TestContext.Current.CancellationToken);

        Assert.Empty(source.Prepared);
    }
}
