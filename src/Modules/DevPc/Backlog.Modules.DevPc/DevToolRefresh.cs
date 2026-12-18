using System;
using System.Collections.Generic;
using System.Linq;
using Backlog.Modules.DevPc.Abstractions;

namespace Backlog.Modules.DevPc;

/// <summary>
/// The source-refresh half of a listing: what has to be pulled before a version
/// column means anything, in what order, and what a column may say when the pull
/// did not happen. Its own type so the ordering is checkable without a machine.
/// </summary>
public static class DevToolRefresh
{
    /// <summary>What the local clone is at.</summary>
    private const string LocalHead = "HEAD";

    /// <summary>What the fetch that just ran wrote, rather than a second network
    /// call. Two calls can answer about two different tips, and a row that
    /// compares one of those against the other is reporting the gap between two
    /// reads as a pending update.</summary>
    private const string FetchedHead = "FETCH_HEAD";

    /// <summary>
    /// The machine's winget inventory, in the order it has to be read.
    ///
    /// <para>The source index is updated before either listing, because both of
    /// them answer out of it: a stale index reports a stale Available column for
    /// every package at once, and <c>winget upgrade</c> then omits the package
    /// that really does have one.</para>
    /// </summary>
    public static IReadOnlyList<DevToolCommandSpec> WingetInventory() =>
    [
        DevToolCommands.WingetVersion(),
        DevToolCommands.WingetSourceUpdate(),
        DevToolCommands.WingetList(),
        DevToolCommands.WingetUpgrade()
    ];

    /// <summary>
    /// One repository-backed row's two commits, in the order they have to be read: the fetch
    /// first, then both commits scoped to <paramref name="artifactPath"/> when the entry declares
    /// one, so a commit elsewhere in the repository is no update for the row.
    /// </summary>
    public static IReadOnlyList<DevToolCommandSpec> Repository(string repoPath, string? artifactPath) =>
    [
        DevToolCommands.GitFetch(repoPath),
        InstalledCommit(repoPath, artifactPath),
        AvailableCommit(repoPath, artifactPath)
    ];

    /// <summary>The local half of <see cref="Repository"/>, for the caller that
    /// reads one side at a time.
    ///
    /// <para><paramref name="artifactPath"/> arrives in whichever form the catalog
    /// spelled it and is converted here, so the conversion happens once and both
    /// sides of a comparison are scoped by the same string.</para></summary>
    public static DevToolCommandSpec InstalledCommit(string repoPath, string? artifactPath) =>
        DevToolCommands.GitCommit(repoPath, LocalHead, ArtifactPath(artifactPath, null));

    /// <inheritdoc cref="InstalledCommit" />
    public static DevToolCommandSpec AvailableCommit(string repoPath, string? artifactPath) =>
        DevToolCommands.GitCommit(repoPath, FetchedHead, ArtifactPath(artifactPath, null));

    /// <summary>
    /// What a Claude row's Available column may say: the published version once its marketplace
    /// was pulled, else <see cref="DevToolOutput.Unknown"/>, since an unpulled version is one
    /// Claude cannot install from.
    /// </summary>
    public static string ClaudeAvailable(bool marketplaceRefreshed, string? publishedVersion) =>
        marketplaceRefreshed && !string.IsNullOrWhiteSpace(publishedVersion)
            ? publishedVersion.Trim()
            : DevToolOutput.Unknown;

    /// <summary>What one commit lookup answered, cut to the width the other side
    /// is cut to. A lookup that did not run or printed nothing is unknown rather
    /// than a sha somebody could compare.</summary>
    public static string RepositoryCommit(bool succeeded, string output) =>
        succeeded && FirstField(output) is { Length: > 0 } sha
            ? DevToolOutput.ShortCommit(sha)
            : DevToolOutput.Unknown;

    /// <summary>
    /// The subtree of the mirror a repository-backed row is versioned by — the folder its
    /// <c>extensionsPath</c> or <c>skillsPath</c> copies out of — or <see langword="null"/> when the
    /// entry declares none. Forward slashes, as a backslash is an escape in a git pathspec.
    /// </summary>
    public static string? ArtifactPath(string? extensionsPath, string? skillsPath)
    {
        var declared = string.IsNullOrWhiteSpace(extensionsPath) ? skillsPath : extensionsPath;

        return string.IsNullOrWhiteSpace(declared) ? null : declared.Trim().Replace('\\', '/');
    }

    /// <summary>
    /// What the row has to say about what it inspected.
    ///
    /// <para>A repository-backed row reports the local mirror, not the files
    /// copied out of it into <c>~/.copilot</c>: nothing here reads that
    /// destination, and two commits from a clone are not a claim about an install.
    /// Rather than let the version columns imply one, the row says which of the
    /// two it is reporting.</para>
    /// </summary>
    public static string MirrorNote(string? artifactPath) =>
        ArtifactPath(artifactPath, null) is { } path
            ? $"Versioned by the local source mirror at {path}, not by the copied artifacts."
            : "Versioned by the local source mirror, not by the copied artifacts.";

    /// <summary>The first whitespace-separated field of a command's output.
    /// <c>log -1 --format=%H</c> answers a bare sha and <c>ls-remote</c> answers
    /// a sha followed by a tab and a ref name, so one reader covers both.</summary>
    private static string FirstField(string output) =>
        output.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries) is [var first, ..] ? first : string.Empty;
}
