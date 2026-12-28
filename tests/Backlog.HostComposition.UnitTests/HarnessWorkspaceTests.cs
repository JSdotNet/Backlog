extern alias DesktopHarness;

using System.Runtime.Versioning;

using Backlog.Infrastructure.FileSystem;

using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Backlog.HostComposition.UnitTests;

/// <summary>
/// <c>BACKLOG_DESKTOP_WORKSPACE_PATH</c>: the opt-in that gives the desktop web harness a
/// workspace of its own instead of the per-user one every worktree shares, and leaves the
/// desktop head's composition alone.
/// </summary>
public sealed class HarnessWorkspaceTests : IDisposable
{
    private readonly TemporaryDirectory _temp = new("backlog-harness-workspace");

    public void Dispose() => _temp.Dispose();

    /// <summary>The harness as the AppHost starts it — Development, for provider
    /// validation — with its own workspace store left in place, and only GitHub cut off.</summary>
    private sealed class UnreplacedHarness : WebApplicationFactory<DesktopHarness::Program>
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder) => builder
            .UseEnvironment("Development")
            .ConfigureTestServices(services => services.IsolateGitHub());
    }

    /// <summary>
    /// The harness's own <c>Program</c>, with nothing replacing the store it composes.
    /// <see cref="HarnessIsolation"/> sets the variable for this process, into its
    /// temporary folder, so the store has to land there.
    /// </summary>
    [Fact]
    public async Task With_the_variable_set_the_harness_composes_its_workspace_under_that_folder()
    {
        _ = HarnessIsolation.Root;
        var folder = Environment.GetEnvironmentVariable("BACKLOG_DESKTOP_WORKSPACE_PATH");
        Assert.False(string.IsNullOrEmpty(folder));

        var harness = new UnreplacedHarness();

        try
        {
            IsolatedGitHub.AssertIn(harness.Services);

            var workspace = harness.Services.GetRequiredService<WorkspaceSettingsStore>();

            Assert.Equal(Path.GetFullPath(folder), workspace.DefaultRootDirectory, ignoreCase: true);
            Assert.Equal(Path.GetFullPath(folder), workspace.RootDirectory, ignoreCase: true);
            Assert.StartsWith(Path.GetFullPath(folder), Path.GetFullPath(workspace.DatabasePath), StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await harness.DisposeAsync();
            HarnessDatabases.Release(folder);
        }
    }

    [Fact]
    public void A_named_folder_holds_the_settings_file_and_the_database()
    {
        var factory = DesktopHarness::Backlog.Desktop.WebHarness.HarnessWorkspace.SettingsFrom(_temp.Path);

        Assert.NotNull(factory);
        var workspace = factory(new ServiceCollection().BuildServiceProvider());

        Assert.Equal(_temp.Path, workspace.RootDirectory, ignoreCase: true);
        Assert.Equal(_temp.Path, Path.GetDirectoryName(workspace.DatabasePath), ignoreCase: true);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Unset_the_harness_keeps_the_default_workspace(string? value) =>
        Assert.Null(DesktopHarness::Backlog.Desktop.WebHarness.HarnessWorkspace.SettingsFrom(value));

    /// <summary>
    /// The default the harness falls back to and the desktop head always takes: the store
    /// by its type, whose parameterless constructor reads the per-user folder. Asked of the
    /// registration rather than resolved, so the test reads no person's workspace.
    /// </summary>
    [Fact]
    [SupportedOSPlatform("windows")]
    public void The_desktop_head_composes_the_default_workspace()
    {
        var services = MauiDesktopCompositionTests.MauiShapedServices(_temp.Path);

        var composed = services.First(descriptor => descriptor.ServiceType == typeof(WorkspaceSettingsStore));

        Assert.Equal(typeof(WorkspaceSettingsStore), composed.ImplementationType);
        Assert.Null(composed.ImplementationFactory);
    }
}
