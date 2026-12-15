using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Api.Security;
using Backlog.Modules.Sync.Features.AcknowledgeInboxItem;
using Backlog.Modules.Sync.Features.CaptureInboxItem;
using Backlog.Modules.Sync.Features.EditCapture;
using Backlog.Modules.Sync.Features.ListInbox;
using Backlog.SharedKernel.Handlers;
using JSdotNet.Domain.Rules;

namespace Backlog.Modules.Sync.Api.Endpoints;

/// <summary>
/// The captures waiting to reach the desktop. The routes and the request and
/// response shapes are unchanged from when this was a dictionary in the host —
/// the mobile client, the desktop inbox pane, and the editor extension all call
/// them, and this slice moved the storage rather than the surface.
/// <para>
/// What changed underneath is that a capture is now a task document in the
/// replica rather than a record of its own, so the desktop pulls it through the
/// ordinary task feed and there is no second sync path for captures.
/// </para>
/// </summary>
internal static class InboxEndpoints
{
    /// <summary>
    /// The capture's person travels as the one <c>@name</c> tag on its document
    /// (<c>.devbook/domain/inbox/domain.invariants.md</c>, local ADR 0079): the handler writes it
    /// there, and this edge refuses every sent tag that reads as a person, so the desktop's
    /// <c>NoteReplication.ToCapture</c> reads the one sigil it finds as the person. A refusal
    /// carries this rule's id, which <see cref="SyncPublishedCodes"/> publishes, over HTTP and the
    /// remote MCP tool alike, as <see cref="SyncErrorCodes.CaptureInvalid"/>, the code the phone
    /// and the extension already read.
    /// </summary>
    internal static readonly Guard<string> PersonTravelsAsItsOneNameTag = Rule.Guard<string>(
        "inbox.item.person-travels-as-its-one-name-tag",
        tag => !tag.Trim().TrimStart('#').TrimStart().StartsWith('@'),
        tag => $"'{tag.Trim()}' names a person, and a person is not a tag; send it as the person.");

    internal static IEndpointRouteBuilder MapInboxEndpoints(this IEndpointRouteBuilder sync)
    {
        var inbox = sync.MapGroup(string.Empty)
            .WithTags("Inbox")
            .RequireAuthorization(SyncPolicies.PairedDevice)
            .AddEndpointFilter<ReplicaFaultFilter>()
            .RequireOwnerScope();

        inbox.MapGet(SyncRoutes.Inbox, ListInbox)
            .WithSummary("The captures waiting for this owner.");

        inbox.MapPost(SyncRoutes.Inbox, CaptureInboxItem)
            .WithSummary("Pushes a capture into this owner's inbox.");

        inbox.MapPut(SyncRoutes.EditInboxItem, EditInboxItem)
            .WithSummary("Replaces the title and body of one capture the desktop has not decided yet.");

        inbox.MapPost(SyncRoutes.AcknowledgeInboxItem, AcknowledgeInboxItem)
            .WithSummary("Acknowledges one capture, taking it out of the inbox.");

        return sync;
    }

    private static async Task<IResult> ListInbox(
        HttpContext context,
        IQueryHandler<ListInboxQuery, Result<IReadOnlyList<InboxItem>>> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.Handle(new ListInboxQuery(context.GetOwnerScope()), cancellationToken);

        return SyncResults.From(context, result, Results.Ok);
    }

    /// <param name="request">Bounded here, at the edge. A capture with nothing in
    /// it is a task nobody can act on, and one the size of a document is a store
    /// failure the person can do nothing about — both are 400s naming the field
    /// rather than something Cosmos answers for.</param>
    /// <remarks>201 for a capture this call wrote; 200 with the stored capture
    /// for a retry whose client id is already here, so a phone that lost its
    /// first answer gets the same item back rather than a second one.</remarks>
    private static async Task<IResult> CaptureInboxItem(
        HttpContext context,
        CaptureRequest request,
        ICommandHandler<CaptureInboxItemCommand, Result<CaptureOutcome>> handler,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        if (OutOfBounds(request, clock.GetUtcNow()) is { } refusal)
        {
            return SyncResults.From(context, Result.Failure<InboxItem>(refusal), Results.Ok);
        }

        var result = await handler.Handle(
            new CaptureInboxItemCommand(
                context.GetOwnerScope(),
                request.Title,
                request.Source,
                request.Id,
                request.BodyMd,
                request.Tags,
                request.Person,
                request.Attachments,
                request.CapturedAt),
            cancellationToken);

        return SyncResults.From(
            context,
            result,
            // The collection, not a per-item route: there is no GET for one
            // capture, and a Location naming an unmapped URL would send a client
            // that followed it to a 404.
            outcome => outcome.Created
                ? Results.Created(SyncRoutes.Absolute(SyncRoutes.Inbox), outcome.Item)
                : Results.Ok(outcome.Item));
    }

    /// <summary>What is wrong with a capture, or null when nothing is.
    /// <para>
    /// Title and source are required; the rest are optional and bounded when
    /// present. Every failure is one code with its own message: a client cannot
    /// do anything different about them, and the message says which field it
    /// was.
    /// </para>
    /// <para>
    /// The capture's time is measured against <paramref name="now"/>, the
    /// service's own clock: a phone's clock is believed within a small skew
    /// ahead and a year behind, and past either it is a clock set wrong.
    /// </para>
    /// </summary>
    internal static Error? OutOfBounds(CaptureRequest request, DateTimeOffset now) =>
        FieldsOutOfBounds(request)
        ?? CapturedAtOutOfBounds(request.CapturedAt, now)
        ?? (request.Tags is { } tags ? TagsOutOfBounds(tags) : null)
        ?? (request.Attachments is { } attachments ? AttachmentsOutOfBounds(attachments) : null);

    /// <param name="request">Bounded here as a new capture's title and body
    /// are, so an edit can never make a capture the capture route would have
    /// refused.</param>
    /// <remarks>200 with the capture as it now reads; 404
    /// <c>inbox.item_not_found</c> for one the desktop already decided, which the
    /// phone counts as delivered.</remarks>
    private static async Task<IResult> EditInboxItem(
        HttpContext context,
        Guid id,
        CaptureEditRequest request,
        ICommandHandler<EditCaptureCommand, Result<InboxItem>> handler,
        CancellationToken cancellationToken)
    {
        if ((TitleOutOfBounds(request.Title) ?? BodyOutOfBounds(request.BodyMd)) is { } refusal)
        {
            return SyncResults.From(context, Result.Failure<InboxItem>(refusal), Results.Ok);
        }

        var result = await handler.Handle(
            new EditCaptureCommand(context.GetOwnerScope(), id, request.Title, request.BodyMd),
            cancellationToken);

        return SyncResults.From(context, result, Results.Ok);
    }

    private static Error? TitleOutOfBounds(string? title) => title switch
    {
        _ when string.IsNullOrWhiteSpace(title) =>
            Invalid("A capture needs a title."),

        { Length: > SyncRequestLimits.MaximumCaptureTitle } =>
            Invalid($"A capture's title may be at most {SyncRequestLimits.MaximumCaptureTitle} characters."),

        _ => null,
    };

    private static Error? BodyOutOfBounds(string? body) => body is { Length: > SyncRequestLimits.MaximumCaptureBody }
        ? Invalid($"A capture's body may be at most {SyncRequestLimits.MaximumCaptureBody} characters.")
        : null;

    private static Error? FieldsOutOfBounds(CaptureRequest request) => TitleOutOfBounds(request.Title) ?? request switch
    {
        { Source: var source } when string.IsNullOrWhiteSpace(source) =>
            Invalid("A capture needs to say where it came from."),

        { Source.Length: var length } when length > SyncRequestLimits.MaximumCaptureSource =>
            Invalid($"A capture's source may be at most {SyncRequestLimits.MaximumCaptureSource} characters."),

        { Id: var id } when id == Guid.Empty =>
            Invalid("A capture's id, when given, may not be empty."),

        { BodyMd.Length: var length } when length > SyncRequestLimits.MaximumCaptureBody =>
            Invalid($"A capture's body may be at most {SyncRequestLimits.MaximumCaptureBody} characters."),

        { Person.Length: var length } when length > SyncRequestLimits.MaximumCapturePerson =>
            Invalid($"A capture's person may be at most {SyncRequestLimits.MaximumCapturePerson} characters."),

        // One handle, because the desktop reads it back as one @name token.
        { Person: { } person } when person.Trim().TrimStart('@').Any(char.IsWhiteSpace) =>
            Invalid("A capture's person is one name, with no spaces."),

        _ => null,
    };

    private static Error? CapturedAtOutOfBounds(DateTimeOffset? capturedAt, DateTimeOffset now) => capturedAt switch
    {
        { } at when at > now + SyncRequestLimits.MaximumCaptureClockSkew =>
            Invalid($"A capture's time may be at most {SyncRequestLimits.MaximumCaptureClockSkew.TotalMinutes:0} minutes ahead of the service's clock."),

        { } at when at < now - SyncRequestLimits.MaximumCaptureAge =>
            Invalid($"A capture's time may be at most {SyncRequestLimits.MaximumCaptureAge.TotalDays:0} days old."),

        _ => null,
    };

    /// <summary>The metadata of the files a capture names, bounded like every
    /// other field. Whether each one was actually uploaded is the handler's to
    /// check against the store; this is only what a well-formed list looks
    /// like.</summary>
    private static Error? AttachmentsOutOfBounds(IReadOnlyList<AttachmentMetadata> attachments)
    {
        if (attachments.Count > SyncRequestLimits.MaximumCaptureAttachments)
            return Invalid($"A capture may name at most {SyncRequestLimits.MaximumCaptureAttachments} attachments.");

        if (attachments.Select(attachment => attachment?.Id).Distinct().Count() != attachments.Count)
            return Invalid("A capture may name each attachment once.");

        foreach (var attachment in attachments)
        {
            if (attachment is null)
                return Invalid("A capture's attachments may not be empty.");

            if (attachment.Id == Guid.Empty)
                return Invalid("An attachment's id may not be empty.");

            if (string.IsNullOrWhiteSpace(attachment.Name) || attachment.Name.Length > SyncRequestLimits.MaximumAttachmentName)
                return Invalid($"An attachment's name is required and may be at most {SyncRequestLimits.MaximumAttachmentName} characters.");

            if (string.IsNullOrWhiteSpace(attachment.ContentType) || attachment.ContentType.Length > SyncRequestLimits.MaximumAttachmentContentType)
                return Invalid($"An attachment's content type is required and may be at most {SyncRequestLimits.MaximumAttachmentContentType} characters.");

            if (attachment.SizeBytes < 0)
                return Invalid("An attachment's size may not be negative.");

            if (attachment.Sha256 is not { Length: 64 } digest || !digest.All(char.IsAsciiHexDigit))
                return Invalid("An attachment's sha256 is 64 hex digits.");
        }

        return null;
    }

    private static Error? TagsOutOfBounds(IReadOnlyList<string> tags)
    {
        if (tags.Count > SyncRequestLimits.MaximumCaptureTags)
            return Invalid($"A capture may carry at most {SyncRequestLimits.MaximumCaptureTags} tags.");

        foreach (var tag in tags)
        {
            if (string.IsNullOrWhiteSpace(tag))
                return Invalid("A capture's tags may not be empty.");

            if (tag.Length > SyncRequestLimits.MaximumCaptureTag)
                return Invalid($"A capture's tags may be at most {SyncRequestLimits.MaximumCaptureTag} characters each.");

            // The person travels among the document's tags as @name, and the
            // desktop reads the sigil as "a person" — so a person sent as a tag
            // would arrive as one. It has a field of its own.
            if (!PersonTravelsAsItsOneNameTag.Check(tag))
                return Error.Validation(PersonTravelsAsItsOneNameTag.Id, $"'{tag.Trim()}' names a person, and a person is not a tag; send it as the person.");
        }

        return null;
    }

    private static Error Invalid(string message) => Error.Validation(SyncErrorCodes.CaptureInvalid, message);

    private static async Task<IResult> AcknowledgeInboxItem(
        HttpContext context,
        Guid id,
        ICommandHandler<AcknowledgeInboxItemCommand, Result> handler,
        CancellationToken cancellationToken)
    {
        var result = await handler.Handle(
            new AcknowledgeInboxItemCommand(context.GetOwnerScope(), id), cancellationToken);

        return SyncResults.From(context, result, Results.NoContent);
    }
}
