namespace Backlog.Modules.Sync.Abstractions;

/// <summary>
/// The stable, machine-readable codes the sync module puts on an
/// <c>Error</c>. The API turns each one into a ProblemDetails <c>type</c> URI
/// (inherited ADR 0017), so a client can branch on the code instead of
/// pattern-matching an English sentence.
/// </summary>
public static class SyncErrorCodes
{
    /// <summary>No live code hashes to what was typed. Covers a typo and a code
    /// that was never issued alike — the service cannot tell them apart and
    /// deliberately does not try.</summary>
    public const string PairingCodeNotFound = "pairing.code_not_found";

    /// <summary>The code existed and its ten minutes are up.</summary>
    public const string PairingCodeExpired = "pairing.code_expired";

    /// <summary>The code existed and has already paired a device. Codes are
    /// single-use.</summary>
    public const string PairingCodeUsed = "pairing.code_used";

    /// <summary>What was typed is not a pairing code at all — wrong length once
    /// normalized, or nothing but characters outside the alphabet.</summary>
    public const string PairingCodeMalformed = "pairing.code_malformed";

    /// <summary>The registration credential does not match the one on file for
    /// that device. Mapped to 401, not 404: it is a failed authentication, and
    /// saying which of the two was wrong would be a hint.</summary>
    public const string DeviceCredentialInvalid = "device.credential_invalid";

    /// <summary>A device has to be called something, so a person can tell two of
    /// them apart in a list.</summary>
    public const string DeviceNameRequired = "device.name_required";

    /// <summary>A public key offered on registration, pairing or a key migration
    /// that is not a base64url SubjectPublicKeyInfo of a P-256 key (local ADR 0058
    /// §2). Mapped to 400: the device has to send its key, not the same body
    /// again.</summary>
    public const string DevicePublicKeyInvalid = "device.public_key_invalid";

    /// <summary>The calling owner has no device with that id: never theirs, or
    /// already revoked. Somebody else's device reads the same way.</summary>
    public const string DeviceNotFound = "device.not_found";

    /// <summary>A device asked to revoke itself. Leaving is not revoking: the
    /// device that is calling would lose the credential it is calling with.</summary>
    public const string DeviceRevokeSelf = "device.revoke_self";

    /// <summary>A device asked to revoke a device it did not pair. Only the
    /// device whose pairing code paired another may revoke it, so a device that
    /// redeemed a code cannot revoke the desktop deciding whether to keep it.</summary>
    public const string DeviceRevokeNotPairer = "device.revoke_not_pairer";

    /// <summary>No capture with that id is waiting for the calling owner. An id
    /// belonging to somebody else reads the same way, because the lookup starts
    /// from the owner and never sees it.</summary>
    public const string InboxItemNotFound = "inbox.item_not_found";

    /// <summary>A capture whose title or source is missing, or any of whose
    /// fields is longer than the service will store — or which puts a person
    /// among its tags. Refused at the edge, so an oversized capture is a 400
    /// naming the field rather than a store failure nobody can act on.</summary>
    public const string CaptureInvalid = "inbox.capture_invalid";

    /// <summary>A capture's client id already names one of this owner's tasks
    /// that is not a capture. Refused rather than written over, because the
    /// capture would replace that task on every device.</summary>
    public const string CaptureIdTaken = "inbox.capture_id_taken";

    /// <summary>A capture names an attachment this owner has not uploaded, or
    /// one whose size or digest differs from what was stored. Refused whole,
    /// naming the ids, so a capture on the replica never names a blob that is not
    /// there (local ADR 0014). The fix is to upload them and post again.</summary>
    public const string CaptureAttachmentMissing = "inbox.capture_attachment_missing";

    /// <summary>An upload that is not one: an empty id, no digest header or one
    /// that is not a SHA-256 in hex, or bytes that do not hash to the digest it
    /// declared. The message names the header or the field.</summary>
    public const string AttachmentInvalid = "sync.attachment_invalid";

    /// <summary>An upload larger than the per-file cap (local ADR 0014), whether
    /// its <c>Content-Length</c> said so up front or the stream went past the cap
    /// on the way in. Mapped to 413: sending it again will not help.</summary>
    public const string AttachmentTooLarge = "sync.attachment_too_large";

    /// <summary>An upload whose declared <c>Content-Type</c> is not on the
    /// allowlist. Mapped to 415, naming what was sent. The list exists to refuse
    /// executables, scripts and HTML, and widening it is a setting.</summary>
    public const string AttachmentTypeNotAllowed = "sync.attachment_type_not_allowed";

    /// <summary>The id already holds this owner's attachment with different
    /// bytes. A repeat upload of the same bytes is a success that writes nothing;
    /// a different file under a used id is refused rather than written over,
    /// because a capture may already name the first.</summary>
    public const string AttachmentConflict = "sync.attachment_conflict";

    /// <summary>No attachment with that id is stored for the calling owner. An
    /// id belonging to somebody else reads the same way: the blob is looked up
    /// under the caller's own owner prefix and never seen.</summary>
    public const string AttachmentNotFound = "sync.attachment_not_found";

    /// <summary>The attachment store is not reachable. Mapped to 503 for the
    /// reason <see cref="ReplicaUnavailable"/> is — locally it is Azurite still
    /// starting — and its own code because it is a different store: a client
    /// told the replica is down would wait on the wrong thing.</summary>
    public const string AttachmentStoreUnavailable = "sync.attachment_store_unavailable";

    /// <summary>The service has a nudge hub but could not mint a client access URL for it just
    /// now (local ADR 0039 §4). A 503, under its own code, so a desktop retries soon — unlike a
    /// success with no URL, which says there is no hub and is asked again only rarely.</summary>
    public const string NudgeUnavailable = "sync.nudge_unavailable";

    /// <summary>A push registration whose FCM token is missing, blank, holds whitespace, or is
    /// longer than any token Firebase issues. Mapped to 400: the phone has to send its token,
    /// not the same body again.</summary>
    public const string PushTokenInvalid = "sync.push_token_invalid";

    /// <summary>The service has a push hub but could not keep the phone's installation just now
    /// (local ADR 0039 §4). A 503 under its own code, so the phone registers again later —
    /// unlike a success with <c>registered: false</c>, which says there is no hub.</summary>
    public const string PushUnavailable = "sync.push_unavailable";

    /// <summary>The service has no transcription endpoint configured (local ADR 0045 §6).
    /// Mapped to 503: the phone falls back to on-device dictation for the rest of the app run
    /// rather than asking again.</summary>
    public const string TranscriptionUnavailable = "sync.transcription_unavailable";

    /// <summary>Foundry failed, answered non-success after its one retry, or ran past the
    /// service's budget. Mapped to 502 with a fixed detail — Foundry's own message may quote
    /// the input, so it never reaches the answer. The phone shows a failed turn and does not
    /// fall back: the person can simply try again.</summary>
    public const string TranscriptionFailed = "sync.transcription_failed";

    /// <summary>A recording over the transcription cap, whether its <c>Content-Length</c> said
    /// so up front or the body ran past it. Mapped to 413.</summary>
    public const string TranscriptionTooLarge = "sync.transcription_too_large";

    /// <summary>A recording whose <c>Content-Type</c> is missing or not on the audio
    /// allowlist. Mapped to 415, naming what was sent.</summary>
    public const string TranscriptionTypeNotAllowed = "sync.transcription_type_not_allowed";

    /// <summary>A transcription request that is not one — a language hint other than those in
    /// <see cref="SyncTranscriptionLimits.Languages"/>. Mapped to 400, naming the value.</summary>
    public const string TranscriptionInvalid = "sync.transcription_invalid";

    /// <summary>More task changes in one push than the service will take. The
    /// client batches well below the cap, so reaching it is either a client that
    /// stopped batching or a caller that is not one of ours.</summary>
    public const string PushBatchTooLarge = "sync.push_batch_too_large";

    /// <summary>More session records in one push than the service will take.
    /// Its own code rather than sharing <see cref="PushBatchTooLarge"/>: the two
    /// caps are different numbers over different containers, and a device told
    /// only "too large" would not know which of its two pushes to make
    /// smaller.</summary>
    public const string SessionBatchTooLarge = "sync.session_batch_too_large";

    /// <summary>A session record the service will not store — an empty session
    /// id or agent kind, or a free-text field longer than the whitelist allows.
    /// Refused at the edge and for the whole batch, so an oversized record is a
    /// 400 naming the field rather than a store failure nobody can act
    /// on.</summary>
    public const string SessionInvalid = "sync.session_invalid";

    /// <summary>One session record is larger than the store will take. Its own
    /// code rather than <see cref="TaskTooLarge"/>, which names a task, and
    /// mapped to 413 for the same reason that one is: it is the one replica
    /// failure a retry cannot help with, so the batch carrying it would fail on
    /// every run for ever and it has to be visible as the caller's to fix.
    /// <para>
    /// Reaching it means the edge bounds in <c>SyncRequestLimits</c> and the
    /// store's own ceiling have drifted apart, because every field of a record is
    /// bounded well below two megabytes before it gets here. That is worth
    /// answering precisely rather than folding into "the replica is
    /// unavailable", which would tell the caller to come back and try the same
    /// record again.
    /// </para></summary>
    public const string SessionTooLarge = "sync.session_too_large";

    /// <summary>More annotation changes in one push than the service will take.
    /// Its own code for the reason <see cref="SessionBatchTooLarge"/> has one: a
    /// device told only "too large" would not know which of its pushes to make
    /// smaller.</summary>
    public const string AnnotationBatchTooLarge = "sync.annotation_batch_too_large";

    /// <summary>An annotation the service will not store — no repository alias
    /// or chapter path, a negative block index, or a field longer than the
    /// bounds allow. Refused at the edge and for the whole batch, so the
    /// device's watermark never moves past a remark nobody stored.</summary>
    public const string AnnotationInvalid = "sync.annotation_invalid";

    /// <summary>One annotation is larger than the store will take. Mapped to
    /// 413 for the reason <see cref="TaskTooLarge"/> is: a retry cannot help,
    /// so it has to be visible as the caller's to fix.</summary>
    public const string AnnotationTooLarge = "sync.annotation_too_large";

    /// <summary>More devbook subject changes in one push than the service will
    /// take. Its own code for the reason <see cref="AnnotationBatchTooLarge"/> has
    /// one.</summary>
    public const string DevbookSubjectBatchTooLarge = "sync.devbook_subject_batch_too_large";

    /// <summary>A devbook subject change the service will not store — no
    /// repository alias, a kind or state <c>devbook.decision@1</c> does not have,
    /// a decision on anything but a proposal, or a field past its bound. Refused
    /// at the edge and for the whole batch, so the device's watermark never moves
    /// past a state nobody stored.</summary>
    public const string DevbookSubjectInvalid = "sync.devbook_subject_invalid";

    /// <summary>One devbook subject document is larger than the store will take.
    /// Mapped to 413 for the reason <see cref="TaskTooLarge"/> is.</summary>
    public const string DevbookSubjectTooLarge = "sync.devbook_subject_too_large";

    /// <summary>More factory configuration changes in one push than the service will take.
    /// Its own code for the reason <see cref="AnnotationBatchTooLarge"/> has one.</summary>
    public const string FactoryConfigurationBatchTooLarge = "sync.factory_configuration_batch_too_large";

    /// <summary>A factory configuration change the service will not store — by
    /// <c>FactoryConfigurationRecordLimits.WhyRefused</c>. Refused at the edge and for the
    /// whole batch, so the device's watermark never moves past a record nobody stored.</summary>
    public const string FactoryConfigurationInvalid = "sync.factory_configuration_invalid";

    /// <summary>One factory configuration document is larger than the store will take.
    /// Mapped to 413 for the reason <see cref="TaskTooLarge"/> is.</summary>
    public const string FactoryConfigurationTooLarge = "sync.factory_configuration_too_large";

    /// <summary>More knowledge event changes in one push than the service will take.</summary>
    public const string KnowledgeEventBatchTooLarge = "sync.knowledge_event_batch_too_large";

    /// <summary>A knowledge event change the service will not store — no id, a kind the feed
    /// does not carry, a document that is not a JSON object or is past its bound. Refused at
    /// the edge and for the whole batch, so the device's watermark never moves past an event
    /// nobody stored.</summary>
    public const string KnowledgeEventInvalid = "sync.knowledge_event_invalid";

    /// <summary>One knowledge event document is larger than the store will take. Mapped to
    /// 413 for the reason <see cref="TaskTooLarge"/> is.</summary>
    public const string KnowledgeEventTooLarge = "sync.knowledge_event_too_large";

    /// <summary>More notifications in one push than the service will take.</summary>
    public const string NotificationBatchTooLarge = "sync.notification_batch_too_large";

    /// <summary>A notification or a reply the service will not store — a missing id, an
    /// unknown state, a document that is not a JSON object or is past its bound. Refused at
    /// the edge, a notification push for the whole batch.</summary>
    public const string NotificationInvalid = "sync.notification_invalid";

    /// <summary>A push names a notification held under another owner instance. A
    /// notification has one writer, its owner instance (local ADR 0039 §1), so it is not
    /// written; the push answers its id in <c>NotOwned</c> and this code is the reason the
    /// trace carries.</summary>
    public const string NotificationNotOwner = "sync.notification_not_owner";

    /// <summary>A push names a notification whose attachment list names an image the owner
    /// has not stored, or stored with another size or digest (local ADR 0039 §7). It is not
    /// written; the push answers its id in <c>AttachmentsMissing</c> and this code is the
    /// reason the trace carries.</summary>
    public const string NotificationAttachmentMissing = "sync.notification_attachment_missing";

    /// <summary>A reply names a notification this owner's replica does not hold — one
    /// under another account, or one its owner has not pushed — or an owner instance the
    /// notification does not name. Mapped to 404, so a guessed id confirms nothing.</summary>
    public const string NotificationNotFound = "sync.notification_not_found";

    /// <summary>A reply id the caller may not delete: there is none, or it is addressed to
    /// another owner instance. Mapped to 404.</summary>
    public const string NotificationReplyNotFound = "sync.notification_reply_not_found";

    /// <summary>The <c>since</c> cursor is not one this service minted — wrong
    /// prefix, not base64, or a signature that does not verify. Mapped to 400:
    /// the caller sent something that is not a cursor, and the fix is to drop it
    /// and pull from the beginning.</summary>
    public const string SyncCursorMalformed = "sync.cursor_malformed";

    /// <summary>The cursor verifies, and it names somebody else's owner. Mapped
    /// to 403 rather than 404 on purpose: this is not a caller who mistyped an
    /// id, it is a correctly-signed cursor for another person's feed being
    /// replayed, and the one thing that must not happen is for it to pass
    /// quietly (.devbook/arc42/adr/0005 §Consequences).</summary>
    public const string SyncCursorNotYours = "sync.cursor_not_yours";

    /// <summary>The cursor was ours and the store will no longer resume from it.
    /// Raised by the replica adapter rather than by the codec — only the store
    /// knows how far back its feed still reaches. Mapped to 400: the client has
    /// to start over from the beginning.</summary>
    public const string SyncCursorExpired = "sync.cursor_expired";

    /// <summary>One task is larger than the store will take — Cosmos caps a
    /// document at two megabytes. Mapped to 413, and it is the one replica
    /// failure a retry cannot help with: the batch carrying that document would
    /// fail on every run for ever, so it has to be visible as the caller's to
    /// fix.</summary>
    public const string TaskTooLarge = "sync.task_too_large";

    /// <summary>The store throttled the request and it outlived the SDK's own
    /// retries. Mapped to 429: come back, and more slowly. Distinct from
    /// <see cref="ReplicaUnavailable"/> because the store is up and answering —
    /// it is this caller's rate that is the problem.</summary>
    public const string ReplicaBusy = "sync.replica_busy";

    /// <summary>The replica is not reachable yet. Mapped to 503, because the
    /// caller should come back rather than change anything: locally this is the
    /// Cosmos emulator still starting, and nothing in the app model waits on
    /// it.</summary>
    public const string ReplicaUnavailable = "sync.replica_unavailable";

    /// <summary>The sync service reports a newer version than this app, so the
    /// app sends nothing and asks the person to update. The service never answers
    /// it: the client's own compatibility check does, as a 426, before a request
    /// leaves the device, so every screen that reads a sync failure reads this one
    /// the same way.</summary>
    public const string ClientOutdated = "sync.client_outdated";

    /// <summary>A first device asked to register without the one-time enrolment
    /// code and the PKCE verifier its owner sign-in hands back (local ADR 0058 §1).
    /// Nobody creates an owner without signing in.</summary>
    public const string EnrolmentCodeRequired = "enrolment.code_required";

    /// <summary>No live enrolment code hashes to what was sent: never issued, or
    /// already reaped. The service cannot tell the two apart.</summary>
    public const string EnrolmentCodeNotFound = "enrolment.code_not_found";

    /// <summary>The enrolment code existed and its minutes are up.</summary>
    public const string EnrolmentCodeExpired = "enrolment.code_expired";

    /// <summary>The enrolment code has already registered a device. It is single-use.</summary>
    public const string EnrolmentCodeUsed = "enrolment.code_used";

    /// <summary>The PKCE verifier does not hash to the challenge the enrolment
    /// started with: the code reached somebody who did not start the sign-in.</summary>
    public const string EnrolmentVerifierMismatch = "enrolment.verifier_mismatch";

    /// <summary>An enrolment start whose redirect is not an <c>http</c> loopback
    /// address with a port (RFC 8252 §7.3), whose challenge is not an S256
    /// challenge, or which carries no state.</summary>
    public const string EnrolmentRequestInvalid = "enrolment.request_invalid";

    /// <summary>A GitHub callback whose state names no sign-in this service started,
    /// or one that already came back or ran out of time. There is no loopback to
    /// send the answer to, so it is answered in place.</summary>
    public const string EnrolmentSignInUnknown = "enrolment.sign_in_unknown";

    /// <summary>A signed-in enrolment or recovery on a deployed service that has no
    /// <c>Owner__OwnerId</c> while devices of another owner are on record (local ADR
    /// 0058 §1). Joining the owner derived from the GitHub user would orphan them, so
    /// nothing is added or revoked until the operator pins the existing owner.</summary>
    public const string EnrolmentOwnerUnpinned = "enrolment.owner_unpinned";

    /// <summary>A device of some owner other than the configured one asked about the
    /// remote connector, or no owner is configured at all. Only the owner manages it.</summary>
    public const string ConnectorNotOwner = "connector.not_owner";

    /// <summary>A GitHub callback whose state names no connector sign-in. Not an answer a
    /// client sees: the callback then tries the state as an enrolment sign-in.</summary>
    public const string ConnectorSignInUnknown = "connector.sign_in_unknown";
}
