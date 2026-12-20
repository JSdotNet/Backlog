namespace Backlog.Infrastructure.GitHub;

/// <summary>The two GitHub settings documents a person's devices share (local ADR
/// 0088 §6 and §7): the repository registry, and the account identities. Two rather than one,
/// so an account added on one PC and a binding changed on another both survive.</summary>
internal enum GitHubSharedDocument
{
    Registry,
    Accounts,
}

/// <summary>
/// One shared settings document as a device holds it: its whole text and the stamp
/// its last change was given. The store reads and weighs copies in this shape; the
/// caller that carries them between devices maps it to its own wire shape and never
/// looks inside <see cref="Content"/>.
/// </summary>
internal sealed record GitHubSharedCopy(string Content, DateTimeOffset UpdatedAt);
