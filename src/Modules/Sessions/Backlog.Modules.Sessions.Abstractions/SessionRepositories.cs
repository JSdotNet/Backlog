namespace Backlog.Modules.Sessions.Abstractions;

/// <summary>
/// PORT — which registered repository a working folder lies inside, on this machine; the
/// answer is held on <see cref="AgentSession.ResolvedRepository"/>. Answer-only, so a session
/// reader cannot register a repository by accident. A head with no repository list leaves it
/// unregistered, and nothing is resolved.
/// </summary>
/// <remarks>Term: .devbook/domain/sessions/domain.session-log.md#working-location</remarks>
public interface ISessionRepositoryResolver
{
    /// <summary>
    /// The <c>owner/name</c> of the registered repository whose clone contains
    /// <paramref name="workingFolder"/>, or null when none does. Null is an
    /// ordinary answer: a session outside every registered clone, a repository
    /// registered without a clone directory, and a folder this machine cannot
    /// place are all the same absence.
    /// </summary>
    string? RepositoryOf(string workingFolder);
}

/// <summary>
/// PORT — the clones registered on this machine, listed: the folders an agent may name a
/// file in, for the images a notification carries (local ADR 0039 §8). Answer-only, like
/// <see cref="ISessionRepositoryResolver"/>.
/// </summary>
public interface IRegisteredClones
{
    /// <summary>Every registered repository with a clone folder on this machine, as it stands
    /// now; empty when there is none.</summary>
    IReadOnlyList<RegisteredClone> List();
}

/// <summary>One registered clone, as the resolver needs it: the repository it
/// is a clone of, and where on this disk it sits.</summary>
/// <param name="Repository">The <c>owner/name</c> the clone was registered against.</param>
/// <param name="CloneDirectory">The clone's root folder on this machine.</param>
public sealed record RegisteredClone(string Repository, string CloneDirectory);

/// <summary>
/// Placing a working folder inside a registered clone. A pure function over the
/// clones it is given — no I/O, no settings store — so the containment rule can be
/// pinned by a test without a Repositories screen behind it, and so an adapter over
/// any registry is a projection into <see cref="RegisteredClone"/> and nothing more.
/// </summary>
public static class RegisteredClones
{
    /// <summary>
    /// The repository whose clone contains <paramref name="workingFolder"/>, or null.
    /// Containment is by path segment, not prefix, and the clone root counts as inside; the
    /// deepest clone wins, so a nested clone is not swallowed by the outer one. Compared the
    /// way the file system compares, with separators normalised and a trailing one stripped.
    /// </summary>
    public static string? RepositoryContaining(string? workingFolder, IEnumerable<RegisteredClone> clones)
    {
        ArgumentNullException.ThrowIfNull(clones);

        var folder = Normalize(workingFolder);
        if (folder is null) return null;

        RegisteredClone? best = null;
        var bestLength = -1;

        foreach (var clone in clones)
        {
            var root = Normalize(clone.CloneDirectory);
            if (root is null || string.IsNullOrWhiteSpace(clone.Repository)) continue;

            if (Contains(root, folder) && root.Length > bestLength)
            {
                best = clone;
                bestLength = root.Length;
            }
        }

        return best?.Repository;
    }

    private static StringComparison Comparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static bool Contains(string root, string folder) =>
        folder.Length == root.Length
            ? string.Equals(folder, root, Comparison)
            : folder.Length > root.Length
                && folder.StartsWith(root, Comparison)
                && folder[root.Length] == '/';

    /// <summary>Forward slashes throughout and no trailing one, or null for a
    /// blank. Not <c>Path.GetFullPath</c>: that would resolve a path from another
    /// machine against this one's current directory, and a relative folder is not
    /// something either agent writes.</summary>
    private static string? Normalize(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return null;

        var normalized = path.Trim().Replace('\\', '/');
        while (normalized.Length > 1 && normalized.EndsWith('/'))
        {
            normalized = normalized[..^1];
        }

        return normalized;
    }
}
