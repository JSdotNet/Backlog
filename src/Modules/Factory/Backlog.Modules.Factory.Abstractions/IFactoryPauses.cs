namespace Backlog.Modules.Factory.Abstractions;

/// <summary>
/// A repository's pause as the Factory map shows it (local ADR 0081 §7): why it paused, when,
/// and whether the person lifts it.
/// </summary>
/// <param name="Reason">What the person reads.</param>
/// <param name="PausedAt">When it paused.</param>
/// <param name="ResumedByPerson">True for a pause after failures in a row, which only the
/// person's Resume lifts; false for a red target's, which lifts once the target is green.</param>
public sealed record FactoryPause(string Reason, DateTimeOffset PausedAt, bool ResumedByPerson);

/// <summary>
/// The pauses that stop a repository's factory (local ADR 0081 §7), for the Factory map: read
/// one, and resume a repository its runs paused for failures in a row. Resuming changes no
/// level, so it asks no Windows Hello.
/// </summary>
public interface IFactoryPauses
{
    /// <summary>The repository's pause, or null when it runs.</summary>
    FactoryPause? Find(string repositoryAlias);

    /// <summary>
    /// Lifts a pause for failures in a row, records when, and tells the person it resumed: the
    /// failures before it no longer count. Answers false, changing nothing, when the repository
    /// has no such pause — a red target's pause lifts only once the target is green.
    /// </summary>
    Task<bool> ResumeAsync(string repositoryAlias, CancellationToken cancellationToken = default);
}
