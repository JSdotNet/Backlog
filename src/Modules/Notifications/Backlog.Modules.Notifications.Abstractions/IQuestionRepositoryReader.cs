namespace Backlog.Modules.Notifications.Abstractions;

/// <summary>
/// PORT — the repository a waiting question belongs to, named on each question
/// <c>list_needs_you</c> answers and read for a list narrowed to one repository (local ADR 0094
/// §16): a project manager reads its own repository's questions and no other's. The host answers
/// it from what it knows about the question's subject — a Claude session's own question, by the
/// repository that session runs in.
/// </summary>
public interface IQuestionRepositoryReader
{
    /// <summary>The repository <paramref name="question"/> belongs to, as <c>owner/name</c>, or
    /// null when it belongs to none this host can name — which no repository's list then holds.</summary>
    Task<string?> RepositoryOfAsync(NotificationView question, CancellationToken cancellationToken = default);

    /// <summary>The repository the Claude session <paramref name="sessionId"/> runs in, as
    /// <c>owner/name</c>, or null when unknown — what a question Backlog holds for a project
    /// manager first is read by (local ADR 0094 §17). A host that cannot place a session names none.</summary>
    Task<string?> RepositoryOfSessionAsync(string? sessionId, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);
}
