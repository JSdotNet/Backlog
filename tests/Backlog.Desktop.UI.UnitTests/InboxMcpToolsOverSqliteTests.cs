using Backlog.Infrastructure.Mcp;
using Backlog.Infrastructure.Sqlite;
using Backlog.Modules.Inbox;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;
using Backlog.Modules.Inbox.Contracts.Services;
using Backlog.Modules.Inbox.FileSystem;
using Backlog.Modules.Inbox.Mcp;
using Backlog.Modules.Inbox.Storage;
using Backlog.Modules.Inbox.Extensions;

using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

using ModelContextProtocol;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The Inbox MCP tools over the real Inbox module and its real <c>backlog.db</c>: the
/// conference-notes case they were made for — thirteen notes from the phone over two days,
/// one with a slide photo — listed, read with the photo's file, and archived once filed;
/// and an action an assistant heard, captured into the queue the way Add by hand files one.
/// </summary>
[Collection(SqlitePoolClearingCollection.Name)]
public sealed class InboxMcpToolsOverSqliteTests : IDisposable
{
    private static readonly DateTimeOffset Day1 = new(2026, 10, 27, 9, 0, 0, TimeSpan.Zero);
    private static readonly byte[] Photo = [0x89, 0x50, 0x4E, 0x47, 1, 2, 3];

    private readonly TemporaryDirectory _temp = new("inbox-mcp");
    private readonly SqliteInboxRepository _store;
    private readonly ServiceProvider _provider;
    private readonly Guid _photoId = Guid.NewGuid();

    public InboxMcpToolsOverSqliteTests()
    {
        _store = new SqliteInboxRepository(_temp.Path);

        var services = new ServiceCollection();
        services.AddSingleton<TimeProvider>(new FakeTimeProvider(Day1.AddDays(5)));
        services.AddSingleton<IInboxItemRepository>(_store);
        services.AddSingleton<IInboxOrganizerRepository>(_store);
        services.AddSingleton<IInboxAttachmentFiles>(new WorkspaceInboxAttachmentFiles(() => _temp.Combine("_inbox")));
        services.AddSingleton<IInboxAttachmentSource>(new PhotoSource(_photoId));
        services.AddSingleton(Unused<IInboxBacklogTarget>());
        services.AddInboxModule();
        _provider = services.BuildServiceProvider();
    }

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _provider.Dispose();
        SqliteConnection.ClearAllPools();
        _temp.Dispose();
    }

    [Fact]
    public async Task Thirteen_conference_notes_are_listed_read_with_their_photo_and_archived()
    {
        var ids = await SeedAsync();
        var tools = Tools();

        var listed = await tools.ListAsync(from: new DateOnly(2026, 10, 27), to: new DateOnly(2026, 10, 28), cancellationToken: Cancellation);

        Assert.Equal(13, listed.Items.Count);
        Assert.All(listed.Items, item => Assert.Equal("mobile", item.Channel));
        Assert.All(listed.Items, item => Assert.Equal("unprocessed", item.Status));
        Assert.Equal(1, listed.Items.Single(item => item.Id == ids[0]).AttachmentCount);

        var read = await tools.ReadAsync(ids[0], Cancellation);
        var photo = Assert.Single(read.Attachments);
        Assert.Equal("slide.png", photo.Name);
        Assert.Equal("image/png", photo.ContentType);
        Assert.Equal(Photo.Length, photo.SizeBytes);
        Assert.NotNull(photo.LocalPath);
        Assert.Equal(Photo, await File.ReadAllBytesAsync(photo.LocalPath, Cancellation));
        Assert.Contains("Session 0", read.BodyMd, StringComparison.Ordinal);

        var archived = await tools.ArchiveAsync(ids[1], cancellationToken: Cancellation);
        Assert.Equal("archived", archived.Status);

        var after = await tools.ListAsync(from: new DateOnly(2026, 10, 27), to: new DateOnly(2026, 10, 28), cancellationToken: Cancellation);
        Assert.Equal(12, after.Items.Count);
        Assert.DoesNotContain(after.Items, item => item.Id == ids[1]);

        // Archived, not deleted: still in the store, still listed under its status.
        Assert.NotNull(await _store.GetAsync(ids[1], Cancellation));
        var archivedList = await tools.ListAsync(status: "archived", cancellationToken: Cancellation);
        Assert.Equal(ids[1], Assert.Single(archivedList.Items).Id);

        var again = await Assert.ThrowsAsync<McpException>(() => tools.ArchiveAsync(ids[1], cancellationToken: Cancellation));
        Assert.Contains("inbox.item.invalid_transition", again.Message, StringComparison.Ordinal);
    }

    /// <summary><c>.devbook/domain/inbox/requirements.md#capture-to-inbox-over-mcp</c>, "Remind
    /// me": the capture is a manual, unprocessed item in the store, its title kept on one line and
    /// its notes as written, with the link it named.</summary>
    [Fact]
    public async Task An_assistants_capture_is_a_manual_unprocessed_item_in_the_queue()
    {
        var tools = Tools();

        const string Notes = "# Not a heading here\n\n- [ ] nor a step";

        var captured = await tools.CaptureAsync(
            "Call Anna\nabout the invoice",
            Notes,
            "https://example.test/invoice/42",
            cancellationToken: Cancellation);

        var stored = await _store.GetAsync(captured.Id, Cancellation);
        Assert.NotNull(stored);
        Assert.Equal("Call Anna about the invoice", stored.Title);
        Assert.Equal(Notes, stored.BodyMd);
        Assert.Equal("https://example.test/invoice/42", stored.SourceUrl);
        Assert.Equal("manual", stored.Source.Channel);
        Assert.Equal(InboxStatus.Unprocessed, stored.Status);

        var listed = await tools.ListAsync(cancellationToken: Cancellation);
        Assert.Equal(captured.Id, Assert.Single(listed.Items).Id);
    }

    /// <summary>The four tools as the MCP server builds them: each from the scope, over its own
    /// use case's handler as the module registers it.</summary>
    private ToolSet Tools()
    {
        var services = _provider.CreateScope().ServiceProvider;
        return new(
            ActivatorUtilities.CreateInstance<ListInboxItems.Tool>(services),
            ActivatorUtilities.CreateInstance<ReadInboxItem.Tool>(services),
            ActivatorUtilities.CreateInstance<ArchiveInboxItem.Tool>(services),
            ActivatorUtilities.CreateInstance<CaptureToInbox.Tool>(services));
    }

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

    private async Task<Guid[]> SeedAsync()
    {
        var intake = _provider.CreateScope().ServiceProvider.GetRequiredService<IInboxIntake>();
        var ids = new Guid[13];

        for (var i = 0; i < 13; i++)
        {
            ids[i] = Guid.NewGuid();
            var at = Day1.AddHours(i * 3);
            IReadOnlyList<InboxCaptureAttachmentDto>? attachments = i == 0
                ? [new InboxCaptureAttachmentDto(_photoId, "slide.png", "image/png", Photo.Length, Sha256(Photo))]
                : null;

            await intake.ReceiveAsync(
                new InboxCaptureDto(ids[i], $"Techorama session {i}", "mobile", at, at, null, BodyMd: $"Session {i} notes", Kind: "note", Attachments: attachments),
                Cancellation);
        }

        // Outside the window: the day before, and the day after.
        foreach (var at in new[] { Day1.AddDays(-1), Day1.AddDays(2) })
        {
            await intake.ReceiveAsync(new InboxCaptureDto(Guid.NewGuid(), "Elsewhere", "mobile", at, at, null, BodyMd: "x", Kind: "note"), Cancellation);
        }

        return ids;
    }

    private static string Sha256(byte[] content) =>
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(content));

    /// <summary>A port the Inbox tools never reach — routing to the backlog — that the
    /// module's composition still asks for. It throws if called.</summary>
    private static T Unused<T>() where T : class => System.Reflection.DispatchProxy.Create<T, Throwing>();

    public class Throwing : System.Reflection.DispatchProxy
    {
        protected override object? Invoke(System.Reflection.MethodInfo? targetMethod, object?[]? args) =>
            throw new InvalidOperationException($"The Inbox tools should not reach {targetMethod?.Name}.");
    }

    private sealed class PhotoSource(Guid id) : IInboxAttachmentSource
    {
        public Task<Result<byte[]>> FetchAsync(Guid attachmentId, CancellationToken cancellationToken = default) =>
            Task.FromResult(attachmentId == id
                ? Result.Success(Photo)
                : Result.Failure<byte[]>(Error.NotFound("test.attachment", "No such attachment.")));
    }
}
