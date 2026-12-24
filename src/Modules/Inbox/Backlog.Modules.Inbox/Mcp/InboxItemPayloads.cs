using System.Globalization;

using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Inbox.Contracts;
using Backlog.Modules.Inbox.Contracts.DataTransferObjects;

namespace Backlog.Modules.Inbox.Mcp;

/// <summary>What the Inbox's tools read and answer: the status filter a call names, and the wire
/// shapes of a listed and a read capture.</summary>
internal static class InboxToolArguments
{
    /// <summary>How much of a body a listed item previews.</summary>
    internal const int PreviewLength = 160;

    /// <summary>The capture <paramref name="id"/> names, as the snapshot lists it, or the tool's
    /// <c>inbox.item.not_found</c>.</summary>
    internal static async Task<InboxItemDto> FindAsync(IInboxReads reads, Guid id, CancellationToken cancellationToken)
    {
        var items = await reads.ListItemsAsync(cancellationToken).ConfigureAwait(false);

        return items.FirstOrDefault(item => item.Id == id)
            ?? throw McpFailure.From(InboxErrors.ItemNotFound);
    }

    /// <summary>The status a call asks for — null for all — or the refusal for one the Inbox has not.</summary>
    internal static Result<InboxStatus?> StatusFilter(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return Result.Success<InboxStatus?>(InboxStatus.Unprocessed);
        if (string.Equals(status, "all", StringComparison.OrdinalIgnoreCase)) return Result.Success<InboxStatus?>(null);

        return Enum.TryParse<InboxStatus>(status, ignoreCase: true, out var parsed) && Enum.IsDefined(parsed)
            && !int.TryParse(status, NumberStyles.Integer, CultureInfo.InvariantCulture, out _)
            ? Result.Success<InboxStatus?>(parsed)
            : Result.Failure<InboxStatus?>(Error.Validation(
                "inbox.unknown_status",
                $"'{status}' is no Inbox status: unprocessed, triaged, deferred, archived, or all."));
    }
}

public sealed record InboxItemsPayload(IReadOnlyList<InboxItemSummaryPayload> Items);

public sealed record InboxItemSummaryPayload(
    Guid Id,
    string Title,
    string Kind,
    string Channel,
    DateTimeOffset CapturedAt,
    string Status,
    int BodyLength,
    string Preview,
    int AttachmentCount,
    DateOnly? DeferredUntil)
{
    internal static InboxItemSummaryPayload From(InboxItemDto item) => new(
        item.Id,
        item.Title,
        item.KindSlug,
        item.Channel,
        item.CapturedAt,
        StatusSlug(item.Status),
        item.BodyMd.Length,
        PreviewOf(item.BodyMd),
        item.Attachments.Count,
        ReviewDay(item));

    /// <summary>The day a deferred item comes up for review again, or null: only a deferred
    /// item has one, and a deferral without a date has none.</summary>
    internal static DateOnly? ReviewDay(InboxItemDto item) =>
        item.Status == InboxStatus.Deferred ? item.DeferredUntil : null;

    internal static string StatusSlug(InboxStatus status) => status.ToString().ToLowerInvariant();

    private static string PreviewOf(string body)
    {
        var flat = string.Join(' ', body.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

        return flat.Length <= InboxToolArguments.PreviewLength ? flat : flat[..InboxToolArguments.PreviewLength] + "…";
    }
}

public sealed record InboxItemPayload(
    Guid Id,
    string Title,
    string Kind,
    string Channel,
    DateTimeOffset CapturedAt,
    string Status,
    string BodyMd,
    string? SourceUrl,
    IReadOnlyList<string> Tags,
    IReadOnlyList<InboxAttachmentPayload> Attachments,
    DateOnly? DeferredUntil)
{
    internal static InboxItemPayload From(InboxItemDto item) => new(
        item.Id,
        item.Title,
        item.KindSlug,
        item.Channel,
        item.CapturedAt,
        InboxItemSummaryPayload.StatusSlug(item.Status),
        item.BodyMd,
        item.SourceUrl,
        [.. item.Tags.Select(tag => tag.Name)],
        [.. item.Attachments.Select(attachment => new InboxAttachmentPayload(
            attachment.Id,
            attachment.Name,
            attachment.ContentType,
            attachment.SizeBytes,
            attachment.LocalPath))],
        InboxItemSummaryPayload.ReviewDay(item));
}

public sealed record InboxAttachmentPayload(Guid Id, string Name, string ContentType, long SizeBytes, string? LocalPath);
