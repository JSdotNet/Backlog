using Backlog.Infrastructure.GitHub;
using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.FileSystem;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.Adapters.UnitTests.Mcp;

/// <summary>
/// A chapter read lists the page's click demos by path — the ones beside it whose
/// name pairs them with the page, and every place a <c>demo</c> field names — and
/// never carries their HTML.
/// </summary>
public sealed class ChapterDemoTests : IDisposable
{
    private const string Html = "<!doctype html><title>Ordering</title><p>SCREEN-MARKUP</p>";

    private const string Features = """
        # Ordering Features

        ```meta
        status: active
        demo: [.domain/ordering/flows.demo.html#walkthrough/checkout, .domain/ordering/gone.demo.html]
        ```

        Orders are placed here.

        ## Checkout

        ```meta
        demo: ".domain/ordering/features.demo.html#cart/total?role=buyer&flags=promo,gift"
        ```

        The cart becomes an order.
        """;

    // A page naming a demo another devbook folder holds, repository-relative, and
    // one that is not there.
    private const string Guests = """
        # Guests

        ```meta
        demo: [.devbook/design/guest-page.demo.html#bring, .devbook/design/gone.demo.html]
        ```

        Who comes.
        """;

    private static readonly TasksRepositoryRef Backlog = new("backlog", "JSdotNet", "Backlog");

    private readonly TemporaryDirectory _root = new("backlog-mcp-demos");

    public ChapterDemoTests()
    {
        var context = Directory.CreateDirectory(Path.Combine(_root.Path, ".domain", "ordering"));

        File.WriteAllText(Path.Combine(context.FullName, "context.md"), "# Ordering\n");
        File.WriteAllText(Path.Combine(context.FullName, "features.md"), Features);
        File.WriteAllText(Path.Combine(context.FullName, "demo.html"), Html);
        File.WriteAllText(Path.Combine(context.FullName, "features.demo.html"), Html);
        File.WriteAllText(Path.Combine(context.FullName, "features.checkout.demo.html"), Html);
        File.WriteAllText(Path.Combine(context.FullName, "flows.demo.html"), Html);
        File.WriteAllText(Path.Combine(context.FullName, "guests.md"), Guests);
    }

    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task A_page_lists_its_demos_by_name_then_by_field_in_document_order()
    {
        var answer = await Read(".domain/ordering/features.md");

        Assert.Equal(
            [
                new ChapterDemoPayload(".domain/ordering/features.demo.html", null, "name", null, true),
                new ChapterDemoPayload(".domain/ordering/flows.demo.html", "walkthrough/checkout", "field", 1, true),
                new ChapterDemoPayload(".domain/ordering/gone.demo.html", null, "field", 1, false),
                new ChapterDemoPayload(".domain/ordering/features.demo.html", "cart/total?role=buyer&flags=promo,gift", "field", 4, true)
            ],
            answer.Demos);
    }

    /// <summary>A field's block is the parse's index — the one a review read
    /// shows the <c>meta</c> fence at, and the one notes anchor to.</summary>
    [Fact]
    public async Task A_field_names_the_meta_block_it_sits_in()
    {
        var review = await Tools().ReadChapterAsync(
            "JSdotNet/Backlog", ".domain/ordering/features.md", review: true, TestContext.Current.CancellationToken);

        Assert.All(
            review.Demos.Where(demo => demo.Block is not null),
            demo => Assert.Equal("meta", review.Blocks.Single(block => block.Index == demo.Block).Language));
    }

    [Fact]
    public async Task The_context_owns_demo_html_and_a_split_page_its_own()
    {
        var context = await Read(".domain/ordering/context.md");

        var demo = Assert.Single(context.Demos);
        Assert.Equal(".domain/ordering/demo.html", demo.Path);
        Assert.Equal("name", demo.PairedBy);
    }

    [Fact]
    public async Task No_demo_html_travels_in_the_answer()
    {
        var answer = await Read(".domain/ordering/features.md");

        Assert.DoesNotContain("SCREEN-MARKUP", answer.Markdown, StringComparison.Ordinal);
        Assert.NotEmpty(answer.Demos);
    }

    [Fact]
    public async Task A_demo_is_not_a_chapter_a_session_can_read()
    {
        var tools = Tools();

        await Assert.ThrowsAnyAsync<Exception>(() => tools.ReadChapterAsync(
            "JSdotNet/Backlog", ".domain/ordering/features.demo.html", cancellationToken: TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_clone_finds_a_demo_another_devbook_folder_holds()
    {
        var design = Directory.CreateDirectory(Path.Combine(_root.Path, ".devbook", "design"));
        File.WriteAllText(Path.Combine(design.FullName, "guest-page.demo.html"), Html);

        var answer = await Read(".domain/ordering/guests.md");

        Assert.Equal(
            [
                new ChapterDemoPayload(".devbook/design/guest-page.demo.html", "bring", "field", 1, true),
                new ChapterDemoPayload(".devbook/design/gone.demo.html", null, "field", 1, false)
            ],
            answer.Demos);
    }

    /// <summary>A snapshot holds on disk only what was fetched — here the chapter
    /// alone — so its demos are told from the branch's listing.</summary>
    [Fact]
    public async Task A_branch_snapshot_tells_its_demos_from_the_branch_listing()
    {
        var listing = new DevbookSnapshotFileTree(_root.Path,
        [
            new DevbookSnapshotEntry(".domain/ordering/guests.md", "blob", false),
            new DevbookSnapshotEntry(".domain/ordering/guests.demo.html", "blob", false),
            new DevbookSnapshotEntry(".devbook/design/guest-page.demo.html", "blob", false)
        ]);

        var answer = await Read(".domain/ordering/guests.md", new FakeDevbookFolderSource(_root.Path, DomainFolder)
        {
            Source = DevbookSourceKind.Branch,
            Listing = listing
        });

        Assert.Equal(
            [
                new ChapterDemoPayload(".domain/ordering/guests.demo.html", null, "name", null, true),
                new ChapterDemoPayload(".devbook/design/guest-page.demo.html", "bring", "field", 1, true),
                new ChapterDemoPayload(".devbook/design/gone.demo.html", null, "field", 1, false)
            ],
            answer.Demos);
    }

    [Fact]
    public async Task A_branch_snapshot_without_its_listing_cannot_tell_its_demos()
    {
        var answer = await Read(".domain/ordering/guests.md", new FakeDevbookFolderSource(_root.Path, DomainFolder)
        {
            Source = DevbookSourceKind.Branch
        });

        Assert.Equal(
            [
                new ChapterDemoPayload(".devbook/design/guest-page.demo.html", "bring", "field", 1, null),
                new ChapterDemoPayload(".devbook/design/gone.demo.html", null, "field", 1, null)
            ],
            answer.Demos);
    }

    private static readonly DevbookFolderSetting DomainFolder = new(".domain", "Domain", ".domain");

    private Task<ChapterPayload> Read(string chapterPath, FakeDevbookFolderSource? source = null) =>
        Tools(source).ReadChapterAsync("JSdotNet/Backlog", chapterPath, review: false, TestContext.Current.CancellationToken);

    private DevbookTools Tools(FakeDevbookFolderSource? source = null) =>
        new(
            source ?? new FakeDevbookFolderSource(_root.Path, DomainFolder),
            new FakeDevbookAnnotationStore(),
            new FakeRepositoryDirectory([Backlog]));
}
