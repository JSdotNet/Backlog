using System.Text;
using System.Text.RegularExpressions;

using Backlog.Modules.Brain.Contracts;

namespace Backlog.Modules.Brain.UnitTests.FileSystem;

/// <summary>
/// The Books shelf against a real Brain folder (<c>.devbook/domain/brain/features.md#books</c>): it lists every <c>book</c> note
/// in shelf order, and each of its four writes lands in one book's own file — its
/// top <c>meta</c> block or its body — and nowhere else.
/// </summary>
public sealed class BrainBookShelfTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("brain-book-shelf-tests");

    public void Dispose() => _temp.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private BrainBookShelf Shelf() => new(new BrainFolderSource(() => _temp.Path));

    private string Write(string relativePath, string text)
    {
        var path = _temp.Combine(relativePath.Split('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    private string Read(string relativePath) => File.ReadAllText(_temp.Combine(relativePath.Split('/')));

    private const string Dune = "# Dune\n\n```meta\ntype: book\nauthor: Frank Herbert\nseries: Dune\nseries-index: 1\nstatus: read\nread: 2025-11\nrating: 4\n```\n\nSand.\n";

    private const string Messiah = "# Dune Messiah\n\n```meta\ntype: book\nauthor: Frank Herbert\nseries: Dune\nseries-index: 2\nstatus: wishlist\n```\n";

    [Fact]
    public async Task The_shelf_lists_every_book_note_in_shelf_order_and_nothing_else()
    {
        Write("resources/books/messiah.md", Messiah);
        Write("resources/books/dune.md", Dune);
        Write("resources/books/gtd.md", "# Getting Things Done\n\n```meta\ntype: book\nauthor: David Allen\nstatus: read\n```\n");
        Write("resources/books/not-a-book.md", "# Reading list\n\n```meta\ntype: note\n```\n");
        Write("books/hail-mary.md", "# Project Hail Mary\n\n```meta\ntype: book\nstatus: wishlist\n```\n");
        Write("resources/books/.draft.md", Dune);

        var books = await Shelf().ReadAsync(Ct);

        Assert.Equal(["Dune", "Dune Messiah", "Getting Things Done", "Project Hail Mary"], books.Select(book => book.Title));
        Assert.Equal("resources/books/dune.md", books[0].Path);
    }

    [Fact]
    public async Task A_brain_that_is_not_set_up_has_an_empty_shelf_and_refuses_writes()
    {
        var shelf = new BrainBookShelf(new BrainFolderSource(() => null));

        Assert.Empty(await shelf.ReadAsync(Ct));
        Assert.False((await shelf.AddAsync(new BrainBookDraft("Dune", null, null, null, BrainBookStatus.Read), Ct)).Written);
        Assert.False((await shelf.SetRatingAsync("resources/books/dune.md", 3, Ct)).Written);
    }

    [Fact]
    public async Task A_rating_and_a_note_are_written_into_the_book_and_nowhere_else()
    {
        Write("resources/books/dune.md", Dune);
        var before = Directory.GetFiles(_temp.Path, "*", SearchOption.AllDirectories);
        var shelf = Shelf();

        Assert.True((await shelf.SetRatingAsync("resources/books/dune.md", 5, Ct)).Written);
        Assert.True((await shelf.SetNoteAsync("resources/books/dune.md", "Spice.\nMore spice.", Ct)).Written);

        Assert.Equal(
            Dune.Replace("rating: 4", "rating: 5", StringComparison.Ordinal).Replace("Sand.\n", "Spice.\nMore spice.\n", StringComparison.Ordinal),
            Read("resources/books/dune.md"));
        Assert.Equal(before, Directory.GetFiles(_temp.Path, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Mark_as_read_sets_the_status_and_this_month()
    {
        var path = Write("resources/books/messiah.md", Messiah);
        File.WriteAllBytes(path, [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(Messiah.Replace("\n", "\r\n", StringComparison.Ordinal))]);
        var shelf = Shelf();

        Assert.Matches(new Regex(@"^\d{4}-\d{2}$"), shelf.CurrentMonth);
        Assert.True((await shelf.MarkReadAsync("resources/books/messiah.md", Ct)).Written);

        var bytes = File.ReadAllBytes(path);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal(
            Messiah.Replace("status: wishlist\n", $"status: read\nread: {shelf.CurrentMonth}\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal),
            Encoding.UTF8.GetString(bytes[3..]));

        var book = Assert.Single(await shelf.ReadAsync(Ct));
        Assert.Equal(BrainBookStatus.Read, book.Status);
    }

    [Fact]
    public async Task A_wishlist_book_takes_no_rating_and_a_path_outside_the_brain_is_refused()
    {
        Write("resources/books/messiah.md", Messiah);
        Write("projects/plan.md", "# Plan\n\n```meta\ntype: project\n```\n");
        var shelf = Shelf();

        Assert.False((await shelf.SetRatingAsync("resources/books/messiah.md", 3, Ct)).Written);
        Assert.False((await shelf.SetNoteAsync("../outside.md", "x", Ct)).Written);
        Assert.False((await shelf.SetNoteAsync("projects/plan.md", "x", Ct)).Written);
        Assert.Equal(Messiah, Read("resources/books/messiah.md"));
        Assert.Equal("# Plan\n\n```meta\ntype: project\n```\n", Read("projects/plan.md"));
    }

    [Fact]
    public async Task Add_book_writes_a_new_note_from_the_template_and_never_overwrites()
    {
        Write("_templates/book.md", "# Book title\n\n```meta\ntype: book\nauthor:\nseries:\nseries-index:\nstatus: wishlist\nread:\nrating:\n# a comment the template keeps\n```\n\nGuidance.\n");
        Write("resources/books/dune.md", Dune);
        var shelf = Shelf();

        var added = await shelf.AddAsync(new BrainBookDraft("Dune", "Frank Herbert", "Dune", "1", BrainBookStatus.Wishlist), Ct);

        Assert.True(added.Written);
        Assert.Equal("resources/books/dune-2.md", added.Path);
        Assert.Equal(Dune, Read("resources/books/dune.md"));
        Assert.Equal(
            "# Dune\n\n```meta\ntype: book\nauthor: Frank Herbert\nseries: Dune\nseries-index: 1\nstatus: wishlist\nread:\nrating:\n# a comment the template keeps\n```\n",
            Read("resources/books/dune-2.md"));

        var read = await shelf.AddAsync(new BrainBookDraft("Children of Time", "Adrian Tchaikovsky", null, null, BrainBookStatus.Read), Ct);
        Assert.Equal("resources/books/children-of-time.md", read.Path);
        Assert.Contains($"status: read\nread: {shelf.CurrentMonth}\n", Read("resources/books/children-of-time.md"), StringComparison.Ordinal);

        Assert.Equal(3, (await shelf.ReadAsync(Ct)).Count);
    }

    [Fact]
    public async Task Add_book_without_a_template_uses_the_shipped_fields()
    {
        var added = await Shelf().AddAsync(new BrainBookDraft("Leviathan Wakes", "James S. A. Corey", "The Expanse", "1", BrainBookStatus.Wishlist), Ct);

        Assert.Equal("resources/books/leviathan-wakes.md", added.Path);
        Assert.Equal(
            "# Leviathan Wakes\n\n```meta\ntype: book\nauthor: James S. A. Corey\nseries: The Expanse\nseries-index: 1\nstatus: wishlist\nread:\nrating:\n```\n",
            Read("resources/books/leviathan-wakes.md"));
    }

    private void WriteBytes(string relativePath, byte[] bytes)
    {
        var path = _temp.Combine(relativePath.Split('/'));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, bytes);
    }

    [Fact]
    public async Task A_cover_beside_the_note_is_read_as_a_data_uri()
    {
        Write("resources/books/dune.md", Dune.Replace("rating: 4\n", "rating: 4\ncover: covers/dune.png\n", StringComparison.Ordinal));
        WriteBytes("resources/books/covers/dune.png", [0x89, 0x50, 0x4E, 0x47]);
        WriteBytes("attachments/dune.jpg", [1, 2, 3]);
        var shelf = Shelf();

        var book = Assert.Single(await shelf.ReadAsync(Ct));
        Assert.Equal("covers/dune.png", book.Cover);

        Assert.Equal("data:image/png;base64,iVBORw==", await shelf.ReadCoverAsync(book.Path, book.Cover!, Ct));
        Assert.Equal("data:image/jpeg;base64,AQID", await shelf.ReadCoverAsync(book.Path, "../../attachments/dune.jpg", Ct));
    }

    [Fact]
    public async Task An_http_cover_is_handed_on_unchanged()
    {
        Assert.Equal(
            "https://covers.example.org/dune.jpg",
            await Shelf().ReadCoverAsync("resources/books/dune.md", "https://covers.example.org/dune.jpg", Ct));
    }

    [Fact]
    public async Task A_cover_outside_the_brain_missing_too_large_or_not_an_image_is_refused()
    {
        Write("resources/books/dune.md", Dune);
        WriteBytes("resources/books/notes.txt", [1, 2, 3]);
        WriteBytes("resources/books/big.png", new byte[BrainBookShelf.MaxCoverBytes + 1]);
        var outside = Path.Combine(Path.GetDirectoryName(_temp.Path)!, "outside-" + Guid.NewGuid().ToString("N") + ".png");
        File.WriteAllBytes(outside, [1, 2, 3]);
        var shelf = Shelf();

        try
        {
            Assert.Null(await shelf.ReadCoverAsync("resources/books/dune.md", "../../../" + Path.GetFileName(outside), Ct));
            Assert.Null(await shelf.ReadCoverAsync("resources/books/dune.md", outside, Ct));
            Assert.Null(await shelf.ReadCoverAsync("resources/books/dune.md", "missing.png", Ct));
            Assert.Null(await shelf.ReadCoverAsync("resources/books/dune.md", "big.png", Ct));
            Assert.Null(await shelf.ReadCoverAsync("resources/books/dune.md", "notes.txt", Ct));
            Assert.Null(await shelf.ReadCoverAsync("resources/books/dune.md", "file:///C:/dune.png", Ct));
            Assert.Null(await new BrainBookShelf(new BrainFolderSource(() => null)).ReadCoverAsync("resources/books/dune.md", "covers/dune.png", Ct));
        }
        finally
        {
            File.Delete(outside);
        }
    }

    [Fact]
    public async Task A_cover_path_the_file_system_cannot_take_is_refused_not_thrown()
    {
        Write("resources/books/dune.md", Dune);
        var shelf = Shelf();

        Assert.Null(await shelf.ReadCoverAsync("resources/books/dune.md", "cov" + (char)0 + "er.png", Ct));
        Assert.Null(await shelf.ReadCoverAsync("resources/books/du\0ne.md", "cover.png", Ct));
        Assert.Null(await shelf.ReadCoverAsync("resources/books/dune.md", "covers/<>|.png", Ct));
    }

    [Fact]
    public async Task A_cover_is_read_again_only_when_its_file_changed()
    {
        Write("resources/books/dune.md", Dune);
        WriteBytes("resources/books/dune.png", [1, 2, 3]);
        var shelf = Shelf();

        Assert.Equal("data:image/png;base64,AQID", await shelf.ReadCoverAsync("resources/books/dune.md", "dune.png", Ct));

        var path = _temp.Combine("resources", "books", "dune.png");
        File.WriteAllBytes(path, [4, 5, 6, 7]);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));

        Assert.Equal("data:image/png;base64,BAUGBw==", await shelf.ReadCoverAsync("resources/books/dune.md", "dune.png", Ct));
    }

    [Fact]
    public async Task A_cover_behind_a_link_is_not_followed()
    {
        Write("resources/books/dune.md", Dune);
        var outside = Path.Combine(Path.GetDirectoryName(_temp.Path)!, "outside-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(outside);
        File.WriteAllBytes(Path.Combine(outside, "dune.png"), [1, 2, 3]);
        WriteBytes("resources/books/real.png", [1, 2, 3]);

        try
        {
            try
            {
                Directory.CreateSymbolicLink(_temp.Combine("resources", "books", "linked"), outside);
                File.CreateSymbolicLink(_temp.Combine("resources", "books", "link.png"), _temp.Combine("resources", "books", "real.png"));
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                Assert.Skip("This machine does not let the test create a symbolic link: " + exception.Message);
            }

            var shelf = Shelf();
            Assert.Null(await shelf.ReadCoverAsync("resources/books/dune.md", "linked/dune.png", Ct));
            Assert.Null(await shelf.ReadCoverAsync("resources/books/dune.md", "link.png", Ct));
            Assert.NotNull(await shelf.ReadCoverAsync("resources/books/dune.md", "real.png", Ct));
        }
        finally
        {
            Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public async Task A_cover_below_a_junction_is_not_followed()
    {
        Write("resources/books/dune.md", Dune);
        WriteBytes("attachments/dune.png", [1, 2, 3]);
        DirectoryLinks.Create(_temp.Combine("resources", "books", "covers"), _temp.Combine("attachments"));

        Assert.Null(await Shelf().ReadCoverAsync("resources/books/dune.md", "covers/dune.png", Ct));
    }

    [Fact]
    public async Task A_cover_below_a_folder_onedrive_marked_is_read()
    {
        Write("resources/books/dune.md", Dune);
        WriteBytes("resources/books/covers/dune.png", [1, 2, 3]);
        CloudReparsePoints.MarkFolderOrSkip(_temp.Combine("resources", "books", "covers"));

        Assert.Equal("data:image/png;base64,AQID", await Shelf().ReadCoverAsync("resources/books/dune.md", "covers/dune.png", Ct));
    }

    [Fact]
    public async Task Covers_past_the_cache_cap_are_still_read_whole()
    {
        Write("resources/books/dune.md", Dune);
        var shelf = Shelf();
        for (var index = 0; index < 300; index++)
        {
            WriteBytes($"resources/books/c{index}.png", [(byte)index]);
            Assert.Equal($"data:image/png;base64,{Convert.ToBase64String([(byte)index])}", await shelf.ReadCoverAsync("resources/books/dune.md", $"c{index}.png", Ct));
        }

        Assert.Equal($"data:image/png;base64,{Convert.ToBase64String([0])}", await shelf.ReadCoverAsync("resources/books/dune.md", "c0.png", Ct));
    }
}
