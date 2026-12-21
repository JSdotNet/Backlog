using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// One of Claude Code's JSON files, read and edited in place: the document it holds is the
/// person's, so an edit changes only the entries it names and leaves the rest as they were.
/// </summary>
/// <remarks>Claude Code writes <c>.claude.json</c> constantly and unlocked, so a write goes to a
/// temporary file beside it and replaces the file only while it still reads as it did; otherwise
/// the edit starts over, up to <see cref="EditAttempts"/> times.</remarks>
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

                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
                var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
                try
                {
                    await File.WriteAllTextAsync(temporary, root!.ToJsonString(Indented), ct).ConfigureAwait(false);
                    beforeReplace?.Invoke();

                    var now = File.Exists(path) ? await File.ReadAllTextAsync(path, ct).ConfigureAwait(false) : null;
                    if (string.Equals(now, read, StringComparison.Ordinal))
                    {
                        File.Move(temporary, path, overwrite: true);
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

    /// <summary>The file's text (null when absent), its document, or the problem reading it.</summary>
    private static async Task<(string? Text, JsonObject? Root, string? Problem)> ReadTextAsync(string path, CancellationToken ct)
    {
        string? text;
        try
        {
            text = File.Exists(path) ? await File.ReadAllTextAsync(path, ct).ConfigureAwait(false) : null;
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
