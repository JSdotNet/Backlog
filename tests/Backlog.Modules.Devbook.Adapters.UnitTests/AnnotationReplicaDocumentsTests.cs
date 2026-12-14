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
        Branch: "claude/annotation-port",
        Quote: "the index says where to look");

    [Fact]
    public void The_wire_shape_round_trips_the_stored_record()
    {
        Assert.Equal(Remark, AnnotationReplicaDocuments.ToAnnotation(AnnotationReplicaDocuments.ToChange(Remark)));
    }

    [Fact]
    public void The_passage_selected_travels_with_a_live_remark()
    {
        Assert.Equal("the index says where to look", AnnotationReplicaDocuments.ToChange(Remark).Annotation.Quote);
    }

    [Fact]
    public void A_tombstone_travels_without_its_body_or_its_quote()
    {
        var deleted = Remark with { DeletedAt = Noon.AddMinutes(5) };

        var change = AnnotationReplicaDocuments.ToChange(deleted);

        Assert.Equal(string.Empty, change.Annotation.Body);
        Assert.Null(change.Annotation.Quote);
        Assert.Equal(deleted with { Body = string.Empty, Quote = null }, AnnotationReplicaDocuments.ToAnnotation(change));
    }

    [Fact]
    public void A_payload_without_a_quote_reads_as_no_quote()
    {
        var change = AnnotationReplicaDocuments.ToChange(Remark);
        var older = change with { Annotation = change.Annotation with { Quote = null } };

        Assert.Null(AnnotationReplicaDocuments.ToAnnotation(older).Quote);
    }

    [Fact]
    public void A_blank_quote_on_the_wire_reads_as_no_quote()
    {
        var change = AnnotationReplicaDocuments.ToChange(Remark);
        var blank = change with { Annotation = change.Annotation with { Quote = "  " } };

        Assert.Null(AnnotationReplicaDocuments.ToAnnotation(blank).Quote);
    }
}
