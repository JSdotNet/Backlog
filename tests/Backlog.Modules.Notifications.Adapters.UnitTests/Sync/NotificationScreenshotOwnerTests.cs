using System.Security.Cryptography;
using System.Text;

using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Notifications.Adapters.FileSystem;
using Backlog.Modules.Notifications.Adapters.Sync;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.Notifications;
using Backlog.SharedKernel.Markdown;
using Backlog.SharedKernel.Storage;
using Backlog.Tests;

namespace Backlog.Modules.Notifications.Adapters.UnitTests.Sync;

/// <summary>
/// The owner's half of a question's screenshots (local ADR 0039 §7, local ADR 0085 §11): the body the
/// Notifications mapping pushes, with the image references ahead of the handoff and no local path
/// on the wire, and the bytes <see cref="NotificationImageFiles"/> reads only from the stored path
/// itself. The exchange's half — uploads, holds, retries — stays in Sync's suite
/// (<c>NotificationScreenshotTests</c>). Moved from there, names kept.
/// </summary>
public sealed class NotificationScreenshotOwnerTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid Instance = Guid.Parse("7f3a0000-0000-0000-0000-0000000000aa");

    private readonly string _folder = Directory.CreateTempSubdirectory("notification-screenshots-").FullName;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // --- The body ------------------------------------------------------------------------

    [Fact]
    public void The_pushed_body_opens_with_the_screenshots_and_then_the_handoff()
    {
        var first = Metadata("board.png");
        var second = Metadata("detail.webp", "image/webp");
        var snapshot = Question(Guid.CreateVersion7(), body: "## Handoff\n\nApprove it.");

        var change = NotificationPayloads.ToChange(snapshot, [], Noon, attachments: [first, second]);

        var body = NotificationPayloads.Read(change)!.Notification.BodyMarkdown;
        Assert.Equal(
            $"![board.png](backlog-attachment:{first.Id:D})\n![detail.webp](backlog-attachment:{second.Id:D})\n\n## Handoff\n\nApprove it.",
            body);
        Assert.Equal([first.Id, second.Id], change.Attachments!.Select(attachment => attachment.Id));
    }

    [Fact]
    public void A_body_without_screenshots_is_pushed_as_written_and_names_none()
    {
        var change = NotificationPayloads.ToChange(Question(Guid.CreateVersion7(), body: "Approve it."), [], Noon);

        Assert.Equal("Approve it.", NotificationPayloads.Read(change)!.Notification.BodyMarkdown);
        Assert.Null(change.Attachments);
    }

    /// <summary>The paths are this desktop's; they never travel.</summary>
    [Fact]
    public void The_local_paths_never_leave_the_desktop()
    {
        var path = Path.Combine(_folder, "board.png");
        var snapshot = Question(Guid.CreateVersion7()) with { Images = [new NotificationImage("board.png", "image/png", 5, path)] };

        var change = NotificationPayloads.ToChange(snapshot, [], Noon, attachments: [Metadata("board.png")]);

        Assert.DoesNotContain(_folder.Replace("\\", "\\\\", StringComparison.Ordinal), change.Notification.GetRawText(), StringComparison.OrdinalIgnoreCase);
        Assert.Null(NotificationPayloads.Read(change)!.Notification.Images);
    }

    /// <summary>A handoff that fills the 32 KB body is cut at its end, so every image reference
    /// stays whole.</summary>
    [Fact]
    public void A_body_cut_to_its_bound_keeps_every_screenshot()
    {
        var images = Enumerable.Range(1, 6).Select(n => Metadata($"shot-{n}.png")).ToList();
        var snapshot = Question(Guid.CreateVersion7(), body: new string('x', 40 * 1024));

        var body = NotificationPayloads.Read(NotificationPayloads.ToChange(snapshot, [], Noon, attachments: images))!.Notification.BodyMarkdown;

        Assert.True(Encoding.UTF8.GetByteCount(body) <= 32 * 1024);
        Assert.All(images, image => Assert.Contains($"(backlog-attachment:{image.Id:D})", body, StringComparison.Ordinal));
    }

    /// <summary>The Markdown parser keeps an image's alt text as written and ends it at the
    /// first <c>]</c>, so a file name is made safe by replacing what would end it, never by
    /// escaping: the reference still parses as an image, and its alt reads as the name.</summary>
    [Theory]
    [InlineData("shot[1].png", "shot[1).png")]
    [InlineData("a[b.png", "a[b.png")]
    [InlineData("back\\slash.png", "back\\slash.png")]
    [InlineData("two\nlines.png", "two lines.png")]
    public void A_file_name_with_brackets_or_breaks_still_parses_as_its_image_reference(string name, string alt)
    {
        var image = Metadata(name);

        var body = NotificationPayloads.Read(NotificationPayloads.ToChange(Question(Guid.CreateVersion7(), body: "Done."), [], Noon, attachments: [image]))!.Notification.BodyMarkdown;

        var parsed = Assert.IsType<MdImage>(Assert.Single(MarkdownPreview.ParseInlines(body.Split('\n')[0])));
        Assert.Equal(alt, parsed.Alt);
        Assert.Equal(NotificationAttachments.LinkFor(image.Id), parsed.Url);
    }

    // --- The bytes -----------------------------------------------------------------------

    /// <summary>A read gives bytes only when the opened file's real path is the stored path itself,
    /// never one derived from the path as it stands at read time. A stored short (8.3) spelling
    /// leads to the very file, through no link, yet the handle answers the long spelling, so
    /// nothing is read: a producer stores the long one. Skipped where the volume keeps no short
    /// names.</summary>
    [Fact]
    public async Task A_screenshot_stored_in_another_spelling_than_its_handles_real_path_gives_no_bytes()
    {
        var stored = Shot(Path.Combine("a-folder-with-a-long-name", "board.png"), "board", folder: true);
        var spelled = stored with { Path = PathSpellings.ShortNameOrSkip(stored.Path) };

        Assert.Equal(Encoding.UTF8.GetBytes("board"), await new NotificationImageFiles().ReadAsync(stored, Cancellation));
        Assert.Null(await new NotificationImageFiles().ReadAsync(spelled, Cancellation));
    }

    /// <summary>The handle is held to the stored path itself. A <c>subst</c> drive passes every
    /// check of the path's text and links — no link is on the way — yet the file system answers
    /// the folder behind the drive for the opened handle, which is not the stored path, so nothing
    /// is read; the same file stored as that answer is read. Windows only; skipped where no drive
    /// letter is free or <c>subst</c> refuses.</summary>
    [Fact]
    public async Task A_screenshot_whose_handle_answers_another_path_than_the_stored_one_gives_no_bytes()
    {
        var real = Shot(Path.Combine("behind", "board.png"), "board", folder: true);
        using var drive = PathSpellings.SubstOrSkip(Path.GetDirectoryName(real.Path)!);
        var substituted = real with { Path = Path.Combine(drive.Root, "board.png") };

        Assert.Null(await new NotificationImageFiles().ReadAsync(substituted, Cancellation));
        Assert.Equal(Encoding.UTF8.GetBytes("board"), await new NotificationImageFiles().ReadAsync(real, Cancellation));
    }

    /// <summary>A stored spelling through a junction that still resolves names the file the
    /// junction leads to, which is not the stored path: nothing is read.</summary>
    [Fact]
    public async Task A_screenshot_stored_through_a_junction_that_still_resolves_gives_no_bytes()
    {
        var real = Shot(Path.Combine("real", "board.png"), "board", folder: true);
        DirectoryLinks.Create(Path.Combine(_folder, "linked"), Path.GetDirectoryName(real.Path)!);
        var linked = real with { Path = Path.Combine(_folder, "linked", "board.png") };

        Assert.Null(await new NotificationImageFiles().ReadAsync(linked, Cancellation));
    }

    /// <summary>The owner's centre gets no bytes for a held file, and draws its name.</summary>
    [Fact]
    public async Task Reading_a_held_screenshot_answers_nothing()
    {
        var image = Shot("board.png", "board");
        using var held = Hold("board.png");

        Assert.Null(await new NotificationImageFiles().ReadAsync(image, Cancellation));
    }

    // --- Doubles --------------------------------------------------------------------------

    /// <summary>A screenshot as a producer names it: its real path in the long spelling the file
    /// system answers for its handle, as a CI runner's short-named temp folder needs.</summary>
    private NotificationImage Shot(string name, string content, string contentType = "image/png", bool folder = false)
    {
        var path = Path.Combine(_folder, name);
        if (folder) Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes(content));
        return new NotificationImage(name, contentType, content.Length, LocalPaths.CanonicalPath(path)!);
    }

    /// <summary>The screenshot held open the way another program writing it would.</summary>
    private FileStream Hold(string name) =>
        new(Path.Combine(_folder, name), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    private static string Sha256Of(string content) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(content)));

    private static AttachmentMetadata Metadata(string name, string contentType = "image/png") =>
        new(Guid.CreateVersion7(), name, contentType, 10, Sha256Of(name));

    private static NotificationSnapshot Question(Guid id, string body = "3 tables changed") =>
        new(
            id,
            Instance,
            new NotificationSource("sessions", "run-58"),
            new NotificationSubject("sessions", "session", "run-58"),
            NotificationKind.Question,
            NotificationSeverity.Warning,
            "Approve the validation of run-58?",
            "Personal Validation",
            body,
            new AnswerSpec([new AnswerChoice("approve", "Approve"), new AnswerChoice("revise", "Revise")]),
            DeepLink: null,
            IsPrivate: false,
            CreatedAt: Noon,
            State: NotificationState.Open,
            SettledAt: null,
            CloseReason: null,
            Answer: null);
}
