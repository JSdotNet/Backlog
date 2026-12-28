using System.Runtime.ExceptionServices;

using Backlog.Modules.Devbook.Contracts;
using Backlog.SharedKernel.Devbook;

namespace Backlog.Modules.Devbook.FileSystem.Instructions;

/// <summary>
/// Reads a repository's instruction documents off the disk: the files each agent
/// loads, found where each agent looks for them. It knows a repository by what the
/// reading needs — an alias for the folder port, a clone directory, the folder settings.
/// </summary>
/// <remarks>Term: .devbook/domain/devbook/domain.md#instruction-set</remarks>
public sealed class InstructionSourceDiscovery
{
    /// <summary>
    /// The instruction files that sit at the repository root rather than inside one
    /// of the instruction folders.
    ///
    /// <para>Public because the Devbook menu builds its roots out of folders and
    /// so has no node to hang these off. It listed only <c>.github</c>, <c>.claude</c>
    /// and <c>.agents</c>, which left <c>CLAUDE.md</c> discovered, listed in the
    /// comparison, and impossible to open. Shared rather than copied, so the menu
    /// cannot drift from what discovery actually reads.</para>
    /// </summary>
    public static IReadOnlyList<string> RootFileNames { get; } = DevbookInstructionSources.RootFileNames;

    /// <summary>
    /// What a branch has to carry on disk before this area can be discovered:
    /// the three agent folders whole, the root files, and every
    /// <c>AGENTS.md</c> wherever it sits. Spelled in the folder port's selection
    /// language and handed to <see cref="IDevbookFolderSource.PrepareContentAsync"/>
    /// by the panel, because the instructions area is the one whose folder is the
    /// repository root — and "fetch the whole area" would be the whole repository,
    /// which is exactly the download branch loading exists to avoid.
    /// </summary>
    public static IReadOnlyList<string> BranchPaths { get; } =
    [
        ".github/",
        ".claude/",
        ".agent/",
        ".agents/",
        .. RootFileNames,
        "**/AGENTS.md"
    ];

    /// <summary>
    /// Reads one repository's instruction documents. <paramref name="folders"/> is how a
    /// repository read from a branch finds its root — instructions' folder is the repository
    /// root — so branch loading goes through the folder port; omitted, the clone is read.
    /// </summary>
    /// <remarks>A file that cannot be read is left out and named in
    /// <see cref="InstructionSourceListing.UnreadablePaths"/>; when none can be, the first
    /// failure is thrown, so a repository full of locked files never reads as an empty one.</remarks>
    public InstructionSourceListing Read(InstructionRepository repository, IDevbookFolderSource? folders = null)
    {
        ArgumentNullException.ThrowIfNull(repository);

        var instructions = DevbookFolderSetting.Normalize(repository.DevbookFolders)
            .FirstOrDefault(folder => string.Equals(folder.Key, "instructions", StringComparison.OrdinalIgnoreCase));
        if (instructions is { Enabled: false })
        {
            return new InstructionSourceListing(
                null,
                [],
                "Instructions are turned off for this repository.");
        }

        var location = folders?.Resolve("instructions", repository.Alias);
        var fromBranch = location?.Source is DevbookSourceKind.Branch;
        // A branch snapshot is never edited, and neither is an archived repository's
        // clone (local ADR 0102 §2): the same answer the port gives every other area.
        var canEdit = !fromBranch && location is not { RepositoryArchived: true };

        if (fromBranch && location is not { Available: true })
        {
            return new InstructionSourceListing(
                location?.RootPath,
                [],
                location?.Message ?? "This repository's branch is being fetched.",
                CanEdit: false);
        }

        var configuredRoot = fromBranch ? location!.FullPath : repository.CloneDirectory;

        if (string.IsNullOrWhiteSpace(configuredRoot))
        {
            return new InstructionSourceListing(
                null,
                [],
                "Set a local clone directory in Settings before instructions can be read.");
        }

        var root = Path.GetFullPath(configuredRoot);
        if (!Directory.Exists(root))
        {
            return new InstructionSourceListing(
                root,
                [],
                fromBranch
                    ? "The fetched copy of this branch is no longer on disk."
                    : "The configured local clone directory was not found.",
                CanEdit: canEdit);
        }

        var documents = new List<InstructionDocument>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var unreadable = new List<(string RelativePath, Exception Failure)>();

        AddDocument(root, ".github/copilot-instructions.md", "GitHub Copilot", "Repository-wide instructions", documents, seen, unreadable);
        AddDocuments(root, ".github/instructions", "*.instructions.md", "GitHub Copilot", "Path-specific instructions", documents, seen, unreadable);
        AddDocuments(root, ".github/skills", "SKILL.md", "GitHub Copilot", "Agent skills", documents, seen, unreadable);
        AddDocument(root, "CLAUDE.md", "Claude Code", "Project instructions", documents, seen, unreadable);
        AddDocument(root, ".claude/CLAUDE.md", "Claude Code", "Project instructions", documents, seen, unreadable);
        AddDocuments(root, ".claude/rules", "*.md", "Claude Code", "Path-specific rules", documents, seen, unreadable);
        // Skills before the folder walk, so they are labelled as skills rather
        // than as whatever else lives under .claude.
        AddDocuments(root, ".claude/skills", "SKILL.md", "Claude Code", "Agent skills", documents, seen, unreadable);
        AddDocuments(root, ".claude", "*.md", "Claude Code", "Claude workspace files", documents, seen, unreadable);
        AddDocuments(root, ".agents/skills", "SKILL.md", "Shared agent convention", "Agent skills", documents, seen, unreadable);
        // Nested project files, read when Claude Code works under their folder.
        // The root one is already in the set, so this only ever adds the rest.
        AddDocuments(root, string.Empty, "CLAUDE.md", "Claude Code", "Directory-scoped project instructions", documents, seen, unreadable);
        AddAgentsDocuments(root, documents, seen, unreadable);

        if (documents.Count == 0 && unreadable.Count > 0) ExceptionDispatchInfo.Throw(unreadable[0].Failure);

        documents.Sort(CompareInListOrder);

        return new InstructionSourceListing(
            root,
            documents,
            documents.Count switch
            {
                0 when fromBranch => "No recognized instruction documents were found on this branch.",
                0 => "No recognized instruction documents were found in this clone.",
                _ => null
            },
            CanEdit: canEdit,
            UnreadablePaths: [.. unreadable.Select(file => file.RelativePath)]);
    }

    /// <summary>The order a listing is in: by agent, then by path.</summary>
    public static int CompareInListOrder(InstructionDocument left, InstructionDocument right)
    {
        ArgumentNullException.ThrowIfNull(left);
        ArgumentNullException.ThrowIfNull(right);

        var agent = AgentOrder(left.Agent).CompareTo(AgentOrder(right.Agent));
        return agent != 0
            ? agent
            : string.Compare(left.RelativePath, right.RelativePath, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// One file under <paramref name="root"/> that discovery did not list, read
    /// because somebody picked it in the Devbook menu: the instructions panel shows
    /// it rather than nothing. Only from <c>.github</c>, <c>.claude</c>, <c>.agent</c> and
    /// <c>.agents</c> (a menu's <c>.agent</c> reads <c>.agents</c> when only that exists),
    /// and only inside the root. Null for anything refused, not on disk, or unreadable.
    /// </summary>
    public static InstructionDocument? ReadDocument(string? root, string selectedPath)
    {
        if (string.IsNullOrWhiteSpace(root)) return null;

        // The dot is kept: .github and .claude are the folders an instruction
        // source lives in, and github/ is not one of them.
        var relativePath = DevbookPath.NormalizeKeepingDotFolder(selectedPath);
        if (!IsInstructionRootPath(relativePath)) return null;

        var fullRoot = Path.GetFullPath(root);
        var fullPath = Path.GetFullPath(Path.Combine(fullRoot, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!File.Exists(fullPath) && relativePath.StartsWith(".agent/", StringComparison.OrdinalIgnoreCase))
        {
            var fallbackPath = ".agents/" + relativePath[".agent/".Length..];
            fullPath = Path.GetFullPath(Path.Combine(fullRoot, fallbackPath.Replace('/', Path.DirectorySeparatorChar)));
        }

        if (!fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(fullPath)) return null;

        try
        {
            var info = new FileInfo(fullPath);
            return new InstructionDocument(
                Path.GetFileName(relativePath),
                relativePath.Replace('/', Path.DirectorySeparatorChar),
                InstructionAgent(relativePath),
                "Repository file",
                File.ReadAllText(fullPath),
                info.Length,
                info.LastWriteTimeUtc);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool IsInstructionRootPath(string path) =>
        path.StartsWith(".github/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(".claude/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(".agent/", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith(".agents/", StringComparison.OrdinalIgnoreCase);

    private static string InstructionAgent(string path)
    {
        if (path.StartsWith(".github/", StringComparison.OrdinalIgnoreCase)) return "GitHub Copilot";
        if (path.StartsWith(".claude/", StringComparison.OrdinalIgnoreCase)) return "Claude Code";
        return "Agent instructions";
    }

    private static int AgentOrder(string agent) => agent switch
    {
        "GitHub Copilot" => 0,
        "Claude Code" => 1,
        _ => 2
    };

    private static void AddDocument(
        string root,
        string relativePath,
        string agent,
        string scope,
        List<InstructionDocument> documents,
        HashSet<string> seen,
        List<(string RelativePath, Exception Failure)> unreadable)
    {
        var fullPath = Path.Combine(root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        if (!File.Exists(fullPath)) return;

        AddResolvedDocument(root, fullPath, agent, scope, documents, seen, unreadable);
    }

    private static void AddDocuments(
        string root,
        string relativeDirectory,
        string pattern,
        string agent,
        string scope,
        List<InstructionDocument> documents,
        HashSet<string> seen,
        List<(string RelativePath, Exception Failure)> unreadable)
    {
        var directory = Path.Combine(root, relativeDirectory.Replace('/', Path.DirectorySeparatorChar));
        if (!Directory.Exists(directory)) return;

        // Pruned as it walks, never filtered afterwards: the excluded folders are
        // where the bulk of a clone's directories are, and a walk that enters them
        // to discard what it finds pays for the whole clone to list the handful
        // of files it keeps. InstructionFileWalk says which and why.
        foreach (var fullPath in InstructionFileWalk.EnumerateFiles(root, directory, pattern))
        {
            AddResolvedDocument(root, fullPath, agent, scope, documents, seen, unreadable);
        }
    }

    private static void AddAgentsDocuments(
        string root,
        List<InstructionDocument> documents,
        HashSet<string> seen,
        List<(string RelativePath, Exception Failure)> unreadable)
    {
        foreach (var fullPath in InstructionFileWalk.EnumerateFiles(root, root, "AGENTS.md"))
        {
            AddResolvedDocument(root, fullPath, "Shared agent convention", "Directory-scoped agent instructions", documents, seen, unreadable);
        }
    }

    private static void AddResolvedDocument(
        string root,
        string fullPath,
        string agent,
        string scope,
        List<InstructionDocument> documents,
        HashSet<string> seen,
        List<(string RelativePath, Exception Failure)> unreadable)
    {
        var normalizedFullPath = Path.GetFullPath(fullPath);
        if (!seen.Add(normalizedFullPath)) return;

        var relativePath = Path.GetRelativePath(root, normalizedFullPath);

        // The same predicate the MCP tool refuses a chapter with, asked here so
        // the two cannot drift: what this panel shows is what a session may read,
        // and a source added to the calls above without being added to the
        // predicate disappears here rather than quietly becoming readable there.
        if (!DevbookInstructionSources.IsInstructionSource(relativePath)) return;

        try
        {
            var info = new FileInfo(normalizedFullPath);
            documents.Add(new InstructionDocument(
                Path.GetFileName(relativePath),
                relativePath,
                agent,
                scope,
                File.ReadAllText(normalizedFullPath),
                info.Length,
                info.LastWriteTimeUtc));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            unreadable.Add((relativePath, ex));
        }
    }
}

/// <summary>The repository whose instructions are read, in the terms the reading
/// needs and nothing more.</summary>
/// <param name="Alias">What the devbook-folder port knows the repository by.</param>
/// <param name="CloneDirectory">The local clone, when one is configured.</param>
/// <param name="DevbookFolders">The repository's folder settings, where the
/// instructions area may be turned off.</param>
public sealed record InstructionRepository(
    string Alias,
    string? CloneDirectory,
    IEnumerable<DevbookFolderSetting>? DevbookFolders);

/// <summary>What one repository's instruction documents read as.</summary>
/// <param name="CanEdit">Whether these documents may be written to. False for a
/// branch snapshot, which is a copy of somebody's commit — an edit to it would
/// survive exactly until the next fetch, and for an archived repository's clone (local
/// ADR 0102 §2). Defaults to true so that every caller predating branch loading keeps
/// offering the edit it always offered.</param>
/// <param name="UnreadablePaths">The files found but not readable, so missing from
/// <paramref name="Documents"/>; null or empty when there were none.</param>
public sealed record InstructionSourceListing(
    string? LocalRoot,
    IReadOnlyList<InstructionDocument> Documents,
    string? Message,
    bool CanEdit = true,
    IReadOnlyList<string>? UnreadablePaths = null);

public sealed record InstructionDocument(
    string Title,
    string RelativePath,
    string Agent,
    string Scope,
    string Content,
    long SizeBytes,
    DateTime LastModifiedUtc);
