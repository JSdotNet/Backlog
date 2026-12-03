using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.Sync;

namespace Backlog.Modules.Devbook.Adapters.UnitTests;

/// <summary>
/// The annotation exchange's wire shape against the annotation store's record: what leaves
/// this machine has to come back in as it went out, and a tombstone leaves its body behind.
/// </summary>
public class AnnotationReplicaDocumentsTests
{
    private static readonly DateTimeOffset Noon = new(2026, 10, 30, 12, 0, 0, TimeSpan.Zero);

    private static readonly DevbookAnnotation Remark = new(
        Guid.Parse("0193a000-0000-7000-8000-000000000001"),
        "JSdotNet/Backlog",
        ".devbook/arc42/adr/0074-sync-participants.md",
        3,
        "Which device wins here?",
        "DEV-TOWER",
        Noon,
        Noon.AddMinutes(2),
        Resolved: true,
        BlockHash: "sha256:0123abcd",
        Kind: DevbookAnnotationKind.Question,
        Branch: "claude/annotation-port");

    [Fact]
    public void The_wire_shape_round_trips_the_stored_record()
    {
        Assert.Equal(Remark, AnnotationReplicaDocuments.ToAnnotation(AnnotationReplicaDocuments.ToChange(Remark)));
    }

    [Fact]
    public void A_tombstone_travels_without_its_body()
    {
        var deleted = Remark with { DeletedAt = Noon.AddMinutes(5) };

        var change = AnnotationReplicaDocuments.ToChange(deleted);

        Assert.Equal(string.Empty, change.Annotation.Body);
        Assert.Equal(deleted with { Body = string.Empty }, AnnotationReplicaDocuments.ToAnnotation(change));
    }
}
