using System.Text.Json.Nodes;

using Backlog.SharedKernel.Storage;

namespace Backlog.SharedKernel.UnitTests;

/// <summary>
/// Editing a JSON file another program writes too: an edit starts over when the file changed under it, and
/// a link is followed and kept.
/// </summary>
public sealed class LinkedJsonFileTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("linked-json-file");

    public void Dispose() => _temp.Dispose();

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_edit_of_a_file_written_meanwhile_starts_over_on_what_it_holds_now()
    {
        var path = _temp.Combine("settings.json");
        File.WriteAllText(path, """{ "count": 1 }""");
        var writes = 0;

        var problem = await LinkedJsonFile.EditAsync(
            path,
            Mark,
            createWhenAbsent: false,
            beforeReplace: () =>
            {
                if (writes++ == 0) File.WriteAllText(path, """{ "count": 2 }""");
            },
            Ct);

        Assert.Null(problem);
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse("""{ "count": 2, "mark": true }"""), JsonNode.Parse(File.ReadAllText(path))));
        Assert.Equal([path], Directory.GetFileSystemEntries(_temp.Path));
    }

    [Fact]
    public async Task A_file_that_keeps_changing_is_left_as_it_was_and_named()
    {
        var path = _temp.Combine("settings.json");
        File.WriteAllText(path, "{}");
        var writes = 0;

        var problem = await LinkedJsonFile.EditAsync(
            path,
            Mark,
            createWhenAbsent: false,
            beforeReplace: () => File.WriteAllText(path, $$"""{ "count": {{++writes}} }"""),
            Ct);

        Assert.Equal($"{path} kept changing while it was being written, so it was left as it was.", problem);
        Assert.Equal(LinkedJsonFile.EditAttempts, writes);
        Assert.Equal([path], Directory.GetFileSystemEntries(_temp.Path));
        Assert.False(JsonNode.Parse(File.ReadAllText(path))!.AsObject().ContainsKey("mark"));
    }

    [Fact]
    public async Task An_edit_through_a_link_writes_its_target_and_keeps_the_link()
    {
        var target = _temp.Combine("target.json");
        var link = _temp.Combine("link.json");
        File.WriteAllText(target, "{}");
        DirectoryLinks.CreateFileLinkOrSkip(link, target);

        var problem = await LinkedJsonFile.EditAsync(link, Mark, createWhenAbsent: false, Ct);

        Assert.Null(problem);
        Assert.Equal(target, new FileInfo(link).LinkTarget);
        Assert.True((bool?)JsonNode.Parse(File.ReadAllText(target))!["mark"]);
    }

    [Theory]
    [InlineData(@"UNC\server\share\settings.json", @"\\server\share\settings.json")]
    [InlineData(@"\\server\share\settings.json", @"\\server\share\settings.json")]
    [InlineData(@"C:\shared\settings.json", @"C:\shared\settings.json")]
    [InlineData(@"C:\UNC\settings.json", @"C:\UNC\settings.json")]
    public void A_final_link_target_on_a_network_share_reads_as_the_share_path(string answered, string expected) =>
        Assert.Equal(expected, LinkedJsonFile.WithShareRoot(answered));

    private static bool Mark(JsonObject root)
    {
        root["mark"] = true;
        return true;
    }
}
