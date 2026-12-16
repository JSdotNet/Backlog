using System.Security.Cryptography;
using Backlog.Modules.Sync.Abstractions;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;
using Backlog.Modules.Sync.Adapters;
using Backlog.Modules.Sync.DomainModels;
using Backlog.Modules.Sync.Features.AcknowledgeInboxItem;
using Backlog.Modules.Sync.Features.CaptureInboxItem;
using Backlog.Modules.Sync.Features.EditCapture;
using Backlog.Modules.Sync.Features.StoreAttachment;
using Backlog.Modules.Sync.Services;
using JSdotNet.Domain.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Sync.UnitTests.Rules;

/// <summary>
/// One proving test per Capture rule (local ADR 0079 §4). Each <c>[ProofFact]</c> runs twice:
/// as written, and with its rule knocked out, where it has to fail on an assertion for the rule
/// to read PROVEN. The id is the invariant chapter's <c>rule:</c> in
/// <c>.devbook/domain/capture/domain.invariants.md</c>.
/// </summary>
public sealed class CaptureRuleProofs
{
    private static readonly OwnerScope Phone = new(OwnerId.New(), DeviceId.New());

    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));
    private readonly InMemoryAttachmentStore _store = new();
    private readonly InMemoryTaskReplica _replica = new();

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    [ProofFact("capture.capture.attachments-named-are-stored")]
    public async Task A_capture_naming_a_file_stored_with_another_digest_is_refused_and_writes_nothing()
    {
        var file = await Uploaded(Bytes(10));
        var claimed = file with { Sha256 = Sha256(Bytes(10, seed: 2)) };
        var id = Guid.CreateVersion7();

        var result = await Capture(new CaptureInboxItemCommand(Phone, "Keynote", "phone", Id: id, Attachments: [claimed]));

        Assert.Equal(CaptureInboxItemCommandHandler.AttachmentsNamedAreStored.Id, Assert.IsType<Failure>(result.Value).Error.Code);
        Assert.Null(await _replica.Find(Phone.OwnerId, id, Cancellation));
    }

    [ProofFact("capture.capture.metadata-travels-bytes-do-not")]
    public async Task A_capture_naming_an_uploaded_file_carries_its_metadata_on_its_document()
    {
        var file = await Uploaded(Bytes(32));

        var captured = Assert.IsType<Ok<CaptureOutcome>>(
            (await Capture(new CaptureInboxItemCommand(Phone, "Keynote", "phone", Attachments: [file]))).Value).Value;

        var document = (await _replica.Find(Phone.OwnerId, captured.Item.Id, Cancellation))!.Change;
        Assert.NotNull(document.Task.Attachments);
        Assert.Equal([file], document.Task.Attachments);
    }

    [ProofFact("capture.capture.stored-bytes-match-their-digest")]
    public async Task Bytes_that_hash_to_another_digest_are_refused_and_nothing_is_stored()
    {
        var id = Guid.CreateVersion7();
        var bytes = Bytes(10);

        var result = await new StoreAttachmentCommandHandler(_store).Handle(
            new StoreAttachmentCommand(Phone, id, "image/png", Sha256(Bytes(10, seed: 2)), new MemoryStream(bytes), 1_000),
            Cancellation);

        Assert.Equal(StoreAttachmentCommandHandler.StoredBytesMatchTheirDigest.Id, Assert.IsType<Failure>(result.Value).Error.Code);
        Assert.Null(await _store.Find(Phone.OwnerId, id, Cancellation));
    }

    [ProofFact("capture.capture.acknowledging-releases-held-attachments")]
    public async Task Acknowledging_a_capture_deletes_the_files_it_named()
    {
        var file = await Uploaded(Bytes(32));
        var captured = Assert.IsType<Ok<CaptureOutcome>>(
            (await Capture(new CaptureInboxItemCommand(Phone, "Keynote", "phone", Attachments: [file]))).Value).Value;

        var result = await Acknowledge(captured.Item.Id);

        Assert.IsType<Ok>(result.Value);
        Assert.Null(await _store.Find(Phone.OwnerId, file.Id, Cancellation));
    }

    [ProofFact("capture.capture.edit-changes-only-a-waiting-capture")]
    public async Task An_edit_of_an_acknowledged_capture_is_not_found_and_writes_nothing()
    {
        var id = await AcknowledgedCapture("Call the dentist");
        var before = await _replica.Find(Phone.OwnerId, id, Cancellation);

        var result = await new EditCaptureCommandHandler(_replica, _clock)
            .Handle(new EditCaptureCommand(Phone, id, "Reworded", null), Cancellation);

        Assert.Equal(EditCaptureCommandHandler.EditChangesOnlyAWaitingCapture.Id, Assert.IsType<Failure>(result.Value).Error.Code);
        Assert.Equal(before, await _replica.Find(Phone.OwnerId, id, Cancellation));
    }

    [ProofFact("capture.capture.tombstone-is-final")]
    public async Task A_live_capture_stamped_after_its_tombstone_does_not_bring_it_back()
    {
        var id = await AcknowledgedCapture("Call the dentist");
        var tombstone = (await _replica.Find(Phone.OwnerId, id, Cancellation))!.Change;
        var phoneEdit = tombstone with { UpdatedAt = tombstone.UpdatedAt.AddHours(1), DeletedAt = null };

        var accepted = await _replica.Upsert(Phone, [phoneEdit], Cancellation);

        Assert.Equal(0, accepted);
        Assert.NotNull((await _replica.Find(Phone.OwnerId, id, Cancellation))!.Change.DeletedAt);
    }

    private async Task<Guid> AcknowledgedCapture(string title)
    {
        var captured = Assert.IsType<Ok<CaptureOutcome>>(
            (await Capture(new CaptureInboxItemCommand(Phone, title, "phone"))).Value).Value;
        Assert.IsType<Ok>((await Acknowledge(captured.Item.Id)).Value);
        _clock.Advance(TimeSpan.FromMinutes(1));
        return captured.Item.Id;
    }

    private async Task<AttachmentMetadata> Uploaded(byte[] bytes)
    {
        var id = Guid.CreateVersion7();
        Assert.IsType<Ok<StoreAttachmentOutcome>>((await new StoreAttachmentCommandHandler(_store).Handle(
            new StoreAttachmentCommand(Phone, id, "image/png", Sha256(bytes), new MemoryStream(bytes), 1_000),
            Cancellation)).Value);
        return new AttachmentMetadata(id, "slide.png", "image/png", bytes.Length, Sha256(bytes));
    }

    private Task<Result<CaptureOutcome>> Capture(CaptureInboxItemCommand command) =>
        new CaptureInboxItemCommandHandler(_replica, _store, _clock).Handle(command, Cancellation);

    private Task<Result> Acknowledge(Guid id) =>
        new AcknowledgeInboxItemCommandHandler(
                _replica,
                new CaptureAttachmentRelease(_store, NullLogger<CaptureAttachmentRelease>.Instance),
                _clock)
            .Handle(new AcknowledgeInboxItemCommand(Phone, id), Cancellation);

    private static byte[] Bytes(int length, int seed = 1)
    {
        var bytes = new byte[length];
        new Random(seed).NextBytes(bytes);
        return bytes;
    }

    private static string Sha256(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
