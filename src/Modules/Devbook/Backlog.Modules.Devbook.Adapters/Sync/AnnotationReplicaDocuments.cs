using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Abstractions.Rules;
using Backlog.Modules.Sync.Abstractions.DataTransferObjects;

namespace Backlog.Modules.Devbook.Adapters.Sync;

/// <summary>
/// Where the annotation exchange's wire shape and the store's record meet, in both directions,
/// so "what leaves this machine" and "what is written into it" have one place to be read
/// (local ADR 0074 §2).
/// </summary>
public static class AnnotationReplicaDocuments
{
    /// <summary>The wire shape of one stored annotation, tombstone or live.
    /// A tombstone travels without its body or its quote: a deletion says nothing
    /// about what the remark said or was about, and a body edited past the
    /// service's bound before the delete would otherwise keep the deletion off
    /// every other device.</summary>
    public static AnnotationChange ToChange(DevbookAnnotation annotation)
    {
        ArgumentNullException.ThrowIfNull(annotation);

        var live = DevbookAnnotationRules.DeletionCarriesNoBody.Check(annotation);

        return new AnnotationChange(
            annotation.Id,
            annotation.UpdatedAt,
            annotation.DeletedAt,
            new AnnotationPayload(
                annotation.RepositoryAlias,
                annotation.ChapterPath,
                annotation.BlockIndex,
                live ? annotation.Body : string.Empty,
                annotation.Author,
                annotation.CreatedAt,
                annotation.Resolved,
                annotation.BlockHash,
                DevbookAnnotationKinds.Name(annotation.Kind),
                annotation.Branch,
                live ? annotation.Quote : null));
    }

    /// <summary>The stored record for one arriving change. A payload without a
    /// kind or a branch — an older build's, or one a service deployed before
    /// them stripped — is a comment on the default branch, and one without a
    /// quote, or with a blank one, has none.</summary>
    public static DevbookAnnotation ToAnnotation(AnnotationChange change)
    {
        ArgumentNullException.ThrowIfNull(change);

        var payload = change.Annotation;

        return new DevbookAnnotation(
            change.Id,
            payload.RepositoryAlias,
            payload.ChapterPath,
            payload.BlockIndex,
            payload.Body,
            payload.Author,
            payload.CreatedAt,
            change.UpdatedAt,
            payload.Resolved,
            change.DeletedAt,
            payload.BlockHash,
            DevbookAnnotationKinds.Parse(payload.Kind),
            DevbookAnnotation.BranchKey(payload.Branch),
            string.IsNullOrWhiteSpace(payload.Quote) ? null : payload.Quote);
    }
}
