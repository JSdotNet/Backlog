using System.Security.Cryptography;

using Backlog.Mobile.UI.Components.Notifications;
using Backlog.Mobile.UI.Notifications;
using Backlog.Modules.Notifications.Sync;
using Backlog.Modules.Sync.Contracts.DataTransferObjects;
using Backlog.Modules.Sync.Contracts.DataTransferObjects.Notifications;
using Backlog.SharedKernel.Markdown;
using Backlog.UI.Components.Markdown;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Mobile.UI.UnitTests;

/// <summary>
/// The phone shows the screenshots a question opens with
/// (<c>.devbook/domain/notifications/requirements.md#requirement-a-run-at-personal-validation-asks-to-be-approved</c>,
/// local ADR 0039 §7): each listed image fetched with the device's credential and checked
/// against its digest, above the handoff; an unlisted id, a failed fetch, a digest that does not
/// match, or a notification older than 30 days shows the file name in its place.
/// </summary>
public sealed class NotificationScreenshotCardTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 12, 0, 0, TimeSpan.Zero);

    private static readonly byte[] Board = [0x89, 0x50, 0x4E, 0x47, 1];
    private static readonly byte[] Detail = [0x89, 0x50, 0x4E, 0x47, 2];

    private readonly BunitContext _context = new();
    private readonly Dictionary<Guid, byte[]> _store = [];
    private readonly List<Guid> _fetched = [];
    private readonly NotificationAttachmentSource _source;

    public NotificationScreenshotCardTests()
    {
        _context.JSInterop.Mode = JSRuntimeMode.Loose;
        _context.Services.AddSingleton<TimeProvider>(new FakeTimeProvider(Now));
        _context.Services.AddSingleton<ISpeechTranscriber>(new ScriptedSpeechTranscriber { Supported = true });
        _source = new NotificationAttachmentSource((id, _, _) =>
        {
            _fetched.Add(id);
            return Task.FromResult(_store.TryGetValue(id, out var bytes) ? bytes : null);
        });
        _context.Services.AddSingleton<INotificationAttachmentSource>(_source);
    }

    public void Dispose() => _context.Dispose();

    [Fact]
    public void Both_listed_screenshots_show_above_the_handoff()
    {
        var board = Stored("board.png", Board);
        var detail = Stored("detail.png", Detail);

        var card = Render(Now.AddMinutes(-5), [board, detail], [board, detail]);

        card.WaitForAssertion(() => Assert.Equal(2, card.FindAll("[data-testid='notification-body'] img.md-image").Count));
        var images = card.FindAll("[data-testid='notification-body'] img.md-image");
        Assert.Equal(["board.png", "detail.png"], images.Select(image => image.GetAttribute("alt")));
        Assert.Equal($"data:image/png;base64,{Convert.ToBase64String(Board)}", images[0].GetAttribute("src"));

        var body = card.Find("[data-testid='notification-body']").InnerHtml;
        Assert.True(body.IndexOf("md-image", StringComparison.Ordinal) < body.IndexOf("Handoff", StringComparison.Ordinal));
    }

    [Fact]
    public void An_id_the_notification_does_not_list_shows_its_name_and_is_not_fetched()
    {
        var unlisted = Stored("board.png", Board);

        var card = Render(Now.AddMinutes(-5), [unlisted], listed: []);

        Assert.Equal("board.png", card.Find("[data-testid='notification-body'] .md-image--inert").TextContent);
        Assert.Empty(card.FindAll("[data-testid='notification-body'] img"));
        Assert.Empty(_fetched);
    }

    [Fact]
    public void A_failed_fetch_shows_the_file_name()
    {
        var gone = Metadata("board.png", Board);

        var card = Render(Now.AddMinutes(-5), [gone], [gone]);

        card.WaitForAssertion(() => Assert.Single(_fetched));
        Assert.Equal("board.png", card.Find("[data-testid='notification-body'] .md-image--inert").TextContent);
        Assert.Empty(card.FindAll("[data-testid='notification-body'] img"));
    }

    [Fact]
    public void Bytes_whose_hash_does_not_match_the_list_show_the_file_name()
    {
        var board = Metadata("board.png", Board);
        _store[board.Id] = Detail;

        var card = Render(Now.AddMinutes(-5), [board], [board]);

        card.WaitForAssertion(() => Assert.Single(_fetched));
        Assert.Equal("board.png", card.Find("[data-testid='notification-body'] .md-image--inert").TextContent);
        Assert.Empty(card.FindAll("[data-testid='notification-body'] img"));
    }

    /// <summary>The store's lifecycle rule has removed the bytes by then; the phone does not ask.</summary>
    [Fact]
    public void A_notification_older_than_thirty_days_shows_the_file_names_without_fetching()
    {
        var board = Stored("board.png", Board);

        var card = Render(Now.AddDays(-31), [board], [board]);

        Assert.Equal("board.png", card.Find("[data-testid='notification-body'] .md-image--inert").TextContent);
        Assert.Empty(_fetched);
    }

    /// <summary>The card can redraw while its page closes, when the page's services can no longer be
    /// asked for anything. The screenshots stay.</summary>
    [Fact]
    public async Task The_screenshots_still_show_once_the_pages_services_are_gone()
    {
        var window = new ClosingWindow();
        window.Add<INotificationAttachmentSource>(_context.Services, _source);
        var board = Stored("board.png", Board);
        var card = Render(Now.AddMinutes(-5), [board], [board]);
        card.WaitForElement("[data-testid='notification-body'] img.md-image");

        window.Close();
        card.Render();

        Assert.Equal("board.png", card.Find("[data-testid='notification-body'] img.md-image").GetAttribute("alt"));
        await ClosingWindow.AssertNoRedrawFailedAsync(_context);
    }

    /// <summary>Without the hook — every other Markdown view — the scheme is refused as an image
    /// source and the alt text stands.</summary>
    [Fact]
    public void A_markdown_view_without_the_hook_shows_the_name_and_requests_nothing()
    {
        var markdown = $"![board.png]({NotificationAttachments.LinkFor(Guid.CreateVersion7())})\n\n![data](data:image/png;base64,AAAA)";

        var view = _context.Render<MarkdownView>(parameters => parameters
            .Add(p => p.Blocks, MarkdownPreview.ParseDocument(markdown))
            .Add(p => p.Source, markdown));

        Assert.Empty(view.FindAll("img"));
        Assert.Equal(["board.png", "data"], view.FindAll(".md-image--inert").Select(span => span.TextContent));
    }

    private IRenderedComponent<PhoneNotificationCard> Render(DateTimeOffset createdAt, IReadOnlyList<AttachmentMetadata> referenced, IReadOnlyList<AttachmentMetadata> listed)
    {
        var body = string.Concat(referenced.Select(image => $"![{image.Name}]({NotificationAttachments.LinkFor(image.Id)})\n")) + "\n## Handoff";
        var question = TestNotifications.Question("Approve the validation of run-58?", createdAt, body: body);
        var notification = new PhoneNotification(question, "WORKSTATION-01", OwnerPresence.Online, Now, NotificationStanding.Answerable, null, null, Attachments: listed);

        return _context.Render<PhoneNotificationCard>(parameters => parameters.Add(p => p.Notification, notification));
    }

    private AttachmentMetadata Stored(string name, byte[] bytes)
    {
        var metadata = Metadata(name, bytes);
        _store[metadata.Id] = bytes;
        return metadata;
    }

    private static AttachmentMetadata Metadata(string name, byte[] bytes) =>
        new(Guid.CreateVersion7(), name, "image/png", bytes.Length, Convert.ToHexStringLower(SHA256.HashData(bytes)));
}
