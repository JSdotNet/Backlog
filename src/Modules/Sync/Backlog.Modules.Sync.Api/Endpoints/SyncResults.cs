using Backlog.Modules.Sync.Abstractions;
using JSdotNet.Domain.Validation;

namespace Backlog.Modules.Sync.Api.Endpoints;

/// <summary>
/// The one place a <see cref="Result"/> becomes an HTTP response
/// (inherited ADR 0017). Endpoints say what success looks like; what a failure
/// looks like is decided here, so two endpoints cannot disagree about which
/// status a conflict is. A refusal a rule made carries the rule id; every way out
/// of here puts it under its published code through <see cref="SyncPublishedCodes"/>
/// first, so the status, <c>type</c> and <c>code</c> a client reads are the ones it
/// always read (local ADR 0079 §3).
/// </summary>
internal static class SyncResults
{
    /// <summary>The base of the <c>type</c> URI in a problem body. It names the
    /// error rather than resolving to a page today; a client branches on the
    /// code at the end of it.</summary>
    internal const string ProblemTypeBase = "https://backlog.jsdotnet.dev/problems/";

    /// <summary>Renders a result: <paramref name="onSuccess"/> when it
    /// succeeded, a problem body when it did not.</summary>
    internal static IResult From<TValue>(HttpContext context, Result<TValue> result, Func<TValue, IResult> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);

        return result switch
        {
            Ok<TValue>(var value) => onSuccess(value),
            Error error => Problem(context, error.Published()),
        };
    }

    /// <summary>The same, for a use case that has nothing to hand back when it
    /// succeeds — the acknowledgement, which answers 204. Separate overload
    /// rather than a <c>Result&lt;Unit&gt;</c>: inventing a value so one method
    /// could serve both would put a name for "nothing" in every signature that
    /// returns nothing.</summary>
    internal static IResult From(HttpContext context, Result result, Func<IResult> onSuccess)
    {
        ArgumentNullException.ThrowIfNull(onSuccess);

        return result switch
        {
            Ok => onSuccess(),
            Error error => Problem(context, error.Published()),
        };
    }

    /// <summary>
    /// A request a rule refused, as a 400 validation problem (local ADR 0079): the errors
    /// dictionary <c>ToValidationProblem()</c> makes of the refusal, keyed by the request field it is
    /// about (<paramref name="field"/>, guideline 0017 §errors), beside the
    /// <c>type</c> and <c>code</c> every problem from this service carries, so a client that
    /// branches on the published code reads it where it always has. A rule id is mapped to that
    /// code first; <paramref name="field"/> names the feed for the push cap, one rule whose feeds
    /// each publish their own code.
    /// </summary>
    internal static IResult ValidationProblem(HttpContext context, Error refusal, string field)
    {
        ArgumentNullException.ThrowIfNull(context);

        refusal = refusal.Published(field);

        return Results.ValidationProblem(
            Result.Failure(refusal).ToValidationProblem(field),
            detail: refusal.Message,
            type: ProblemTypeBase + refusal.Code,
            title: TitleFor(StatusCodes.Status400BadRequest),
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = refusal.Code });
    }

    /// <summary>A problem body in the shape every failure from this service
    /// uses. <c>traceId</c> is added by the customization in
    /// <c>Program</c>, so it is on framework-generated problems too.</summary>
    internal static IResult Problem(HttpContext context, int status, string code, string detail)
    {
        ArgumentNullException.ThrowIfNull(context);

        code = SyncPublishedCodes.For(code);

        return Results.Problem(
            type: ProblemTypeBase + code,
            title: TitleFor(status),
            statusCode: status,
            detail: detail,
            extensions: new Dictionary<string, object?>(StringComparer.Ordinal) { ["code"] = code });
    }

    /// <summary>A refusal already under its published code, at the status that code or its
    /// type answers with.</summary>
    private static IResult Problem(HttpContext context, Error published) =>
        Problem(context, StatusFor(published), published.Code, published.Message);

    private static int StatusFor(Error error) => error.Code switch
    {
        // A credential that does not match is a failed authentication however
        // the handler classified it, and 401 is what tells a client to go and
        // get a new token rather than to change its request.
        SyncErrorCodes.DeviceCredentialInvalid => StatusCodes.Status401Unauthorized,

        // 403 and not 404, which is the opposite of how this service treats
        // every other "that is not yours". The difference is what the caller
        // had to hold: an inbox id is a guess, and answering 404 keeps a guess
        // from confirming anything, whereas a correctly-signed cursor for
        // another owner's feed can only have been obtained, and pretending it
        // does not exist would hide the one event .devbook/arc42/adr/0005 asks to be
        // loud about.
        SyncErrorCodes.SyncCursorNotYours => StatusCodes.Status403Forbidden,

        // A device of the same owner, named correctly, that the caller did not
        // pair: the caller knows it exists, so 404 would hide nothing, and 403
        // says it is this caller who may not revoke it.
        SyncErrorCodes.DeviceRevokeNotPairer => StatusCodes.Status403Forbidden,

        // A device of some other owner asking about the remote connector. Its token is
        // valid, so it is not unauthenticated; the connector is the configured owner's.
        SyncErrorCodes.ConnectorNotOwner => StatusCodes.Status403Forbidden,

        // The replica is not there yet — locally, the Cosmos emulator still
        // starting. Come back; there is nothing to change about the request.
        SyncErrorCodes.ReplicaUnavailable => StatusCodes.Status503ServiceUnavailable,

        // The store is up and this one document is the problem, so it is the
        // caller's to fix rather than to retry. 413 says which of the two.
        SyncErrorCodes.TaskTooLarge => StatusCodes.Status413PayloadTooLarge,

        // The same answer for the other container. Separate codes because a
        // client told only "too large" would not know which of its two pushes
        // to make smaller.
        SyncErrorCodes.SessionTooLarge => StatusCodes.Status413PayloadTooLarge,

        // And for the third. Same 413, own code, same reason.
        SyncErrorCodes.AnnotationTooLarge => StatusCodes.Status413PayloadTooLarge,

        // And for the subject state container.
        SyncErrorCodes.DevbookSubjectTooLarge => StatusCodes.Status413PayloadTooLarge,

        // And for the factory configuration container.
        SyncErrorCodes.FactoryConfigurationTooLarge => StatusCodes.Status413PayloadTooLarge,

        // And for the knowledge event container.
        SyncErrorCodes.KnowledgeEventTooLarge => StatusCodes.Status413PayloadTooLarge,

        // More than the store will take from this caller right now. Same shape
        // as the 503 above and a different sentence: the store is answering.
        SyncErrorCodes.ReplicaBusy => StatusCodes.Status429TooManyRequests,

        // A batch larger than this service will accept. Clamped rather than
        // trimmed, because silently dropping the tail of a push would leave the
        // device believing tasks were stored that were not.
        SyncErrorCodes.PushBatchTooLarge => StatusCodes.Status400BadRequest,

        // The same rule over the other container, and the same refusal: a batch
        // trimmed to the cap would leave the machine believing records were
        // appended that were not.
        SyncErrorCodes.SessionBatchTooLarge => StatusCodes.Status400BadRequest,

        // And over the annotation container, under the same rule.
        SyncErrorCodes.AnnotationBatchTooLarge => StatusCodes.Status400BadRequest,
        SyncErrorCodes.DevbookSubjectBatchTooLarge => StatusCodes.Status400BadRequest,
        SyncErrorCodes.FactoryConfigurationBatchTooLarge => StatusCodes.Status400BadRequest,
        SyncErrorCodes.FactoryConfigurationInvalid => StatusCodes.Status400BadRequest,
        SyncErrorCodes.KnowledgeEventBatchTooLarge => StatusCodes.Status400BadRequest,
        SyncErrorCodes.KnowledgeEventInvalid => StatusCodes.Status400BadRequest,

        // And over the notification container. A notification the store refused
        // as too large surfaces under the same invalid code the edge uses, and
        // as the same 400: the owner has to change it, not send it again.
        SyncErrorCodes.NotificationBatchTooLarge => StatusCodes.Status400BadRequest,
        SyncErrorCodes.NotificationInvalid => StatusCodes.Status400BadRequest,

        // An upload over the per-file cap (local ADR 0014). The same 413 as a
        // task too large for the store: sending it again will not help.
        SyncErrorCodes.AttachmentTooLarge => StatusCodes.Status413PayloadTooLarge,

        // A declared type the allowlist refuses. 415 is the status that names
        // exactly that, and a client can branch on it without reading the code.
        SyncErrorCodes.AttachmentTypeNotAllowed => StatusCodes.Status415UnsupportedMediaType,

        // The attachment store not there yet — locally, Azurite still starting.
        // The same 503 as the replica, under its own code.
        SyncErrorCodes.AttachmentStoreUnavailable => StatusCodes.Status503ServiceUnavailable,

        // A nudge hub that did not mint a URL just now: the desktop retries soon.
        SyncErrorCodes.NudgeUnavailable => StatusCodes.Status503ServiceUnavailable,

        // A push registration with no usable FCM token: the phone has to send one.
        SyncErrorCodes.PushTokenInvalid => StatusCodes.Status400BadRequest,

        // A push hub that did not keep the installation just now: the phone registers again later.
        SyncErrorCodes.PushUnavailable => StatusCodes.Status503ServiceUnavailable,

        // No transcription model on this service (local ADR 0045 §6): the phone falls back
        // to on-device dictation for the rest of its run rather than asking again.
        SyncErrorCodes.TranscriptionUnavailable => StatusCodes.Status503ServiceUnavailable,

        // The model failed or ran out of time. 502 says it was the upstream, and the phone
        // shows a failed turn the person can retry rather than falling back.
        SyncErrorCodes.TranscriptionFailed => StatusCodes.Status502BadGateway,

        // A recording over the cap, or of a type off the audio list: the same 413 and 415
        // as an attachment, under the relay's own codes.
        SyncErrorCodes.TranscriptionTooLarge => StatusCodes.Status413PayloadTooLarge,
        SyncErrorCodes.TranscriptionTypeNotAllowed => StatusCodes.Status415UnsupportedMediaType,
        // Every other code by its type, with no catch-all arm (org ADR 0004: one exhaustive
        // switch): a new ErrorType fails the build here (CS8509) instead of being filed
        // under 500 unseen. A failure nobody classified is the service's, not the caller's.
        _ => error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Failure or ErrorType.Unexpected => StatusCodes.Status500InternalServerError,
        },
    };

    private static string TitleFor(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "The request was not acceptable.",
        StatusCodes.Status401Unauthorized => "This device is not authenticated.",
        StatusCodes.Status403Forbidden => "This device may not do that.",
        StatusCodes.Status404NotFound => "There is no such thing here.",
        StatusCodes.Status409Conflict => "The request conflicts with the current state.",
        StatusCodes.Status413PayloadTooLarge => "That is more than the sync service accepts.",
        StatusCodes.Status415UnsupportedMediaType => "The sync service does not accept that type of file.",
        StatusCodes.Status429TooManyRequests => "The sync service is busy.",
        StatusCodes.Status502BadGateway => "A service the sync service relies on did not answer.",
        StatusCodes.Status503ServiceUnavailable => "The sync service is not ready yet.",
        _ => "The sync service could not complete the request.",
    };
}
