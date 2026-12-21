using System.Text;

using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Sessions.Abstractions;
using Backlog.SharedKernel.Storage;

using Microsoft.Extensions.Time.Testing;

using ModelContextProtocol;

namespace Backlog.Modules.Notifications.UnitTests.Mcp;

/// <summary>
/// The <c>images</c> argument of <c>notify</c> and <c>ask</c> (local ADR 0039 §8,
/// <c>.devbook/domain/notifications/requirements.md#attaching-images-from-an-agent</c>): full
/// paths of files the app reads only inside a registered clone or one of its worktrees, through
/// no link, checked by their text before any file system call, then by the file they open —
/// one refused image refusing the whole call, and the draft carrying each file's real path in
/// call order. Real files in a temporary folder registered as a clone, with a real junction, a
/// real symbolic link and real worktree metadata.
/// </summary>
public sealed class NotificationToolsImageTests : IDisposable
{
    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private readonly TemporaryDirectory _root = new("notification-tools-images");
    private readonly FakeNotifications _notifications = new();
    private readonly RecordingClones _clones;

    public NotificationToolsImageTests()
    {
        Directory.CreateDirectory(Clone(".git"));
        Directory.CreateDirectory(Clone("shots"));
        Directory.CreateDirectory(_root.Combine("outside"));
        _clones = new RecordingClones(new RegisteredClone("JSdotNet/Backlog", Clone()));
    }

    public void Dispose() => _root.Dispose();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    // --- what is published ----------------------------------------------------------------

    [Fact]
    public async Task Notify_with_images_publishes_each_real_path_in_call_order_and_answers_the_id()
    {
        var board = Png(Clone("shots", "board.png"));
        var photo = Jpeg(Clone("shots", "photo.jpg"));
        var sketch = Webp(Clone("shots", "sketch.webp"));

        var payload = await Tools().Notify.NotifyAsync("Look", images: [sketch, board, photo], cancellationToken: Cancellation);

        var (id, draft) = Assert.Single(_notifications.Published);
        Assert.Equal(id, payload.Id);
        Assert.Collection(
            draft.Images!,
            image => Assert.Equal(("sketch.webp", "image/webp", new FileInfo(sketch).Length), (image.Name, image.ContentType, image.SizeBytes)),
            image => Assert.Equal(("board.png", "image/png", new FileInfo(board).Length), (image.Name, image.ContentType, image.SizeBytes)),
            image => Assert.Equal(("photo.jpg", "image/jpeg", new FileInfo(photo).Length), (image.Name, image.ContentType, image.SizeBytes)));
        Assert.Equal([Real(sketch), Real(board), Real(photo)], draft.Images!.Select(image => image.Path), LocalPaths.Comparer);
    }

    [Fact]
    public async Task Ask_which_of_two_layouts_carries_both_images_in_order()
    {
        var first = Png(Clone("shots", "layout-a.png"));
        var second = Png(Clone("shots", "layout-b.png"));

        await Tools().Ask.AskAsync("Which of these two layouts?", ["A", "B"], images: [first, second], cancellationToken: Cancellation);

        var draft = Assert.Single(_notifications.Published).Draft;
        Assert.Equal(NotificationKind.Question, draft.Kind);
        Assert.Equal(["layout-a.png", "layout-b.png"], draft.Images!.Select(image => image.Name));
        Assert.Equal([Real(first), Real(second)], draft.Images!.Select(image => image.Path), LocalPaths.Comparer);
    }

    [Fact]
    public async Task A_path_spelled_with_dots_is_published_as_the_file_it_names()
    {
        var board = Png(Clone("shots", "board.png"));

        await Tools().Notify.NotifyAsync("Look", images: [Clone("shots", ".", "..", "shots", "board.png")], cancellationToken: Cancellation);

        Assert.Equal(Real(board), Assert.Single(Assert.Single(_notifications.Published).Draft.Images!).Path, LocalPaths.Comparer);
    }

    [Fact]
    public async Task No_images_and_an_empty_list_publish_as_before_without_asking_for_the_checkouts()
    {
        await Tools().Notify.NotifyAsync("One", cancellationToken: Cancellation);
        await Tools().Notify.NotifyAsync("Two", images: [], cancellationToken: Cancellation);

        Assert.All(_notifications.Published, published => Assert.Empty(published.Draft.Images ?? []));
        Assert.Equal(0, _clones.Calls);
    }

    [Fact]
    public async Task A_relayed_ask_with_images_is_refused_before_the_relay_is_asked()
    {
        var relay = new FakeQuestionRelay(new FakeTimeProvider());
        var board = Png(Clone("shots", "board.png"));

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            NotificationToolSet.Over(_notifications, relay, clones: _clones)
                .Ask.AskAsync(sessionId: "sess-1", questions: [new AskQuestion("Which?")], images: [board], cancellationToken: Cancellation));

        Assert.StartsWith("notification.image_invalid", failure.Message, StringComparison.Ordinal);
        Assert.Empty(relay.Asked);
        Assert.Empty(_notifications.Published);
    }

    // --- which paths are allowed ------------------------------------------------------------

    [Fact]
    public async Task A_path_outside_every_checkout_is_not_allowed_with_one_answer_whether_or_not_it_exists()
    {
        var there = Png(_root.Combine("outside", "secret.png"));
        var absent = _root.Combine("outside", "absent.png");

        var existing = await RefusedNotify(there);
        var missing = await RefusedNotify(absent);

        Assert.StartsWith("notification.image_not_allowed: Image 1:", existing.Message, StringComparison.Ordinal);
        Assert.Equal(existing.Message, missing.Message);
        Assert.DoesNotContain(_root.Path, existing.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Empty(_notifications.Published);
    }

    [Fact]
    public async Task A_path_climbing_out_of_the_checkout_with_dots_is_not_allowed()
    {
        Png(_root.Combine("outside", "secret.png"));

        var failure = await RefusedNotify(Clone("shots", "..", "..", "outside", "secret.png"));

        Assert.StartsWith("notification.image_not_allowed", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_folder_beside_the_clone_that_shares_its_name_as_a_prefix_is_not_inside_it()
    {
        Directory.CreateDirectory(_root.Combine("clone2"));
        var beside = Png(_root.Combine("clone2", "board.png"));

        var failure = await RefusedNotify(beside);

        Assert.StartsWith("notification.image_not_allowed", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_junction_folder_inside_a_checkout_is_not_allowed()
    {
        Png(_root.Combine("outside", "board.png"));
        DirectoryLinks.Create(Clone("linked"), _root.Combine("outside"));

        var failure = await RefusedNotify(Clone("linked", "board.png"));

        Assert.StartsWith("notification.image_not_allowed", failure.Message, StringComparison.Ordinal);
        Assert.Empty(_notifications.Published);
    }

    /// <summary>Skipped where this machine will not make a symbolic link without elevation.</summary>
    [Fact]
    public async Task A_symbolic_link_folder_inside_a_checkout_is_not_allowed()
    {
        Png(_root.Combine("outside", "board.png"));
        DirectoryLinks.CreateSymbolicLinkOrSkip(Clone("linked"), _root.Combine("outside"));

        var failure = await RefusedNotify(Clone("linked", "board.png"));

        Assert.StartsWith("notification.image_not_allowed", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>Skipped where this machine will not make a file link without elevation.</summary>
    [Fact]
    public async Task A_symbolic_link_file_inside_a_checkout_is_not_allowed()
    {
        var secret = Png(_root.Combine("outside", "secret.png"));
        DirectoryLinks.CreateFileLinkOrSkip(Clone("shots", "board.png"), secret);

        var failure = await RefusedNotify(Clone("shots", "board.png"));

        Assert.StartsWith("notification.image_not_allowed", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_checkout_folder_kept_behind_a_junction_of_the_persons_own_is_read()
    {
        Directory.CreateDirectory(_root.Combine("real", "shots"));
        var board = Png(_root.Combine("real", "shots", "board.png"));
        DirectoryLinks.Create(_root.Combine("behind"), _root.Combine("real"));
        var clones = new RecordingClones(new RegisteredClone("JSdotNet/Backlog", _root.Combine("behind")));

        await Tools(clones).Notify.NotifyAsync("Look", images: [_root.Combine("behind", "shots", "board.png")], cancellationToken: Cancellation);

        Assert.Equal(Real(board), Assert.Single(Assert.Single(_notifications.Published).Draft.Images!).Path, LocalPaths.Comparer);
    }

    [Fact]
    public async Task A_path_under_the_git_folder_is_not_allowed()
    {
        var config = Png(Clone(".git", "config.png"));

        var failure = await RefusedNotify(config);

        Assert.StartsWith("notification.image_not_allowed", failure.Message, StringComparison.Ordinal);
    }

    public static TheoryData<string> PathsRefusedByTheirText()
    {
        var unused = Enumerable.Range('D', 'Z' - 'D' + 1).Select(letter => (char)letter)
            .FirstOrDefault(letter => !DriveInfo.GetDrives().Any(drive => char.ToUpperInvariant(drive.Name[0]) == letter));

        var paths = new TheoryData<string>
        {
            @"\\host\share\a.png",
            @"\\?\C:\x\a.png",
            @"\\.\C:\x\a.png",
            @"\\?\UNC\host\share\a.png",
            @"shots\a.png",
            @"..\a.png",
            @"C:x\a.png",
            @"C:\x\a.png:stream",
            @"C:\x\a.png::$DATA",
            "",
            " ",
        };

        if (unused != default) paths.Add(unused + @":\x\a.png");

        return paths;
    }

    /// <summary>Refused by its text, before any file system call: the checkouts — whose listing
    /// reads each clone's git metadata — are never asked for.</summary>
    [Theory]
    [MemberData(nameof(PathsRefusedByTheirText))]
    public async Task A_path_refused_by_its_text_is_not_allowed_and_never_asks_for_the_checkouts(string path)
    {
        var failure = await RefusedNotify(path);

        Assert.StartsWith("notification.image_not_allowed: Image 1:", failure.Message, StringComparison.Ordinal);
        Assert.Equal(0, _clones.Calls);
    }

    [Fact]
    public async Task An_alternate_stream_of_a_file_inside_the_checkout_is_refused_by_its_text()
    {
        Png(Clone("shots", "board.png"));

        var failure = await RefusedNotify(Clone("shots", "board.png") + ":hidden.png");

        Assert.StartsWith("notification.image_not_allowed", failure.Message, StringComparison.Ordinal);
        Assert.Equal(0, _clones.Calls);
    }

    [Fact]
    public async Task A_host_with_no_registered_clones_refuses_every_image()
    {
        var board = Png(Clone("shots", "board.png"));

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            NotificationToolSet.Over(_notifications).Notify.NotifyAsync("Look", images: [board], cancellationToken: Cancellation));

        Assert.StartsWith("notification.image_not_allowed", failure.Message, StringComparison.Ordinal);
        Assert.Empty(_notifications.Published);
    }

    // --- worktrees --------------------------------------------------------------------------

    [Fact]
    public async Task A_worktree_outside_the_clone_folder_that_the_clone_names_back_is_attached()
    {
        var worktree = Worktree("feature", claims: Clone(".git", "worktrees", "feature"));
        var board = Png(Path.Combine(worktree, "board.png"));

        await Tools().Notify.NotifyAsync("Look", images: [board], cancellationToken: Cancellation);

        Assert.Equal(Real(board), Assert.Single(Assert.Single(_notifications.Published).Draft.Images!).Path, LocalPaths.Comparer);
    }

    [Fact]
    public async Task A_worktree_whose_git_file_names_another_entry_is_not_allowed()
    {
        Directory.CreateDirectory(Clone(".git", "worktrees", "other"));
        var worktree = Worktree("feature", claims: Clone(".git", "worktrees", "other"));
        var board = Png(Path.Combine(worktree, "board.png"));

        var failure = await RefusedNotify(board);

        Assert.StartsWith("notification.image_not_allowed", failure.Message, StringComparison.Ordinal);
    }

    /// <summary>A worktree's folder comes from git metadata any local agent can write, so unlike a
    /// clone the person registered it may sit behind no link: a paired worktree whose folder is a
    /// junction to another folder lends that folder nothing.</summary>
    [Fact]
    public async Task A_paired_worktree_whose_folder_is_a_junction_is_not_allowed()
    {
        var pictures = Directory.CreateDirectory(_root.Combine("pictures")).FullName;
        Png(Path.Combine(pictures, "holiday.png"));
        Directory.CreateDirectory(_root.Combine("worktrees"));
        DirectoryLinks.Create(_root.Combine("worktrees", "feature"), pictures);
        var worktree = Worktree("feature", claims: Clone(".git", "worktrees", "feature"));

        var failure = await RefusedNotify(Path.Combine(worktree, "holiday.png"));

        Assert.StartsWith("notification.image_not_allowed", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_folder_with_a_git_file_the_clone_does_not_name_is_not_allowed()
    {
        var stray = _root.Combine("stray");
        Directory.CreateDirectory(stray);
        File.WriteAllText(Path.Combine(stray, ".git"), "gitdir: " + Clone(".git", "worktrees", "stray") + "\n");
        var board = Png(Path.Combine(stray, "board.png"));

        var failure = await RefusedNotify(board);

        Assert.StartsWith("notification.image_not_allowed", failure.Message, StringComparison.Ordinal);
    }

    // --- the opened file ------------------------------------------------------------------

    [Fact]
    public async Task An_absent_file_inside_a_checkout_is_not_found()
    {
        var failure = await RefusedNotify(Clone("shots", "gone.png"));

        Assert.StartsWith("notification.image_not_found: Image 1:", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_seven_megabyte_second_image_refuses_the_call_naming_image_2_and_the_5_MB_bound()
    {
        var small = Png(Clone("shots", "small.png"), 1024 * 1024);
        var large = Png(Clone("shots", "large.png"), 7 * 1024 * 1024);

        var failure = await RefusedNotify(small, large);

        Assert.StartsWith("notification.image_invalid: Image 2:", failure.Message, StringComparison.Ordinal);
        Assert.Contains("5 MB", failure.Message, StringComparison.Ordinal);
        Assert.Empty(_notifications.Published);
    }

    [Fact]
    public async Task A_text_file_named_like_a_png_is_refused_by_its_signature()
    {
        var key = Clone("shots", "key.png");
        File.WriteAllText(key, "-----BEGIN PRIVATE KEY-----\nMIIE...\n");

        var failure = await RefusedNotify(key);

        Assert.StartsWith("notification.image_invalid: Image 1:", failure.Message, StringComparison.Ordinal);
        Assert.Empty(_notifications.Published);
    }

    [Fact]
    public async Task A_file_that_is_no_image_type_by_its_extension_is_invalid()
    {
        var text = Clone("shots", "notes.txt");
        File.WriteAllBytes(text, PngSignature);

        var failure = await RefusedNotify(text);

        Assert.StartsWith("notification.image_invalid: Image 1:", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_seventh_image_refuses_the_call_naming_image_7()
    {
        var images = Enumerable.Range(1, 7).Select(n => Png(Clone("shots", $"shot-{n}.png"))).ToArray();

        var failure = await RefusedNotify(images);

        Assert.StartsWith("notification.image_invalid: Image 7:", failure.Message, StringComparison.Ordinal);
        Assert.Empty(_notifications.Published);
    }

    [Fact]
    public async Task A_body_whose_image_references_pass_32_KB_is_refused_whole_and_not_cut()
    {
        var board = Png(Clone("shots", "board.png"));
        var body = new string('x', 32 * 1024 - 10);

        var failure = await Assert.ThrowsAsync<McpException>(() =>
            Tools().Notify.NotifyAsync("Look", body: body, images: [board], cancellationToken: Cancellation));

        Assert.StartsWith("notification.content_too_long", failure.Message, StringComparison.Ordinal);
        Assert.Empty(_notifications.Published);
    }

    [Fact]
    public async Task A_body_that_fits_beside_its_image_references_is_published_as_written()
    {
        var board = Png(Clone("shots", "board.png"));
        var references = NotificationImage.ReferenceBytes([new NotificationImage("board.png", "image/png", 1, board)]);
        var body = new string('x', 32 * 1024 - references);

        await Tools().Notify.NotifyAsync("Look", body: body, images: [board], cancellationToken: Cancellation);

        Assert.Equal(body, Assert.Single(_notifications.Published).Draft.BodyMarkdown);
    }

    // --- helpers ----------------------------------------------------------------------------

    private NotificationToolSet Tools(IRegisteredClones? clones = null) =>
        NotificationToolSet.Over(_notifications, clones: clones ?? _clones);

    private Task<McpException> RefusedNotify(params string[] images) =>
        Assert.ThrowsAsync<McpException>(() => Tools().Notify.NotifyAsync("Look", images: images, cancellationToken: Cancellation));

    private string Clone(params string[] parts) => _root.Combine(["clone", .. parts]);

    /// <summary>A worktree folder beside the clone: the clone's <c>.git/worktrees/&lt;name&gt;/gitdir</c>
    /// names its <c>.git</c> file, and that file names <paramref name="claims"/>, as git writes
    /// both — forward slashes, and a line break at the end.</summary>
    private string Worktree(string name, string claims)
    {
        var worktree = _root.Combine("worktrees", name);
        Directory.CreateDirectory(worktree);
        Directory.CreateDirectory(Clone(".git", "worktrees", name));
        File.WriteAllText(Clone(".git", "worktrees", name, "gitdir"), Path.Combine(worktree, ".git").Replace('\\', '/') + "\n");
        File.WriteAllText(Path.Combine(worktree, ".git"), "gitdir: " + claims.Replace('\\', '/') + "\n");
        return worktree;
    }

    private static string Png(string path, int size = 64) => Image(path, PngSignature, size);

    private static string Jpeg(string path) => Image(path, [0xFF, 0xD8, 0xFF, 0xE0], 64);

    private static string Webp(string path) => Image(path, [.. Encoding.ASCII.GetBytes("RIFF"), 0, 0, 0, 0, .. Encoding.ASCII.GetBytes("WEBP")], 64);

    private static string Image(string path, byte[] signature, int size)
    {
        var bytes = new byte[size];
        signature.CopyTo(bytes, 0);
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static string Real(string path) => LocalPaths.CanonicalPath(path)!;

    /// <summary>The registered clones, counting how often they are listed.</summary>
    private sealed class RecordingClones(params RegisteredClone[] clones) : IRegisteredClones
    {
        public int Calls { get; private set; }

        public IReadOnlyList<RegisteredClone> List()
        {
            Calls++;
            return clones;
        }
    }
}
