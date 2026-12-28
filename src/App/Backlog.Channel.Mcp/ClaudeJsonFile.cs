using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Backlog.Channel.Mcp;

/// <summary>
/// One of Claude Code's JSON files, read and edited in place: the document it holds is the
/// person's, so an edit changes only the entries it names and leaves the rest as they were.
/// </summary>
/// <remarks>Claude Code writes <c>.claude.json</c> unlocked, so a temporary file replaces it only
/// while it still reads as it did; else the edit starts over (<see cref="EditAttempts"/>). Accounts
/// may share a file through a link, so the file it leads to is replaced, never the link.</remarks>
internal static class ClaudeJsonFile
{
    /// <summary>How many times <see cref="EditAsync"/> starts over on a file another process keeps
    /// writing before it reports the file as busy.</summary>
    internal const int EditAttempts = 3;

    /// <summary>Indented, as Claude writes these files, and with quotes and non-ASCII text kept
    /// readable: a command line is full of quotes, and a person edits these files by hand.</summary>
    private static readonly JsonSerializerOptions Indented = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly JsonDocumentOptions Lenient = new() { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };

    /// <summary>
    /// The document at <paramref name="path"/>: an empty one when the file is absent or blank,
    /// or the sentence saying why it could not be read — it does not parse, or is not a JSON
    /// object. Writes nothing.
    /// </summary>
    public static async Task<(JsonObject? Root, string? Problem)> ReadAsync(string path, CancellationToken ct)
    {
        var (_, root, problem) = await ReadTextAsync(path, ct).ConfigureAwait(false);
        return (root, problem);
    }

    /// <summary>
    /// Runs <paramref name="edit"/> on the document at <paramref name="path"/> and, when it answers
    /// true, writes the result back in one replace. An absent file is an empty document when
    /// <paramref name="createWhenAbsent"/>, and is left absent otherwise. Answers null, or the
    /// sentence saying why the file was left as it was. <paramref name="beforeReplace"/> is the
    /// test seam before the replace.
    /// </summary>
    public static async Task<string?> EditAsync(
        string path,
        Func<JsonObject, bool> edit,
        bool createWhenAbsent,
        CancellationToken ct,
        Action? beforeReplace = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(edit);

        try
        {
            for (var attempt = 1; ; attempt++)
            {
                var (read, root, problem) = await ReadTextAsync(path, ct).ConfigureAwait(false);
                if (problem is not null) return problem;
                if (read is null && !createWhenAbsent) return null;
                if (!edit(root!)) return null;

                var file = LinkedFile(path);
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(file))!);
                var temporary = $"{file}.{Guid.NewGuid():N}.tmp";
                try
                {
                    await File.WriteAllTextAsync(temporary, root!.ToJsonString(Indented), ct).ConfigureAwait(false);
                    beforeReplace?.Invoke();

                    var now = File.Exists(file) ? await File.ReadAllTextAsync(file, ct).ConfigureAwait(false) : null;
                    if (string.Equals(now, read, StringComparison.Ordinal))
                    {
                        File.Move(temporary, file, overwrite: true);
                        return null;
                    }
                }
                finally
                {
                    if (File.Exists(temporary)) File.Delete(temporary);
                }

                if (attempt == EditAttempts)
                {
                    return $"{path} kept changing while it was being written, so it was left as it was.";
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"{path} could not be written: {ex.Message}";
        }
    }

    /// <summary>The file <paramref name="path"/> leads to through every link, which need not exist;
    /// <paramref name="path"/> itself when it is no link.</summary>
    internal static string LinkedFile(string path)
    {
        try
        {
            // As answered, not FullName: that roots a cut share path in the current folder.
            return File.ResolveLinkTarget(path, returnFinalTarget: true) is { } target ? WithShareRoot(target.ToString()) : path;
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return path;
        }
    }

    /// <summary><paramref name="target"/>, a final link target as .NET answers it, as a full path.</summary>
    /// <remarks>.NET cuts four characters off <c>\\?\UNC\server\share</c>, which leaves
    /// <c>UNC\server\share</c>; every other final target is a full path already.</remarks>
    internal static string WithShareRoot(string target)
    {
        const string cut = @"UNC\";
        return target.StartsWith(cut, StringComparison.OrdinalIgnoreCase) ? @"\\" + target[cut.Length..] : target;
    }

    /// <summary>The file's text (null when absent), its document, or the problem reading it.</summary>
    private static async Task<(string? Text, JsonObject? Root, string? Problem)> ReadTextAsync(string path, CancellationToken ct)
    {
        string? text;
        var file = path;
        try
        {
            file = LinkedFile(path);
            text = await File.ReadAllTextAsync(file, ct).ConfigureAwait(false);
        }
        // Not asked with File.Exists, which answers false for a share that cannot be reached too. A
        // link to a drive that is not connected is no absent file either, so it is a problem below.
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException
            && (file == path || Directory.Exists(Path.GetPathRoot(file))))
        {
            text = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (null, null, $"{path} could not be read: {ex.Message}");
        }

        if (string.IsNullOrWhiteSpace(text)) return (text, [], null);

        try
        {
            return JsonNode.Parse(text, documentOptions: Lenient) is JsonObject root
                ? (text, root, null)
                : (text, null, $"{path} is not a JSON object, so it was left as it was.");
        }
        catch (JsonException ex)
        {
            return (text, null, $"{path} could not be read ({ex.Message}), so it was left as it was.");
        }
    }
}
