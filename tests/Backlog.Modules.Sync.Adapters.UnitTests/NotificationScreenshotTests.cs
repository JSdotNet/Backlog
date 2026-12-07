using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Backlog.Modules.Notifications.Adapters.FileSystem;
using Backlog.Modules.Notifications.Adapters.Sync;
using Backlog.Modules.Sync.Adapters.Notifications;
using Backlog.Modules.Notifications.Abstractions;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects.Notifications;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Markdown;
using Backlog.SharedKernel.Storage;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// The screenshots a question opens with on the other devices (local ADR 0039 §7): the owner's
/// exchange uploads each one to the attachment store under an id derived from the notification
/// and the bytes, pushes the notification only once every upload is done, drops an image the
/// store refuses, holds the notification on a failure that may pass, and puts the image
/// references ahead of the handoff in the body it pushes.
/// </summary>
public sealed class NotificationScreenshotTests : IDisposable
{
    private static readonly DateTimeOffset Noon = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static readonly Guid Instance = Guid.Parse("7f3a0000-0000-0000-0000-0000000000aa");

    private static readonly DeviceCredential Paired = new(
        Guid.Parse("11111111-1111-1111-1111-111111111111"),
        Guid.Parse("22222222-2222-2222-2222-222222222222"),
        "Workshop PC",
        "a-registration-credential");

    private readonly string _folder = Directory.CreateTempSubdirectory("notification-screenshots-").FullName;

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // --- The derived id -----------------------------------------------------------------

    [Fact]
    public void The_same_notification_and_bytes_name_the_same_attachment()
    {
        var notification = Guid.Parse("0d000000-0000-0000-0000-000000000001");
        var digest = Sha256Of("board");

        Assert.Equal(NotificationAttachments.IdFor(notification, digest), NotificationAttachments.IdFor(notification, digest));
        Assert.Equal(NotificationAttachments.IdFor(notification, digest), NotificationAttachments.IdFor(notification, digest.ToUpperInvariant()));
    }

    [Fact]
    public void Other_bytes_or_another_notification_name_another_attachment()
    {
        var notification = Guid.Parse("0d000000-0000-0000-0000-000000000001");
        var other = Guid.Parse("0d000000-0000-0000-0000-000000000002");

        var id = NotificationAttachments.IdFor(notification, Sha256Of("board"));

        Assert.NotEqual(id, NotificationAttachments.IdFor(notification, Sha256Of("detail")));
        Assert.NotEqual(id, NotificationAttachments.IdFor(other, Sha256Of("board")));
        Assert.NotEqual(Guid.Empty, id);
    }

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

    // --- The exchange ---------------------------------------------------------------------

    [Fact]
    public async Task Every_screenshot_is_uploaded_before_the_notification_that_names_it_is_pushed()
    {
        var service = new ScriptedService();
        var question = Question(Guid.CreateVersion7()) with { Images = [Shot("board.png", "board"), Shot("detail.webp", "detail", "image/webp")] };
        var exchange = Exchange(service, question);

        var synced = await exchange.Session.SyncAsync(Cancellation);

        Assert.IsType<Ok<NotificationSyncSummary>>(synced.Value);
        Assert.Equal(["PUT", "PUT", "POST"], service.Calls.Where(call => call.Method != "GET").Select(call => call.Method).Take(3));

        var pushed = Assert.Single(service.Pushed);
        Assert.Equal(
            [NotificationAttachments.IdFor(question.Id, Sha256Of("board")), NotificationAttachments.IdFor(question.Id, Sha256Of("detail"))],
            pushed.Attachments!.Select(attachment => attachment.Id));
        Assert.Equal([Sha256Of("board"), Sha256Of("detail")], pushed.Attachments!.Select(attachment => attachment.Sha256));
        Assert.Equal(["image/png", "image/webp"], pushed.Attachments!.Select(attachment => attachment.ContentType));
        Assert.Equal([Sha256Of("board"), Sha256Of("detail")], service.Uploads.Select(upload => upload.Sha256Header));
    }

    [Fact]
    public async Task A_transient_upload_failure_holds_the_notification_for_the_next_cycle()
    {
        var service = new ScriptedService();
        var question = Question(Guid.CreateVersion7()) with { Images = [Shot("board.png", "board")] };
        var exchange = Exchange(service, question);
        service.UploadAnswer = _ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);

        await exchange.Session.SyncAsync(Cancellation);

        Assert.Empty(service.Pushed);
        Assert.True(exchange.State.Current.Tracked[question.Id].Dirty);

        service.UploadAnswer = null;
        await exchange.Session.SyncAsync(Cancellation);

        Assert.Single(Assert.Single(service.Pushed).Attachments!);
    }

    [Theory]
    [InlineData(HttpStatusCode.RequestEntityTooLarge, SyncErrorCodes.AttachmentTooLarge)]
    [InlineData(HttpStatusCode.UnsupportedMediaType, SyncErrorCodes.AttachmentTypeNotAllowed)]
    [InlineData(HttpStatusCode.Conflict, SyncErrorCodes.AttachmentConflict)]
    public async Task A_refused_upload_takes_that_screenshot_off_the_list_and_out_of_the_body_and_the_notification_still_goes(HttpStatusCode status, string code)
    {
        var service = new ScriptedService();
        var question = Question(Guid.CreateVersion7(), body: "Approve it.") with { Images = [Shot("board.png", "board"), Shot("detail.png", "detail")] };
        var exchange = Exchange(service, question);
        var refused = NotificationAttachments.IdFor(question.Id, Sha256Of("board"));
        service.UploadAnswer = id => id == refused ? StubHttpMessageHandler.Problem(status, code, "No.") : null;

        await exchange.Session.SyncAsync(Cancellation);

        var pushed = Assert.Single(service.Pushed);
        var kept = Assert.Single(pushed.Attachments!);
        Assert.Equal(NotificationAttachments.IdFor(question.Id, Sha256Of("detail")), kept.Id);
        var body = NotificationPayloads.Read(pushed)!.Notification.BodyMarkdown;
        Assert.DoesNotContain(refused.ToString("D"), body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("board.png", body, StringComparison.Ordinal);
    }

    /// <summary>Two screenshots with the same bytes name one attachment: the push lists it once,
    /// so the service does not refuse the notification for naming an attachment twice.</summary>
    [Fact]
    public async Task Two_identical_screenshots_are_named_once_and_the_notification_still_goes()
    {
        var service = new ScriptedService();
        var question = Question(Guid.CreateVersion7()) with { Images = [Shot("board.png", "board"), Shot("copy.png", "board"), Shot("detail.png", "detail")] };
        var exchange = Exchange(service, question);

        await exchange.Session.SyncAsync(Cancellation);

        var pushed = Assert.Single(service.Pushed);
        Assert.Equal(["board.png", "detail.png"], pushed.Attachments!.Select(attachment => attachment.Name));
        Assert.Null(NotificationRecordLimits.WhyRefused(pushed));
        Assert.False(exchange.State.Current.Tracked[question.Id].Withheld);
    }

    /// <summary>A screenshot gone from disk, or grown past 5 MB, is left out as a refused one is.</summary>
    [Fact]
    public async Task A_screenshot_gone_from_disk_is_left_out_and_the_notification_still_goes()
    {
        var service = new ScriptedService();
        var question = Question(Guid.CreateVersion7()) with
        {
            Images = [new NotificationImage("gone.png", "image/png", 10, Path.Combine(_folder, "gone.png")), Shot("board.png", "board")],
        };
        var exchange = Exchange(service, question);

        await exchange.Session.SyncAsync(Cancellation);

        Assert.Equal(["board.png"], Assert.Single(service.Pushed).Attachments!.Select(attachment => attachment.Name));
        Assert.Single(service.Uploads);
    }

    /// <summary>A folder swapped for a link after the question was asked leads somewhere the
    /// worktree check never saw: the screenshot is gone, and nothing behind the link is read.</summary>
    [Fact]
    public async Task A_screenshot_whose_folder_became_a_link_after_it_was_named_is_left_out()
    {
        var shots = Directory.CreateDirectory(Path.Combine(_folder, "shots")).FullName;
        var elsewhere = Directory.CreateDirectory(Path.Combine(_folder, "elsewhere")).FullName;
        File.WriteAllBytes(Path.Combine(elsewhere, "board.png"), Encoding.UTF8.GetBytes("other"));
        var question = Question(Guid.CreateVersion7()) with { Images = [Shot(Path.Combine("shots", "board.png"), "board") with { Name = "board.png" }] };
        var service = new ScriptedService();
        var exchange = Exchange(service, question);

        Directory.Delete(shots, recursive: true);
        DirectoryLinks.Create(shots, elsewhere);
        await exchange.Session.SyncAsync(Cancellation);

        Assert.Empty(service.Uploads);
        Assert.Empty(Assert.Single(service.Pushed).Attachments ?? []);
    }

    /// <summary>An alert an agent published with images (local ADR 0039 §8) names each file by its
    /// real path. Its folder swapped for a junction to a folder outside, holding a file of the same
    /// name, between the call and the exchange: nothing is read or uploaded from behind the
    /// junction, and the alert still goes, without that image.</summary>
    [Fact]
    public async Task An_agents_alert_whose_image_folder_became_a_junction_after_the_call_uploads_nothing_from_it_and_still_goes()
    {
        var shots = Directory.CreateDirectory(Path.Combine(_folder, "clone", "shots")).FullName;
        var outside = Directory.CreateDirectory(Path.Combine(_folder, "outside")).FullName;
        File.WriteAllBytes(Path.Combine(outside, "board.png"), Encoding.UTF8.GetBytes("secret"));
        var alert = Alert(Guid.CreateVersion7(), Attached(Path.Combine("clone", "shots", "board.png"), "board"), Attached("detail.png", "detail"));
        var service = new ScriptedService();
        var exchange = Exchange(service, alert);

        Directory.Delete(shots, recursive: true);
        DirectoryLinks.Create(shots, outside);
        await exchange.Session.SyncAsync(Cancellation);

        Assert.Equal([Sha256Of("detail")], service.Uploads.Select(upload => upload.Sha256Header));
        var pushed = Assert.Single(service.Pushed);
        Assert.Equal(["detail.png"], pushed.Attachments!.Select(attachment => attachment.Name));
        Assert.DoesNotContain("board.png", NotificationPayloads.Read(pushed)!.Notification.BodyMarkdown, StringComparison.Ordinal);
    }

    /// <summary>One of an agent's two images deleted after the call: the alert goes with the other
    /// alone (local ADR 0039 §7 and §8).</summary>
    [Fact]
    public async Task An_agents_alert_with_one_of_its_two_images_deleted_after_the_call_goes_with_the_other()
    {
        var board = Attached("board.png", "board");
        var alert = Alert(Guid.CreateVersion7(), board, Attached("detail.png", "detail"));
        var service = new ScriptedService();
        var exchange = Exchange(service, alert);

        File.Delete(board.Path);
        await exchange.Session.SyncAsync(Cancellation);

        Assert.Equal([Sha256Of("detail")], service.Uploads.Select(upload => upload.Sha256Header));
        Assert.Equal(["detail.png"], Assert.Single(service.Pushed).Attachments!.Select(attachment => attachment.Name));
    }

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

    /// <summary>A file another program holds open is not gone: the notification waits for it.</summary>
    [Fact]
    public async Task A_screenshot_held_open_by_another_program_holds_the_notification_until_it_is_free()
    {
        var service = new ScriptedService();
        var question = Question(Guid.CreateVersion7()) with { Images = [Shot("board.png", "board")] };
        var exchange = Exchange(service, question);

        using (Hold("board.png"))
        {
            await exchange.Session.SyncAsync(Cancellation);

            Assert.Empty(service.Pushed);
            Assert.True(exchange.State.Current.Tracked[question.Id].Dirty);
        }

        await exchange.Session.SyncAsync(Cancellation);

        Assert.Equal(["board.png"], Assert.Single(service.Pushed).Attachments!.Select(attachment => attachment.Name));
    }

    /// <summary>One locked file never keeps a question from the phone: ten minutes after it was
    /// asked the question goes without it — and not a moment sooner.</summary>
    [Fact]
    public async Task A_screenshot_still_held_ten_minutes_after_the_question_was_asked_is_left_out_and_the_question_goes()
    {
        var service = new ScriptedService();
        var question = Question(Guid.CreateVersion7()) with { Images = [Shot("board.png", "board"), Shot("detail.png", "detail")] };
        var exchange = Exchange(service, question);
        using var held = Hold("board.png");

        exchange.Clock.Advance(TimeSpan.FromMinutes(10) - TimeSpan.FromSeconds(1));
        await exchange.Session.SyncAsync(Cancellation);
        Assert.Empty(service.Pushed);

        exchange.Clock.Advance(TimeSpan.FromSeconds(2));
        await exchange.Session.SyncAsync(Cancellation);

        Assert.Equal(["detail.png"], Assert.Single(service.Pushed).Attachments!.Select(attachment => attachment.Name));
    }

    /// <summary>The owner's centre gets no bytes for a held file, and draws its name.</summary>
    [Fact]
    public async Task Reading_a_held_screenshot_answers_nothing()
    {
        var image = Shot("board.png", "board");
        using var held = Hold("board.png");

        Assert.Null(await new NotificationImageFiles().ReadAsync(image, Cancellation));
    }

    [Fact]
    public async Task Retrying_after_the_service_lost_a_screenshot_uploads_it_again_under_the_same_id()
    {
        var service = new ScriptedService();
        var question = Question(Guid.CreateVersion7()) with { Images = [Shot("board.png", "board")] };
        var exchange = Exchange(service, question);
        service.MissingOnNextPush = true;

        // An open question pushes again in the same cycle, once its replies are read.
        await exchange.Session.SyncAsync(Cancellation);
        await exchange.Session.SyncAsync(Cancellation);

        Assert.Equal(2, service.Uploads.Count);
        Assert.Equal(service.Uploads[0].Id, service.Uploads[1].Id);
        Assert.Single(service.Pushed);
        Assert.False(exchange.State.Current.Tracked[question.Id].Dirty);
    }

    /// <summary>Once its screenshots are on the store, the ten-minute presence refresh pushes
    /// the notification again without reading or sending a byte.</summary>
    [Fact]
    public async Task A_refresh_push_names_the_screenshots_without_uploading_them_again()
    {
        var service = new ScriptedService();
        var question = Question(Guid.CreateVersion7()) with { Images = [Shot("board.png", "board")] };
        var exchange = Exchange(service, question);

        await exchange.Session.SyncAsync(Cancellation);
        exchange.Clock.Advance(NotificationSyncSession.PresenceRefresh + TimeSpan.FromMinutes(1));
        await exchange.Session.SyncAsync(Cancellation);

        Assert.Single(service.Uploads);
        Assert.Equal(2, service.Pushed.Count);
        Assert.Equal(service.Pushed[0].Attachments!.Single().Id, service.Pushed[1].Attachments!.Single().Id);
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

    /// <summary>An image as <c>notify</c> names it once its checks pass: the file name, and the
    /// real path of the file — its long spelling, as the file system answers for its handle.</summary>
    private NotificationImage Attached(string relativePath, string content)
    {
        var path = Path.Combine(_folder, relativePath);
        File.WriteAllBytes(path, Encoding.UTF8.GetBytes(content));
        var real = LocalPaths.CanonicalPath(path)!;
        return new NotificationImage(Path.GetFileName(real), "image/png", content.Length, real);
    }

    /// <summary>An alert as <c>notify</c> publishes it: the <c>mcp</c> source, keyed by the call.</summary>
    private static NotificationSnapshot Alert(Guid id, params NotificationImage[] images) =>
        Question(id) with
        {
            Source = new NotificationSource("mcp", Guid.NewGuid().ToString("D")),
            Subject = null,
            Kind = NotificationKind.Alert,
            Title = "Backlog · Layouts · Look",
            Answer = null,
            Images = images,
        };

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

    private static (NotificationSyncSession Session, StateStore State, FakeTimeProvider Clock) Exchange(ScriptedService service, NotificationSnapshot question)
    {
        var state = new StateStore();
        var clock = new FakeTimeProvider(Noon);
        var http = new HttpClient(service) { BaseAddress = new Uri("https://sync.test") };
        var session = new NotificationSyncSession(
            new NotificationSyncClient(http),
            new NotificationReplication(new Replication(question), new NoReplies()),
            state,
            new InMemoryDeviceCredentialStore(Paired),
            new StubDeviceIdentity(new(Instance, "WORKSHOP-PC")),
            clock);

        return (session, state, clock);
    }

    /// <summary>A sync service that stores what is uploaded and answers a push from a script.</summary>
    private sealed class ScriptedService : HttpMessageHandler
    {
        public List<(string Method, string Path)> Calls { get; } = [];

        public List<(Guid Id, string? Sha256Header)> Uploads { get; } = [];

        public List<NotificationChange> Pushed { get; } = [];

        /// <summary>The answer to the upload of one id, or null for the store's own.</summary>
        public Func<Guid, HttpResponseMessage?>? UploadAnswer { get; set; }

        /// <summary>Whether the next push answers every notification naming an image as
        /// missing — the store lost it.</summary>
        public bool MissingOnNextPush { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri!.AbsolutePath;
            Calls.Add((request.Method.Method, path));

            if (request.Method == HttpMethod.Put)
            {
                var id = Guid.Parse(path[(path.LastIndexOf('/') + 1)..]);
                var header = request.Headers.TryGetValues(SyncRoutes.AttachmentSha256Header, out var values) ? values.Single() : null;
                var bytes = await request.Content!.ReadAsByteArrayAsync(cancellationToken);

                if (UploadAnswer?.Invoke(id) is { } scripted) return scripted;

                Uploads.Add((id, header));
                return StubHttpMessageHandler.Json(
                    HttpStatusCode.Created,
                    JsonSerializer.Serialize(new StoredAttachment(id, request.Content.Headers.ContentType!.MediaType!, bytes.Length, header!), JsonSerializerOptions.Web));
            }

            if (request.Method == HttpMethod.Post)
            {
                var push = (await request.Content!.ReadFromJsonAsync<PushNotificationsRequest>(JsonSerializerOptions.Web, cancellationToken))!;
                var missing = MissingOnNextPush
                    ? push.Notifications.Where(change => change.Attachments is { Count: > 0 }).Select(change => change.Id).ToList()
                    : [];
                MissingOnNextPush = false;

                Pushed.AddRange(push.Notifications.Where(change => !missing.Contains(change.Id)));

                return StubHttpMessageHandler.Json(
                    HttpStatusCode.OK,
                    JsonSerializer.Serialize(new PushNotificationsResponse(push.Notifications.Count - missing.Count, [], missing.Count > 0 ? missing : null), JsonSerializerOptions.Web));
            }

            if (request.Method == HttpMethod.Delete) return new HttpResponseMessage(HttpStatusCode.NoContent);

            return StubHttpMessageHandler.Json(HttpStatusCode.OK, JsonSerializer.Serialize(new PullNotificationRepliesResponse([]), JsonSerializerOptions.Web));
        }
    }

    private sealed class Replication(NotificationSnapshot question) : INotificationSnapshots
    {
        public Task<IReadOnlyList<NotificationSnapshot>> ListOpenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<NotificationSnapshot>>([question]);

        public Task<NotificationSnapshot?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(notificationId == question.Id ? question : null);
    }

    private sealed class NoReplies : INotificationReplies
    {
        public Task<Result<NotificationAnswer>> AcceptReplyAsync(NotificationReply reply, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("No reply is listed here.");

        public Task<Result> AcknowledgeAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());
    }

    private sealed class StateStore : INotificationSyncStateStore
    {
        public NotificationSyncState Current { get; private set; } = NotificationSyncState.Nowhere;

        public string StorePath => "in memory";

        public void Save(NotificationSyncState state) => Current = state;
    }
}
