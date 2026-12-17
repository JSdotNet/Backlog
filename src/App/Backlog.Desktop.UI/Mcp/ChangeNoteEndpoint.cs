using System.Text.Json;
using System.Text.Json.Serialization;

using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.Mcp;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using JSdotNet.Domain.Results;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// The route the herdr Changes mod posts a note on a changed line to: <c>POST /change-notes</c>,
/// behind <c>/mcp</c>'s guard and for the Herdr mods grant alone (<see cref="McpScopePolicies.RoutePolicy"/>).
/// The body is a <see cref="ChangeNoteRequest"/> as JSON, saved through <see cref="ChangeNotes.Post"/>
/// as a private note. Answers <c>201</c> with the <see cref="ChangeNotePayload"/>, <c>400</c> for an
/// unreadable or refused note, <c>404</c> for an unknown repository, <c>409</c> for an archived
/// one, and <c>413</c> for a body over <see cref="MaxBodyBytes"/>.
/// </summary>
/// <remarks>Decision: local ADR 0058 §4; a route, so no session can post a note in the person's name.</remarks>
public static class ChangeNoteEndpoint
{
    /// <summary>Where the route is served, under the listener's address.</summary>
    public const string RoutePath = "/change-notes";

    /// <summary>The largest body read: a note and its line, not a file.</summary>
    public const int MaxBodyBytes = 64 * 1024;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>What to send: the status code and the JSON body.</summary>
    public sealed record Reply(int StatusCode, byte[] Body)
    {
        public const string ContentType = "application/json; charset=utf-8";
    }

    private sealed record Body(
        [property: JsonPropertyName("repository")] string? Repository,
        [property: JsonPropertyName("path")] string? Path,
        [property: JsonPropertyName("line")] int? Line,
        [property: JsonPropertyName("body")] string? Note,
        [property: JsonPropertyName("side")] string? Side,
        [property: JsonPropertyName("excerpt")] string? Excerpt,
        [property: JsonPropertyName("session")] string? Session,
        [property: JsonPropertyName("entry")] Guid? Entry);

    /// <summary>Reads, saves and answers one note.</summary>
    public static async Task<Reply> AcceptAsync(
        Stream body,
        long? contentLength,
        IDevbookAnnotationStore annotations,
        IDevbookFolderSource folders,
        IRepositoryDirectory repositories,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(body);
        ArgumentNullException.ThrowIfNull(annotations);
        ArgumentNullException.ThrowIfNull(folders);
        ArgumentNullException.ThrowIfNull(repositories);

        if (contentLength > MaxBodyBytes) return Refused(413, "The note is larger than a note is.");

        Body? read;

        try
        {
            using var buffer = new MemoryStream();
            var chunk = new byte[16 * 1024];
            int count;

            while ((count = await body.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) > 0)
            {
                if (buffer.Length + count > MaxBodyBytes) return Refused(413, "The note is larger than a note is.");

                buffer.Write(chunk, 0, count);
            }

            read = buffer.Length == 0 ? null : JsonSerializer.Deserialize<Body>(buffer.ToArray(), Json);
        }
        catch (JsonException)
        {
            return Refused(400, "The body is not a JSON note.");
        }

        if (read is null) return Refused(400, "The body is not a JSON note.");
        if (read.Line is not { } line) return Refused(400, "A note names its line.");

        var request = new ChangeNoteRequest(read.Repository, read.Path, line, read.Note, read.Side, read.Excerpt, read.Session, read.Entry);

        return ChangeNotes.Post(annotations, folders, repositories, request) switch
        {
            Ok<ChangeNotePayload> ok => new Reply(201, JsonSerializer.SerializeToUtf8Bytes(ok.Value, Json)),
            Failure { Error: { Type: ErrorType.NotFound } error } => Refused(404, error.Message, error.Code),
            Failure { Error: { Type: ErrorType.Conflict } error } => Refused(409, error.Message, error.Code),
            Failure { Error: var error } => Refused(400, error.Message, error.Code),
        };
    }

    private static Reply Refused(int statusCode, string reason, string? code = null) =>
        new(statusCode, JsonSerializer.SerializeToUtf8Bytes(new { error = reason, code }, Json));
}
