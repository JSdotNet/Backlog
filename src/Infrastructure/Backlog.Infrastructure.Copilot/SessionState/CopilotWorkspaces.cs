using System.Globalization;

namespace Backlog.Infrastructure.Copilot.SessionState;

/// <summary>
/// One <c>workspace.yaml</c> Copilot CLI left under <c>session-state/&lt;id&gt;/</c>,
/// as the file states it. <see cref="Id"/> falls back to the folder name, which is the
/// session id too, so a descriptor missing its own id field still names its session.
/// </summary>
/// <param name="Id">The <c>id</c> field, or the folder name when the field is absent.</param>
/// <param name="Cwd">The <c>cwd</c> field.</param>
/// <param name="GitRoot">The <c>git_root</c> field.</param>
/// <param name="Repository">The <c>repository</c> field, in <c>owner/name</c> form.</param>
/// <param name="Branch">The <c>branch</c> field.</param>
/// <param name="CreatedAt">The <c>created_at</c> field, when it parses.</param>
/// <param name="UpdatedAt">The <c>updated_at</c> field, when it parses.</param>
/// <param name="WrittenAt">When the descriptor file was last written.</param>
public sealed record CopilotWorkspace(
    string Id,
    string? Cwd,
    string? GitRoot,
    string? Repository,
    string? Branch,
    DateTimeOffset? CreatedAt,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset WrittenAt);

/// <summary>The descriptors read, and how many were found before any cap applied.</summary>
public sealed record CopilotWorkspaceReading(IReadOnlyList<CopilotWorkspace> Workspaces, int Found)
{
    /// <summary>No <c>session-state</c> folder: nothing found, nothing read.</summary>
    public static CopilotWorkspaceReading None { get; } = new([], 0);
}

/// <summary>
/// Reads the <c>workspace.yaml</c> descriptors Copilot CLI keeps under
/// <c>&lt;home&gt;/session-state/</c> into Copilot's own model.
/// <para>
/// Parsed by hand rather than with a YAML library. The file is a flat block of
/// <c>key: value</c> lines with no nesting, no anchors and no multi-line scalars,
/// and taking a package for it would put a YAML parser in the dependency graph of
/// the desktop app to read seven strings. If Copilot ever nests something in here,
/// that trade changes and the package is the right answer then.
/// </para>
/// </summary>
public static class CopilotWorkspaces
{
    /// <summary>
    /// Every descriptor written at or after <paramref name="writtenSince"/> is found and
    /// counted, and only the <paramref name="newest"/> most recently written are read.
    /// <para>
    /// Copilot keeps a folder per session forever — one machine had 705 of them — so
    /// reading all of them would cost a file read per folder to produce rows nobody
    /// scrolls to. The horizon is decided on the file's timestamp before it is opened:
    /// a superset of the sessions whose <c>updated_at</c> is inside it, because a file
    /// is written when the session is updated, never before.
    /// </para>
    /// <para>
    /// Guarded per descriptor: a session's own process may be writing the file, and an
    /// IOException let out of here would cost every descriptor instead of the one it
    /// concerns.
    /// </para>
    /// </summary>
    public static async Task<CopilotWorkspaceReading> ReadAsync(
        string home,
        DateTimeOffset? writtenSince,
        int? newest,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(home);

        var folder = new DirectoryInfo(Path.Combine(home, "session-state"));

        if (!folder.Exists) return CopilotWorkspaceReading.None;

        var descriptors = folder
            .EnumerateDirectories()
            .Select(directory => new FileInfo(Path.Combine(directory.FullName, "workspace.yaml")))
            .Where(descriptor => descriptor.Exists)
            .Where(descriptor => writtenSince is not { } since || descriptor.LastWriteTimeUtc >= since.UtcDateTime)
            .ToList();

        var recent = descriptors
            .OrderByDescending(descriptor => descriptor.LastWriteTimeUtc)
            .Take(newest ?? descriptors.Count);

        var workspaces = new List<CopilotWorkspace>();

        foreach (var descriptor in recent)
        {
            cancellationToken.ThrowIfCancellationRequested();

            string[] lines;

            try
            {
                lines = await File.ReadAllLinesAsync(descriptor.FullName, cancellationToken).ConfigureAwait(false);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            var workspace = Parse(lines, descriptor.Directory!.Name, new DateTimeOffset(descriptor.LastWriteTimeUtc, TimeSpan.Zero));

            if (workspace is not null) workspaces.Add(workspace);
        }

        return new CopilotWorkspaceReading(workspaces, descriptors.Count);
    }

    /// <summary>One descriptor's lines, or null when neither the file nor its folder
    /// names a session.</summary>
    internal static CopilotWorkspace? Parse(IEnumerable<string> lines, string folderName, DateTimeOffset writtenAt)
    {
        var fields = Fields(lines);
        var id = Value(fields, "id") ?? folderName;

        if (string.IsNullOrWhiteSpace(id)) return null;

        return new CopilotWorkspace(
            Id: id,
            Cwd: Value(fields, "cwd"),
            GitRoot: Value(fields, "git_root"),
            Repository: Value(fields, "repository"),
            Branch: Value(fields, "branch"),
            CreatedAt: Timestamp(fields, "created_at"),
            UpdatedAt: Timestamp(fields, "updated_at"),
            WrittenAt: writtenAt);
    }

    /// <summary>
    /// The flat <c>key: value</c> pairs. The first occurrence of a key is kept, because
    /// a repeated key in a flat block is malformed and the first one is the one Copilot
    /// wrote.
    /// <para>
    /// Indented lines are skipped rather than parsed. An indented line is a child of
    /// something, and this reader does not claim to understand structure; treating
    /// it as a top-level key would invent one.
    /// </para>
    /// </summary>
    private static Dictionary<string, string> Fields(IEnumerable<string> lines)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in lines)
        {
            if (line.Length == 0 || char.IsWhiteSpace(line[0]) || line[0] is '#' or '-') continue;

            var separator = line.IndexOf(':', StringComparison.Ordinal);

            if (separator <= 0) continue;

            var key = line[..separator].Trim();
            var value = line[(separator + 1)..].Trim().Trim('"', '\'');

            if (key.Length != 0 && value.Length != 0) fields.TryAdd(key, value);
        }

        return fields;
    }

    private static string? Value(Dictionary<string, string> fields, string key) =>
        fields.TryGetValue(key, out var value) ? value : null;

    private static DateTimeOffset? Timestamp(Dictionary<string, string> fields, string key) =>
        Value(fields, key) is { } text
        && DateTimeOffset.TryParse(
            text,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal,
            out var value)
            ? value
            : null;
}
