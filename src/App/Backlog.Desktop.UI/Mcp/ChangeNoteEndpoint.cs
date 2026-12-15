using System.Text.Json;
using System.Text.Json.Serialization;

using Backlog.Modules.Devbook.Abstractions;
using Backlog.Modules.Devbook.Adapters.Mcp;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using JSdotNet.Domain.Results;

namespace Backlog.Desktop.UI.Mcp;

/// <summary>
/// The route the herdr Changes mod posts a note on a changed line to: <c>POST /change-notes</c>,
/// on the MCP listener behind the same <c>Origin</c> check and bearer token as <c>/mcp</c>, and
/// for the Herdr mods grant alone (<see cref="McpScopePolicies.RoutePolicy"/>, local ADR 0058 §4).
/// The body is a <see cref="ChangeNoteRequest"/> as JSON — <c>repository</c>, <c>path</c>,
/// <c>line</c>, <c>body</c>, and <c>side</c>, <c>excerpt</c>, <c>session</c> and <c>entry</c>
/// where known — saved through <see cref="ChangeNotes.Post"/> as one of Backlog's private notes,
/// which the session reads with <c>list_annotations</c>.
/// <para>
/// It answers <c>201</c> with the saved note (<see cref="ChangeNotePayload"/>), <c>400</c> for a
/// body it cannot read or a note it refuses, <c>404</c> for a repository Backlog does not know,
/// <c>409</c> for an archived one, and <c>413</c> for a body over <see cref="MaxBodyBytes"/>.
/// </para>
/// <para>
/// A route rather than a tool on <c>/mcp</c> because only the app grants <c>herdr:mods</c>: no
/// agent can hold the scope it requires, so no session can post a note in the person's name.
/// </para>
/// </summary>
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
            Error { Type: ErrorType.NotFound } error => Refused(404, error.Message, error.Code),
            Error { Type: ErrorType.Conflict } error => Refused(409, error.Message, error.Code),
            Error error => Refused(400, error.Message, error.Code),
            Failure { Error: { Type: ErrorType.NotFound } error } => Refused(404, error.Message, error.Code),
            Failure { Error: { Type: ErrorType.Conflict } error } => Refused(409, error.Message, error.Code),
            Failure { Error: var error } => Refused(400, error.Message, error.Code),
            _ => Refused(400, "The note was refused."),
        };
    }

    private static Reply Refused(int statusCode, string reason, string? code = null) =>
        new(statusCode, JsonSerializer.SerializeToUtf8Bytes(new { error = reason, code }, Json));
}
