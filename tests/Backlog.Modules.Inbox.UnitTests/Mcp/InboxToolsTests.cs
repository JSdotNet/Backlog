using System.Reflection;

using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Mcp;
using Backlog.SharedKernel.Handlers;

using ModelContextProtocol;

namespace Backlog.Modules.Inbox.UnitTests.Mcp;

/// <summary>
/// <c>list_inbox_items</c>, <c>read_inbox_item</c>, <c>archive_inbox_item</c> and
/// <c>capture_to_inbox</c>: the filters, the shape of each answer, that an archive is the
/// module's own and never a delete, and that a capture is Add by hand's own.
/// The same tools over the real module and SQLite are in
/// <c>Backlog.Desktop.UI.UnitTests/InboxMcpToolsOverSqliteTests</c>.
/// </summary>
public class InboxToolsTests
{
    private static readonly DateTimeOffset Day = new(2026, 10, 27, 10, 0, 0, TimeSpan.Zero);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Unprocessed_is_the_default_and_newest_comes_first()
    {
        var older = Item("older", Day);
        var newer = Item("newer", Day.AddHours(1));
        var archived = Item("archived", Day.AddHours(2)) with { Status = InboxStatus.Archived };

        var answer = await Tools(older, newer, archived).ListAsync(cancellationToken: Cancel);

        Assert.Equal(["newer", "older"], answer.Items.Select(item => item.Title));
    }

    [Fact]
    public async Task Status_all_channel_kind_and_the_window_filter()
    {
        var items = new[]
        {
            Item("in", Day, channel: "mobile", kind: "note"),
            Item("web", Day, channel: "web", kind: "note"),
            Item("youtube", Day, channel: "mobile", kind: "youtube"),
            Item("late", Day.AddDays(2), channel: "mobile", kind: "note"),
            Item("done", Day, channel: "mobile", kind: "note") with { Status = InboxStatus.Archived },
        };

        var answer = await Tools(items).ListAsync(
            status: "all", channel: "MOBILE", kind: "note",
            from: new DateOnly(2026, 10, 27), to: new DateOnly(2026, 10, 28), cancellationToken: Cancel);

        Assert.Equal(["done", "in"], answer.Items.Select(item => item.Title).Order());
    }

    [Fact]
    public async Task A_listed_item_carries_its_body_length_a_flat_preview_and_its_attachment_count()
    {
        var body = "line one\n\nline two " + new string('x', 300);
        var answer = await Tools(Item("long", Day, body: body)).ListAsync(cancellationToken: Cancel);

        var listed = Assert.Single(answer.Items);
        Assert.Equal(body.Length, listed.BodyLength);
        Assert.StartsWith("line one line two x", listed.Preview, StringComparison.Ordinal);
        Assert.Equal(InboxToolArguments.PreviewLength + 1, listed.Preview.Length);
        Assert.Equal(0, listed.AttachmentCount);
    }

    [Theory]
    [InlineData("processed")]
    [InlineData("1")]
    public async Task An_unknown_status_is_refused(string status)
    {
        var refused = await Assert.ThrowsAsync<McpException>(() => Tools().ListAsync(status: status, cancellationToken: Cancel));

        Assert.Contains("inbox.unknown_status", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_reversed_window_is_refused()
    {
        var refused = await Assert.ThrowsAsync<McpException>(() => Tools().ListAsync(
            from: new DateOnly(2026, 10, 28), to: new DateOnly(2026, 10, 27), cancellationToken: Cancel));

        Assert.Contains("inbox.window_reversed", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Read_answers_the_body_tags_and_each_attachments_file()
    {
        var item = Item("slides", Day, body: "# Talk") with
        {
            SourceUrl = "https://example.test/talk",
            Tags = [new InboxTagDto("techorama", false)],
            Attachments = [new InboxAttachmentDto(Guid.NewGuid(), "slide.png", "image/png", 42, true, true, null) { LocalPath = @"C:\inbox\slide.png" }],
        };

        var read = await Tools(item).ReadAsync(item.Id, Cancel);

        Assert.Equal("# Talk", read.BodyMd);
        Assert.Equal("https://example.test/talk", read.SourceUrl);
        Assert.Equal(["techorama"], read.Tags);
        var photo = Assert.Single(read.Attachments);
        Assert.Equal(("slide.png", "image/png", 42L, @"C:\inbox\slide.png"), (photo.Name, photo.ContentType, photo.SizeBytes, photo.LocalPath));
    }

    [Fact]
    public async Task A_deferred_item_carries_its_review_day_in_the_list_and_in_full()
    {
        var review = new DateOnly(2026, 11, 3);
        var dated = Item("dated", Day) with { Status = InboxStatus.Deferred, DeferredUntil = review };
        var undated = Item("undated", Day.AddHours(1)) with { Status = InboxStatus.Deferred };
        var tools = Tools(dated, undated);

        var listed = await tools.ListAsync(status: "deferred", cancellationToken: Cancel);
        var read = await tools.ReadAsync(dated.Id, Cancel);

        Assert.Equal([("undated", (DateOnly?)null), ("dated", review)], listed.Items.Select(item => (item.Title, item.DeferredUntil)));
        Assert.Equal(review, read.DeferredUntil);
        Assert.Null((await tools.ReadAsync(undated.Id, Cancel)).DeferredUntil);
    }

    [Fact]
    public async Task An_item_that_is_not_deferred_carries_no_review_day()
    {
        var resurfaced = Item("resurfaced", Day) with { DeferredUntil = new DateOnly(2026, 11, 3) };

        var listed = await Tools(resurfaced).ListAsync(cancellationToken: Cancel);

        Assert.Null(Assert.Single(listed.Items).DeferredUntil);
    }

    [Fact]
    public async Task Read_refuses_an_unknown_id()
    {
        var refused = await Assert.ThrowsAsync<McpException>(() => Tools().ReadAsync(Guid.NewGuid(), Cancel));

        Assert.Contains(InboxErrors.ItemNotFound.Code, refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Archive_goes_through_the_modules_archive_and_never_deletes()
    {
        var item = Item("filed", Day);
        var fake = new FakeInbox(item);

        var answer = await Over(fake).ArchiveAsync(item.Id, cancellationToken: Cancel);

        Assert.Equal("archived", answer.Status);
        Assert.Equal(["ArchiveItem"], fake.Writes);
    }

    [Fact]
    public async Task Archive_passes_the_modules_refusal_on()
    {
        var item = Item("done", Day) with { Status = InboxStatus.Archived };

        var refused = await Assert.ThrowsAsync<McpException>(() => Tools(item).ArchiveAsync(item.Id, cancellationToken: Cancel));

        Assert.Contains("inbox.item.invalid_transition", refused.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Capture_goes_through_add_by_hand_as_a_manual_capture_and_answers_its_id()
    {
        var fake = new FakeInbox();

        var answer = await Over(fake).CaptureAsync(
            "Call Anna about the invoice", "Before Friday.", "https://example.test/invoice/42", cancellationToken: Cancel);

        var call = Assert.Single(fake.Captures);
        Assert.Equal(("Call Anna about the invoice", "Before Friday.", "manual", "https://example.test/invoice/42"), call);
        Assert.Equal(["CaptureItem"], fake.Writes);

        var captured = Assert.Single(fake.Items);
        Assert.Equal(captured.Id, answer.Id);
        Assert.Equal("unprocessed", answer.Status);
        Assert.Equal("manual", answer.Channel);
        Assert.Equal("Call Anna about the invoice", answer.Title);
    }

    [Fact]
    public async Task Capture_with_a_title_alone_sends_no_notes_and_no_link()
    {
        var fake = new FakeInbox();

        await Over(fake).CaptureAsync("Book the dentist", cancellationToken: Cancel);

        var call = Assert.Single(fake.Captures);
        Assert.Equal(("Book the dentist", (string?)null, "manual", (string?)null), call);
    }

    [Fact]
    public async Task Capture_passes_the_modules_refusal_on_and_keeps_nothing()
    {
        var fake = new FakeInbox();

        var refused = await Assert.ThrowsAsync<McpException>(() => Over(fake).CaptureAsync("   ", cancellationToken: Cancel));

        Assert.Contains(InboxErrors.ItemNeedsTitle.Code, refused.Message, StringComparison.Ordinal);
        Assert.Empty(fake.Items);
    }

    /// <summary>The two writes go through the pane's own handlers and nothing else: a read sends
    /// no command, and a refused write is the handler's refusal. Their announcement is the
    /// module's, after the commit (<c>InboxChangeNoticeTests</c>).</summary>
    [Fact]
    public async Task Only_the_writes_send_a_command()
    {
        var item = Item("filed", Day);
        var fake = new FakeInbox(item);
        var tools = Over(fake);

        await tools.ListAsync(cancellationToken: Cancel);
        await tools.ReadAsync(item.Id, Cancel);
        Assert.Empty(fake.Writes);

        await tools.CaptureAsync("Remind me to call the plumber", cancellationToken: Cancel);
        await tools.ArchiveAsync(item.Id, cancellationToken: Cancel);
        Assert.Equal(["CaptureItem", "ArchiveItem"], fake.Writes);
    }

    /// <summary>The description is what an assistant chooses by: an action to clarify
    /// later comes here, a note already judged knowledge goes to <c>capture_note</c>.</summary>
    [Fact]
    public void Capture_is_described_against_capture_note()
    {
        var description = typeof(CaptureToInbox.Tool).GetMethod(nameof(CaptureToInbox.Tool.CaptureAsync))!
            .GetCustomAttribute<System.ComponentModel.DescriptionAttribute>()!.Description;

        Assert.Contains("clarif", description, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("capture_note", description, StringComparison.Ordinal);
    }

    private static ToolSet Tools(params InboxItemDto[] items) => Over(new FakeInbox(items));

    /// <summary>The four tools as the host composes them, each over its own use case's handler, and
    /// those over the fake's reads and the pane's two write handlers.</summary>
    private static ToolSet Over(FakeInbox inbox) => new(
        new ListInboxItems.Tool(new ListInboxItems.Handler(inbox)),
        new ReadInboxItem.Tool(new ReadInboxItem.Handler(inbox)),
        new ArchiveInboxItem.Tool(new ArchiveInboxItem.Handler(inbox, inbox)),
        new CaptureToInbox.Tool(new CaptureToInbox.Handler(inbox)));

    private sealed record ToolSet(ListInboxItems.Tool List, ReadInboxItem.Tool Read, ArchiveInboxItem.Tool Archive, CaptureToInbox.Tool Capture)
    {
        public Task<InboxItemsPayload> ListAsync(
            string? status = null, string? channel = null, string? kind = null, DateOnly? from = null, DateOnly? to = null,
            CancellationToken cancellationToken = default) =>
            List.ListAsync(status, channel, kind, from, to, cancellationToken);

        public Task<InboxItemPayload> ReadAsync(Guid id, CancellationToken cancellationToken = default) =>
            Read.ReadAsync(id, cancellationToken);

        public Task<InboxItemSummaryPayload> ArchiveAsync(Guid id, string? sessionId = null, CancellationToken cancellationToken = default) =>
            Archive.ArchiveAsync(id, sessionId, cancellationToken);

        public Task<InboxItemSummaryPayload> CaptureAsync(
            string title, string? body = null, string? sourceUrl = null, string? sessionId = null, CancellationToken cancellationToken = default) =>
            Capture.CaptureAsync(title, body, sourceUrl, sessionId, cancellationToken);
    }

    private static InboxItemDto Item(string title, DateTimeOffset at, string channel = "mobile", string kind = "note", string body = "text") =>
        new(Guid.NewGuid(), title, body, null, at, at, InboxStatus.Unprocessed, ContentKind.Note, kind, channel, null, [], [], null, null, null);

    /// <summary>
    /// The reads and the two handlers the tools reach, answered over a list; every other read
    /// throws, so a tool that reached for one fails its test.
    /// </summary>
    internal sealed class FakeInbox(params InboxItemDto[] items)
        : IInboxReads,
          ICommandHandler<ArchiveItem.Command, Result>,
          ICommandHandler<CaptureItem.Command, Result<InboxItemDto>>
    {
        private readonly List<InboxItemDto> _items = [.. items];

        public List<string> Writes { get; } = [];

        public List<(string Title, string? Notes, string Channel, string? SourceUrl)> Captures { get; } = [];

        public IReadOnlyList<InboxItemDto> Items => _items;

        public Task<IReadOnlyList<InboxItemDto>> ListItemsAsync(CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<InboxItemDto>>([.. _items]);

        public Task<IReadOnlyList<InboxListDto>> ListListsAsync(CancellationToken cancellationToken = default) => throw Unexpected();

        public Task<IReadOnlyList<InboxGroupDto>> ListGroupsAsync(CancellationToken cancellationToken = default) => throw Unexpected();

        public Task<IReadOnlyList<InboxNoteDto>> ListPendingNotesAsync(CancellationToken cancellationToken = default) => throw Unexpected();

        public Task<Result<string>> DownloadedAttachmentPathAsync(Guid itemId, Guid attachmentId, CancellationToken cancellationToken = default) =>
            throw Unexpected();

        public Task<Result> Handle(ArchiveItem.Command command, CancellationToken cancellationToken = default)
        {
            Writes.Add(nameof(ArchiveItem));
            var index = _items.FindIndex(item => item.Id == command.Id);
            if (index < 0) return Task.FromResult(Result.Failure(InboxErrors.ItemNotFound));
            if (_items[index].Status == InboxStatus.Archived)
            {
                return Task.FromResult(Result.Failure(InboxErrors.InvalidTransition("Archived cannot become archived.")));
            }

            _items[index] = _items[index] with { Status = InboxStatus.Archived };
            return Task.FromResult(Result.Success());
        }

        public Task<Result<InboxItemDto>> Handle(CaptureItem.Command command, CancellationToken cancellationToken = default)
        {
            Writes.Add(nameof(CaptureItem));
            Captures.Add((command.Title, command.Notes, command.Channel, command.SourceUrl));
            if (string.IsNullOrWhiteSpace(command.Title)) return Task.FromResult(Result.Failure<InboxItemDto>(InboxErrors.ItemNeedsTitle));

            var made = Item(command.Title.Trim(), DateTimeOffset.UtcNow, channel: command.Channel, body: command.Notes ?? string.Empty)
                with { SourceUrl = command.SourceUrl };
            _items.Add(made);
            return Task.FromResult(Result.Success(made));
        }

        private static InvalidOperationException Unexpected([System.Runtime.CompilerServices.CallerMemberName] string? member = null) =>
            new($"The Inbox tools should not call {member}.");
    }
}
