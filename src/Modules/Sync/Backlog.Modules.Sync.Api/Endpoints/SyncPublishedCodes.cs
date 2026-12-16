using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Features.Connector;

namespace Backlog.Modules.Sync.Api.Endpoints;

/// <summary>
/// The one mapping from a rule id to the code the sync service publishes (local ADR 0079 §3).
/// Inside the module a refusal a named rule makes carries that rule's id,
/// <c>&lt;context&gt;.&lt;aggregate&gt;.&lt;rule&gt;</c>; a client reads the code this service
/// has always published for it. Each edge calls this once at its boundary — the problem
/// details of <see cref="SyncResults"/> (inherited ADR 0017), the remote MCP tools and the
/// OAuth token endpoint — so no published code, status or message changes.
/// <para>
/// Every other code passes through unchanged: the refusals no rule makes already carry their
/// published code.
/// </para>
/// </summary>
internal static class SyncPublishedCodes
{
    /// <summary>The rule a push over its feed's cap breaks. One rule over four feeds, each of
    /// which publishes its own code, so the refused field names the feed.</summary>
    private const string PushOverTheCap = "sync.change-precedence.push-over-the-cap-refused-whole";

    /// <summary>The rule a presented secret that is not the one on file breaks. One rule over
    /// two secrets, each of which publishes its own code: a registration credential, about no one
    /// request field, and a pull cursor's signature, about <see cref="CursorField"/>.</summary>
    private const string SecretComparedInConstantTime = "sync.device.secret-compared-in-constant-time";

    /// <summary>The request field a pull's cursor arrives in, which a pull endpoint names so a
    /// cursor whose signature is not this service's publishes <c>sync.cursor_malformed</c>.</summary>
    internal const string CursorField = "since";

    /// <summary><paramref name="error"/> under the code this service publishes for it, with its
    /// message and type unchanged.</summary>
    /// <param name="error">The refusal as the module made it.</param>
    /// <param name="field">The request field a validation problem is keyed by, which names the
    /// feed a push cap refused, or <see cref="CursorField"/> on a pull; null where the refusal is
    /// about no one field.</param>
    internal static Error Published(this Error error, string? field = null) =>
        error with { Code = For(error.Code, field) };

    /// <summary>The published code for <paramref name="code"/>: the one its rule maps to, or
    /// <paramref name="code"/> itself when no rule made the refusal.</summary>
    internal static string For(string code, string? field = null) => code switch
    {
        // Capture (.devbook/domain/capture/domain.invariants.md).
        "capture.capture.attachments-named-are-stored" => SyncErrorCodes.CaptureAttachmentMissing,
        "capture.capture.edit-changes-only-a-waiting-capture" => SyncErrorCodes.InboxItemNotFound,
        "capture.capture.stored-bytes-match-their-digest" => SyncErrorCodes.AttachmentInvalid,

        // The Inbox rule the capture edge holds (.devbook/domain/inbox/domain.invariants.md).
        "inbox.item.person-travels-as-its-one-name-tag" => SyncErrorCodes.CaptureInvalid,

        // Sync (.devbook/domain/sync/domain.invariants.md).
        "sync.device.has-a-name" => SyncErrorCodes.DeviceNameRequired,
        "sync.device.key-is-p256" => SyncErrorCodes.DevicePublicKeyInvalid,
        "sync.device.key-or-credential-never-both" => SyncErrorCodes.DeviceCredentialInvalid,
        "sync.device.assertion-taken-once" => SyncErrorCodes.DeviceCredentialInvalid,
        "sync.device.assertion-is-es256-from-its-device" => SyncErrorCodes.DeviceCredentialInvalid,
        SecretComparedInConstantTime => field switch
        {
            null => SyncErrorCodes.DeviceCredentialInvalid,
            CursorField => SyncErrorCodes.SyncCursorMalformed,
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "A secret refusal is about a credential or a pull's cursor."),
        },
        "sync.pairing-code.burned-before-device-added" => SyncErrorCodes.PairingCodeUsed,
        "sync.cursor.carries-its-owner" => SyncErrorCodes.SyncCursorNotYours,
        "sync.change-precedence.devbook-subject-unstorable-refuses-push" => SyncErrorCodes.DevbookSubjectInvalid,
        PushOverTheCap => field switch
        {
            "tasks" => SyncErrorCodes.PushBatchTooLarge,
            "sessions" => SyncErrorCodes.SessionBatchTooLarge,
            "annotations" => SyncErrorCodes.AnnotationBatchTooLarge,
            "subjects" => SyncErrorCodes.DevbookSubjectBatchTooLarge,
            _ => throw new ArgumentOutOfRangeException(nameof(field), field, "A push cap refusal names the feed it refused."),
        },

        // The connector's token endpoint publishes RFC 6749 §5.2 errors.
        "sync.connector-authorization.code-works-once" => OAuthErrors.InvalidGrant,
        "sync.connector-refresh-token.spent-token-revokes-family" => OAuthErrors.InvalidGrant,
        "sync.connector-client.generation-outlives-nothing-earlier" => OAuthErrors.InvalidGrant,

        _ => code,
    };
}
