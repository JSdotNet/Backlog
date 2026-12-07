using Backlog.Infrastructure.FileSystem;
using Backlog.Modules.Factory.Abstractions;
using Backlog.Modules.Factory.Adapters.FileSystem;
using Backlog.Modules.Factory.Autonomy;
using Backlog.SharedKernel;
using Microsoft.Extensions.Time.Testing;

namespace Backlog.Modules.Factory.Adapters.UnitTests.FileSystem;

/// <summary>
/// The autonomy record on disk (local ADR 0081 §1): one file per repository under
/// <c>factory-autonomy</c> in the storage folder, what survives a new store over the same
/// folder, and a damaged file reading as the default record — never a higher level.
/// </summary>
public sealed class FactoryAutonomyStoreTests : IDisposable
{
    private const string Repository = "JSdotNet/Backlog";

    private readonly TemporaryDirectory _temp = new("factory-autonomy-store-tests");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 12, 4, 9, 0, 0, TimeSpan.Zero));

    private FactoryAutonomy Autonomy() => new(new FactoryAutonomyStore(_temp.Path), new UnknownAutonomyRepositoryFacts(), new UnavailableUserConsent(), _time);

    private string Folder => Path.Combine(_temp.Path, FactoryAutonomyStore.FolderName);

    public void Dispose() => _temp.Dispose();

    [Fact]
    public void The_record_survives_a_new_store_over_the_same_folder()
    {
        var autonomy = Autonomy();
        autonomy.SaveSettings(
            Repository,
            new AutonomyLimits("2M tokens", "300k tokens", 3, 4, 2, 1),
            new AutonomySwitches(false, true, false, 20),
            new AutonomyReviewer(),
            true,
            ["infra/**"],
            "Job");
        autonomy.Lower(Repository, AutonomyLevel.Manual, "Job");
        var saved = autonomy.Get(Repository);

        var read = Autonomy().Get(Repository.ToLowerInvariant());

        Assert.Equal(saved with { ProtectedPaths = [] }, read with { ProtectedPaths = [] });
        Assert.Equal(["infra/**"], read.ProtectedPaths);
        Assert.Equal(AutonomyLevel.Manual, read.Level);
        Assert.Single(Directory.GetFiles(Folder, "*.json"));
        Assert.Contains("\"level\": \"manual\"", File.ReadAllText(Directory.GetFiles(Folder, "*.json")[0]), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("""{ "repositoryAlias": "JSdotNet/Backlog", "level": "unlimited" }""")]
    [InlineData("""{ "repositoryAlias": "JSdotNet/Backlog", "level": 3 }""")]
    [InlineData("""{ "repositoryAlias": "JSdotNet/Backlog", "level": "dark" }""")]
    public void A_damaged_file_reads_as_the_default_record(string text)
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(Path.Combine(Folder, CachePaths.Safe("jsdotnet/backlog") + ".json"), text);

        var record = Autonomy().Get(Repository);

        Assert.Equal(AutonomyRecord.Default(Repository), record);
    }
}
