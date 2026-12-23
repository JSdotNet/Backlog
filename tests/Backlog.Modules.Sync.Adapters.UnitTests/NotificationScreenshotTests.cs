using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using Backlog.Modules.Notifications.Contracts;
using Backlog.Modules.Notifications.Sync;
using Backlog.Modules.Sync.Adapters.Notifications;
using Backlog.Modules.Sync.Contracts;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.DataTransferObjects.Notifications;
using Backlog.SharedKernel;
using Backlog.SharedKernel.Storage;

using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.Adapters.UnitTests;

/// <summary>
/// The screenshots a question opens with on the other devices (local ADR 0039 §7): the owner's
/// exchange uploads each one to the attachment store under an id derived from the notification
/// and the bytes, pushes the notification only once every upload is done, drops an image the
/// store refuses, and holds the notification on a failure that may pass. The owner's half — the
/// body it is pushed with and the bytes read from disk — is proved in the Notifications adapters'
/// suite (<c>NotificationScreenshotOwnerTests</c>, local ADR 0085 §11).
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
            ExchangeDoubles.Replication(new Replication(question), new NoReplies()),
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

    private sealed class Replication(NotificationSnapshot question) : SnapshotReadsDouble
    {
        public override Task<IReadOnlyList<NotificationSnapshot>> ListOpenAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<NotificationSnapshot>>([question]);

        public override Task<NotificationSnapshot?> GetAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(notificationId == question.Id ? question : null);

        public override Task<IReadOnlyList<Guid>> ListSettledIdsSinceAsync(DateTimeOffset settledSince, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<Guid>>([]);
    }

    private sealed class NoReplies : RepliesDouble
    {
        public override Task<Result<NotificationAnswer>> AcceptReplyAsync(NotificationReply reply, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("No reply is listed here.");

        public Task<Result> AcknowledgeAsync(Guid notificationId, CancellationToken cancellationToken = default) =>
            Task.FromResult(Result.Success());

        public override Task<Result> AcknowledgeAsync(NotificationReply acknowledgement, CancellationToken cancellationToken = default) =>
            throw new InvalidOperationException("No reply is listed here.");
    }

    private sealed class StateStore : INotificationSyncStateStore
    {
        public NotificationSyncState Current { get; private set; } = NotificationSyncState.Nowhere;

        public string StorePath => "in memory";

        public void Save(NotificationSyncState state) => Current = state;
    }
}
