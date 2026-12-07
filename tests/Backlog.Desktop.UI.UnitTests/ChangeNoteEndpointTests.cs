using System.Text;
using System.Text.Json;

using Backlog.Desktop.UI.Mcp;
using Backlog.Modules.Work.Abstractions.Tasks.Services;
using Backlog.Tests;

namespace Backlog.Desktop.UI.UnitTests;

/// <summary>
/// The route the herdr Changes mod posts a note on a changed line to: <c>201</c> with the saved
/// note, <c>400</c> for a body that is no note, <c>404</c> for a repository Backlog does not know,
/// <c>409</c> for an archived one and <c>413</c> for a body too large — and nothing kept on any
/// refusal.
/// </summary>
public class ChangeNoteEndpointTests
{
    private static readonly TasksRepositoryRef Backlog = new("backlog", "JSdotNet", "Backlog");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static Task<ChangeNoteEndpoint.Reply> PostAsync(
        string json,
        FakeDevbookAnnotationStore store,
        long? contentLength = null,
        params TasksRepositoryRef[] repositories)
    {
        var bytes = Encoding.UTF8.GetBytes(json);

        return ChangeNoteEndpoint.AcceptAsync(
            new MemoryStream(bytes),
            contentLength ?? bytes.Length,
            store,
            new FakeDevbookFolderSource(Path.GetTempPath()),
            new FakeRepositoryDirectory(repositories.Length == 0 ? [Backlog] : repositories),
            Ct);
    }

    private static FakeDevbookAnnotationStore Store() => new() { WritesAt = new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero) };

    [Fact]
    public void The_route_is_change_notes()
    {
        Assert.Equal("/change-notes", ChangeNoteEndpoint.RoutePath);
    }

    [Fact]
    public async Task A_note_is_saved_and_answered_with_where_list_annotations_finds_it()
    {
        var store = Store();

        var reply = await PostAsync(
            """{"repository":"JSdotNet/Backlog","path":"src/App/Program.cs","line":12,"side":"new","excerpt":"var app = builder.Build();","body":"Build after the guard.","session":"0b7c","entry":"aa0235cc-a197-474c-99f9-b7a7b9b0eb8d"}""",
            store);

        Assert.Equal(201, reply.StatusCode);

        using var json = JsonDocument.Parse(reply.Body);
        Assert.Equal("JSdotNet/Backlog", json.RootElement.GetProperty("repository").GetString());
        Assert.Equal("src/App/Program.cs", json.RootElement.GetProperty("chapterPath").GetString());
        Assert.Equal(12, json.RootElement.GetProperty("line").GetInt32());

        var note = Assert.Single(store.All);
        Assert.Equal(12, note.BlockIndex);
        Assert.Equal("src/App/Program.cs", note.ChapterPath);
        Assert.Equal(note.Id, json.RootElement.GetProperty("note").GetProperty("id").GetGuid());
        Assert.EndsWith("Build after the guard.", note.Body, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("""{"repository":"JSdotNet/Backlog","path":"a.cs","body":"no line"}""")]
    [InlineData("""{"repository":"JSdotNet/Backlog","path":"../a.cs","line":1,"body":"outside"}""")]
    [InlineData("""{"repository":"JSdotNet/Backlog","path":"a.cs","line":1,"body":" "}""")]
    public async Task A_body_that_is_no_note_is_400_and_keeps_nothing(string json)
    {
        var store = Store();

        var reply = await PostAsync(json, store);

        Assert.Equal(400, reply.StatusCode);
        Assert.Empty(store.All);
        using var answer = JsonDocument.Parse(reply.Body);
        Assert.False(string.IsNullOrWhiteSpace(answer.RootElement.GetProperty("error").GetString()));
    }

    [Fact]
    public async Task An_unknown_repository_is_404()
    {
        var store = Store();

        var reply = await PostAsync("""{"repository":"someone/else","path":"a.cs","line":1,"body":"hi"}""", store);

        Assert.Equal(404, reply.StatusCode);
        Assert.Empty(store.All);
    }

    [Fact]
    public async Task An_archived_repository_is_409()
    {
        var store = Store();

        var reply = await PostAsync(
            """{"repository":"JSdotNet/Backlog","path":"a.cs","line":1,"body":"hi"}""", store, null, Backlog with { IsArchived = true });

        Assert.Equal(409, reply.StatusCode);
        Assert.Empty(store.All);
    }

    [Fact]
    public async Task A_body_over_the_limit_is_413_whatever_its_length_header_says()
    {
        var store = Store();
        var big = """{"repository":"JSdotNet/Backlog","path":"a.cs","line":1,"body":" """ + new string('x', ChangeNoteEndpoint.MaxBodyBytes) + "\"}";

        Assert.Equal(413, (await PostAsync(big, store)).StatusCode);
        Assert.Equal(413, (await PostAsync(big, store, contentLength: 10)).StatusCode);
        Assert.Empty(store.All);
    }
}
