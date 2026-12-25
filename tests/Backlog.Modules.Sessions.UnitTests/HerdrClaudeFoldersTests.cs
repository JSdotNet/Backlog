using Backlog.Infrastructure.Mcp;
using Backlog.Modules.Sessions.DeliveryRuns;
using Backlog.Modules.Sessions.Extensions;
using Backlog.Modules.Sessions.FileSystem;
using Backlog.Modules.Sessions.GitHub;
using Backlog.Modules.Sessions.Mcp;
using Backlog.Modules.Sessions.Storage;
using Backlog.Modules.Sessions.Subjects;
using Backlog.Modules.Sessions.Sync;
using Backlog.Modules.Sessions.Transcripts;
namespace Backlog.Modules.Sessions.UnitTests;

/// <summary>
/// The Claude folders herdr's accounts add beside <c>~/.claude</c>, read from
/// <c>&lt;herdr app home&gt;/backlog/agent-settings.json</c> by the rules
/// <c>plugins/herdr-ide/mods/backlog-agents/agent-settings.js</c> in JSdotNet/herdr-ide
/// keeps an account by.
/// </summary>
public sealed class HerdrClaudeFoldersTests : IDisposable
{
    private const string Home = "C:/Users/person/.claude";

    private readonly TemporaryDirectory _temp = new("backlog-herdr-folders-tests");

    public void Dispose() => _temp.Dispose();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("""{ "folders": {} }""")]
    [InlineData("""{ "accounts": [] }""")]
    public void No_account_is_claude_home_alone(string? settings) =>
        Assert.Equal([Home], HerdrClaudeFolders.Of(Home, settings));

    [Fact]
    public void Each_account_folder_follows_claude_home_once()
    {
        var folders = HerdrClaudeFolders.Of(Home, """
            { "accounts": [
              { "id": "work", "name": "Work", "provider": "claude", "configDir": "D:/claude/work" },
              { "id": "side", "name": "Side", "configDir": "D:\\claude\\side\\" },
              { "id": "work-2", "name": "Work again", "provider": "claude", "configDir": "d:/Claude/Work" }
            ] }
            """);

        Assert.Equal([Home, "D:/claude/work", "D:/claude/side"], folders);
    }

    /// <summary>herdr refuses an account on ~/.claude outright, so it claims no id and a later
    /// account of the same id still counts.</summary>
    [Fact]
    public void An_account_on_claude_home_claims_no_id()
    {
        var folders = HerdrClaudeFolders.Of(Home, """
            { "accounts": [
              { "id": "work", "name": "Work", "configDir": "C:/Users/person/.claude" },
              { "id": "work", "name": "Work", "configDir": "D:/claude/work" }
            ] }
            """);

        Assert.Equal([Home, "D:/claude/work"], folders);
    }

    [Theory]
    [InlineData("""{ "id": "default", "name": "Default", "configDir": "D:/claude/x" }""")]
    [InlineData("""{ "id": "Not Kebab", "name": "X", "configDir": "D:/claude/x" }""")]
    [InlineData("""{ "id": "x", "name": " ", "configDir": "D:/claude/x" }""")]
    [InlineData("""{ "id": "x", "name": "X", "provider": "copilot", "configDir": "D:/claude/x" }""")]
    [InlineData("""{ "id": "x", "name": "X", "configDir": "claude/x" }""")]
    [InlineData("""{ "id": "x", "name": "X" }""")]
    [InlineData("""{ "id": "x", "name": "X", "configDir": "C:/Users/person/.claude" }""")]
    public void What_herdr_would_not_launch_under_adds_no_folder(string account) =>
        Assert.Equal([Home], HerdrClaudeFolders.Of(Home, $$"""{ "accounts": [{{account}}] }"""));

    [Fact]
    public void The_settings_are_read_from_herdrs_app_home_on_every_call()
    {
        var appHome = Path.Combine(_temp.Path, "herdr-app");
        var folders = new HerdrClaudeFolders(Home, appHome);

        Assert.Equal([Home], folders.Current());

        var backlog = Directory.CreateDirectory(Path.Combine(appHome, "backlog"));
        File.WriteAllText(
            Path.Combine(backlog.FullName, "agent-settings.json"),
            """{ "accounts": [{ "id": "work", "name": "Work", "configDir": "D:/claude/work" }] }""");

        Assert.Equal([Home, "D:/claude/work"], folders.Current());
    }

    [Fact]
    public void The_app_home_is_herdrs_variable_else_its_default()
    {
        Assert.Equal(@"E:\herdr", HerdrClaudeFolders.AppHome(@"E:\herdr", @"C:\Users\person"));
        Assert.Equal(Path.Combine(@"C:\Users\person", ".config", "herdr-app"), HerdrClaudeFolders.AppHome(null, @"C:\Users\person"));
        Assert.Equal(Path.Combine(@"C:\Users\person", ".config", "herdr-app"), HerdrClaudeFolders.AppHome(" ", @"C:\Users\person"));
    }
}
