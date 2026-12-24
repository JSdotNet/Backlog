using Backlog.Modules.Inbox.Domain;
using JSdotNet.Domain.Testing;

namespace Backlog.Modules.Inbox.UnitTests.Rules;

/// <summary>
/// The proving tests for the rules <see cref="InboxAttachment"/> declares (local ADR 0079 §4),
/// from the Inbox Item chapter of <c>.devbook/domain/inbox/domain.invariants.md</c>.
/// </summary>
public sealed class InboxAttachmentRuleProofs
{
    private static readonly string Digest = new('a', 64);

    [ProofFact("inbox.item.unfetchable-file-is-refused")]
    public void A_file_whose_digest_no_fetch_could_check_is_refused()
    {
        var refused = InboxAttachment.Named(Guid.CreateVersion7(), "photo.jpg", "image/jpeg", 10, "not-a-digest");

        Assert.True(refused is Failure { Error: { Code: "inbox.item.unfetchable-file-is-refused" } });
    }

    [ProofFact("inbox.item.nameless-file-is-still-a-file")]
    public void A_file_with_no_name_or_type_takes_its_id_and_the_octet_stream_type()
    {
        var id = Guid.CreateVersion7();

        var file = InboxAttachment.Named(id, "  ", null, 10, Digest).Expect("a file a fetch could honour");

        Assert.Equal(id.ToString("D"), file.Name);
        Assert.Equal("application/octet-stream", file.ContentType);
    }
}
