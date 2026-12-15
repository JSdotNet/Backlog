namespace Backlog.Modules.Notifications.Abstractions;

/// <summary>
/// PORT — the repository a waiting question belongs to, for <c>list_needs_you</c> narrowed to
/// one repository (local ADR 0080 §2): a project manager reads its own repository's questions and
/// no other's. The host answers it from what it knows about the question's subject — a Claude
/// session's own question, by the repository that session runs in.
/// </summary>
public interface IQuestionRepositoryReader
{
    /// <summary>The repository <paramref name="question"/> belongs to, as <c>owner/name</c>, or
    /// null when it belongs to none this host can name — which no repository's list then holds.</summary>
    Task<string?> RepositoryOfAsync(NotificationView question, CancellationToken cancellationToken = default);
}
